using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ChequeNegar.Core;

namespace ChequeNegar.App;

public sealed partial class MainWindow
{
    private static string FeedMediaDescription(DirectFeed feed) =>
        $"اندازهٔ کاغذ در تنظیمات چاپگر: عرض بین گیره‌ها {Persian.Digits(feed.Width.ToString("0.##"))} و طول در مسیر ورود {Persian.Digits(feed.Height.ToString("0.##"))} میلی‌متر.";

    private List<string> PrinterNames()
    {
        try
        {
            using var server = new LocalPrintServer();
            using var queues = server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections]);
            return queues.Select(q => q.FullName).Distinct().OrderBy(x => x).ToList();
        }
        catch (Exception ex) { SetStatus("فهرست چاپگرها در دسترس نیست: " + ex.Message); return []; }
    }
    private void CalibrationPage()
    {
        var p = BeginPage("تنظیم چاپگر", "برای هر چاپگر یک پروفایل مستقل ذخیره می‌شود. مقیاس چاپ پیش‌فرض ۱۰۰ درصد است.");
        var form = new StackPanel { MaxWidth = 660, HorizontalAlignment = HorizontalAlignment.Right };
        var names = PrinterNames();
        var printers = new ComboBox { ItemsSource = names, FlowDirection = FlowDirection.LeftToRight, SelectedIndex = names.Count > 0 ? 0 : -1 }; Label(form, "چاپگر", printers);
        var editor = new StackPanel(); form.Children.Add(editor);
        Action? commit = null;
        void Load()
        {
            editor.Children.Clear(); commit = null;
            if (printers.SelectedItem is not string printer) { editor.Children.Add(T("چاپگری پیدا نشد. چاپگر یا Microsoft Print to PDF را در تنظیمات ویندوز اضافه کنید.", 13, Muted)); return; }
            var profile = store.Profile(printer);
            TextBox N(string label, double v)
            {
                var b = new TextBox { Text = v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), FlowDirection = FlowDirection.LeftToRight }; Label(editor, label, b); return b;
            }
            var x = N("فاصلهٔ چپ برگ چک از چپ کاغذ (میلی‌متر)", profile.OffsetX);
            var y = N("فاصلهٔ بالای برگ چک از بالای کاغذ (میلی‌متر)", profile.OffsetY);
            var sx = N("مقیاس افقی (درصد)", profile.ScaleX); var sy = N("مقیاس عمودی (درصد)", profile.ScaleY);
            var rotate = new ComboBox { ItemsSource = new[] { "۰ درجه", "۹۰ درجه", "۱۸۰ درجه", "۲۷۰ درجه" }, SelectedIndex = profile.Rotation / 90 }; Label(editor, "چرخش کل چک روی کاغذ", rotate);
            commit = () =>
            {
                var copy = new PrinterProfile { PrinterName = printer, OffsetX = Number(x, -300, 300, "جابه‌جایی افقی"), OffsetY = Number(y, -300, 300, "جابه‌جایی عمودی"), ScaleX = Number(sx, 80, 120, "مقیاس افقی"), ScaleY = Number(sy, 80, 120, "مقیاس عمودی"), Rotation = rotate.SelectedIndex * 90 };
                store.SaveProfile(copy); SetStatus("پروفایل چاپگر ذخیره شد.");
            };
            editor.Children.Add(Actions(Btn("ذخیرهٔ پروفایل", () => commit(), true), Btn("چاپ خط‌کش کالیبراسیون", () => { commit(); Print(true, true, printer); })));
            editor.Children.Add(T("۱. ابتدا روی کاغذ سفید چاپ کنید.\n۲. خط افقی باید ۱۰۰ و خط عمودی باید ۵۰ میلی‌متر باشد.\n۳. مقیاس جدید = مقیاس فعلی × طول مورد انتظار ÷ طول اندازه‌گیری‌شده.\n۴. اگر چاپ ۲ میلی‌متر به راست جابه‌جا است، فاصلهٔ چپ را ۲ میلی‌متر کم کنید.\n۵. پس از تغییر مقیاس یا جهت کاغذ، آزمایش را تکرار کنید.", 13, Muted));
            var measuredX = N("طول اندازه‌گیری‌شدهٔ خط افقی (میلی‌متر)", 100); var measuredY = N("طول اندازه‌گیری‌شدهٔ خط عمودی (میلی‌متر)", 50);
            editor.Children.Add(Btn("محاسبهٔ اصلاح مقیاس", () =>
            {
                // The two calibration axes exchange physical directions at quarter turns.
                var horizontal = Number(measuredX, 50, 150, "طول افقی"); var vertical = Number(measuredY, 25, 75, "طول عمودی");
                var quarter = rotate.SelectedIndex is 1 or 3;
                if (quarter) throw new InvalidDataException("برای محاسبهٔ خودکار خط‌کش، چرخش را موقتاً صفر کنید و دوباره آزمایش بگیرید.");
                var nx = Number(sx, 80, 120, "مقیاس افقی") * 100 / horizontal; var ny = Number(sy, 80, 120, "مقیاس عمودی") * 50 / vertical;
                if (nx is < 80 or > 120 || ny is < 80 or > 120) throw new InvalidDataException("اصلاح خارج از محدوده است؛ تنظیم Fit to page چاپگر را خاموش کنید.");
                sx.Text = nx.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); sy.Text = ny.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                SetStatus("مقیاس اصلاح شد؛ پروفایل را ذخیره و دوباره آزمایش کنید.");
            }));
        }
        printers.SelectionChanged += (_, _) => Load(); Load(); p.Children.Add(Card(form));
    }
    private void Print(bool calibration, bool test, string? preferredPrinter = null)
    {
        commitDesigner?.Invoke();
        var t = calibration ? PrintRenderer.CalibrationTemplate() : Json.Clone(CurrentChequeLayout);
        var d = calibration ? new ChequeData { Memo = "آزمایش کالیبراسیون؛ طول افقی ۱۰۰ و طول عمودی ۵۰ میلی‌متر" } : Json.Clone(data);
        DirectFeed? feed = calibration || d.Feed == FeedEdge.PrinterProfile ? null : DirectFeed.From(t, d.Feed, d.ReverseFeed);
        var runs = PrintPlan.Build(t, d, !calibration);
        var dialog = new PrintDialog { PageRangeSelection = PageRangeSelection.AllPages, UserPageRangeEnabled = false, SelectedPagesEnabled = false, CurrentPageEnabled = false };
        if (preferredPrinter is not null)
        {
            using var server = new LocalPrintServer(); dialog.PrintQueue = server.GetPrintQueue(preferredPrinter);
        }
        if (dialog.ShowDialog() != true) { SetStatus("انتخاب چاپگر لغو شد؛ چیزی ارسال نشد."); return; }
        var queue = dialog.PrintQueue ?? throw new InvalidOperationException("چاپگر انتخاب نشده است.");
        var profile = store.Profile(queue.FullName);
        dialog.PrintTicket ??= queue.DefaultPrintTicket;
        dialog.PrintTicket.CopyCount = 1; dialog.PrintTicket.PageScalingFactor = 100;
        if (dialog.PrintTicket.PagesPerSheet is > 1) throw new InvalidOperationException("گزینهٔ چند صفحه روی یک برگ را در تنظیمات چاپگر خاموش کنید.");
        dialog.PrintTicket.PagesPerSheet = 1;
        dialog.PrintTicket.Duplexing = Duplexing.OneSided;
        var validated = queue.MergeAndValidatePrintTicket(queue.DefaultPrintTicket, dialog.PrintTicket).ValidatedPrintTicket;
        dialog.PrintTicket = validated;
        if (validated.PageScalingFactor is not (null or 100) || validated.CopyCount is > 1 || validated.PagesPerSheet is > 1) throw new InvalidOperationException("چاپگر مقیاس ۱۰۰ درصد و یک نسخه را نپذیرفت؛ تنظیمات درایور را بررسی کنید.");
        var capabilities = queue.GetPrintCapabilities(validated);
        var image = capabilities.PageImageableArea ?? throw new InvalidOperationException("چاپگر محدودهٔ قابل چاپ را گزارش نکرده است.");
        var size = new Size(capabilities.OrientedPageMediaWidth ?? throw new InvalidOperationException("عرض کاغذ نامشخص است."), capabilities.OrientedPageMediaHeight ?? throw new InvalidOperationException("ارتفاع کاغذ نامشخص است."));
        var imageable = new Rect(image.OriginWidth, image.OriginHeight, image.ExtentWidth, image.ExtentHeight);
        if (feed is DirectFeed direct)
        {
            if (!direct.MatchesMedia(size.Width / PrintRenderer.D, size.Height / PrintRenderer.D))
                throw new InvalidOperationException(FeedMediaDescription(direct) + "\nبرای ورود مستقیم، اندازه و جهت کاغذ را در درایور مطابق ابعاد بالا انتخاب کنید.");
            profile.OffsetX = 0;
            profile.OffsetY = 0;
            profile.Rotation = direct.Rotation;
        }
        var errors = PrintRenderer.Check(runs, t, profile, imageable, size, directFeed: feed is not null);
        if (calibration)
        {
            var ruler = new MatrixTransform(PrintRenderer.Calibration(t, profile)).TransformBounds(new Rect(8 * PrintRenderer.D, 5 * PrintRenderer.D, 104 * PrintRenderer.D, 52 * PrintRenderer.D));
            if (!imageable.Contains(ruler)) errors.Add("خط‌کش کالیبراسیون در محدودهٔ قابل چاپ جا نمی‌شود.");
        }
        if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
        Canvas CreatePage() => calibration ? PrintRenderer.CalibrationPage(profile, size) : PrintRenderer.Page(t, runs, profile, size, test);
        var title = calibration ? "آزمایش کالیبراسیون" : test ? "چاپ آزمایشی" : "بررسی نهایی چاپ چک";
        var duplicate = !calibration && !test && store.History("").Any(h =>
            (h.State is "ارسال‌شده به چاپگر" or "در حال ارسال؛ نتیجه نامشخص" or "خطا هنگام ارسال؛ خروجی را بررسی کنید") &&
            h.Payee == d.Payee && Persian.DateDigits(h.Date) == Persian.DateDigits(d.Date) &&
            Persian.TryAmount(h.Amount, out var previousAmount) && Persian.TryAmount(d.Amount, out var amount) && previousAmount == amount &&
            Persian.Ascii(h.Serial).Trim() == Persian.Ascii(d.Serial).Trim());
        var window = new Window { Owner = this, Title = title, Width = 780, Height = Math.Min(850, SystemParameters.WorkArea.Height - 24), MinWidth = 620, MinHeight = 540, WindowStartupLocation = WindowStartupLocation.CenterOwner, FlowDirection = FlowDirection.RightToLeft, FontFamily = PrintRenderer.PersianFont };
        var panel = new DockPanel { Margin = new(22) }; window.Content = panel;
        var details = Stack(T(title, 22, null, true), T($"چاپگر: {queue.FullName}\nکاغذ: {size.Width / PrintRenderer.D:0.#} × {size.Height / PrintRenderer.D:0.#} میلی‌متر  •  یک نسخه\nفاصله از چپ: {profile.OffsetX:0.##}، بالا: {profile.OffsetY:0.##} میلی‌متر  •  چرخش: {profile.Rotation} درجه", 12, Muted));
        if (!calibration)
        {
            details.Children.Add(T($"چیدمان: {t.Name}\nدر وجه: {d.Payee}\nمبلغ: {Persian.Digits(d.Amount)} ریال\n{Persian.Words(Persian.TryAmount(d.Amount, out var n) ? n : 0)} ریال\nتاریخ: {Persian.Digits(d.Date)}", 13));
            var omitted = new[] { (FieldKind.NationalId, d.NationalId), (FieldKind.Iban, d.Iban), (FieldKind.Memo, d.Memo) }
                .Where(x => !string.IsNullOrWhiteSpace(x.Item2) && !t.Fields.Any(f => f.Visible && f.Kind == x.Item1))
                .Select(x => Labels.Field(x.Item1)).ToArray();
            if (omitted.Length > 0) details.Children.Add(T("این فیلدهای واردشده در چیدمان فعال چاپ نمی‌شوند: " + string.Join("، ", omitted), 12, Brushes.DarkRed));
        }
        if (duplicate) details.Children.Add(T("برای این اطلاعات یک تلاش چاپ ثبت شده است. پیش از ارسال، خروجی قبلی را بررسی کنید.", 12, Brushes.DarkRed, true));
        var detailScroll = new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 275 };
        DockPanel.SetDock(detailScroll, Dock.Top); panel.Children.Add(detailScroll);
        if (feed is DirectFeed activeFeed) details.Children.Add(T(FeedMediaDescription(activeFeed), 12, Muted));
        var testConfirmation = feed is null ? "کاغذ سفید قرار داده‌ام و جای‌گذاری را بررسی کردم." : "کاغذ سفیدِ هم‌اندازهٔ چک را با جهت انتخاب‌شده در سینی گذاشته‌ام.";
        var confirm = new CheckBox { Content = calibration || test ? testConfirmation : "مبلغ، تاریخ، دریافت‌کننده و قرارگیری برگ اصلی را بررسی کردم.", Margin = new(0, 12, 0, 10) };
        var send = Btn("ارسال به چاپگر", () => window.DialogResult = true, true); send.IsEnabled = false; confirm.Checked += (_, _) => send.IsEnabled = true; confirm.Unchecked += (_, _) => send.IsEnabled = false;
        var bottom = Stack(T("این تصویر، خروجی چاپ روی تمام کاغذ است. تصویر مرجع در خروجی وجود ندارد.", 11, Muted), confirm, Actions(send, Btn("بازگشت", () => window.DialogResult = false)));
        DockPanel.SetDock(bottom, Dock.Bottom); panel.Children.Add(bottom);
        var holder = new Border { Background = new SolidColorBrush(Color.FromRgb(221, 229, 223)), Padding = new(10), Margin = new(0, 12, 0, 0), Child = PrintRenderer.Preview(CreatePage()) }; panel.Children.Add(holder);
        if (window.ShowDialog() != true) { SetStatus("چاپ لغو شد؛ چیزی به چاپگر ارسال نشد."); return; }
        // Persist an intent first. A crash can never make an attempted real print vanish from history.
        var historyId = store.SaveHistory(d, t, profile, calibration ? "آزمایش کالیبراسیون؛ در حال ارسال" : test ? "چاپ آزمایشی؛ در حال ارسال" : "در حال ارسال؛ نتیجه نامشخص");
        try
        {
            dialog.PrintDocument(new OnePagePaginator(CreatePage, size, imageable), "ChequeNegar • " + title);
        }
        catch
        {
            store.UpdateState(historyId, "خطا هنگام ارسال؛ خروجی را بررسی کنید");
            throw;
        }
        try
        {
            store.UpdateState(historyId, calibration ? "خط‌کش ارسال شد" : test ? "آزمایشی ارسال شد" : "ارسال‌شده به چاپگر");
            SetStatus("کار به صف چاپ ارسال شد. خروجی روی کاغذ را بررسی کنید.");
        }
        catch (Exception ex)
        {
            SetStatus("کار به صف چاپ ارسال شد، اما ثبت وضعیت نهایی انجام نشد.");
            MessageBox.Show(this, "کار به صف چاپ ارسال شد، اما ثبت وضعیت نهایی انجام نشد. قبل از چاپ دوباره، صف و خروجی چاپگر را بررسی کنید.\n\n" + ex.Message, "وضعیت چاپ", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
