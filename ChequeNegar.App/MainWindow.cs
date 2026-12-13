using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ChequeNegar.Core;
using Microsoft.Win32;

namespace ChequeNegar.App;

public sealed partial class MainWindow : Window
{
    private readonly Storage store;
    private ChequeData data = new();
    private ChequeTemplate template;
    private ChequeTemplate? chequeLayout;
    private ChequeTemplate CurrentChequeLayout => chequeLayout ?? template;
    private List<ChequeTemplate> templates;
    private readonly Grid content = new();
    private readonly TextBlock status = new() { Foreground = Brushes.DimGray, Margin = new(24, 8, 24, 12) };
    private readonly Dictionary<string, Button> nav = [];
    private string current = "entry";
    private bool templateDirty;
    private Action? refreshPreview;
    private Action? commitDesigner;
    private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(30, 91, 72));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(106, 121, 116));
    public MainWindow(Storage storage)
    {
        store = storage; templates = store.Templates(); template = templates[0];
        Title = "چک‌نگار | چاپ اطلاعات چک"; Width = Math.Min(1320, SystemParameters.WorkArea.Width - 32); Height = Math.Min(890, SystemParameters.WorkArea.Height - 32); MinWidth = 960; MinHeight = 680; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = PrintRenderer.PersianFont;
        var shell = new Grid { FlowDirection = FlowDirection.LeftToRight };
        shell.ColumnDefinitions.Add(new()); shell.ColumnDefinitions.Add(new() { Width = new(210) });
        var side = new Border { Background = new SolidColorBrush(Color.FromRgb(21, 47, 43)), Padding = new(18, 30, 18, 20), FlowDirection = FlowDirection.RightToLeft };
        Grid.SetColumn(side, 1); shell.Children.Add(side);
        var sideDock = new DockPanel(); side.Child = sideDock;
        var brand = new StackPanel { Margin = new(8, 0, 8, 32) }; brand.Children.Add(T("چک‌نگار", 27, Brushes.White, true)); brand.Children.Add(T("چاپ دقیق، روی برگ اصلی", 11, new SolidColorBrush(Color.FromRgb(174, 197, 187))));
        DockPanel.SetDock(brand, Dock.Top); sideDock.Children.Add(brand);
        var foot = T("نسخهٔ ۱.۰  •  آفلاین\nاطلاعات در همین رایانه ذخیره می‌شود.", 11, new SolidColorBrush(Color.FromRgb(174, 197, 187)));
        DockPanel.SetDock(foot, Dock.Bottom); sideDock.Children.Add(foot);
        var links = new StackPanel(); sideDock.Children.Add(links);
        foreach (var (id, label) in new[] { ("entry", "صدور و چاپ چک"), ("designer", "طراح قالب"), ("calibration", "تنظیم چاپگر"), ("history", "سوابق چک‌ها"), ("help", "راهنما و پشتیبان") })
        {
            var b = Btn(label, () => Navigate(id)); b.HorizontalContentAlignment = HorizontalAlignment.Right; b.Foreground = Brushes.White; b.BorderThickness = new(0); b.BorderBrush = Brushes.Transparent;
            links.Children.Add(b); nav[id] = b;
        }
        var main = new DockPanel { FlowDirection = FlowDirection.RightToLeft };
        DockPanel.SetDock(status, Dock.Bottom); main.Children.Add(status); main.Children.Add(content); shell.Children.Add(main); Content = shell;
        Closing += (_, e) => { if (!KeepTemplate()) e.Cancel = true; };
        Navigate("entry");
    }
    private static TextBlock T(string text, double size = 13, Brush? color = null, bool bold = false) => new() { Text = text, FontSize = size, Foreground = color ?? new SolidColorBrush(Color.FromRgb(29, 48, 48)), FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, LineHeight = size * 1.85 };
    private Button Btn(string text, Action action, bool primary = false)
    {
        var b = new Button { Content = text, FontFamily = PrintRenderer.PersianFont };
        if (primary) { b.Background = Green; b.Foreground = Brushes.White; b.BorderBrush = Green; }
        b.Click += (_, _) => Guard(action); return b;
    }
    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "عملیات انجام نشد", MessageBoxButton.OK, MessageBoxImage.Warning); SetStatus("عملیات انجام نشد؛ پیام را بررسی کنید."); }
    }
    private void SetStatus(string text) => status.Text = text;
    private static Border Card(UIElement child, Thickness? padding = null) => new() { Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(225, 232, 228)), BorderThickness = new(1), CornerRadius = new(12), Padding = padding ?? new(20), Child = child, Margin = new(0, 0, 0, 16) };
    private static StackPanel Stack(params UIElement[] children) { var p = new StackPanel(); foreach (var c in children) p.Children.Add(c); return p; }
    private static WrapPanel Actions(params UIElement[] children)
    {
        var p = new WrapPanel(); foreach (var c in children) { if (c is FrameworkElement f) f.Margin = new(0, 4, 0, 4); p.Children.Add(c); } return p;
    }
    private static void Label(Panel p, string title, UIElement input) { p.Children.Add(T(title, 12, Muted)); p.Children.Add(input); }
    private TextBox Input(string label, string value, Panel parent, Action<string> change, bool numeric = false)
    {
        var box = new TextBox { Text = value, FlowDirection = numeric ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, MaxLength = 500 };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        box.TextChanged += (_, _) => { change(box.Text); refreshPreview?.Invoke(); };
        Label(parent, label, box); return box;
    }
    private ComboBox TemplatePicker()
    {
        var c = new ComboBox { ItemsSource = templates, SelectedItem = template, DisplayMemberPath = "Name" };
        var restoringSelection = false;
        c.SelectionChanged += (_, _) => Guard(() =>
        {
            if (restoringSelection || c.SelectedItem is not ChequeTemplate t || t == template) return;
            var resetChequeLayout = current == "entry" && chequeLayout is not null;
            if ((resetChequeLayout && !ConfirmLayoutReset()) || !KeepTemplate())
            {
                restoringSelection = true;
                try { c.SelectedItem = template; }
                finally { restoringSelection = false; }
                return;
            }
            if (resetChequeLayout) chequeLayout = null;
            template = templates.FirstOrDefault(x => x.Id == t.Id) ?? t; templateDirty = false; Navigate(current);
        }); return c;
    }
    private bool ConfirmLayoutReset() => MessageBox.Show(this, "تنظیم اختصاصی این چک کنار گذاشته شود؟", "تنظیم چاپ این چک", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    private bool KeepTemplate()
    {
        try { commitDesigner?.Invoke(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "مشخصات قالب را اصلاح کنید"); return false; }
        if (!templateDirty) return true;
        var decision = MessageBox.Show(this, "تغییرات قالب ذخیره شود؟", "قالب ویرایش‌شده", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (decision == MessageBoxResult.Cancel) return false;
        if (decision == MessageBoxResult.Yes)
        {
            try { store.SaveTemplate(template); templateDirty = false; }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "قالب معتبر نیست"); return false; }
        }
        else { var id = template.Id; templates = store.Templates(); template = templates.FirstOrDefault(t => t.Id == id) ?? templates[0]; templateDirty = false; }
        return true;
    }
    private StackPanel BeginPage(string title, string subtitle)
    {
        refreshPreview = null; content.Children.Clear();
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new(28, 22, 28, 10) };
        var p = new StackPanel(); scroll.Content = p; content.Children.Add(scroll);
        p.Children.Add(T(title, 25, null, true)); var sub = T(subtitle, 12, Muted); sub.Margin = new(0, 0, 0, 20); p.Children.Add(sub); return p;
    }
    private void Navigate(string page)
    {
        if (current == "designer") { try { commitDesigner?.Invoke(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "مشخصات قالب را اصلاح کنید"); return; } }
        commitDesigner = null;
        current = page;
        foreach (var (id, button) in nav) button.Background = id == page || (page == "cheque-layout" && id == "entry") ? new SolidColorBrush(Color.FromRgb(45, 79, 66)) : Brushes.Transparent;
        switch (page)
        {
            case "designer": DesignerPage(); break;
            case "cheque-layout": DesignerPage(Json.Clone(CurrentChequeLayout)); break;
            case "calibration": CalibrationPage(); break;
            case "history": HistoryPage(); break;
            case "help": HelpPage(); break;
            default: EntryPage(); break;
        }
    }
    private void EntryPage()
    {
        var p = BeginPage("صدور چک", "مبلغ را به ریال وارد کنید و پیش از چاپ، قالب و جای‌گذاری را بررسی کنید.");
        p.Children.Add(Actions(Btn("چک جدید", NewCheque)));
        var row = new Grid(); row.ColumnDefinitions.Add(new() { Width = new(350) }); row.ColumnDefinitions.Add(new() { Width = new(20) }); row.ColumnDefinitions.Add(new());
        var form = new StackPanel(); Label(form, "قالب برگ چک", TemplatePicker());
        Input("در وجه", data.Payee, form, x => data.Payee = Persian.Normalize(x));
        Input("مبلغ به ریال", data.Amount, form, x => data.Amount = x, true);
        var words = T("", 12, Green); words.Margin = new(0, 0, 0, 16); form.Children.Add(words);
        Input("تاریخ شمسی • سال/ماه/روز", Persian.Digits(data.Date), form, x => data.Date = x, true);
        Input("کد ملی یا شناسه ملی • اختیاری", data.NationalId, form, x => data.NationalId = x, true);
        Input("شماره شبا • اختیاری", data.Iban, form, x => data.Iban = x, true);
        Input("بابت • اختیاری", data.Memo, form, x => data.Memo = Persian.Normalize(x));
        Input("شماره چک • فقط برای سوابق", data.Serial, form, x => data.Serial = x, true);
        Input("یادداشت خصوصی • چاپ نمی‌شود", data.Note, form, x => data.Note = x);
        row.Children.Add(Card(form));
        var right = new StackPanel(); Grid.SetColumn(right, 2); row.Children.Add(right);
        var previewHost = new Border { Background = new SolidColorBrush(Color.FromRgb(239, 243, 240)), CornerRadius = new(9), Padding = new(16), MinHeight = 270 };
        var showImage = new CheckBox { Content = "نمایش تصویر مرجع در پیش‌نمایش", IsChecked = true };
        var explanation = T("پیش‌نمایش قالب؛ اندازهٔ روی نمایشگر مبنای اندازه‌گیری نیست.", 11, Muted);
        right.Children.Add(Card(Stack(T("پیش‌نمایش زنده", 16, null, true), showImage, previewHost, explanation)));
        var warning = T("قالب نمونه مختصات تأییدشدهٔ هیچ بانکی نیست. ابتدا در طراح قالب تنظیم کنید و روی کاغذ سفید آزمایش بگیرید. تصویر مرجع فقط برای پیش‌نمایش است.", 12, Muted);
        var layoutActions = Stack(Btn("تنظیم چاپ همین چک", () => Navigate("cheque-layout")));
        if (chequeLayout is not null)
        {
            layoutActions.Children.Insert(0, T($"تنظیم اختصاصی فعال است: {chequeLayout.Name}", 12, Green, true));
            layoutActions.Children.Add(Btn("بازگشت به قالب انتخاب‌شده", () =>
            {
                if (!ConfirmLayoutReset()) return;
                chequeLayout = null;
                Navigate("entry");
            }));
        }
        var feed = new ComboBox
        {
            ItemsSource = new[] { "طبق پروفایل چاپگر", "ضلع بلند بین گیره‌های سینی", "ضلع کوتاه بین گیره‌های سینی" },
            SelectedIndex = (int)data.Feed
        };
        var reverseFeed = new CheckBox { Content = "چرخاندن جهت ورود به اندازهٔ ۱۸۰ درجه", IsChecked = data.ReverseFeed };
        var feedHint = T("", 12, Muted);
        void ShowFeedHint()
        {
            bool direct = data.Feed != FeedEdge.PrinterProfile;
            reverseFeed.Visibility = direct ? Visibility.Visible : Visibility.Collapsed;
            feedHint.Visibility = direct ? Visibility.Visible : Visibility.Collapsed;
            if (direct) feedHint.Text = FeedMediaDescription(DirectFeed.From(CurrentChequeLayout, data.Feed, data.ReverseFeed));
        }
        feed.SelectionChanged += (_, _) => { data.Feed = (FeedEdge)feed.SelectedIndex; ShowFeedHint(); };
        reverseFeed.Click += (_, _) => { data.ReverseFeed = reverseFeed.IsChecked == true; ShowFeedHint(); };
        Label(layoutActions, "جهت گذاشتن برگ در سینی", feed);
        layoutActions.Children.Add(reverseFeed);
        layoutActions.Children.Add(feedHint);
        ShowFeedHint();
        right.Children.Add(Card(Stack(T("پیش از چاپ", 15, null, true), warning,
            layoutActions,
            Btn("ذخیرهٔ پیش‌نویس", SaveDraft),
            Btn("چاپ آزمایشی روی کاغذ سفید", () => Print(false, true)),
            Btn("بررسی نهایی و چاپ", () => Print(false, false), true))));
        right.Children.Add(T("چاپ برنامه به‌تنهایی به معنی ثبت چک در صیاد نیست.", 11, Muted));
        p.Children.Add(row);
        refreshPreview = () =>
        {
            words.Text = Persian.TryAmount(data.Amount, out var n) ? Persian.Words(n) + " ریال" : "مبلغ معتبر را وارد کنید.";
            previewHost.Child = Preview(CurrentChequeLayout, false, showImage.IsChecked == true, null);
        };
        showImage.Click += (_, _) => refreshPreview(); refreshPreview();
    }
    private void NewCheque()
    {
        var hasDraft = chequeLayout is not null || !string.IsNullOrWhiteSpace(data.Payee + data.Amount + data.NationalId + data.Iban + data.Memo + data.Serial + data.Note) || Persian.Ascii(data.Date) != Persian.Today();
        if (hasDraft && MessageBox.Show(this, "فرم پاک شود؟ سوابق و پیش‌نویس‌های ذخیره‌شده باقی می‌مانند.", "چک جدید", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        data = new ChequeData();
        chequeLayout = null;
        Navigate("entry");
        SetStatus("فرم چک جدید آماده است.");
    }
    private UIElement Preview(ChequeTemplate layout, bool designer, bool showReference, Action<FieldSpec>? select, Action<FieldSpec>? dragged = null, string? selectedId = null, Action? beforeDrag = null)
    {
        var canvas = new Canvas { Width = layout.Width * PrintRenderer.D, Height = layout.Height * PrintRenderer.D, Background = Brushes.White, FlowDirection = FlowDirection.LeftToRight, ClipToBounds = true };
        if (showReference && layout.ReferencePath is not null && File.Exists(layout.ReferencePath))
        {
            try
            {
                var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.UriSource = new Uri(layout.ReferencePath); bitmap.DecodePixelWidth = 2200; bitmap.EndInit(); bitmap.Freeze();
                canvas.Children.Add(new Image { Source = bitmap, Width = canvas.Width, Height = canvas.Height, Stretch = Stretch.Fill, Opacity = .5, IsHitTestVisible = false });
            }
            catch { SetStatus("تصویر مرجع باز نشد؛ فایل دیگری انتخاب کنید."); }
        }
        if (designer)
        {
            for (var x = 0; x <= layout.Width; x += 10) canvas.Children.Add(new Line { X1 = x * PrintRenderer.D, X2 = x * PrintRenderer.D, Y1 = 0, Y2 = canvas.Height, Stroke = Brushes.LightGray, StrokeThickness = .4, IsHitTestVisible = false });
            for (var y = 0; y <= layout.Height; y += 10) canvas.Children.Add(new Line { X1 = 0, X2 = canvas.Width, Y1 = y * PrintRenderer.D, Y2 = y * PrintRenderer.D, Stroke = Brushes.LightGray, StrokeThickness = .4, IsHitTestVisible = false });
        }
        var runs = PrintPlan.Build(layout, data, false);
        var ink = PrintRenderer.Ink(layout, runs);
        var inkIndex = canvas.Children.Add(ink);
        if (designer) foreach (var f in layout.Fields)
        {
            var overlay = new Border { Width = f.Width * PrintRenderer.D, Height = f.Height * PrintRenderer.D, BorderBrush = f.Id == selectedId ? Green : Brushes.SlateGray, BorderThickness = new(f.Id == selectedId ? 1.5 : .6), Background = new SolidColorBrush(Color.FromArgb(16, 25, 90, 65)), ToolTip = f.Label, Cursor = Cursors.SizeAll };
            if (!f.Visible) overlay.Opacity = .4;
            if (f.Cells)
            {
                var guides = new Canvas { IsHitTestVisible = false };
                for (var i = 1; i < f.CellCount; i++) guides.Children.Add(new Line { X1 = i * f.CellPitch * PrintRenderer.D, X2 = i * f.CellPitch * PrintRenderer.D, Y1 = 0, Y2 = f.Height * PrintRenderer.D, Stroke = Brushes.SlateGray, StrokeThickness = .4 });
                overlay.Child = guides;
            }
            Canvas.SetLeft(overlay, f.X * PrintRenderer.D); Canvas.SetTop(overlay, f.Y * PrintRenderer.D);
            Point start = default; double ox = 0, oy = 0; bool moving = false;
            overlay.MouseLeftButtonDown += (_, e) =>
            {
                try { beforeDrag?.Invoke(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "مشخصات فیلد"); return; }
                start = e.GetPosition(canvas); ox = f.X; oy = f.Y; moving = true; overlay.CaptureMouse(); e.Handled = true;
            };
            overlay.MouseMove += (_, e) =>
            {
                if (!moving || e.LeftButton != MouseButtonState.Pressed) return;
                var pt = e.GetPosition(canvas);
                f.X = Math.Clamp(Math.Round(ox + (pt.X - start.X) / PrintRenderer.D, 1), 0, Math.Max(0, layout.Width - f.Width));
                f.Y = Math.Clamp(Math.Round(oy + (pt.Y - start.Y) / PrintRenderer.D, 1), 0, Math.Max(0, layout.Height - f.Height));
                if (ReferenceEquals(layout, template) && (f.X != ox || f.Y != oy)) templateDirty = true;
                Canvas.SetLeft(overlay, f.X * PrintRenderer.D); Canvas.SetTop(overlay, f.Y * PrintRenderer.D);
                canvas.Children.Remove(ink); ink = PrintRenderer.Ink(layout, PrintPlan.Build(layout, data, false)); canvas.Children.Insert(inkIndex, ink);
                if (canvas.Children.Count > 0) SetStatus($"{f.Label} • X: {f.X:0.0} / Y: {f.Y:0.0} میلی‌متر");
            };
            overlay.MouseLeftButtonUp += (_, e) => { if (!moving) return; moving = false; overlay.ReleaseMouseCapture(); select?.Invoke(f); if (Math.Abs(f.X - ox) + Math.Abs(f.Y - oy) > .0001) dragged?.Invoke(f); e.Handled = true; };
            canvas.Children.Add(overlay);
        }
        var view = PrintRenderer.Preview(canvas);
        view.MaxHeight = designer ? 460 : 350;
        return view;
    }
    private void SaveDraft()
    {
        var layout = CurrentChequeLayout;
        var errors = data.Validate().Concat(layout.Validate()).ToList();
        if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
        store.SaveHistory(data, layout, new(), "پیش‌نویس");
        SetStatus("پیش‌نویس و چیدمان چاپ در سوابق ذخیره شدند.");
    }
    private static double Number(TextBox box, double min, double max, string label)
    {
        var raw = Persian.Ascii(box.Text).Trim().Replace('٫', '.');
        if (!double.TryParse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v) || v < min || v > max) throw new InvalidDataException($"{label} باید بین {min} و {max} باشد. برای اعشار از نقطه استفاده کنید.");
        return v;
    }
}
