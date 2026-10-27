using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace SEP490_SPORTNEXUS_BE.API
{
    /// <summary>
    /// Npgsql chỉ ghi / so sánh DateTimeOffset có offset 0 với cột timestamptz: client gửi "2026-11-20T08:00:00+07:00" sẽ lỗi 500.
    /// Converter này đổi mọi DateTimeOffset trong body JSON sang UTC khi đọc; khi trả về giữ nguyên giá trị (giờ Việt Nam do service tự đổi)
    /// </summary>
    public sealed class UtcDateTimeOffsetJsonConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetDateTimeOffset().ToUniversalTime();

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);
    }

    /// <summary>Như trên nhưng cho DateTimeOffset nhận từ query string / route (vd fromTime, toDate của các bộ lọc)</summary>
    public sealed class UtcDateTimeOffsetModelBinder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext bindingContext)
        {
            var value = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
            if (value == ValueProviderResult.None) return Task.CompletedTask;
            bindingContext.ModelState.SetModelValue(bindingContext.ModelName, value);

            var text = value.FirstValue;
            if (string.IsNullOrWhiteSpace(text))
            {
                if (bindingContext.ModelMetadata.IsReferenceOrNullableType) bindingContext.Result = ModelBindingResult.Success(null);
                return Task.CompletedTask;
            }

            if (DateTimeOffset.TryParse(text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
                bindingContext.Result = ModelBindingResult.Success(parsed.ToUniversalTime());
            else
                bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"Giá trị thời gian '{text}' không hợp lệ.");
            return Task.CompletedTask;
        }
    }

    public sealed class UtcDateTimeOffsetModelBinderProvider : IModelBinderProvider
    {
        public IModelBinder? GetBinder(ModelBinderProviderContext context)
        {
            var type = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
            var source = context.BindingInfo.BindingSource;
            bool fromBody = source != null && source.CanAcceptDataFrom(BindingSource.Body);
            return type == typeof(DateTimeOffset) && !fromBody ? new UtcDateTimeOffsetModelBinder() : null;
        }
    }
}
