using System.Globalization;
using System.Text;

namespace ChequeNegar.Core;

public static class Persian
{
    private static readonly PersianCalendar Calendar = new();
    private static readonly string[] Ones = ["", "یک", "دو", "سه", "چهار", "پنج", "شش", "هفت", "هشت", "نه", "ده", "یازده", "دوازده", "سیزده", "چهارده", "پانزده", "شانزده", "هفده", "هجده", "نوزده"];
    private static readonly string[] Tens = ["", "", "بیست", "سی", "چهل", "پنجاه", "شصت", "هفتاد", "هشتاد", "نود"];
    private static readonly string[] Hundreds = ["", "صد", "دویست", "سیصد", "چهارصد", "پانصد", "ششصد", "هفتصد", "هشتصد", "نهصد"];
    private static readonly string[] Magnitudes = ["", "هزار", "میلیون", "میلیارد", "تریلیون", "هزار تریلیون"];
    private static readonly string[] Months = ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];
    public static string Ascii(string? text)
    {
        var b = new StringBuilder();
        foreach (var c in text ?? "") b.Append(c is >= '۰' and <= '۹' ? (char)('0' + c - '۰') : c is >= '٠' and <= '٩' ? (char)('0' + c - '٠') : c);
        return b.ToString();
    }
    public static string Digits(string text) => string.Concat(text.Select(c => char.IsAsciiDigit(c) ? (char)('۰' + c - '0') : c));
    public static string Normalize(string text) => text.Replace('ي', 'ی').Replace('ك', 'ک').Trim();
    public static bool TryAmount(string text, out long amount)
    {
        amount = 0;
        var s = Ascii(text).Trim();
        // Reject malformed groups rather than silently changing a fractional/ambiguous value.
        if (s.Contains(',') || s.Contains('٬'))
        {
            if (s.Contains(',') && s.Contains('٬')) return false;
            var parts = s.Split(s.Contains(',') ? ',' : '٬');
            if (parts[0].Length is < 1 or > 3 || parts.Skip(1).Any(p => p.Length != 3)) return false;
            s = string.Concat(parts);
        }
        return s.Length is >= 1 and <= 18 && s.All(char.IsAsciiDigit) && long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out amount) && amount > 0;
    }
    public static string Words(long n)
    {
        if (n is < 0 or > 999_999_999_999_999_999) throw new ArgumentOutOfRangeException(nameof(n));
        if (n == 0) return "صفر";
        var groups = new List<string>();
        var i = 0;
        while (n > 0)
        {
            var chunk = (int)(n % 1000);
            if (chunk > 0) groups.Insert(0, UnderThousand(chunk) + (i > 0 ? " " + Magnitudes[i] : ""));
            n /= 1000; i++;
        }
        return string.Join(" و ", groups);
    }
    private static string UnderThousand(int n)
    {
        var p = new List<string>();
        if (n >= 100) { p.Add(Hundreds[n / 100]); n %= 100; }
        if (n >= 20) { p.Add(Tens[n / 10]); n %= 10; }
        if (n > 0) p.Add(Ones[n]);
        return string.Join(" و ", p);
    }
    public static bool TryDate(string text, out int y, out int m, out int d)
    {
        y = m = d = 0;
        var p = Ascii(text).Trim().Split('/');
        if (p.Length != 3 || p[0].Length != 4 || p[1].Length is < 1 or > 2 || p[2].Length is < 1 or > 2 || p.Any(x => !x.All(char.IsAsciiDigit))) return false;
        if (!int.TryParse(p[0], out y) || !int.TryParse(p[1], out m) || !int.TryParse(p[2], out d)) return false;
        if (y is < 1200 or > 1600 || m is < 1 or > 12 || d < 1) return false;
        return d <= Calendar.GetDaysInMonth(y, m);
    }
    public static string Today()
    {
        var now = DateTime.Now;
        return $"{Calendar.GetYear(now):0000}/{Calendar.GetMonth(now):00}/{Calendar.GetDayOfMonth(now):00}";
    }
    public static string DateDigits(string text)
    {
        if (!TryDate(text, out var y, out var m, out var d)) return "";
        return $"{y:0000}{m:00}{d:00}";
    }
    public static string DateWords(string text) => TryDate(text, out var y, out var m, out var d) ? $"{Words(d)} {Months[m - 1]} {Words(y)}" : "";
}
