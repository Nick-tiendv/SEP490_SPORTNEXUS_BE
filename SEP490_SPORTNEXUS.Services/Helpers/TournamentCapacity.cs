using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Số trận của từng thể thức theo số đấu thủ (khớp cách chia bảng / sinh nhánh trong TournamentService.Formats), để so với giờ sân đang giữ</summary>
    public static class TournamentCapacity
    {
        public static int KnockoutMatches(int n) => Math.Max(0, n - 1);
        public static int RoundRobinMatches(int n) => n * (n - 1) / 2;

        /// <summary>Vòng bảng (mỗi bảng khoảng 4 đấu thủ) + loại trực tiếp với số đội đi tiếp = lũy thừa 2 lớn nhất ≤ 2 × số bảng</summary>
        public static int GroupKnockoutMatches(int n)
        {
            int groups = GroupCount(n), total = 0;
            for (int g = 0; g < groups; g++) total += RoundRobinMatches(n / groups + (g < n % groups ? 1 : 0));
            int qualifiers = 1;
            while (qualifiers * 2 <= groups * 2) qualifiers *= 2;
            return total + KnockoutMatches(qualifiers);
        }

        public static int GroupCount(int n) => (n + 3) / 4;

        /// <summary>"15,5 giờ", "45 phút"</summary>
        public static string Hours(int minutes) =>
            minutes < 60 ? $"{minutes} phút" : (minutes / 60m).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " giờ";
    }
}
