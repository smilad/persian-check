using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
        // A normal-sized window must not force horizontal scrolling to expose the form.
        Width = 1080; Height = 740; Navigate("entry"); UpdateLayout();
        Snapshot(this, Path.Combine(output, "entry-compact.png"));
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
