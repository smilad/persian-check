using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ChequeNegar.Core;
using Microsoft.Win32;

namespace ChequeNegar.App;

public sealed partial class MainWindow
{
    private void DesignerPage(ChequeTemplate? chequeCopy = null)
    {
        var oneCheque = chequeCopy is not null;
        var layout = chequeCopy ?? template;
        var p = oneCheque
            ? BeginPage("تنظیم چاپ همین چک", "چیدمان را برای چک فعلی تنظیم کنید. مبدأ مختصات، گوشهٔ بالا و چپ برگ است.")
            : BeginPage("طراح قالب", "مبدأ مختصات، گوشهٔ بالا و چپ برگ است. شبکهٔ راهنما هر ۱۰ میلی‌متر است.");
        var templateControls = new StackPanel();
        if (!oneCheque) Label(templateControls, "قالب فعال", TemplatePicker());
        var top = new WrapPanel();
        var namePanel = new StackPanel { Width = 300, Margin = new(0, 0, 0, 8) };
        var name = new TextBox { Text = layout.Name }; Label(namePanel, "نام قالب", name);
        if (!oneCheque) top.Children.Add(namePanel);
        var wPanel = new StackPanel { Width = 140 }; var w = new TextBox { Text = LayoutNumber(layout.Width), FlowDirection = FlowDirection.LeftToRight }; Label(wPanel, "عرض برگ (میلی‌متر)", w); top.Children.Add(wPanel);
        var hPanel = new StackPanel { Width = 140 }; var h = new TextBox { Text = LayoutNumber(layout.Height), FlowDirection = FlowDirection.LeftToRight }; Label(hPanel, "ارتفاع برگ (میلی‌متر)", h); top.Children.Add(hPanel);
        templateControls.Children.Add(top);
        Action? commitField = null;
        void ApplyEdits()
        {
            var newW = Number(w, 30, 420, "عرض برگ"); var newH = Number(h, 20, 297, "ارتفاع برگ");
            if (string.IsNullOrWhiteSpace(name.Text)) throw new InvalidDataException("نام قالب را وارد کنید.");
            commitField?.Invoke();
            if (!oneCheque && (layout.Width != newW || layout.Height != newH || layout.Name != name.Text.Trim())) templateDirty = true;
            layout.Width = newW; layout.Height = newH; layout.Name = name.Text.Trim();
        }
        if (oneCheque)
        {
            templateControls.Children.Add(Actions(Btn("اعمال برای این چک", () =>
            {
                ApplyEdits();
                ApplyChequeLayout(layout);
                Navigate("entry");
                SetStatus("تنظیم اختصاصی این چک اعمال شد.");
            }, true), Btn("انصراف", () => Navigate("entry"))));
        }
        else
        {
            commitDesigner = ApplyEdits;
            templateControls.Children.Add(Actions(
                Btn("ذخیرهٔ قالب", () => { ApplyEdits(); store.SaveTemplate(layout); templateDirty = false; SetStatus("قالب ذخیره شد."); DesignerPage(); }, true),
                Btn("قالب تازه", () => { if (!KeepTemplate()) return; template = ChequeTemplate.Default(); template.Id = Guid.NewGuid().ToString("N"); template.Name = "قالب شخصی جدید"; templates.Add(template); store.SaveTemplate(template); DesignerPage(); }),
                Btn("ساخت کپی", () => { if (!KeepTemplate()) return; template = Json.Clone(template); template.Id = Guid.NewGuid().ToString("N"); template.Name += " • کپی"; templates.Add(template); store.SaveTemplate(template); DesignerPage(); }),
                Btn("ورود قالب", ImportTemplate), Btn("خروجی قالب", ExportTemplate)));
        }
        p.Children.Add(Card(templateControls));
        var split = new Grid(); split.ColumnDefinitions.Add(new() { Width = new(290) }); split.ColumnDefinitions.Add(new() { Width = new(16) }); split.ColumnDefinitions.Add(new());
        var properties = new StackPanel(); split.Children.Add(Card(properties));
        var list = new ListBox { ItemsSource = layout.Fields, DisplayMemberPath = "Label", Height = 190 };
        properties.Children.Add(T("فیلدهای قالب", 15, null, true)); properties.Children.Add(list);
        var kinds = new ComboBox { ItemsSource = Enum.GetValues<FieldKind>().Select(k => new KindOption(k)).ToList(), SelectedIndex = 0, DisplayMemberPath = "Label" }; properties.Children.Add(kinds);
        properties.Children.Add(Btn("افزودن فیلد", () =>
        {
            ApplyEdits();
            if (layout.Fields.Count >= 32) throw new InvalidDataException("حداکثر ۳۲ فیلد مجاز است.");
            var kind = ((KindOption)kinds.SelectedItem).Kind;
            var f = new FieldSpec { Kind = kind, X = 5, Y = 5, Width = Math.Min(60, layout.Width - 10), Height = 10, Rtl = kind is not (FieldKind.AmountDigits or FieldKind.DateDigits or FieldKind.NationalId or FieldKind.Iban) };
            layout.Fields.Add(f); if (!oneCheque) templateDirty = true; list.Items.Refresh(); list.SelectedItem = f;
        }));
        properties.Children.Add(Btn("حذف فیلد انتخاب‌شده", () =>
        {
            if (list.SelectedItem is not FieldSpec f) return;
            if (layout.Fields.Count <= 1) throw new InvalidDataException("قالب باید حداقل یک فیلد داشته باشد.");
            commitField = null; layout.Fields.Remove(f); if (!oneCheque) templateDirty = true; list.Items.Refresh(); list.SelectedIndex = 0;
        }));
        var editor = new StackPanel { Margin = new(0, 12, 0, 0) }; properties.Children.Add(editor);
        var view = new StackPanel(); Grid.SetColumn(view, 2); split.Children.Add(view);
        var preview = new Border { Background = new SolidColorBrush(Color.FromRgb(236, 241, 237)), CornerRadius = new(10), Padding = new(14), MinHeight = 290 };
        var imageToggle = new CheckBox { Content = "تصویر مرجع؛ فقط در پیش‌نمایش", IsChecked = true };
        FieldSpec? selected = null;
        var validation = T("", 12, Muted);
        var previewPanel = Stack(T("جای‌گذاری فیلدها", 16, null, true), T("کادر فیلد را بکشید و مشخصات دقیق را در کنار آن تنظیم کنید.", 11, Muted), imageToggle, preview);
        if (!oneCheque) previewPanel.Children.Add(Actions(Btn("انتخاب تصویر مرجع", () => { ApplyEdits(); ImportReference(); Refresh(); }), Btn("حذف تصویر مرجع", () => { layout.ReferencePath = null; templateDirty = true; Refresh(); })));
        view.Children.Add(Card(previewPanel));
        view.Children.Add(Card(Stack(T("کنترل قالب", 15, null, true), validation,
            T("فاصلهٔ خانه، فاصلهٔ شروع هر رقم تا رقم بعدی است. عرض فیلد باید دست‌کم حاصل‌ضرب تعداد خانه‌ها در فاصلهٔ خانه باشد. ترتیب ارقام تاریخ از چپ: سال، ماه، روز.", 12, Muted),
            Btn("به‌روزرسانی پیش‌نمایش", () => { ApplyEdits(); Refresh(); }))));
        p.Children.Add(split);
        bool changing = false;
        void Refresh()
        {
            preview.Child = Preview(layout, true, imageToggle.IsChecked == true, f => { commitField = null; if (list.SelectedItem != f) list.SelectedItem = f; else Show(f); }, _ => Refresh(), selected?.Id, ApplyEdits);
            var e = layout.Validate(); validation.Text = e.Count == 0 ? "ابعاد و مشخصات قالب معتبرند. چاپ نهایی، جا شدن متن و حاشیهٔ چاپگر را نیز بررسی می‌کند." : string.Join("\n", e);
        }
        void Show(FieldSpec f)
        {
            editor.Children.Clear(); selected = f;
            TextBox Num(string label, double value)
            {
                var b = new TextBox { Text = LayoutNumber(value), FlowDirection = FlowDirection.LeftToRight };
                System.Windows.Automation.AutomationProperties.SetName(b, label);
                Label(editor, label, b); return b;
            }
            editor.Children.Add(T(f.Label, 15, null, true));
            var x = Num("فاصله از چپ (X)", f.X); var y = Num("فاصله از بالا (Y)", f.Y);
            var fw = Num("عرض فیلد", f.Width); var fh = Num("ارتفاع فیلد", f.Height);
            var size = Num("اندازهٔ قلم (پوینت)", f.FontSize); var rotation = Num("چرخش (درجه)", f.Rotation);
            var font = new ComboBox { ItemsSource = new[] { "Vazirmatn", "Tahoma", "Arial", "Segoe UI" }, SelectedItem = f.Font };
            System.Windows.Automation.AutomationProperties.SetName(font, "قلم");
            Label(editor, "قلم", font);
            var align = new ComboBox { ItemsSource = new[] { "چپ", "وسط", "راست" }, SelectedIndex = (int)f.Align }; Label(editor, "تراز", align);
            CheckBox Check(string title, bool value) { var c = new CheckBox { Content = title, IsChecked = value }; editor.Children.Add(c); return c; }
            var visible = Check("چاپ این فیلد", f.Visible); var bold = Check("قلم ضخیم", f.Bold); var rtl = Check("جهت متن راست‌به‌چپ", f.Rtl); var digits = Check("ارقام فارسی", f.PersianDigits);
            var cells = Check("چاپ خانه‌به‌خانه (مبلغ و تاریخ عددی)", f.Cells);
            var count = Num("تعداد خانه‌ها", f.CellCount); var pitch = Num("فاصلهٔ خانه (میلی‌متر)", f.CellPitch);
            var pad = Check("خانه‌های خالی پیش از عدد (سمت چپ)", f.PadLeft);
            var fill = new ComboBox { ItemsSource = new[] { "-", "*", "خالی" }, SelectedIndex = f.Fill == "-" ? 0 : f.Fill == "*" ? 1 : 2 }; Label(editor, "پرکنندهٔ خانهٔ خالی", fill);
            commitField = () =>
            {
                // Parse everything before mutating the model so invalid edits cannot partly apply.
                var copy = Json.Clone(f);
                copy.X = Number(x, 0, 420, "X"); copy.Y = Number(y, 0, 297, "Y");
                copy.Width = Number(fw, 1, 420, "عرض فیلد"); copy.Height = Number(fh, 1, 297, "ارتفاع فیلد");
                copy.FontSize = Number(size, 5, 48, "اندازهٔ قلم"); copy.Rotation = Number(rotation, -180, 180, "چرخش");
                var cellCount = Number(count, 1, 24, "تعداد خانه‌ها"); if (cellCount != Math.Truncate(cellCount)) throw new InvalidDataException("تعداد خانه‌ها باید عدد صحیح باشد.");
                copy.CellCount = (int)cellCount; copy.CellPitch = Number(pitch, 1, 20, "فاصلهٔ خانه");
                copy.Font = font.SelectedItem as string ?? "Vazirmatn"; copy.Align = (FieldAlign)align.SelectedIndex;
                copy.Visible = visible.IsChecked == true; copy.Bold = bold.IsChecked == true; copy.Rtl = rtl.IsChecked == true; copy.PersianDigits = digits.IsChecked == true;
                copy.Cells = cells.IsChecked == true; copy.PadLeft = pad.IsChecked == true; copy.Fill = fill.SelectedIndex == 2 ? "" : fill.SelectedItem as string ?? "-";
                // Dragging can have changed X/Y since this panel was created; drag commits edits before moving.
                if (Json.Write(copy) == Json.Write(f)) return;
                f.X = copy.X; f.Y = copy.Y; f.Width = copy.Width; f.Height = copy.Height; f.FontSize = copy.FontSize; f.Rotation = copy.Rotation;
                f.CellCount = copy.CellCount; f.CellPitch = copy.CellPitch; f.Font = copy.Font; f.Align = copy.Align; f.Visible = copy.Visible; f.Bold = copy.Bold;
                f.Rtl = copy.Rtl; f.PersianDigits = copy.PersianDigits; f.Cells = copy.Cells; f.PadLeft = copy.PadLeft; f.Fill = copy.Fill;
                if (!oneCheque) templateDirty = true;
            };
        }
        list.SelectionChanged += (_, _) =>
        {
            if (changing || list.SelectedItem is not FieldSpec f) return;
            try { commitField?.Invoke(); }
            catch (Exception ex) { changing = true; list.SelectedItem = selected; changing = false; MessageBox.Show(this, ex.Message, "مشخصات فیلد"); return; }
            Show(f); Refresh();
        };
        imageToggle.Click += (_, _) => Refresh(); list.SelectedIndex = 0; Refresh();
    }
    private static string LayoutNumber(double value) => value.ToString("0.###############", System.Globalization.CultureInfo.InvariantCulture);

