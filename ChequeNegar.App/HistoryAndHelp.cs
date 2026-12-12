using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ChequeNegar.Core;
using Microsoft.Win32;

namespace ChequeNegar.App;

public sealed partial class MainWindow
{
    private void HistoryPage()
    {
        var p = BeginPage("سوابق چک‌ها", "پیش‌نویس‌ها و تلاش‌های چاپ با نسخهٔ همان قالب نگهداری می‌شوند. وضعیت ارسال، تأیید چاپ فیزیکی نیست.");
        var search = new TextBox { FlowDirection = FlowDirection.RightToLeft };
        var grid = new DataGrid { Height = 480, SelectionMode = DataGridSelectionMode.Single };
        foreach (var (label, property, width) in new[] { ("دریافت‌کننده", "Payee", 180), ("مبلغ", "AmountDisplay", 180), ("تاریخ چک", "DateDisplay", 110), ("شماره چک", "Serial", 120), ("وضعیت", "State", 200), ("زمان ذخیره (میلادی)", "TimeDisplay", 160), ("چاپگر", "Printer", 180) })
            grid.Columns.Add(new DataGridTextColumn { Header = label, Binding = new Binding(property), Width = width });
        var hint = T("", 11, Muted);
        void Reload() { var items = store.History(search.Text); grid.ItemsSource = items; hint.Text = $"{Persian.Digits(items.Count.ToString())} رکورد نمایش داده می‌شود؛ حداکثر ۲۰۰۰ نتیجهٔ آخر."; }
        search.TextChanged += (_, _) => Reload();
        var tools = Actions(
            Btn("بازکردن اطلاعات انتخاب‌شده", () =>
            {
                if (grid.SelectedItem is not HistoryItem h) throw new InvalidOperationException("یک ردیف انتخاب کنید.");
                OpenHistory(h);
            }, true),
            Btn("خروجی جدول", () =>
            {
                var d = new SaveFileDialog { Filter = "جدول CSV|*.csv", FileName = "cheque-history.csv" }; if (d.ShowDialog(this) != true) return;
                static string Cell(string s) { if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s; return "\"" + s.Replace("\"", "\"\"") + "\""; }
                var lines = new List<string> { "دریافت‌کننده,مبلغ ریال,تاریخ چک,شماره چک,وضعیت,چاپگر,زمان ذخیره" };
                lines.AddRange(store.History(search.Text).Select(h => string.Join(",", new[] { h.Payee, h.Amount, h.Date, h.Serial, h.State, h.Printer, h.SavedAt }.Select(Cell))));
                File.WriteAllLines(d.FileName, lines, new System.Text.UTF8Encoding(true)); SetStatus("جدول نتایج فعلی صادر شد.");
            }), Btn("تازه‌سازی", Reload));
        p.Children.Add(Card(Stack(T("جست‌وجو در نام، مبلغ، تاریخ یا شماره چک", 12, Muted), search, tools, grid, hint))); Reload();
    }

