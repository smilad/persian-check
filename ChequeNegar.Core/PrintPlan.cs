namespace ChequeNegar.Core;

// Deliberately text-only DTO. No images, paths, backgrounds or arbitrary drawing commands.
public sealed record TextRun(string Text, double X, double Y, double Width, double Height, string Font, double FontSize, bool Bold, bool Rtl, FieldAlign Align, double Rotation, string FieldId);
public readonly record struct MmPoint(double X, double Y);
public readonly record struct DirectFeed(double Width, double Height, int Rotation)
{
    public static DirectFeed From(ChequeTemplate layout, FeedEdge edge, bool reverse)
    {
        bool longEdgeAcross = layout.Width >= layout.Height;
        bool turn = edge switch
        {
            FeedEdge.LongEdgeFirst => !longEdgeAcross,
            FeedEdge.ShortEdgeFirst => longEdgeAcross,
            _ => throw new ArgumentOutOfRangeException(nameof(edge))
        };
        int rotation = (turn ? 90 : 0) + (reverse ? 180 : 0);
        return turn ? new(layout.Height, layout.Width, rotation) : new(layout.Width, layout.Height, rotation);
    }

    public bool MatchesMedia(double width, double height) => Math.Abs(Width - width) <= 1 && Math.Abs(Height - height) <= 1;
}
public static class PrintPlan
{
    public static string Text(FieldSpec f, ChequeData d)
    {
        var text = f.Kind switch
        {
            FieldKind.Payee => Persian.Normalize(d.Payee),
            FieldKind.AmountDigits => Persian.TryAmount(d.Amount, out var n) ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : "",
            FieldKind.AmountWords => Persian.TryAmount(d.Amount, out var n) ? Persian.Words(n) + " ریال" : "",
            FieldKind.DateDigits => f.Cells ? Persian.DateDigits(d.Date) : Persian.TryDate(d.Date, out var y, out var m, out var day) ? $"{y:0000}/{m:00}/{day:00}" : "",
            FieldKind.DateWords => Persian.DateWords(d.Date),
            FieldKind.NationalId => Persian.Ascii(d.NationalId.Trim()),
            FieldKind.Iban => Persian.Ascii(d.Iban.Replace(" ", "")).ToUpperInvariant(),
            FieldKind.Memo => Persian.Normalize(d.Memo),
            _ => throw new InvalidDataException("نوع فیلد ناشناخته است.")
        };
        return f.PersianDigits ? Persian.Digits(text) : Persian.Ascii(text);
    }
    public static List<TextRun> Build(ChequeTemplate t, ChequeData d, bool validate = true)
    {
        if (validate)
        {
            var e = t.Validate().Concat(d.Validate()).ToList();
            if (e.Count > 0) throw new InvalidDataException(string.Join("\n", e));
            if (!t.Fields.Any(f => f.Visible && f.Kind == FieldKind.Payee) || !t.Fields.Any(f => f.Visible && f.Kind == FieldKind.AmountDigits) || !t.Fields.Any(f => f.Visible && f.Kind == FieldKind.AmountWords) || !t.Fields.Any(f => f.Visible && f.Kind == FieldKind.DateDigits))
                throw new InvalidDataException("قالب چاپ باید دریافت‌کننده، مبلغ عددی و حروفی و تاریخ عددی فعال داشته باشد.");
        }
        var list = new List<TextRun>();
        foreach (var f in t.Fields.Where(f => f.Visible))
        {
            var text = Text(f, d);
            if (f.Cells)
            {
                if (text.Length > f.CellCount)
                {
                    if (validate) throw new InvalidDataException($"تعداد خانه‌های «{f.Label}» برای همهٔ ارقام کافی نیست.");
                    continue;
                }
                var padded = f.PadLeft ? text.PadLeft(f.CellCount, f.Fill.Length == 0 ? ' ' : f.Fill[0]) : text.PadRight(f.CellCount, f.Fill.Length == 0 ? ' ' : f.Fill[0]);
                // Numeric order is always left-to-right: YYYYMMDD and highest place to lowest.
                for (var i = 0; i < padded.Length; i++)
                    list.Add(new(padded[i].ToString(), f.X + i * f.CellPitch, f.Y, f.CellPitch, f.Height, f.Font, f.FontSize, f.Bold, false, FieldAlign.Center, f.Rotation, f.Id));
            }
            else list.Add(new(text, f.X, f.Y, f.Width, f.Height, f.Font, f.FontSize, f.Bold, f.Rtl, f.Align, f.Rotation, f.Id));
        }
        return list;
    }
    // Physical sheet origin: top-left. Rotation maintains positive bounds, then scaling and translation.
    public static MmPoint Transform(MmPoint p, double w, double h, PrinterProfile c)
    {
        var q = c.Rotation switch { 90 => new MmPoint(h - p.Y, p.X), 180 => new MmPoint(w - p.X, h - p.Y), 270 => new MmPoint(p.Y, w - p.X), _ => p };
        return new(c.OffsetX + q.X * c.ScaleX / 100, c.OffsetY + q.Y * c.ScaleY / 100);
    }
}
