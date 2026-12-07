# -*- coding: utf-8 -*-
"""Mô tả chức năng của các hàm chưa có comment <summary> trong mã nguồn (tên hàm bỏ hậu tố Async).
python fn_desc.py <modules.json>: điền 'desc' còn thiếu vào modules.json."""
import json
import sys

D = {
 'AccountRules': {
  'IsValidEmail': 'Kiểm tra định dạng email (có @, tên miền, tối đa độ dài cho phép)',
  'IsValidPhone': 'Kiểm tra số điện thoại Việt Nam 10 chữ số, đầu số hợp lệ',
  'IsValidUsername': 'Kiểm tra tên đăng nhập 3 - 30 ký tự, không dấu, không khoảng trắng',
  'NormalizeEmail': 'Chuẩn hóa email: bỏ khoảng trắng, chuyển chữ thường',
  'ValidateFullName': 'Kiểm tra họ tên bắt buộc, tối đa 100 ký tự',
  'ValidatePassword': 'Kiểm tra mật khẩu bắt buộc, tối thiểu 6 ký tự'},
 'AccountService': {
  'Create': 'Admin tạo tài khoản mới (kiểm tra trùng username / SĐT / email, gán vai trò)',
  'Delete': 'Admin xóa mềm tài khoản',
  'GetAll': 'Admin xem danh sách tài khoản, lọc theo vai trò / trạng thái / từ khóa, phân trang',
  'GetById': 'Admin xem chi tiết 1 tài khoản',
  'GetByPhone': 'Tìm tài khoản theo số điện thoại',
  'LookupByPhone': 'Tra cứu nhanh người chơi theo SĐT (thêm bạn vào đơn / kèo)',
  'ToggleStatus': 'Admin khóa / mở khóa tài khoản',
  'Update': 'Admin cập nhật thông tin tài khoản'},
 'AdminDashboardService': {'GetOverview': 'Số liệu tổng quan cho Admin (người dùng, cơ sở, đơn đặt, doanh thu) theo khoảng ngày'},
 'AdminFacilityReviewService': {
  'GetById': 'Admin xem chi tiết 1 đánh giá sân', 'GetReviews': 'Admin xem danh sách đánh giá sân, lọc theo sao / trạng thái / ngày / từ khóa',
  'GetStatistics': 'Thống kê đánh giá toàn hệ thống', 'Hide': 'Admin ẩn đánh giá vi phạm (bắt buộc lý do)', 'Unhide': 'Admin hiển thị lại đánh giá đã ẩn'},
 'AdminFacilityService': {
  'Approve': 'Admin duyệt cơ sở chờ duyệt', 'GetFacilities': 'Admin xem danh sách cơ sở, lọc theo trạng thái duyệt / khóa',
  'GetFacilityDetail': 'Admin xem chi tiết cơ sở', 'GetStatistics': 'Thống kê số cơ sở theo trạng thái',
  'Lock': 'Admin khóa cơ sở (bắt buộc lý do)', 'Reject': 'Admin từ chối cơ sở (bắt buộc lý do)', 'Unlock': 'Admin mở khóa cơ sở'},
 'AdminFairPlayService': {
  'Adjust': 'Admin cộng / trừ điểm Fair Play của người chơi (tối đa 100 điểm mỗi lần, bắt buộc lý do)',
  'GetRatings': 'Admin xem danh sách đánh giá Fair Play giữa người chơi', 'GetSettings': 'Xem cấu hình điểm tối thiểu để nhận suất',
  'GetStatistics': 'Thống kê phân bố điểm Fair Play', 'GetUserDetail': 'Admin xem điểm, lịch sử và đánh giá của 1 người chơi',
  'GetUsers': 'Admin xem danh sách người chơi theo điểm Fair Play', 'SetClaimBan': 'Admin cấm / gỡ cấm người chơi nhận suất ghép kèo',
  'SetRatingHidden': 'Admin ẩn / hiện đánh giá Fair Play', 'UpdateSettings': 'Admin đổi điểm tối thiểu để nhận suất (0 - 100)'},
 'AdminLfgService': {
  'CancelCard': 'Admin hủy kèo vi phạm, hoàn tiền người tham gia, tùy chọn hủy cả đơn đặt sân', 'GetCardDetail': 'Admin xem chi tiết kèo',
  'GetCards': 'Admin xem danh sách kèo, lọc theo trạng thái / chủ kèo / ngày', 'GetStatistics': 'Thống kê số kèo theo trạng thái'},
 'AdminMasterDataService': {
  'CreateAmenity': 'Admin thêm tiện ích', 'CreateSport': 'Admin thêm môn thể thao', 'DeleteSport': 'Admin xóa mềm môn thể thao',
  'GetAmenities': 'Admin xem danh sách tiện ích (kể cả đã xóa)', 'GetSports': 'Admin xem danh sách môn thể thao (kể cả đã xóa)',
  'RestoreAmenity': 'Admin khôi phục tiện ích đã xóa', 'RestoreSport': 'Admin khôi phục môn thể thao đã xóa',
  'UpdateAmenity': 'Admin sửa tiện ích', 'UpdateSport': 'Admin sửa môn thể thao (tên, thời lượng ca mặc định, luật tính điểm)'},
 'AdminNotificationService': {
  'CreateBroadcast': 'Admin gửi / hẹn giờ thông báo hàng loạt theo nhóm (ALL / PLAYER / OWNER / danh sách người dùng)',
  'GetBroadcast': 'Admin xem chi tiết 1 đợt thông báo', 'GetBroadcasts': 'Admin xem danh sách đợt thông báo theo trạng thái',
  'GetStatistics': 'Thống kê thông báo đã gửi / đã đọc trong N ngày'},
 'AdminTeamService': {
  'DisbandTeam': 'Admin giải tán đội (không cho khi đội đang thi đấu)', 'GetStatistics': 'Thống kê số đội theo trạng thái',
  'GetTeamDetail': 'Admin xem chi tiết đội, thành viên, lời mời', 'GetTeams': 'Admin xem danh sách đội, lọc theo đội trưởng / trạng thái',
  'LockTeam': 'Admin khóa đội, hủy các lời mời đang chờ', 'UnlockTeam': 'Admin mở khóa đội'},
 'AdminTournamentService': {
  'GetStatistics': 'Thống kê số giải theo trạng thái', 'GetTournaments': 'Admin xem danh sách giải, lọc theo trạng thái / cơ sở / chủ sân / khóa',
  'SetLock': 'Admin khóa / mở khóa giải tổng (bảng con khóa theo)'},
 'AdminWalletService': {
  'AdjustBalance': 'Admin điều chỉnh số dư ví (cộng / trừ, bắt buộc lý do)', 'GetCommission': 'Xem % hoa hồng nền tảng trên đơn đặt sân',
  'GetStatistics': 'Thống kê dòng tiền toàn hệ thống', 'GetTransactions': 'Admin xem giao dịch, lọc theo loại / trạng thái / ngày',
  'GetWalletDetail': 'Admin xem chi tiết ví và giao dịch của 1 người dùng', 'GetWallets': 'Admin xem danh sách ví',
  'UpdateCommission': 'Admin đổi % hoa hồng nền tảng (0 - 100)'},
 'AiAssistantService': {
  'CreateSession': 'Tạo cuộc trò chuyện mới với trợ lý AI', 'DeleteSession': 'Xóa cuộc trò chuyện của mình',
  'GetMessages': 'Xem tin nhắn trong cuộc trò chuyện', 'GetSessions': 'Xem danh sách cuộc trò chuyện của mình'},
 'AuthService': {
  'ChangePassword': 'Đổi mật khẩu (kiểm tra mật khẩu cũ)', 'DeleteMyAccount': 'Người dùng tự xóa tài khoản (xác nhận mật khẩu)',
  'ForgotPassword': 'Gửi OTP đặt lại mật khẩu qua email / SĐT', 'GetProfile': 'Xem hồ sơ của mình',
  'Login': 'Đăng nhập bằng username / SĐT / email và mật khẩu, trả JWT + refresh token',
  'LoginWithFacebook': 'Đăng nhập / đăng ký bằng Facebook access token', 'LoginWithGoogle': 'Đăng nhập / đăng ký bằng Google ID token',
  'Logout': 'Đăng xuất, thu hồi refresh token', 'RefreshToken': 'Cấp lại access token từ refresh token',
  'RegisterAdmin': 'Tạo tài khoản Admin (chỉ Admin)', 'Register': 'Đăng ký tài khoản người chơi / chủ sân (SĐT đã xác thực Firebase)',
  'ResetPassword': 'Đặt lại mật khẩu bằng OTP', 'SendEmailOtp': 'Gửi OTP xác thực email', 'SendOtp': 'Gửi OTP theo mục đích (đăng ký, quên mật khẩu)',
  'UpdateProfile': 'Cập nhật hồ sơ (họ tên, ngày sinh, giới tính, ảnh, mô tả)', 'UploadAvatar': 'Tải ảnh đại diện lên Cloudinary',
  'VerifyEmail': 'Xác thực email bằng OTP', 'VerifyOtp': 'Kiểm tra OTP còn hiệu lực'},
 'BookingService': {
  'AddParticipants': 'Chủ đơn thêm bạn vào đơn chia tiền', 'AdminCancelBooking': 'Admin hủy đơn, hoàn tiền theo tỷ lệ chỉ định',
  'CancelBooking': 'Người chơi hủy đơn, hoàn tiền theo chính sách thời gian', 'CreateBooking': 'Đặt sân: trả đủ hoặc chia tiền với bạn, giữ tiền (escrow)',
  'CreateWalkInBooking': 'Chủ sân tạo đơn cho khách vãng lai tại quầy', 'GetAdminBookingDetail': 'Admin xem chi tiết đơn',
  'GetAdminBookings': 'Admin xem danh sách đơn toàn hệ thống', 'GetAdminBookingStatistics': 'Thống kê đơn đặt sân cho Admin',
  'GetBookingDetail': 'Xem chi tiết đơn (chủ đơn / thành viên / chủ sân)', 'GetCancellationReasons': 'Danh sách lý do hủy đơn mẫu',
  'GetDynamicQrTicket': 'Lấy vé QR động (đổi theo khung thời gian) để check-in', 'GetMyBookings': 'Xem lịch sử đơn của mình theo trạng thái',
  'GetOwnerBookings': 'Chủ sân xem đơn tại cơ sở của mình', 'GetUpcomingBookings': 'Xem các đơn sắp diễn ra',
  'JoinBooking': 'Thành viên xác nhận tham gia và trả phần tiền của đơn chia tiền', 'OwnerCancelBooking': 'Chủ sân hủy đơn, hoàn 100% cho người chơi',
  'OwnerManualCheckIn': 'Chủ sân check-in thủ công cho người chơi'},
 'CheckInService': {'RateFairPlay': 'Đánh giá Fair Play người chơi cùng trận sau khi kết thúc', 'ScanQrCode': 'Chủ sân quét QR vé để check-in (đơn đặt / kèo / giải)'},
 'CloudinaryStorageService': {'UploadImage': 'Tải ảnh lên Cloudinary, trả về đường dẫn https'},
 'CommunityService': {
  'CreateComment': 'Bình luận / trả lời bình luận bài viết', 'CreatePost': 'Đăng bài cộng đồng (ảnh, môn, đính kèm kèo / giải)',
  'DeleteComment': 'Xóa bình luận (của mình hoặc trong bài của mình), xóa kèm câu trả lời', 'DeletePost': 'Xóa bài viết của mình',
  'GetComments': 'Xem bình luận của bài viết, phân trang', 'GetFeed': 'Xem bảng tin cộng đồng, lọc theo môn / tác giả / từ khóa, sắp xếp mới / nổi bật',
  'GetPost': 'Xem chi tiết bài viết', 'Like': 'Thích bài viết', 'Unlike': 'Bỏ thích bài viết', 'UpdateComment': 'Sửa bình luận của mình',
  'UpdatePost': 'Sửa bài viết của mình', 'UploadImage': 'Tải ảnh cho bài viết (JPG / PNG / WEBP, tối đa 5MB)'},
 'CourtService': {
  'CreateCourt': 'Chủ sân thêm sân con vào cơ sở', 'DeleteCourt': 'Chủ sân xóa sân con (không cho khi còn đơn sắp tới)',
  'GetCourtDetail': 'Xem chi tiết sân con', 'GetCourtsByFacility': 'Xem danh sách sân con của cơ sở', 'UpdateCourt': 'Chủ sân sửa sân con (tên, giá, trạng thái)'},
 'CourtSlotService': {
  'BulkDeleteSlots': 'Chủ sân xóa nhiều ca trống cùng lúc', 'BulkUpdateSlots': 'Chủ sân đổi giá / trạng thái nhiều ca cùng lúc',
  'DeleteSlot': 'Chủ sân xóa 1 ca trống', 'GenerateCourtSlots': 'Sinh ca cho 1 sân con theo khung giờ và khoảng ngày',
  'GenerateFacilitySlots': 'Sinh ca cho mọi sân con của cơ sở', 'GetFacilityAvailability': 'Xem ca còn trống của cơ sở theo ngày (người chơi)',
  'GetFacilityCalendar': 'Chủ sân xem lịch ca theo ngày', 'GetFacilityCalendarRange': 'Chủ sân xem lịch ca theo khoảng ngày',
  'GetTimeGrid': 'Lưới khung giờ của sân con theo ngày', 'UpdateSlotStatus': 'Chủ sân đổi trạng thái 1 ca (Available / Locked / Maintenance)'},
 'DeviceTokenService': {'Register': 'Đăng ký token FCM của thiết bị để nhận push', 'Unregister': 'Gỡ token FCM khi đăng xuất'},
 'FacilityReviewService': {
  'CheckEligibility': 'Kiểm tra người chơi có được đánh giá cơ sở không (đã check-in, chưa đánh giá)',
  'Create': 'Người chơi đánh giá cơ sở (1 - 5 sao, nội dung)', 'Delete': 'Xóa đánh giá của mình (Admin xóa mọi đánh giá)',
  'GetById': 'Xem chi tiết 1 đánh giá', 'GetMyReviews': 'Xem các đánh giá mình đã viết', 'Update': 'Sửa đánh giá của mình'},
 'FacilityService': {
  'CreateFacility': 'Chủ sân tạo cơ sở mới (chờ Admin duyệt)', 'DeleteImage': 'Chủ sân xóa ảnh cơ sở',
  'GetFacilityBookings': 'Chủ sân xem đơn của cơ sở', 'GetFacilityReviews': 'Xem đánh giá công khai của cơ sở',
  'GetLocations': 'Danh sách tỉnh / quận có cơ sở', 'GetMyFacilities': 'Chủ sân xem các cơ sở của mình',
  'SearchFacilitiesAdvanced': 'Tìm cơ sở nâng cao (môn, khoảng giá, bán kính, giờ trống)', 'SearchFacilities': 'Tìm cơ sở theo từ khóa / môn / vị trí',
  'SetThumbnail': 'Chủ sân chọn ảnh đại diện cơ sở', 'UpdateAmenities': 'Chủ sân cập nhật tiện ích của cơ sở',
  'UpdateFacility': 'Chủ sân sửa thông tin cơ sở', 'UploadImages': 'Chủ sân tải ảnh cơ sở (tối đa 10 ảnh)'},
 'FairPlayRules': {'GetMinClaimScore': 'Đọc điểm Fair Play tối thiểu để nhận suất (mặc định 30)'},
 'FairPlayService': {'GetMyHistory': 'Xem điểm Fair Play hiện tại và lịch sử thay đổi của mình'},
 'FcmClient': {'Send': 'Gửi push FCM tới 1 thiết bị (OAuth bằng service account), nhận biết token hết hiệu lực'},
 'FirebasePhoneVerifier': {'Verify': 'Xác minh Firebase ID token, trả về SĐT đã xác thực OTP'},
 'LfgService': {
  'Approve': 'Chủ kèo duyệt người xin vào, tạm giữ tiền của người đó', 'Cancel': 'Chủ kèo hủy kèo chưa chốt, hoàn tiền mọi người',
  'ClaimSlot': 'Người chơi nhận suất (kèm bạn đi cùng), tạm giữ tiền', 'Create': 'Tạo kèo ghép: đặt ca sân (host trả 100%), chia phần mỗi người',
  'CreateCancelRequest': 'Chủ kèo gửi yêu cầu hủy kèo đã chốt để mọi người bỏ phiếu', 'GetCancelReasons': 'Danh sách lý do hủy kèo mẫu',
  'GetCancelRequest': 'Xem yêu cầu hủy kèo đang bỏ phiếu', 'GetDetail': 'Xem chi tiết kèo, người tham gia, phe',
  'GetJoinedCards': 'Xem các kèo mình đã tham gia theo trạng thái', 'GetMyCards': 'Xem các kèo mình tạo theo trạng thái',
  'GetQrTicket': 'Lấy vé QR check-in của người tham gia kèo', 'Leave': 'Rời kèo (hoàn tiền nếu chưa chốt, phạt điểm nếu hủy muộn)',
  'Reject': 'Chủ kèo từ chối người xin vào', 'RemoveParticipant': 'Chủ kèo loại người chơi khi kèo chưa chốt, hoàn tiền',
  'Search': 'Tìm kèo đang mở (môn, giờ, giá, bán kính, từ khóa)', 'Update': 'Chủ kèo sửa kèo (số người, trình độ, mô tả)',
  'VoteCancelRequest': 'Thành viên bỏ phiếu đồng ý / không đồng ý hủy kèo'},
 'MasterDataService': {'GetAllAmenities': 'Danh sách tiện ích đang dùng', 'GetAllSportCategories': 'Danh sách môn thể thao đang dùng'},
 'NotificationService': {
  'DeleteAllRead': 'Xóa mọi thông báo đã đọc', 'Delete': 'Xóa 1 thông báo của mình', 'GetMyNotifications': 'Xem thông báo của mình, lọc theo nhóm / chưa đọc',
  'GetSettings': 'Xem cài đặt bật / tắt từng nhóm thông báo', 'GetUnreadCount': 'Đếm thông báo chưa đọc theo nhóm',
  'MarkAllAsRead': 'Đánh dấu đã đọc tất cả (hoặc theo nhóm)', 'MarkAsRead': 'Đánh dấu 1 thông báo đã đọc',
  'UpdateSettings': 'Tắt các nhóm thông báo không bắt buộc'},
 'OwnerFacilityReviewService': {
  'DeleteReply': 'Chủ sân xóa phản hồi đánh giá', 'GetReviews': 'Chủ sân xem đánh giá các cơ sở của mình, lọc theo sao / đã phản hồi',
  'GetStatistics': 'Chủ sân xem điểm trung bình và phân bố sao', 'Reply': 'Chủ sân phản hồi đánh giá', 'UpdateReply': 'Chủ sân sửa phản hồi'},
 'PayOsClient': {'CreatePaymentLink': 'Tạo link thanh toán PayOS (ký HMAC), trả checkoutUrl và mã QR', 'Sign': 'Tính chữ ký HMAC-SHA256 bằng ChecksumKey'},
 'PlatformSettings': {'Set': 'Lưu / cập nhật 1 cấu hình nền tảng trong SystemSettings'},
 'PromotionService': {
  'CreatePackage': 'Admin tạo gói đẩy tin (cơ sở / giải đấu)', 'DeletePackage': 'Admin xóa gói đẩy tin',
  'GetPackages': 'Xem các gói đẩy tin theo loại', 'GetPromotions': 'Xem các lượt đẩy tin đã mua',
  'Purchase': 'Chủ sân mua gói đẩy tin cho cơ sở / giải của mình (trừ ví, nối thời hạn)', 'UpdatePackage': 'Admin sửa gói đẩy tin'},
 'PushNotificationPusher': {
  'NotificationCreated': 'Đẩy thông báo mới qua SignalR và push FCM tới mọi thiết bị của người dùng',
  'NotificationsBroadcast': 'Đẩy thông báo hàng loạt qua SignalR và FCM theo lô',
  'UnreadCountChanged': 'Đẩy số thông báo chưa đọc qua SignalR'},
 'QrTokens': {'Dynamic': 'Sinh mã QR động có chữ ký theo khung thời gian', 'New': 'Sinh mã QR tĩnh ngẫu nhiên có tiền tố'},
 'ReportService': {
  'AdminResolveReport': 'Admin phân xử khiếu nại: hoàn tiền / không hoàn / bác bỏ, trừ điểm, gỡ bài', 'CreateReport': 'Gửi báo cáo / khiếu nại (đơn đặt sân, cơ sở, người chơi, bài viết)',
  'GetAdminReportDetail': 'Admin xem chi tiết khiếu nại', 'GetAdminReports': 'Admin xem danh sách khiếu nại toàn hệ thống',
  'GetAdminReportStatistics': 'Thống kê khiếu nại cho Admin', 'GetMyReports': 'Xem các khiếu nại mình đã gửi',
  'GetOwnerReportDetail': 'Chủ sân xem chi tiết khiếu nại về cơ sở', 'GetOwnerReports': 'Chủ sân xem khiếu nại về cơ sở của mình',
  'GetReportDetail': 'Xem chi tiết khiếu nại (người gửi / chủ sân / Admin)', 'GetReportReasons': 'Danh sách lý do báo cáo theo loại',
  'OwnerAcceptRefund': 'Chủ sân chấp nhận khiếu nại và hoàn tiền cho khách', 'RespondToReport': 'Chủ sân gửi giải trình khiếu nại',
  'UpdateReport': 'Người gửi sửa khiếu nại đang chờ', 'WithdrawReport': 'Người gửi rút khiếu nại'},
 'SignalRNotificationPusher': {
  'NotificationCreated': 'Gửi thông báo mới và số chưa đọc tới người dùng qua SignalR',
  'NotificationsBroadcast': 'Gửi thông báo tới nhiều người dùng qua SignalR theo lô 500',
  'UnreadCountChanged': 'Gửi số thông báo chưa đọc qua SignalR'},
 'SmtpEmailSender': {'Send': 'Gửi email HTML qua SMTP'},
 'SportScoringRules': {
  'EffectiveRule': 'Luật tính điểm thực tế: theo cấu hình môn hoặc nhận theo tên môn',
  'Evaluate': 'Kiểm tra tỉ số các hiệp / set theo luật môn và xác định bên thắng',
  'ModeName': 'Tên chế độ tính điểm (SETS / TOTAL_SCORE)', 'NormalizeRule': 'Chuẩn hóa mã luật tính điểm', 'Resolve': 'Lấy bộ luật tính điểm của môn'},
 'SportTeamFormats': {'AllowedTeamSizes': 'Danh sách số người mỗi đội hợp lệ theo môn (bóng đá 5 / 7 / 11, bóng rổ 3 / 5 / 7)'},
 'TeamService': {
  'AcceptInvitation': 'Chấp nhận lời mời vào đội', 'CancelInvitation': 'Đội trưởng hủy lời mời', 'CreateTeam': 'Tạo đội, gửi lời mời thành viên',
  'DeclineInvitation': 'Từ chối lời mời vào đội', 'DisbandTeam': 'Đội trưởng giải tán đội', 'GetMyInvitations': 'Xem lời mời vào đội của mình',
  'GetMyTeams': 'Xem các đội mình tham gia', 'GetTeamDetail': 'Xem chi tiết đội', 'GetTeamInvitations': 'Đội trưởng xem lời mời đã gửi',
  'GetTeamMembers': 'Xem thành viên đội', 'GetTeamTournaments': 'Xem lịch sử giải đấu của đội', 'InviteMember': 'Đội trưởng mời thành viên theo Id / SĐT',
  'LeaveTeam': 'Thành viên rời đội', 'RemoveTeamMember': 'Đội trưởng xóa thành viên', 'SearchTeams': 'Tìm đội theo tên',
  'TransferCaptain': 'Chuyển quyền đội trưởng', 'UpdateTeam': 'Đội trưởng sửa thông tin đội', 'UploadLogo': 'Đội trưởng tải logo đội'},
 'TournamentCourtService': {
  'Block': 'Chủ sân giữ ca sân cho giải theo ngày / khung giờ', 'GetSchedule': 'Xem lịch giữ sân và trận đấu của giải',
  'Release': 'Chủ sân trả lại ca đã giữ cho giải'},
 'TournamentService': {
  'AddParticipant': 'Chủ sân thêm vận động viên / đội vào bảng đấu', 'AssignMatchCourt': 'Chủ sân phân ca sân cho trận đấu',
  'CancelRegistration': 'Người chơi hủy đăng ký giải (hoàn phí nếu trước hạn)', 'CheckInParticipant': 'Chủ sân điểm danh vận động viên bằng QR / Id',
  'CreateTournament': 'Chủ sân tạo giải tổng và các bảng đấu, giữ quỹ thưởng', 'ExecuteRandomPairing': 'Bốc thăm ghép đôi ngẫu nhiên',
  'GenerateBracket': 'Chốt danh sách và sinh nhánh đấu loại trực tiếp', 'GetBracket': 'Xem sơ đồ nhánh đấu', 'GetMatchDetail': 'Xem chi tiết trận đấu',
  'GetMyRegistrations': 'Xem các giải mình đã đăng ký', 'GetMyTournaments': 'Chủ sân xem các giải của mình', 'GetQrTicket': 'Lấy vé QR tham dự giải',
  'GetTournamentDetail': 'Xem chi tiết giải / bảng đấu', 'GetTournamentParticipants': 'Xem danh sách người tham gia giải',
  'GetTournaments': 'Xem danh sách giải theo cơ sở / môn / trạng thái', 'RegisterTournament': 'Đăng ký tham gia bảng đấu (cá nhân / đội), trừ lệ phí',
  'RemoveParticipant': 'Chủ sân xóa người tham gia khỏi bảng đấu', 'UpdateScoreAndAdvance': 'Nhập tỉ số, đưa đội thắng vào vòng sau, trao thưởng khi xong chung kết',
  'UpdateTournamentInfo': 'Sửa thông tin / lịch giải'},
 'UserProfileService': {
  'GetMyVerification': 'Chủ sân xem hồ sơ xác minh của mình', 'GetSports': 'Xem môn thể thao yêu thích của mình', 'GetSportsList': 'Danh sách môn để chọn',
  'GetVerificationDetail': 'Admin xem chi tiết hồ sơ xác minh', 'GetVerifications': 'Admin xem danh sách hồ sơ xác minh chủ sân',
  'ReviewVerification': 'Admin duyệt / từ chối hồ sơ xác minh chủ sân', 'SubmitVerification': 'Chủ sân nộp hồ sơ xác minh (CCCD, giấy phép)',
  'UpdateSports': 'Cập nhật môn thể thao yêu thích', 'UploadVerificationImage': 'Tải ảnh giấy tờ xác minh'},
 'VietnamTime': {'Format': 'Định dạng thời gian theo giờ Việt Nam'},
 'WalletReconciliationService': {'Reconcile': 'Đối soát số dư ví với tổng giao dịch, ghi nhận chênh lệch'},
 'WalletService': {'GetMyTransactions': 'Xem lịch sử giao dịch ví, lọc theo loại / ngày', 'GetMyWallet': 'Xem số dư khả dụng và tạm giữ của ví'},
 'WalletTransactionDisplay': {'Describe': 'Mô tả tiếng Việt cho giao dịch theo loại và trạng thái'},
 'WithdrawalService': {
  'Cancel': 'Người dùng hủy yêu cầu rút tiền đang chờ, hoàn lại số dư', 'Complete': 'Admin xác nhận đã chuyển khoản rút tiền',
  'Create': 'Tạo yêu cầu rút tiền về tài khoản ngân hàng (tạm giữ số tiền)', 'GetAll': 'Admin xem yêu cầu rút tiền theo trạng thái',
  'GetBankAccount': 'Xem tài khoản ngân hàng nhận tiền', 'GetMine': 'Xem yêu cầu rút tiền của mình', 'Reject': 'Admin từ chối rút tiền, hoàn lại số dư',
  'UpdateBankAccount': 'Cập nhật tài khoản ngân hàng nhận tiền'},
}

