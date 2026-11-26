using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Collections.Generic;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.API
{
    /// <summary>
    /// Lỗi validation tự động của [ApiController] (DataAnnotation, sai kiểu JSON) trả về cùng dạng ApiResponse với lỗi từ service:
    /// { statusCode: 400, message: lỗi đầu tiên, data: null, errors: { field: [lỗi] } }. Giữ "errors" như ValidationProblemDetails cho FE cũ
    /// </summary>
    public static class ValidationErrorResponse
    {
        public const string DefaultMessage = "Dữ liệu không hợp lệ.";

        public static IActionResult Create(ActionContext context) => new BadRequestObjectResult(Build(context.ModelState));

        public static object Build(ModelStateDictionary modelState)
        {
            var errors = modelState.Where(e => e.Value != null && e.Value.Errors.Count > 0)
                .ToDictionary(e => e.Key, e => e.Value!.Errors.Select(x => string.IsNullOrWhiteSpace(x.ErrorMessage) ? DefaultMessage : x.ErrorMessage).ToArray());
            var message = errors.Values.SelectMany(v => v).FirstOrDefault() ?? DefaultMessage;
            return new Body(400, message, errors);
        }

        public record Body(int StatusCode, string Message, Dictionary<string, string[]> Errors)
        {
            public object? Data => null;
        }
    }
}
