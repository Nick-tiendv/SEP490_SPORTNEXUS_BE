using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Khảo sát người chơi (lần đăng nhập đầu, sửa lại được). Bắt buộc: ít nhất 1 môn và 1 khung giờ rảnh</summary>
    public class OnboardingRequest
    {
        /// <summary>MALE | FEMALE (không bắt buộc)</summary>
        public string? Gender { get; set; }
        /// <summary>Môn hay chơi + trình độ + nội dung hay chơi (1 - 10 môn)</summary>
        public List<OnboardingSportItem> Sports { get; set; } = new();
        /// <summary>Khung giờ rảnh trong tuần (1 - 28 khung, giờ Việt Nam)</summary>
        public List<AvailabilityItem> Availability { get; set; } = new();
        /// <summary>Khu vực hay chơi (không bắt buộc, phải có cả 2)</summary>
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        /// <summary>Sẵn sàng đi tối đa bao nhiêu km (1 - 50)</summary>
        public int? RadiusKm { get; set; }
        /// <summary>Mức giá sân chấp nhận được mỗi giờ</summary>
        public decimal? MaxPricePerHour { get; set; }
        /// <summary>EXCHANGE | TRAINING | COMPETITION</summary>
        public string? Goal { get; set; }
        /// <summary>RARELY | WEEKLY_1_2 | WEEKLY_3_PLUS</summary>
        public string? Frequency { get; set; }
    }

    public class OnboardingSportItem
    {
        public Guid SportCategoryId { get; set; }
        /// <summary>BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL</summary>
        public string SkillLevel { get; set; } = null!;
        /// <summary>SINGLES / DOUBLES (môn cá nhân) hoặc số người mỗi đội "5", "7"... (môn đồng đội); không bắt buộc</summary>
        public List<string>? PreferredFormats { get; set; }
    }

    public class AvailabilityItem
    {
        /// <summary>0 = Chủ nhật ... 6 = Thứ bảy</summary>
        public int DayOfWeek { get; set; }
        /// <summary>"HH:mm"</summary>
        public string StartTime { get; set; } = null!;
        /// <summary>"HH:mm", sau StartTime</summary>
        public string EndTime { get; set; } = null!;
    }
}
