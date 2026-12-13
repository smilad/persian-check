using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChequeNegar.Core;

public enum FieldKind { DateDigits, DateWords, AmountDigits, AmountWords, Payee, NationalId, Iban, Memo }
public enum FieldAlign { Left, Center, Right }
public enum FeedEdge { PrinterProfile, LongEdgeFirst, ShortEdgeFirst }
public sealed class ChequeData
{
    public string Payee { get; set; } = "";
    public string Amount { get; set; } = "";
    public string Date { get; set; } = Persian.Today();
    public string NationalId { get; set; } = "";
    public string Iban { get; set; } = "";
    public string Memo { get; set; } = "";
    public string Serial { get; set; } = "";
    public string Note { get; set; } = "";
    public FeedEdge Feed { get; set; }
    public bool ReverseFeed { get; set; }
    public List<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Payee)) errors.Add("نام دریافت‌کننده را وارد کنید.");
        if (Payee.Length > 120 || Memo.Length > 160) errors.Add("نام یا بابت بیش از حد طولانی است.");
        if (!Persian.TryAmount(Amount, out _)) errors.Add("مبلغ باید عدد صحیح مثبت، حداکثر ۱۸ رقم و برحسب ریال باشد.");
        if (!Persian.TryDate(Date, out _, out _, out _)) errors.Add("تاریخ شمسی معتبر را به شکل ۱۴۰۵/۰۹/۲۱ وارد کنید.");
        var id = Persian.Ascii(NationalId.Trim());
        if (id.Length > 0 && (id.Length is not (10 or 11) || !id.All(char.IsAsciiDigit))) errors.Add("کد ملی یا شناسه ملی باید ۱۰ یا ۱۱ رقم باشد.");
        var iban = Persian.Ascii(Iban.Replace(" ", "").Trim()).ToUpperInvariant();
        if (iban.Length > 0 && (iban.Length != 26 || !iban.StartsWith("IR") || !iban[2..].All(char.IsAsciiDigit) || !ValidIban(iban))) errors.Add("شماره شبا معتبر نیست؛ IR و ۲۴ رقم وارد کنید.");
        foreach (var s in new[] { Payee, Memo, NationalId, Iban, Serial })
            if (s.Any(c => char.IsControl(c) || c is '\u202a' or '\u202b' or '\u202c' or '\u202d' or '\u202e' or '\u2066' or '\u2067' or '\u2068' or '\u2069'))
                errors.Add("فیلدها نباید شامل شکست خط یا نویسهٔ تغییر جهت مخفی باشند.");
        return errors.Distinct().ToList();
    }
    private static bool ValidIban(string iban)
    {
        var n = 0;
        foreach (var c in iban[4..] + iban[..4])
            foreach (var digit in char.IsAsciiLetter(c) ? (c - 'A' + 10).ToString() : c.ToString()) n = (n * 10 + digit - '0') % 97;
        return n == 1;
    }
}

public sealed class FieldSpec
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public FieldKind Kind { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 60;
    public double Height { get; set; } = 8;
    public string Font { get; set; } = "Vazirmatn";
    public double FontSize { get; set; } = 11; // points
    public bool Bold { get; set; }
    public FieldAlign Align { get; set; } = FieldAlign.Right;
    public bool Rtl { get; set; } = true;
    public bool PersianDigits { get; set; } = true;
    public bool Visible { get; set; } = true;
    public bool Cells { get; set; }
    public int CellCount { get; set; } = 8;
    public double CellPitch { get; set; } = 5;
    public bool PadLeft { get; set; } = true;
    public string Fill { get; set; } = "-";
    public double Rotation { get; set; }
    [JsonIgnore] public string Label => Labels.Field(Kind);
    public override string ToString() => Label;
}

