using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed
{
    /// <summary>Nội dung tiếng Việt cố định của bộ dữ liệu mẫu (tên người, cơ sở, địa chỉ, bài viết...)</summary>
    internal static class DemoSeedContent
    {
        public const string EmailDomain = "@demo.sportnexus.vn";
        /// <summary>Mật khẩu chung của mọi tài khoản mẫu (chỉ dùng cho demo)</summary>
        public const string Password = "Demo@123";

        public sealed record Person(string Username, string FullName, string Gender, string Phone, string Bio);

        public static readonly Person Admin = new("admin.demo", "Quản trị viên Demo", "MALE", "0938000001", "Tài khoản quản trị dùng để trình diễn.");

        public static readonly Person[] Owners =
        {
            new("owner.tuan", "Nguyễn Minh Tuấn", "MALE", "0938100001", "Chủ chuỗi sân cầu lông, pickleball tại TP.HCM, 10 năm kinh nghiệm vận hành sân."),
            new("owner.ha", "Trần Thu Hà", "FEMALE", "0938100002", "Quản lý các cụm sân cầu lông, tennis và pickleball ở Hà Nội."),
            new("owner.bao", "Lê Quốc Bảo", "MALE", "0938100003", "Chủ hệ thống sân bóng đá mini cỏ nhân tạo."),
            new("owner.lan", "Phạm Ngọc Lan", "FEMALE", "0938100004", "Vận hành sân thể thao ven biển Đà Nẵng."),
            new("owner.long", "Võ Hoàng Long", "MALE", "0938100005", "Đam mê bóng rổ, bóng chuyền; chủ nhà thi đấu đa năng."),
        };

        public static readonly Person[] Players =
        {
            new("khoa.nguyen", "Nguyễn Đăng Khoa", "MALE", "0938200001", "Cầu lông đánh đôi, rảnh tối thứ 3, 5."),
            new("huy.tran", "Trần Gia Huy", "MALE", "0938200002", "Đá banh sân 5 mỗi tối thứ 4."),
            new("phuc.le", "Lê Hoàng Phúc", "MALE", "0938200003", "Mới tập pickleball, tìm bạn đánh cùng."),
            new("nam.pham", "Phạm Hải Nam", "MALE", "0938200004", "Tiền vệ, thích đá giao lưu cuối tuần."),
            new("minh.vo", "Võ Nhật Minh", "MALE", "0938200005", "Tennis đơn, trình độ khá."),
            new("duc.dang", "Đặng Anh Đức", "MALE", "0938200006", "Cầu lông + bóng rổ."),
            new("thanh.bui", "Bùi Tiến Thành", "MALE", "0938200007", "Thủ môn sân 7."),
            new("quang.do", "Đỗ Minh Quang", "MALE", "0938200008", "Chơi pickleball 3 buổi mỗi tuần."),
            new("tung.ho", "Hồ Sơn Tùng", "MALE", "0938200009", "Bóng chuyền hơi và bóng chuyền trong nhà."),
            new("hieu.ngo", "Ngô Trung Hiếu", "MALE", "0938200010", "Đánh cầu lông từ hồi đại học."),
            new("vinh.duong", "Dương Quang Vinh", "MALE", "0938200011", "Thích đá sân cỏ nhân tạo buổi tối."),
            new("kien.ly", "Lý Trung Kiên", "MALE", "0938200012", "Bóng rổ 3x3."),
            new("long.mai", "Mai Thành Long", "MALE", "0938200013", "Tennis, tập thêm pickleball."),
            new("son.truong", "Trương Hoài Sơn", "MALE", "0938200014", "Cầu lông đơn nam."),
            new("an.phan", "Phan Thiên Ân", "MALE", "0938200015", "Đá banh, chạy bộ."),
            new("tai.huynh", "Huỳnh Tấn Tài", "MALE", "0938200016", "Pickleball đôi nam nữ."),
            new("dat.vu", "Vũ Tiến Đạt", "MALE", "0938200017", "Bóng đá sân 5, hậu vệ."),
            new("loc.chau", "Châu Phước Lộc", "MALE", "0938200018", "Mê bóng rổ."),
            new("hung.lam", "Lâm Quốc Hưng", "MALE", "0938200019", "Cầu lông, tennis."),
            new("tri.kieu", "Kiều Minh Trí", "MALE", "0938200020", "Sinh viên, chơi pickleball."),
            new("bach.ta", "Tạ Xuân Bách", "MALE", "0938200021", "Bóng chuyền bãi biển."),
            new("phong.cao", "Cao Thanh Phong", "MALE", "0938200022", "Đá banh giao lưu công ty."),
            new("linh.nguyen", "Nguyễn Khánh Linh", "FEMALE", "0938300001", "Cầu lông đôi nữ, tìm đồng đội."),
            new("trang.tran", "Trần Thu Trang", "FEMALE", "0938300002", "Pickleball mỗi sáng cuối tuần."),
            new("mai.le", "Lê Ngọc Mai", "FEMALE", "0938300003", "Tennis, thích đánh buổi sáng."),
            new("vy.pham", "Phạm Tường Vy", "FEMALE", "0938300004", "Bóng chuyền nữ."),
            new("ngoc.hoang", "Hoàng Bảo Ngọc", "FEMALE", "0938300005", "Cầu lông giải trí."),
            new("thao.vo", "Võ Phương Thảo", "FEMALE", "0938300006", "Pickleball và chạy bộ."),
            new("anh.dang", "Đặng Quỳnh Anh", "FEMALE", "0938300007", "Mới chơi cầu lông."),
            new("ha.bui", "Bùi Thanh Hà", "FEMALE", "0938300008", "Tennis đôi nữ."),
            new("chi.do", "Đỗ Linh Chi", "FEMALE", "0938300009", "Bóng rổ nữ."),
            new("huong.ngo", "Ngô Thu Hương", "FEMALE", "0938300010", "Cầu lông, yoga."),
            new("yen.duong", "Dương Hải Yến", "FEMALE", "0938300011", "Pickleball đôi nam nữ."),
            new("nhi.ly", "Lý Tuyết Nhi", "FEMALE", "0938300012", "Bóng chuyền hơi."),
            new("my.truong", "Trương Diễm My", "FEMALE", "0938300013", "Tennis mới chơi."),
            new("tam.phan", "Phan Minh Tâm", "FEMALE", "0938300014", "Cầu lông đánh đơn."),
            new("giang.huynh", "Huỳnh Trà Giang", "FEMALE", "0938300015", "Pickleball buổi tối."),
            new("thu.vu", "Vũ Hoài Thu", "FEMALE", "0938300016", "Bóng chuyền, cầu lông."),
            new("loan.chau", "Châu Kim Loan", "FEMALE", "0938300017", "Đi đánh cầu cùng nhóm bạn."),
            new("uyen.lam", "Lâm Tú Uyên", "FEMALE", "0938300018", "Tennis, pickleball."),
        };

        /// <summary>Môn: khóa nội bộ khớp với ScoringRule / tên môn trong bảng SportCategories</summary>
        public const string Badminton = "BADMINTON", Pickleball = "PICKLEBALL", Football = "FOOTBALL", Tennis = "TENNIS", Basketball = "BASKETBALL", Volleyball = "VOLLEYBALL";

        public sealed record CourtGroup(string Sport, int Count, string NamePrefix, string CourtType, bool Indoor, string Surface, int MaxPlayers, int? TeamSize, int SlotMinutes, decimal Price, decimal PeakPrice, decimal WeekendPrice);

        public sealed record FacilityDef(int Owner, string Name, string Province, string Ward, string Street, double Lat, double Lng, string Phone,
            TimeSpan Open, TimeSpan Close, string Description, string[] Amenities, CourtGroup[] Courts, bool Pending = false, int RecurringDiscount = 0);

        private static TimeSpan H(double hours) => TimeSpan.FromHours(hours);

        private static CourtGroup Badm(int n, decimal p) => new(Badminton, n, "Sân cầu lông", "Sân đôi tiêu chuẩn", true, "Thảm PU", 4, null, 60, p, p + 30_000, p + 20_000);
        private static CourtGroup Pick(int n, decimal p, bool indoor = false) => new(Pickleball, n, "Sân pickleball", "Sân đôi", indoor, indoor ? "Sàn gỗ" : "Acrylic", 4, null, 60, p, p + 40_000, p + 30_000);
        private static CourtGroup Foot5(int n, decimal p) => new(Football, n, "Sân 5", "Sân 5 người", false, "Cỏ nhân tạo", 12, 5, 90, p, p + 150_000, p + 100_000);
        private static CourtGroup Foot7(int n, decimal p) => new(Football, n, "Sân 7", "Sân 7 người", false, "Cỏ nhân tạo", 16, 7, 90, p, p + 250_000, p + 150_000);
        private static CourtGroup Ten(int n, decimal p, string surface = "Cứng (Hard court)") => new(Tennis, n, "Sân tennis", "Sân đơn/đôi", false, surface, 4, null, 120, p, p + 80_000, p + 60_000);
        private static CourtGroup Bask(int n, decimal p, bool indoor) => new(Basketball, n, "Sân bóng rổ", "Full court", indoor, indoor ? "Sàn gỗ" : "Sơn Acrylic", 10, 5, 120, p, p + 100_000, p + 60_000);
        private static CourtGroup Voll(int n, decimal p, bool beach = false) => new(Volleyball, n, beach ? "Sân bóng chuyền bãi biển" : "Sân bóng chuyền", beach ? "Sân cát" : "Sân tiêu chuẩn", !beach, beach ? "Cát" : "Sàn gỗ", 12, 6, 90, p, p + 80_000, p + 50_000);

        private static readonly string[] AllIn = { "wifi", "parking", "shower", "water", "equipment", "light", "canteen", "air_conditioner" };

        public static readonly FacilityDef[] Facilities =
        {
            // ===== TP. Hồ Chí Minh =====
            new(0, "Cầu Lông Tân Định", "79", "26737", "45 Trần Quang Khải", 10.7905, 106.6905, "0283820001", H(5.5), H(22),
                "Cụm 6 sân cầu lông trong nhà thảm PU chuẩn thi đấu, trần cao 9m, đèn LED chống chói. Có bán cầu, cho thuê vợt và căng tin nước mát.",
                new[] { "wifi", "parking", "water", "equipment", "light", "canteen" }, new[] { Badm(6, 80_000) }, RecurringDiscount: 10),
            new(0, "Pickleball Thảo Điền Club", "79", "27094", "12 Quốc Hương", 10.8030, 106.7330, "0283820002", H(6), H(22),
                "4 sân pickleball ngoài trời mặt Acrylic, lưới chuẩn USA Pickleball, có mái che khu chờ và HLV hướng dẫn người mới vào sáng thứ 7.",
                new[] { "parking", "water", "equipment", "light", "shower" }, new[] { Pick(4, 140_000) }, RecurringDiscount: 10),
            new(2, "Sân Bóng Mini Phú Nhuận", "79", "27073", "180 Hoàng Văn Thụ", 10.7990, 106.6750, "0283820003", H(6), H(23),
                "4 sân 5 người và 1 sân 7 người cỏ nhân tạo thế hệ mới, đèn cao áp, khán đài nhỏ. Miễn phí nước đá cho đội đặt từ 2 ca.",
                new[] { "parking", "shower", "water", "light", "canteen" }, new[] { Foot5(4, 400_000), Foot7(1, 750_000) }),
            new(2, "Sân Bóng Gò Vấp Arena", "79", "26884", "350 Quang Trung", 10.8380, 106.6600, "0283820004", H(6), H(23),
                "Cụm sân bóng đá mini lớn nhất khu Gò Vấp: 3 sân 5 người, 2 sân 7 người, có phòng thay đồ và bãi xe rộng.",
                new[] { "parking", "shower", "water", "light", "canteen", "wifi" }, new[] { Foot5(3, 380_000), Foot7(2, 720_000) }),
            new(0, "Trung Tâm Cầu Lông Bình Thạnh", "79", "26929", "102 Đinh Bộ Lĩnh", 10.8070, 106.7080, "0283820005", H(5.5), H(22),
                "8 sân cầu lông có máy lạnh, sàn thảm Yonex, phù hợp tập luyện và tổ chức giải phong trào.",
                AllIn, new[] { Badm(8, 90_000) }, RecurringDiscount: 15),
            new(1, "Sân Tennis Phú Thọ", "79", "27226", "1 Lữ Gia", 10.7690, 106.6560, "0283820006", H(6), H(22),
                "4 sân tennis mặt cứng tiêu chuẩn ITF, có dịch vụ nhặt bóng và HLV cá nhân.",
                new[] { "parking", "shower", "water", "light", "equipment" }, new[] { Ten(4, 320_000) }),
            new(4, "Sân Bóng Rổ Tân Bình", "79", "27004", "264 Cộng Hòa", 10.8010, 106.6480, "0283820007", H(6), H(22),
                "2 sân bóng rổ ngoài trời sơn Acrylic, rổ thủy lực, đèn chiếu sáng ban đêm. Thường xuyên có kèo 3x3 buổi tối.",
                new[] { "parking", "water", "light" }, new[] { Bask(2, 300_000, false) }),
            new(0, "Pickleball Thủ Đức Riverside", "79", "26824", "68 Võ Văn Ngân", 10.8500, 106.7700, "0283820008", H(6), H(22),
                "6 sân pickleball (2 sân trong nhà), view sông, có khu cafe và cho thuê vợt.",
                AllIn, new[] { Pick(4, 130_000), Pick(2, 160_000, indoor: true) }, RecurringDiscount: 10),
            new(4, "Nhà Thi Đấu Hiệp Bình", "79", "26809", "25 Hiệp Bình", 10.8370, 106.7250, "0283820009", H(6), H(22),
                "Nhà thi đấu đa năng: 2 sân bóng chuyền sàn gỗ và 1 sân bóng rổ trong nhà.",
                new[] { "parking", "shower", "water", "light", "air_conditioner" }, new[] { Voll(2, 250_000), Bask(1, 350_000, true) }),
            new(2, "Sân Bóng An Lạc", "79", "27460", "540 Kinh Dương Vương", 10.7270, 106.6100, "0283820010", H(6), H(23),
                "3 sân 5 người cỏ nhân tạo, giá mềm, phù hợp đá giao lưu công ty và sinh viên.",
                new[] { "parking", "water", "light", "canteen" }, new[] { Foot5(3, 350_000) }),

            // ===== Hà Nội =====
            new(1, "Cầu Lông Cầu Giấy Star", "01", "00166", "88 Trần Thái Tông", 21.0330, 105.7900, "0243820011", H(5.5), H(22),
                "6 sân cầu lông trong nhà, ánh sáng chuẩn thi đấu, có lớp dạy cầu lông cho người mới.",
                new[] { "wifi", "parking", "water", "equipment", "light", "air_conditioner" }, new[] { Badm(6, 90_000) }, RecurringDiscount: 10),
            new(1, "Sân Tennis Tây Hồ", "01", "00103", "614 Lạc Long Quân", 21.0640, 105.8100, "0243820012", H(6), H(22),
                "3 sân tennis đất nện và mặt cứng cạnh Hồ Tây, không gian thoáng mát.",
                new[] { "parking", "shower", "water", "light" }, new[] { Ten(2, 350_000), Ten(1, 400_000, "Đất nện") }),
            new(1, "Pickleball Ba Đình Club", "01", "00004", "120 Đội Cấn", 21.0350, 105.8250, "0243820013", H(6), H(22),
                "4 sân pickleball ngoài trời, cộng đồng người chơi đông vui, có giải giao lưu hằng tháng.",
                new[] { "water", "equipment", "light", "parking" }, new[] { Pick(4, 150_000) }),
            new(3, "Sân Bóng Thanh Xuân", "01", "00367", "275 Nguyễn Trãi", 20.9950, 105.8080, "0243820014", H(6), H(23),
                "4 sân bóng đá 5 người cỏ nhân tạo, gần các trường đại học khu Thanh Xuân.",
                new[] { "parking", "shower", "water", "light", "canteen" }, new[] { Foot5(4, 420_000) }),
            new(1, "Nhà Thi Đấu Đống Đa", "01", "00235", "15 Hoàng Cầu", 21.0150, 105.8270, "0243820015", H(6), H(22),
                "Nhà thi đấu có 4 sân cầu lông và 1 sân bóng chuyền, có máy lạnh.",
                AllIn, new[] { Badm(4, 100_000), Voll(1, 300_000) }),
            new(4, "Sân Bóng Rổ Hoàng Mai", "01", "00331", "8 Linh Đường", 20.9750, 105.8500, "0243820016", H(6), H(22),
                "2 sân bóng rổ ngoài trời mới sơn lại, có đèn ban đêm và khu ghế ngồi.",
                new[] { "parking", "water", "light" }, new[] { Bask(2, 280_000, false) }),

            // ===== Đà Nẵng =====
            new(3, "Pickleball Sơn Trà Beach", "48", "20263", "210 Võ Nguyên Giáp", 16.0700, 108.2460, "0236382017", H(6), H(22),
                "4 sân pickleball sát biển Mỹ Khê, gió mát, có khu tắm tráng và gửi đồ.",
                new[] { "parking", "shower", "water", "equipment", "light" }, new[] { Pick(4, 130_000) }),
            new(3, "Cầu Lông Hải Châu", "48", "20242", "36 Lê Duẩn", 16.0600, 108.2150, "0236382018", H(5.5), H(22),
                "5 sân cầu lông trong nhà ngay trung tâm Hải Châu.",
                new[] { "wifi", "parking", "water", "equipment", "light" }, new[] { Badm(5, 70_000) }),
            new(3, "Sân Bóng Hòa Cường", "48", "20257", "99 Núi Thành", 16.0380, 108.2180, "0236382019", H(6), H(23),
                "3 sân bóng đá 5 người cỏ nhân tạo, giá tốt cho sinh viên.",
                new[] { "parking", "water", "light", "canteen" }, new[] { Foot5(3, 320_000) }),
            new(3, "Bóng Chuyền Bãi Biển Mỹ Khê", "48", "20275", "Bãi tắm Mỹ Khê, Võ Nguyên Giáp", 16.0560, 108.2470, "0236382020", H(6), H(19),
                "2 sân bóng chuyền bãi biển cát mịn, cho thuê bóng và lưới.",
                new[] { "shower", "water", "equipment" }, new[] { Voll(2, 200_000, beach: true) }, Pending: true),
        };

        public static readonly string[] ReviewGood =
        {
            "Sân sạch, ánh sáng tốt, nhân viên nhiệt tình. Sẽ quay lại.",
            "Mặt sân đẹp, đặt online nhanh, check-in bằng QR rất tiện.",
            "Giá hợp lý so với chất lượng, giờ vàng hơi đông nhưng vẫn ổn.",
            "Chỗ để xe rộng, có nước uống miễn phí. Rất hài lòng!",
            "Sân mới, lưới chuẩn, chủ sân dễ thương.",
            "Không gian thoáng, nhà vệ sinh sạch sẽ, đáng tiền.",
        };
        public static readonly string[] ReviewMixed =
        {
            "Sân ổn nhưng buổi tối hơi nóng, mong chủ sân lắp thêm quạt.",
            "Đèn một góc sân hơi tối, còn lại mọi thứ ổn.",
            "Bãi xe nhỏ, cuối tuần phải gửi bên ngoài.",
        };
        public static readonly string[] OwnerReplies =
        {
            "Cảm ơn bạn đã ủng hộ sân, hẹn gặp lại bạn sớm!",
            "Cảm ơn góp ý của bạn, sân sẽ khắc phục trong tuần này.",
            "Rất vui vì bạn hài lòng, chúc bạn chơi thể thao vui vẻ!",
        };

        public static readonly string[] LfgDescriptions =
        {
            "Thiếu người đánh đôi, ưu tiên bạn đánh ổn định, vui vẻ không gắt.",
            "Kèo giao lưu nhẹ nhàng sau giờ làm, ai rảnh vào chơi cùng nhé!",
            "Cần thêm người cho đủ đội, đá vui là chính, có áo bib.",
            "Kèo luyện tập, mỗi người tự mang vợt, sân đã có bóng.",
            "Tìm bạn cùng trình độ để đánh tập, có thể đánh xoay vòng.",
        };

        public sealed record PostDef(string Sport, string Content, bool WithImage);
        public static readonly PostDef[] Posts =
        {
            new(Badminton, "Sáng nay đánh 3 set liền ở Tân Định, sân mới thay thảm êm chân hẳn. Ai ở Q1, Q3 rảnh sáng thứ 7 thì rủ mình nhé 🏸", true),
            new(Pickleball, "Lần đầu chơi pickleball mà ghiền luôn. Môn này dễ làm quen hơn tennis nhiều, recommend cho mọi người!", true),
            new(Football, "Đội mình cần thêm 2 bạn đá sân 5 tối thứ 4 hàng tuần ở Phú Nhuận, trình độ phong trào. Inbox nha!", false),
            new(Tennis, "Mẹo nhỏ: khởi động vai và cổ tay kỹ 10 phút trước khi đánh tennis giúp hạn chế chấn thương khuỷu tay rất nhiều.", true),
            new(Basketball, "Kèo 3x3 tối nay ở Tân Bình đông vui quá, cảm ơn anh em đã đến 🏀", true),
            new(Volleyball, "Có ai muốn lập đội bóng chuyền hơi nữ ở Thủ Đức không? Mình đang tìm thêm 4 bạn.", false),
            new(Badminton, "Review vợt mới mua: nặng đầu, đập sướng tay nhưng phòng thủ hơi chậm. Ai có kinh nghiệm cho mình xin lời khuyên.", true),
            new(Pickleball, "Giải giao lưu pickleball Ba Đình tháng này vui thật, hẹn tháng sau đông hơn!", true),
            new(Football, "Chúc mừng FC Phú Nhuận vô địch giải mini tháng 10 ⚽ Một mùa giải quá cảm xúc!", true),
            new(Tennis, "Tìm bạn đánh tennis đôi buổi sáng sớm ở Tây Hồ, trình độ trung bình.", false),
            new(Badminton, "Đặt sân qua app tiện thật, chia tiền với bạn bè không còn phải nhắc nhau chuyển khoản nữa.", false),
            new(Pickleball, "Sân pickleball Sơn Trà view biển đẹp xuất sắc, đánh buổi chiều gió mát cực.", true),
            new(Football, "Anh em nhớ mang giày TF khi đá sân cỏ nhân tạo nhé, giày đinh dài dễ lật cổ chân lắm.", false),
            new(Basketball, "Tuyển thành viên đội bóng rổ Hoàng Mai, tập 2 buổi/tuần, ưu tiên các bạn cao trên 1m70.", true),
            new(Volleyball, "Buổi tập bóng chuyền hôm qua cả đội tiến bộ rõ rệt, chuyền 1 chắc tay hơn hẳn 💪", true),
            new(Badminton, "Ai biết chỗ căng vợt uy tín khu Cầu Giấy không ạ?", false),
            new(Tennis, "Lần đầu đánh sân đất nện, bóng nảy chậm và cao khác hẳn sân cứng, thú vị ghê.", true),
            new(Pickleball, "Kèo pickleball Thủ Đức tối thứ 6 còn 2 suất, vào app nhận suất nhé mọi người!", false),
            new(Football, "Video bàn thắng đẹp nhất tuần của đội mình, cú vô lê không thể tin được 😂", true),
            new(Badminton, "Giải cầu lông Tân Định vừa rồi tổ chức chuyên nghiệp, trọng tài nhiệt tình. 10 điểm!", true),
            new(Basketball, "Hỏi chút: sân bóng rổ trong nhà ở Hiệp Bình có cho thuê theo giờ buổi trưa không ạ?", false),
            new(Tennis, "Tập cú giao bóng mãi mới vào được 60%, cố lên bản thân 🎾", false),
            new(Pickleball, "Mình bán lại vợt pickleball dùng 2 tháng, còn mới 95%, ai cần liên hệ.", false),
            new(Football, "Sân Gò Vấp Arena mới thay cỏ, đá êm chân hơn hẳn, anh em tranh thủ đặt nhé.", true),
            new(Volleyball, "Bóng chuyền bãi biển Mỹ Khê sắp mở sân rồi, hóng quá!", true),
        };
        public static readonly string[] Comments =
        {
            "Hay quá, cho mình tham gia với!", "Mình cũng hay đánh ở đó, sân ok lắm.", "Tối nay mình rảnh nè.", "Cảm ơn bạn chia sẻ 👍",
            "Trình độ mới chơi có được không bạn?", "Đỉnh thật sự!", "Chúc mừng cả đội!", "Lần sau rủ mình với nha.",
            "Sân này giá giờ vàng bao nhiêu vậy bạn?", "Chuẩn luôn, mình cũng từng bị lật cổ chân vì giày.", "Inbox bạn rồi nhé.", "Quá đẹp 😍",
        };

        public static readonly string[] NotificationTips =
        {
            "Bạn có thể bật thông báo nhắc giờ chơi trong phần Cài đặt.",
            "Mời bạn bè cùng chia tiền sân ngay khi đặt để không phải nhắc chuyển khoản.",
        };
    }
}