    private void ApplyChequeLayout(ChequeTemplate layout)
    {
        var errors = layout.Validate();
        if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
        chequeLayout = Json.Clone(layout);
    }
    private sealed record KindOption(FieldKind Kind) { public string Label => Labels.Field(Kind); }
    private void ImportReference()
    {
        var d = new OpenFileDialog { Title = "انتخاب تصویر مرجع خودتان", Filter = "تصویر|*.png;*.jpg;*.jpeg;*.bmp", CheckFileExists = true };
        if (d.ShowDialog(this) != true) return;
        if (new FileInfo(d.FileName).Length > 20 * 1024 * 1024) throw new InvalidDataException("حجم تصویر باید کمتر از ۲۰ مگابایت باشد.");
        var bitmap = new System.Windows.Media.Imaging.BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 2400; bitmap.UriSource = new Uri(d.FileName); bitmap.EndInit();
        if (bitmap.PixelHeight > 8000) throw new InvalidDataException("ابعاد تصویر بیش از حد بزرگ است.");
        // Re-encode as a managed PNG; it remains in the preview-only local reference directory.
        var dest = Path.Combine(store.DirectoryPath, "references", Guid.NewGuid().ToString("N") + ".png");
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); using (var stream = File.Create(dest)) encoder.Save(stream);
        template.ReferencePath = dest; templateDirty = true; SetStatus("تصویر وارد شد. نسبت تصویر باید با ابعاد اندازه‌گیری‌شدهٔ برگ یکسان باشد.");
    }
    private void ExportTemplate()
    {
        commitDesigner?.Invoke();
        var errors = template.Validate(); if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
        var d = new SaveFileDialog { Filter = "قالب چک‌نگار|*.cheque.json", FileName = "template.cheque.json" };
        if (d.ShowDialog(this) != true) return;
        var copy = Json.Clone(template); copy.ReferencePath = null; File.WriteAllText(d.FileName, Json.Write(copy)); SetStatus("قالب صادر شد؛ تصویر مرجع همراه قالب صادر نمی‌شود.");
    }
    private void ImportTemplate()
    {
        if (!KeepTemplate()) return;
        var d = new OpenFileDialog { Filter = "قالب چک‌نگار|*.json", CheckFileExists = true }; if (d.ShowDialog(this) != true) return;
        if (new FileInfo(d.FileName).Length > 1024 * 1024) throw new InvalidDataException("فایل قالب بیش از حد بزرگ است.");
        var imported = Json.Read<ChequeTemplate>(File.ReadAllText(d.FileName)); imported.ReferencePath = null; imported.Id = Guid.NewGuid().ToString("N");
        var errors = imported.Validate(); if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
        store.SaveTemplate(imported); templates = store.Templates(); template = templates.First(t => t.Id == imported.Id); templateDirty = false; DesignerPage(); SetStatus("قالب وارد شد. پیش از چاپ، جای‌گذاری را آزمایش کنید.");
    }
}