public sealed class ChequeTemplate
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "قالب شخصی";
    public double Width { get; set; } = 170;
    public double Height { get; set; } = 85;
    public string? ReferencePath { get; set; } // preview-only: never passed to the print renderer
    public List<FieldSpec> Fields { get; set; } = [];
    public override string ToString() => Name;
    public static ChequeTemplate Default() => new()
    {
        Name = "قالب نمونه • نیازمند تنظیم با برگ واقعی",
        Fields = [
            new() { Kind = FieldKind.DateDigits, X = 113, Y = 8, Width = 48, Height = 7, Cells = true, CellCount = 8, CellPitch = 6, Rtl = false },
            new() { Kind = FieldKind.DateWords, X = 35, Y = 19, Width = 125, Height = 8, FontSize = 10 },
            new() { Kind = FieldKind.AmountWords, X = 12, Y = 31, Width = 148, Height = 10, FontSize = 11, Bold = true },
            new() { Kind = FieldKind.Payee, X = 50, Y = 45, Width = 110, Height = 8 },
            new() { Kind = FieldKind.AmountDigits, X = 20, Y = 61, Width = 108, Height = 9, Cells = true, CellCount = 18, CellPitch = 6, Rtl = false, Bold = true }
        ]
    };
    public List<string> Validate()
    {
        var e = new List<string>();
        if (SchemaVersion != 1) e.Add("نسخهٔ قالب پشتیبانی نمی‌شود.");
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 150) e.Add("نام قالب معتبر نیست.");
        if (!Finite(Width, 30, 420) || !Finite(Height, 20, 297)) e.Add("ابعاد برگ خارج از محدوده است.");
        if (Fields is null || Fields.Count is < 1 or > 32) { e.Add("تعداد فیلدها باید بین ۱ تا ۳۲ باشد."); return e; }
        if (Fields.Select(f => f.Id).Distinct().Count() != Fields.Count) e.Add("شناسهٔ فیلدها تکراری است.");
        foreach (var f in Fields)
        {
            if (!Enum.IsDefined(f.Kind) || !Enum.IsDefined(f.Align)) { e.Add("نوع فیلد معتبر نیست."); continue; }
            if (!Finite(f.X, 0, Width) || !Finite(f.Y, 0, Height) || !Finite(f.Width, 1, Width) || !Finite(f.Height, 1, Height) || f.X + f.Width > Width + .001 || f.Y + f.Height > Height + .001)
                e.Add($"فیلد «{f.Label}» از محدودهٔ برگ بیرون است.");
            if (!Finite(f.FontSize, 5, 48) || !Finite(f.Rotation, -180, 180)) e.Add($"اندازهٔ قلم یا زاویهٔ «{f.Label}» معتبر نیست.");
            if (f.Font is not ("Vazirmatn" or "Tahoma" or "Arial" or "Segoe UI")) e.Add("قلم قالب پشتیبانی نمی‌شود.");
            if (f.Cells && (f.Kind is not (FieldKind.DateDigits or FieldKind.AmountDigits) || f.CellCount is < 1 or > 24 || !Finite(f.CellPitch, 1, 20) || f.CellPitch * f.CellCount > f.Width + .001))
                e.Add($"تنظیم خانه‌های «{f.Label}» با عرض فیلد سازگار نیست.");
            if (f.Fill is not ("-" or "*" or "")) e.Add("نویسهٔ پرکننده باید خط تیره، ستاره یا خالی باشد.");
        }
        return e.Distinct().ToList();
    }
    private static bool Finite(double v, double min, double max) => double.IsFinite(v) && v >= min && v <= max;
}

public sealed class PrinterProfile
{
    public string PrinterName { get; set; } = "";
    public double OffsetX { get; set; } = 10;
    public double OffsetY { get; set; } = 10;
    public double ScaleX { get; set; } = 100;
    public double ScaleY { get; set; } = 100;
    public int Rotation { get; set; }
    public bool IsValid => double.IsFinite(OffsetX) && double.IsFinite(OffsetY) && Math.Abs(OffsetX) <= 300 && Math.Abs(OffsetY) <= 300 && double.IsFinite(ScaleX) && ScaleX is >= 80 and <= 120 && double.IsFinite(ScaleY) && ScaleY is >= 80 and <= 120 && Rotation is 0 or 90 or 180 or 270;
}

public static class Labels
{
    public static string Field(FieldKind k) => k switch { FieldKind.DateDigits => "تاریخ عددی", FieldKind.DateWords => "تاریخ حروفی", FieldKind.AmountDigits => "مبلغ عددی", FieldKind.AmountWords => "مبلغ حروفی", FieldKind.Payee => "دریافت‌کننده", FieldKind.NationalId => "کد یا شناسه ملی", FieldKind.Iban => "شماره شبا", _ => "بابت" };
}
public static class Json
{
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T Read<T>(string value) => JsonSerializer.Deserialize<T>(value, Options) ?? throw new InvalidDataException("داده خالی است.");
    public static T Clone<T>(T value) => Read<T>(Write(value));
}