    private void OpenHistory(HistoryItem item)
    {
        var savedData = Json.Read<ChequeData>(item.DataJson);
        if (string.IsNullOrWhiteSpace(savedData.Payee)) throw new InvalidOperationException("این ردیف یک آزمون کالیبراسیون است و اطلاعات چک ندارد.");
        if (!KeepTemplate()) return;
        var layout = Json.Read<ChequeTemplate>(item.TemplateJson);
        ApplyChequeLayout(layout);
        template = templates.FirstOrDefault(t => t.Id == layout.Id) ?? template;
        data = savedData;
        Navigate("entry");
        SetStatus("اطلاعات چک و چیدمان ذخیره‌شدهٔ آن باز شدند.");
    }
    private void HelpPage()
    {
        var p = BeginPage("راهنما و پشتیبان", "چک‌نگار به اینترنت یا حساب کاربری نیاز ندارد.");
        p.Children.Add(Card(Stack(T("شروع کار", 17, null, true), T(
            "۱. در طراح قالب، عرض و ارتفاع برگ واقعی را اندازه بگیرید و وارد کنید. قالب نمونه صرفاً برای شروع طراحی است.\n" +
            "۲. تصویر مرجع خودتان را، بدون حاشیهٔ اضافه و با اسکن صاف وارد کنید. تصویر برای پوشاندن تمام ابعاد قالب کشیده می‌شود.\n" +
            "۳. فیلدها را جابه‌جا کنید و قالب را ذخیره کنید. برای تغییر چیدمان یک برگ، در فرم صدور «تنظیم چاپ همین چک» را بزنید. مختصات از بالا و چپ، برحسب میلی‌متر است.\n" +
            "۴. در تنظیم چاپگر، فاصلهٔ چک از لبهٔ کاغذ یا سینی را تنظیم کنید. برای چکی که مستقیم وارد سینی می‌شود، اندازهٔ کاغذ در درایور باید ابعاد همان برگ باشد.\n" +
            "۵. خط‌کش کالیبراسیون و سپس چاپ آزمایشی را روی کاغذ سفید بگیرید. تنظیم‌های Fit، Shrink و چند صفحه در یک برگ را در درایور خاموش کنید.\n" +
            "۶. مبلغ‌ها به ریال هستند. تاریخ ورودی شمسی است. در چاپ خانه‌به‌خانه، تاریخ به ترتیب YYYYMMDD از چپ چاپ می‌شود. واحد ریال فقط کنار مبلغ حروفی افزوده می‌شود.\n" +
            "۷. در پیش‌نمایش نهایی، خروجی بدون تصویر مرجع و محل آن روی کاغذ دیده می‌شود. پیش از ارسال، اطلاعات و جهت تغذیهٔ برگ را بررسی کنید.", 13, Muted))));
        p.Children.Add(Card(Stack(T("داده‌ها و پشتیبان", 17, null, true), T("سوابق، قالب‌ها و تنظیم چاپگر در پوشهٔ محلی برنامه نگهداری می‌شوند. پایگاه داده رمزگذاری نشده است. پشتیبان پایگاه داده شامل سوابق، قالب‌ها و پروفایل‌هاست؛ برای نگهداری تصویرهای مرجع، پوشهٔ references را نیز کپی کنید.", 13, Muted),
            Btn("پشتیبان پایگاه داده", () =>
            {
                var d = new SaveFileDialog { Filter = "پایگاه داده SQLite|*.db", FileName = "ChequeNegar-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".db" };
                if (d.ShowDialog(this) == true) { store.Backup(d.FileName); SetStatus("پشتیبان پایگاه داده ذخیره شد."); }
            }),
            Btn("بازکردن پوشهٔ داده‌ها", () => Process.Start(new ProcessStartInfo(store.DirectoryPath) { UseShellExecute = true })),
            T("بازیابی دستی: برنامه را ببندید، یک کپی از کل پوشهٔ داده‌ها نگه دارید و فایل پشتیبان را با نام chequenegar.db جایگزین کنید. فایل‌های chequenegar.db-wal و chequenegar.db-shm قدیمی را نیز کنار بگذارید. برنامه را دوباره باز کنید.", 12, Muted))));
        p.Children.Add(Card(Stack(T("محدودهٔ این نسخه", 17, null, true), T("برنامه فقط متن فیلدهای انتخاب‌شده را روی برگ موجود چاپ می‌کند. تصویر مرجع، پس‌زمینه، QR و امضا به خروجی چاپ منتقل نمی‌شوند. این نسخه به صیاد متصل نیست. مختصات بانکی آماده و تأییدشده ندارد. راه‌اندازی و رندر رابط کاربری در آزمون خودکار ویندوز بررسی شده است؛ کار با چاپگر واقعی و دقت چاپ فیزیکی هنوز آزموده نشده‌اند. فایل اجرایی امضای دیجیتال ندارد.", 13, Muted))));
        p.Children.Add(Card(Stack(T("مجوزهای اجزای همراه", 17, null, true), Btn("نمایش مجوزها", () =>
        {
            var text = new System.Text.StringBuilder();
            foreach (var file in new[] { "OFL.txt", "Licenses/DotNet-LICENSE.txt", "Licenses/WPF-LICENSE.txt", "Licenses/DotNet-THIRD-PARTY-NOTICES.txt" })
            {
                var resource = Application.GetResourceStream(new Uri("pack://application:,,,/ChequeNegar;component/Assets/" + file));
                using var reader = new StreamReader(resource.Stream); text.AppendLine(file).AppendLine(reader.ReadToEnd()).AppendLine();
            }
            var window = new Window { Owner = this, Title = "مجوزهای قلم و دات‌نت", Width = 800, Height = 600, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new TextBox { Text = text.ToString(), IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FlowDirection = FlowDirection.LeftToRight, FontFamily = new System.Windows.Media.FontFamily("Consolas"), Margin = new(15) } }; window.ShowDialog();
        }))));
    }
}
