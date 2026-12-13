using System.Globalization;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using ChequeNegar.Core;

namespace ChequeNegar.App;

public static class PrintRenderer
{
    public const double D = 96.0 / 25.4;
    // Keep the physical page axes independent of the direction of the surrounding Persian UI.
    public static Viewbox Preview(Canvas page) => new() { Child = page, Stretch = Stretch.Uniform, FlowDirection = FlowDirection.LeftToRight };

    public static readonly FontFamily PersianFont = new(new Uri("pack://application:,,,/ChequeNegar;component/Assets/"), "./#Vazirmatn");
    public static FontFamily Font(string name) => name == "Vazirmatn" ? PersianFont : new FontFamily(name);
    public static Matrix Calibration(ChequeTemplate t, PrinterProfile p)
    {
        var a = PrintPlan.Transform(new(0, 0), t.Width, t.Height, p);
        var b = PrintPlan.Transform(new(1, 0), t.Width, t.Height, p);
        var c = PrintPlan.Transform(new(0, 1), t.Width, t.Height, p);
        return new(b.X - a.X, b.Y - a.Y, c.X - a.X, c.Y - a.Y, a.X * D, a.Y * D);
    }
    public static FormattedText Format(TextRun r)
    {
        var text = new FormattedText(r.Text, CultureInfo.GetCultureInfo("fa-IR"), r.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            new Typeface(Font(r.Font), FontStyles.Normal, r.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), r.FontSize * 96 / 72, Brushes.Black, 1)
        {
            MaxTextWidth = Math.Max(1, r.Width * D),
            // WPF's FormattedText reverses left and right for RTL paragraphs. Template alignment is physical.
            TextAlignment = r.Align switch
            {
                FieldAlign.Left => r.Rtl ? TextAlignment.Right : TextAlignment.Left,
                FieldAlign.Right => r.Rtl ? TextAlignment.Left : TextAlignment.Right,
                _ => TextAlignment.Center
            },
            Trimming = TextTrimming.None
        };
        return text;
    }
    public static Canvas Ink(ChequeTemplate t, IReadOnlyList<TextRun> runs)
    {
        var canvas = new Canvas { Width = t.Width * D, Height = t.Height * D, FlowDirection = FlowDirection.LeftToRight };
        foreach (var run in runs)
        {
            if (string.IsNullOrWhiteSpace(run.Text)) continue;
            var visual = new Glyph(run) { Width = run.Width * D, Height = run.Height * D, RenderTransformOrigin = new(.5, .5), RenderTransform = new RotateTransform(run.Rotation) };
            Canvas.SetLeft(visual, run.X * D); Canvas.SetTop(visual, run.Y * D); canvas.Children.Add(visual);
        }
        return canvas;
    }
    public static List<string> Check(IReadOnlyList<TextRun> runs, ChequeTemplate t, PrinterProfile p, Rect imageable, Size media, bool directFeed = false)
    {
        var errors = new List<string>();
        if (!p.IsValid) { errors.Add("تنظیم کالیبراسیون معتبر نیست."); return errors; }
        var matrix = Calibration(t, p);
        var page = new Rect(media);
        var sheet = new Rect(0, 0, t.Width * D, t.Height * D);
        var sheetBounds = new MatrixTransform(matrix).TransformBounds(sheet);
        if (!directFeed && !page.Contains(sheetBounds)) errors.Add("برگ چک با این جابه‌جایی یا چرخش در کاغذ انتخاب‌شده جا نمی‌شود.");
        sheet.Inflate(.001, .001); // Ignore floating-point rounding at an exact edge.
        foreach (var r in runs.Where(r => !string.IsNullOrWhiteSpace(r.Text)))
        {
            var ft = Format(r);
            if (ft.Height > r.Height * D + .1 || ft.MinWidth > r.Width * D + .1) errors.Add($"متن «{r.Text[..Math.Min(r.Text.Length, 24)]}» در کادر جا نمی‌شود؛ عرض، ارتفاع یا اندازهٔ قلم را تنظیم کنید.");
            var bounds = new Rect(r.X * D, r.Y * D, r.Width * D, r.Height * D);
            bounds = new RotateTransform(r.Rotation, bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2).TransformBounds(bounds);
            if (!sheet.Contains(bounds)) errors.Add("یک یا چند فیلد از لبهٔ برگ چک بیرون است. مختصات، ابعاد یا چرخش فیلد را اصلاح کنید.");
            bounds = new MatrixTransform(matrix).TransformBounds(bounds);
            if (!imageable.Contains(bounds)) errors.Add("یک یا چند فیلد از محدودهٔ قابل چاپ چاپگر بیرون است؛ جابه‌جایی و حاشیه‌ها را اصلاح کنید.");
        }
        return errors.Distinct().ToList();
    }
    public static Canvas Page(ChequeTemplate t, IReadOnlyList<TextRun> runs, PrinterProfile p, Size media, bool test)
    {
        var page = new Canvas { Width = media.Width, Height = media.Height, Background = Brushes.White, FlowDirection = FlowDirection.LeftToRight };
        var ink = Ink(t, runs); ink.RenderTransform = new MatrixTransform(Calibration(t, p)); page.Children.Add(ink);
        if (test) AddGuides(ink, t);
        page.Measure(media); page.Arrange(new Rect(media)); page.UpdateLayout();
        return page;
    }
    public static void AddGuides(Canvas canvas, ChequeTemplate t)
    {
        canvas.Children.Add(new Rectangle { Width = t.Width * D, Height = t.Height * D, Stroke = Brushes.Gray, StrokeThickness = .5, StrokeDashArray = [3, 3] });
        for (var x = 0; x <= t.Width; x += 10)
        {
            var line = new Line { X1 = x * D, X2 = x * D, Y1 = 0, Y2 = 3 * D, Stroke = Brushes.Gray, StrokeThickness = .5 }; canvas.Children.Add(line);
        }
        for (var y = 0; y <= t.Height; y += 10) canvas.Children.Add(new Line { X1 = 0, X2 = 3 * D, Y1 = y * D, Y2 = y * D, Stroke = Brushes.Gray, StrokeThickness = .5 });
    }
    public static ChequeTemplate CalibrationTemplate() => new() { Name = "خط‌کش کالیبراسیون", Width = 120, Height = 70, Fields = [new() { Kind = FieldKind.Memo, X = 10, Y = 8, Width = 100, Height = 12, FontSize = 10 }] };
    public static Canvas CalibrationPage(PrinterProfile p, Size media)
    {
        var t = CalibrationTemplate();
        var page = Page(t, PrintPlan.Build(t, new ChequeData { Memo = "آزمایش کالیبراسیون؛ طول افقی ۱۰۰ و طول عمودی ۵۰ میلی‌متر" }, false), p, media, false);
        var ink = (Canvas)page.Children[0];
        ink.Children.Add(new Line { X1 = 10 * D, Y1 = 55 * D, X2 = 110 * D, Y2 = 55 * D, Stroke = Brushes.Black, StrokeThickness = .7 });
        ink.Children.Add(new Line { X1 = 10 * D, Y1 = 5 * D, X2 = 10 * D, Y2 = 55 * D, Stroke = Brushes.Black, StrokeThickness = .7 });
        foreach (var x in new[] { 10, 110 }) ink.Children.Add(new Line { X1 = x * D, X2 = x * D, Y1 = 53 * D, Y2 = 57 * D, Stroke = Brushes.Black });
        foreach (var y in new[] { 5, 55 }) ink.Children.Add(new Line { X1 = 8 * D, X2 = 12 * D, Y1 = y * D, Y2 = y * D, Stroke = Brushes.Black });
        page.Measure(media); page.Arrange(new Rect(media)); return page;
    }
    private sealed class Glyph(TextRun run) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) { base.OnRender(dc); dc.DrawText(Format(run), new Point(0, 0)); }
    }
}

// An element arranged under an RTL parent can retain a WPF mirror transform after detachment.
// Give the print writer a freshly arranged page that has never been inside the UI tree.
public sealed class OnePagePaginator(Func<Canvas> createPage, Size size, Rect imageable) : DocumentPaginator
{
    public override bool IsPageCountValid => true;
    public override int PageCount => 1;
    public override Size PageSize { get => size; set => throw new NotSupportedException(); }
    public override IDocumentPaginatorSource Source => null!;
    public override DocumentPage GetPage(int pageNumber) => pageNumber == 0 ? new DocumentPage(createPage(), size, new Rect(size), imageable) : DocumentPage.Missing;
}
