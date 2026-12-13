using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Xps.Packaging;
using ChequeNegar.Core;

namespace ChequeNegar.App;

public sealed partial class MainWindow
{
    // Runs on the Windows UI thread in CI. It never opens a print dialog or submits a job.
    public void RunSmoke(string output)
    {
        data = new() { Payee = "شرکت نمونه", Amount = "1250000000", Date = "1405/09/21", Serial = "۱۲۳۴۵۶", Memo = "تسویهٔ قرارداد" };
        if (PrintRenderer.PersianFont.GetTypefaces().All(f => !f.TryGetGlyphTypeface(out var g) || !g.CharacterToGlyphMap.ContainsKey('چ'))) throw new Exception("Embedded Persian font missing.");
        foreach (var screen in new[] { "entry", "designer", "calibration", "history", "help" })
        {
            Navigate(screen); UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
            Snapshot(this, Path.Combine(output, screen + ".png"));
        }
        var runs = PrintPlan.Build(template, data);
        var profile = new PrinterProfile { OffsetX = 10, OffsetY = 10 };
        var media = new Size(210 * PrintRenderer.D, 297 * PrintRenderer.D);
        var imageable = new Rect(5 * PrintRenderer.D, 5 * PrintRenderer.D, 200 * PrintRenderer.D, 287 * PrintRenderer.D);
        var errors = PrintRenderer.Check(runs, template, profile, imageable, media);
        if (errors.Count > 0) throw new Exception("Sample print preflight failed: " + string.Join(";", errors));
        var longData = Json.Clone(data); longData.Payee = string.Join(" ", Enumerable.Repeat("نام بسیار طولانی", 25));
        if (PrintRenderer.Check(PrintPlan.Build(template, longData, false), template, profile, imageable, media).Count == 0) throw new Exception("Text overflow was not rejected.");
        if (PrintRenderer.Check(runs, template, new() { OffsetX = -100 }, imageable, media).Count == 0) throw new Exception("Out-of-page print was not rejected.");
        var rotatedOffCheque = new TextRun("یک", 0, 20, 8, 16, "Vazirmatn", 8, false, true, FieldAlign.Right, 90, "rotation-test");
        if (!PrintRenderer.Check([rotatedOffCheque], template, new() { OffsetX = 20 }, imageable, media).Any(e => e.Contains("لبهٔ برگ چک")))
            throw new Exception("A field that rotates outside the cheque can be printed on A4.");
        foreach (var angle in new[] { 0, 90, 180, 270 })
        {
            profile.Rotation = angle;
            var a = PrintPlan.Transform(new(20, 30), template.Width, template.Height, profile);
            var b = PrintRenderer.Calibration(template, profile).Transform(new Point(20 * PrintRenderer.D, 30 * PrintRenderer.D));
            if (Math.Abs(a.X - b.X / PrintRenderer.D) > .00001 || Math.Abs(a.Y - b.Y / PrintRenderer.D) > .00001) throw new Exception("WPF calibration matrix mismatch.");
        }
        profile.Rotation = 0;
        template.ReferencePath = "C:/must-never-be-read-by-print.png";
        var actual = PrintRenderer.Page(template, PrintPlan.Build(template, data), profile, media, false);
        Snapshot(actual, Path.Combine(output, "print-fields-only.png"));
        if (Descendants(actual).Any(e => e is Image)) throw new Exception("Image leaked into print tree.");
        // Verify an identical raster regardless of a reference path, not just the DTO type.
        var before = Raster(actual);
        template.ReferencePath = null;
        var after = Raster(PrintRenderer.Page(template, PrintPlan.Build(template, data), profile, media, false));
        if (!before.SequenceEqual(after)) throw new Exception("Reference changed printed pixels.");
        CheckPrintDirection(output);
        CheckDirectFeed(runs);
        CheckChequeLayoutWorkflow(output);
        // A normal-sized window must not force horizontal scrolling to expose the form.
        Width = 1080; Height = 740; Navigate("entry"); UpdateLayout();
        Snapshot(this, Path.Combine(output, "entry-compact.png"));
    }

    private void CheckDirectFeed(IReadOnlyList<TextRun> runs)
    {
        foreach (var edge in new[] { FeedEdge.LongEdgeFirst, FeedEdge.ShortEdgeFirst })
        {
            var feed = DirectFeed.From(template, edge, reverse: false);
            var pageSize = new Size(feed.Width * PrintRenderer.D, feed.Height * PrintRenderer.D);
            var imageable = new Rect(pageSize);
            imageable.Inflate(-4 * PrintRenderer.D, -4 * PrintRenderer.D);
            var profile = new PrinterProfile { OffsetX = 0, OffsetY = 0, Rotation = feed.Rotation };
            var errors = PrintRenderer.Check(runs, template, profile, imageable, pageSize, directFeed: true);
            if (errors.Count != 0) throw new Exception($"The cheque layout does not fit direct feed ({edge}): {string.Join("; ", errors)}");
        }
    }