# ---- bổ sung 12/2026 (gộp vào D)
D2 = {
 'AccountService': {'GetPaged': 'Admin xem danh sách tài khoản có phân trang, lọc theo vai trò / trạng thái / từ khóa'},
 'AdminCommunityService': {'SetPostHidden': 'Admin ẩn / hiện bài viết cộng đồng (ẩn bắt buộc lý do)',
  'SetCommentHidden': 'Admin ẩn / hiện bình luận cộng đồng (ẩn bắt buộc lý do)'},
 'AdminDashboardService': {'Seed': 'Sinh dữ liệu doanh thu mẫu để demo biểu đồ thống kê'},
 'AiAssistantService': {'ConfirmLfg': 'Xác nhận tạo kèo ghép (LFG) từ đề xuất của trợ lý AI'},
 'CloudinaryStorageService': {'ResolveUrl': 'Tạo đường dẫn truy cập file đã lưu (ảnh công khai / file riêng tư có chữ ký)'},
 'Database (Migration)': {'SeedSystemAccount': 'Migration tạo sẵn tài khoản Hệ thống SportNexus (ẩn khỏi danh sách)',
  'FacilityLocationGeographyGist': 'Cột vị trí cơ sở kiểu geography có chỉ mục GiST (PostGIS) để tính khoảng cách',
  'DB': 'Ràng buộc dữ liệu ở database (unique index thành viên đội đang hoạt động)'},
 'DemoTournamentFillService': {'Fill': 'Điền người tham gia mẫu vào giải để demo (đủ số lượng, đã check-in)'},
 'EloRules': {'KFactor': 'Hệ số K của Elo theo loại trận (chung kết / vòng bảng) và số trận đã đấu',
  'StartingRating': 'Điểm Elo khởi đầu theo trình độ tự đánh giá', 'LevelOf': 'Quy đổi điểm Elo ra cấp trình độ'},
 'InsufficientBalance': {'InsufficientBalance': 'Thông tin thiếu số dư ví: số tiền thiếu, số tiền cần nạp (không dưới mức nạp tối thiểu)'},
 'LfgMatchScore': {'Score': 'Chấm điểm mức phù hợp giữa kèo và người chơi (môn, trình độ, khoảng cách, giờ rảnh) kèm lý do',
  'FitsFreeTime': 'Kiểm tra giờ của kèo có nằm trong khung giờ rảnh của người chơi'},
 'PasswordHashing': {'Hash': 'Băm mật khẩu trước khi lưu'},
 'PricePeriodService': {'Get': 'Xem các khung giá theo giờ của sân', 'Create': 'Chủ sân tạo khung giá (không chồng giờ, giá hợp lệ)',
  'Update': 'Chủ sân sửa khung giá, cập nhật giá các ca chưa đặt', 'Delete': 'Chủ sân xóa khung giá'},
 'RatingService': {'GetLeaderboard': 'Bảng xếp hạng điểm trình độ theo môn, có phân trang'},
 'RecommendationService': {'GetCourtSuggestions': 'Gợi ý sân phù hợp cho người chơi (môn yêu thích, khoảng cách)',
  'GetTournamentSuggestions': 'Gợi ý giải đấu đang mở đăng ký phù hợp cho người chơi'},
 'ShopService': {'CreateProduct': 'Chủ sân thêm sản phẩm bán tại cơ sở', 'GetProducts': 'Xem danh sách sản phẩm của cơ sở',
  'UpdateProduct': 'Chủ sân sửa sản phẩm', 'DeleteProduct': 'Chủ sân xóa sản phẩm',
  'CreateOrder': 'Người chơi đặt mua sản phẩm (trừ ví, giữ tồn kho)', 'GetMyOrders': 'Xem đơn mua hàng của mình',
  'CancelMyOrder': 'Người chơi hủy đơn hàng chưa xử lý, hoàn tiền', 'UpdateOrderStatus': 'Chủ sân cập nhật trạng thái đơn hàng (xác nhận / giao / hủy)'},
 'SignalRNotificationPusher': {'NotificationRemoved': 'Đẩy sự kiện xóa thông báo tới người dùng qua SignalR'},
 'SkillAssessmentRules': {'Score': 'Tính điểm trình độ từ bài tự đánh giá', 'Validate': 'Kiểm tra bài tự đánh giá đầy đủ và không mâu thuẫn'},
 'SkillRatingService': {'GetForm': 'Lấy bộ câu hỏi tự đánh giá trình độ theo môn', 'Submit': 'Nộp bài tự đánh giá trình độ',
  'GetMyAssessments': 'Xem lịch sử bài tự đánh giá của mình', 'GetAssessments': 'Admin xem danh sách bài tự đánh giá',
  'ReviewAssessment': 'Admin duyệt / điều chỉnh kết quả bài tự đánh giá', 'SubmitFeedback': 'Người chơi đánh giá trình độ đối thủ sau trận',
  'ClearFlag': 'Admin gỡ cờ nghi vấn khai khống trình độ', 'Penalize': 'Admin phạt người khai khống trình độ',
  'RevokePenalty': 'Admin thu hồi hình phạt trình độ', 'CreateQuestion': 'Admin thêm câu hỏi tự đánh giá', 'UpdateQuestion': 'Admin sửa câu hỏi tự đánh giá'},
 'SportScoringRules': {'Limits': 'Giới hạn điểm / số set hợp lệ theo luật tính điểm từng môn'},
 'TournamentDocuments': {'Read': 'Đọc danh sách file điều lệ giải (hỗ trợ định dạng cũ)', 'Validate': 'Kiểm tra file điều lệ giải (loại file, số lượng)'},
 'TournamentRules': {'Label': 'Tên hiển thị của luật thi đấu', 'TournamentRules': 'Các luật thi đấu của giải'},
 'TournamentService': {'AddStaff': 'Ban tổ chức thêm trọng tài / nhân sự cho giải',
  'GetCourtAvailability': 'Xem sân con còn trống theo cơ sở, môn, ngày, buổi để chọn sân khi tạo giải',
  'SetMatchOfficials': 'Phân công trọng tài cho trận đấu', 'RespondInvitation': 'Người được mời chấp nhận / từ chối lời mời tham gia giải',
  'CancelInvitation': 'Ban tổ chức hủy lời mời tham gia giải'},
 'UploadController': {'UploadImage': 'API tải ảnh lên (kiểm tra loại file, dung lượng)', 'UploadDocument': 'API tải tài liệu lên (kiểm tra loại file, dung lượng)'},
 'UploadFiles': {'Collect': 'Gom toàn bộ file gửi lên dưới các khóa file / files', 'NormalizeContentType': 'Chuẩn hóa content-type theo phần mở rộng file'},
 'UserProfileService': {'GetOnboarding': 'Xem thông tin khởi tạo hồ sơ (môn, trình độ, giờ rảnh)', 'SaveOnboarding': 'Lưu thông tin khởi tạo hồ sơ sau đăng ký'},
 'ValidationErrorResponse': {'Build': 'Tạo phản hồi 400 thống nhất từ lỗi kiểm tra dữ liệu đầu vào'},
 'VoucherService': {'GetAll': 'Admin xem danh sách voucher', 'Create': 'Admin tạo voucher (mã, mức giảm, hạn dùng)', 'Update': 'Admin sửa voucher',
  'Delete': 'Admin xóa voucher', 'GetMyVouchers': 'Người chơi xem voucher của mình còn dùng được',
  'GetById': 'Admin xem chi tiết 1 voucher',
  'ValidateAndUseVoucher': 'Kiểm tra voucher khi đặt sân (chủ sở hữu, còn hạn, đúng cơ sở) và đánh dấu đã dùng trong transaction đặt sân',
  'IssueOwnerCancellationVouchers': 'Phát voucher đền bù cho người đã trả tiền khi chủ sân hủy đơn (chỉ dùng lại ở cơ sở đó)'},
 'CloudinaryStorageService': {'UploadPrivateImage': 'Tải ảnh riêng tư (giấy tờ xác minh) lên Cloudinary, chỉ xem được bằng link có chữ ký',
  'UploadDocument': 'Tải tài liệu (PDF điều lệ, hợp đồng) lên Cloudinary dạng raw'},
 'AdminCommunityService': {'GetHiddenContent': 'Admin xem danh sách bài viết và bình luận đang bị ẩn kèm lý do'},
 'CommunityService': {'GetEditHistory': 'Xem lịch sử chỉnh sửa của bài viết / bình luận'},
 'MasterDataService': {'GetProvinces': 'Danh sách tỉnh / thành phố', 'GetWards': 'Danh sách phường / xã theo tỉnh'},
 'DemoRevenueSeedService': {'Seed': 'Sinh lịch sử doanh thu mẫu theo tháng cho cơ sở demo (chạy lại không tạo trùng)'},
 'DemoDataSeedService': {'Seed': 'Sinh bộ dữ liệu mẫu đầy đủ cho demo (tài khoản, cơ sở, đặt sân, kèo, giải, ví...); chạy lại không tạo trùng'},
 'PromotionService': {'GetRecommendation': 'Chủ sân xem gợi ý gói đẩy tin Admin gửi cho cơ sở'},
 'ShopService': {'GetFacilityOrders': 'Chủ sân xem đơn mua hàng của cơ sở, lọc theo trạng thái, phân trang'},
 'SkillRatingService': {'GetFlagged': 'Admin xem hồ sơ Elo bị gắn cờ nghi vấn, lọc theo môn',
  'GetQuestions': 'Admin xem bộ câu hỏi tự đánh giá (câu chung / theo luật tính điểm)', 'DeleteQuestion': 'Admin xóa câu hỏi tự đánh giá (khảo sát đã làm giữ nguyên)'},
 'TournamentService': {'GetStandings': 'Bảng xếp hạng vòng bảng của giải', 'GetStaff': 'Ban tổ chức xem nhân sự của giải',
  'RemoveStaff': 'Ban tổ chức xóa nhân sự khỏi giải (bỏ phân công ở trận chưa đá)',
  'Invite': 'Ban tổ chức mời người / đội tham gia giải nội bộ', 'GetInvitations': 'Ban tổ chức xem lời mời đã gửi của giải',
  'GetMyInvitations': 'Người chơi xem lời mời giải đấu của mình, lọc theo trạng thái'},
}
for _cls, _fns in D2.items():
    D.setdefault(_cls, {}).update(_fns)

p = sys.argv[1]
mods = json.load(open(p, encoding='utf-8'))
filled = missing = 0
for k, v in mods.items():
    if '.' not in k or v.get('desc'):
        continue
    cls, fn = k.split('.', 1)
    d = D.get(cls, {}).get(fn[:-5] if fn.endswith('Async') else fn)
    if d:
        v['desc'] = d
        filled += 1
    else:
        missing += 1
        print('thiếu mô tả:', k)
json.dump(mods, open(p, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print('filled', filled, 'missing', missing)
