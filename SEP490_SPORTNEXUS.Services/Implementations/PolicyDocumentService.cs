using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Admin quản lý văn bản chính sách (file PDF); mỗi lần thêm / sửa / xóa đều báo mọi tài khoản (PolicyNotice)</summary>
    public class PolicyDocumentService : IPolicyDocumentService
    {
        private const string Table = "PolicyDocuments";
        private const int MaxNoteLength = 500;
        private static readonly string[] Types = { PolicyDocument.Terms, PolicyDocument.Privacy, PolicyDocument.Other };

        private readonly ApplicationDbContext _context;

        public PolicyDocumentService(ApplicationDbContext context)
        {
            _context = context;
        }

        private static ApiResponse<T> Res<T>(int code, string message, T data = default!) => new() { StatusCode = code, Message = message, Data = data };

        private static PolicyDocumentResponse ToResponse(PolicyDocument d) => new() { Id = d.Id, Type = d.Type, Title = d.Title, FileUrl = d.FileUrl, UpdatedAt = d.UpdatedAt };

        private static object Audit(PolicyDocument d) => new { d.Id, d.Type, d.Title, d.FileUrl };

        private static string Note(string? note) => string.IsNullOrWhiteSpace(note) ? "" : $" Nội dung thay đổi: {note.Trim()}";

        /// <summary>Lỗi của tên, link file, tóm tắt thay đổi; null = hợp lệ</summary>
        private static string? Validate(PolicyDocumentRequest? r)
        {
            if (string.IsNullOrWhiteSpace(r?.Title)) return "Vui lòng nhập tên văn bản";
            if (r.Title.Trim().Length > 255) return "Tên văn bản tối đa 255 ký tự";
            var url = r.FileUrl?.Trim() ?? "";
            if (url.Length is 0 or > 1000 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || !uri.AbsolutePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                return "Vui lòng tải lên file PDF của văn bản (fileUrl là link https tới file .pdf)";
            if (r.ChangeNote?.Trim().Length > MaxNoteLength) return $"Tóm tắt thay đổi tối đa {MaxNoteLength} ký tự";
            return null;
        }

        public async Task<ApiResponse<List<PolicyDocumentResponse>>> GetAllAsync()
        {
            var docs = await _context.PolicyDocuments.AsNoTracking().Where(d => !d.IsDeleted).OrderBy(d => d.CreatedAt).ToListAsync();
            return Res(200, "Success", docs.OrderBy(d => Array.IndexOf(Types, d.Type)).Select(ToResponse).ToList());
        }

        public async Task<ApiResponse<PolicyDocumentResponse?>> CreateAsync(Guid adminId, PolicyDocumentRequest? request)
        {
            var error = Validate(request);
            if (error != null) return Res<PolicyDocumentResponse?>(400, error);
            var type = string.IsNullOrWhiteSpace(request!.Type) ? PolicyDocument.Other : request.Type.Trim().ToUpperInvariant();
            if (!Types.Contains(type)) return Res<PolicyDocumentResponse?>(400, $"type chỉ nhận: {string.Join(", ", Types)}");
            if (type != PolicyDocument.Other)
            {
                var existing = await _context.PolicyDocuments.Where(d => d.Type == type && !d.IsDeleted).Select(d => d.Title).FirstOrDefaultAsync();
                if (existing != null) return Res<PolicyDocumentResponse?>(409, $"Đã có \"{existing}\", hãy sửa văn bản đó thay vì thêm mới");
            }

            var doc = new PolicyDocument { Id = Guid.NewGuid(), Type = type, Title = request.Title!.Trim(), FileUrl = request.FileUrl!.Trim() };
            _context.PolicyDocuments.Add(doc);
            AuditTrail.Add(_context, adminId, AuditTrail.CreatePolicyDocument, Table, null, Audit(doc));
            PolicyNotice.Add(_context, adminId, $"Hệ thống vừa ban hành \"{doc.Title}\".{Note(request.ChangeNote)}", doc.Id);
            try { await _context.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
            { return Res<PolicyDocumentResponse?>(409, $"Đã có \"{doc.Title}\", vui lòng tải lại danh sách"); }
            return Res<PolicyDocumentResponse?>(201, "Đã thêm văn bản và gửi thông báo tới mọi tài khoản", ToResponse(doc));
        }

        public async Task<ApiResponse<PolicyDocumentResponse?>> UpdateAsync(Guid adminId, Guid id, PolicyDocumentRequest? request)
        {
            var error = Validate(request);
            if (error != null) return Res<PolicyDocumentResponse?>(400, error);
            var doc = await _context.PolicyDocuments.FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted);
            if (doc == null) return Res<PolicyDocumentResponse?>(404, "Không tìm thấy văn bản");
            if (!string.IsNullOrWhiteSpace(request!.Type) && !request.Type.Trim().Equals(doc.Type, StringComparison.OrdinalIgnoreCase))
                return Res<PolicyDocumentResponse?>(400, "Không đổi được loại văn bản");

            string oldTitle = doc.Title, title = request.Title!.Trim(), url = request.FileUrl!.Trim();
            bool newFile = url != doc.FileUrl;
            if (!newFile && title == oldTitle) return Res<PolicyDocumentResponse?>(200, "Không có gì thay đổi", ToResponse(doc));

            var before = Audit(doc);
            doc.Title = title; doc.FileUrl = url; doc.UpdatedAt = DateTimeOffset.UtcNow;
            AuditTrail.Add(_context, adminId, AuditTrail.UpdatePolicyDocument, Table, before, Audit(doc));
            var renamed = title == oldTitle ? "" : $" (tên trước đây: \"{oldTitle}\")";
            PolicyNotice.Add(_context, adminId, $"\"{title}\"{renamed} {(newFile ? "vừa có bản mới" : "vừa đổi tên")}.{Note(request.ChangeNote)}", doc.Id);
            await _context.SaveChangesAsync();
            return Res<PolicyDocumentResponse?>(200, "Đã cập nhật văn bản và gửi thông báo tới mọi tài khoản", ToResponse(doc));
        }

        public async Task<ApiResponse<object?>> DeleteAsync(Guid adminId, Guid id)
        {
            var doc = await _context.PolicyDocuments.FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted);
            if (doc == null) return Res<object?>(404, "Không tìm thấy văn bản");
            if (doc.Type != PolicyDocument.Other) return Res<object?>(400, $"Màn đăng ký cần \"{doc.Title}\" nên không xóa được, hãy tải bản mới để thay thế");

            doc.IsDeleted = true;
            AuditTrail.Add(_context, adminId, AuditTrail.DeletePolicyDocument, Table, Audit(doc), null);
            PolicyNotice.Add(_context, adminId, $"\"{doc.Title}\" không còn áp dụng.");
            await _context.SaveChangesAsync();
            return Res<object?>(200, "Đã xóa văn bản và gửi thông báo tới mọi tài khoản");
        }
    }
}