    private static void CheckPrintDirection(string output)
    {
        var layout = ChequeTemplate.Default();
        var profile = new PrinterProfile { OffsetX = 10, OffsetY = 10 };
        var size = new Size(210 * PrintRenderer.D, 110 * PrintRenderer.D);
        var pageBounds = new Rect(size);
        var right = new TextRun("در وجه شرکت نمونه", 93, 10, 65, 12, "Vazirmatn", 12, false, true, FieldAlign.Right, 0, "rtl-right");
        var left = right with { Y = 32, Align = FieldAlign.Left, FieldId = "rtl-left" };
        var digits = right with { Text = "۱۴۰۵/۰۹/۲۲", X = 18, Y = 54, Width = 48, Rtl = false, Align = FieldAlign.Left, FieldId = "digits" };
        Canvas Page() => PrintRenderer.Page(layout, [right, left, digits], profile, size, false);

        var previewPage = Page();
        var rtlHost = new Border { FlowDirection = FlowDirection.RightToLeft, Child = PrintRenderer.Preview(previewPage) };
        rtlHost.Measure(size);
        rtlHost.Arrange(pageBounds);
        rtlHost.UpdateLayout();
        if (VisualTreeHelper.GetTransform(previewPage) is { } previewTransform && previewTransform.Value.Determinant <= 0)
            throw new Exception("The RTL preview applied a mirror transform to the paper itself.");

        var paginator = new OnePagePaginator(Page, size, pageBounds);
        var printPage = paginator.GetPage(0).Visual;
        if (ReferenceEquals(printPage, previewPage) || VisualTreeHelper.GetParent(printPage) is not null)
            throw new Exception("The print writer got a page from the UI tree.");

        // Use the print paginator and the Windows XPS writer to check the output consumed by printing.
        var xpsPath = Path.Combine(output, "print-direction.xps");
        File.Delete(xpsPath);
        using (var document = new XpsDocument(xpsPath, FileAccess.ReadWrite))
            XpsDocument.CreateXpsDocumentWriter(document).Write(paginator);
        using (var document = new XpsDocument(xpsPath, FileAccess.Read))
        {
            var xpsPage = document.GetFixedDocumentSequence().DocumentPaginator.GetPage(0).Visual;
            var rightInk = InkBounds(xpsPage, size, 19, 34);
            var leftInk = InkBounds(xpsPage, size, 41, 56);
            var digitInk = InkBounds(xpsPage, size, 63, 78);
            if (rightInk.IsEmpty || Math.Abs(rightInk.Right - (profile.OffsetX + right.X + right.Width) * PrintRenderer.D) > 5)
                throw new Exception($"The right-aligned RTL line was not printed near the right edge of its field: {rightInk}.");
            if (leftInk.IsEmpty || Math.Abs(leftInk.Left - (profile.OffsetX + left.X) * PrintRenderer.D) > 5)
                throw new Exception($"The left-aligned RTL line was not printed near the left edge of its field: {leftInk}.");
            if (digitInk.IsEmpty || Math.Abs(digitInk.Left - (profile.OffsetX + digits.X) * PrintRenderer.D) > 5)
                throw new Exception($"The numeric field was mirrored across the paper: {digitInk}.");
        }
    }

    private static Rect InkBounds(Visual visual, Size paper, double topMm, double bottomMm)
    {
        var width = (int)Math.Ceiling(paper.Width);
        var height = (int)Math.Ceiling(paper.Height);
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        var pixels = new byte[width * height * 4];
        image.CopyPixels(pixels, width * 4, 0);
        var bounds = Rect.Empty;
        for (var y = (int)(topMm * PrintRenderer.D); y < (int)(bottomMm * PrintRenderer.D); y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = (y * width + x) * 4;
                if (pixels[index + 3] < 128 || pixels[index] > 127) continue;
                bounds.Union(new Point(x, y));
            }
        }
        return bounds;
    }

    private void CheckChequeLayoutWorkflow(string output)
    {
        void Click(string label)
        {
            UpdateLayout();
            var button = Descendants(this).OfType<Button>().Single(b => Equals(b.Content, label));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            UpdateLayout();
        }
        TextBox Position() => Descendants(this).OfType<TextBox>().Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "فاصله از چپ (X)");
        var templateBefore = Json.Write(template);
        var templateCount = store.Templates().Count;
        Navigate("entry");
        Click("تنظیم چاپ همین چک");
        Position().Text = "۱۱۰٫۵";
        var font = Descendants(this).OfType<ComboBox>().Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "قلم");
        font.SelectedItem = "Tahoma";
        Snapshot(this, Path.Combine(output, "cheque-layout.png"));
        Click("اعمال برای این چک");
        var effective = PrintPlan.Build(CurrentChequeLayout, data).First();
        if (effective.X != 110.5 || effective.Font != "Tahoma" || Json.Write(template) != templateBefore)
            throw new Exception("One-cheque changes must reach the print plan without changing the shared template.");
        Click("تنظیم چاپ همین چک");
        Position().Text = "111";
        Click("انصراف");
        if (PrintPlan.Build(CurrentChequeLayout, data).First().X != 110.5) throw new Exception("Cancel changed the active cheque layout.");
        Click("ذخیرهٔ پیش‌نویس");
        var saved = store.History("").First();
        chequeLayout = null;
        OpenHistory(saved);
        if (PrintPlan.Build(CurrentChequeLayout, data).First() != effective || store.Templates().Count != templateCount || Json.Write(template) != templateBefore)
            throw new Exception("History did not restore the private print layout without changing shared templates.");
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
    private static byte[] Raster(FrameworkElement element)
    {
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(element.ActualWidth)), Math.Max(1, (int)Math.Ceiling(element.ActualHeight)), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element); var bytes = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(bytes, bitmap.PixelWidth * 4, 0); return bytes;
    }
    private static void Snapshot(FrameworkElement element, string path)
    {
        element.UpdateLayout(); var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(element.ActualWidth)), Math.Max(1, (int)Math.Ceiling(element.ActualHeight)), 96, 96, PixelFormats.Pbgra32); bitmap.Render(element);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(path); encoder.Save(stream);
    }
}
