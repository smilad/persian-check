using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ChequeNegar.Core;
using Microsoft.Win32;

namespace ChequeNegar.App;

public sealed partial class MainWindow
{
    private void DesignerPage()
    {
        var p = BeginPage("طراح قالب", "مبدأ مختصات، گوشهٔ بالا و چپ برگ است. شبکهٔ راهنما هر ۱۰ میلی‌متر است.");
        var templateControls = new StackPanel(); Label(templateControls, "قالب فعال", TemplatePicker());
        var top = new WrapPanel();
        var namePanel = new StackPanel { Width = 300, Margin = new(0, 0, 0, 8) };
        var name = new TextBox { Text = template.Name }; Label(namePanel, "نام قالب", name); top.Children.Add(namePanel);
        var wPanel = new StackPanel { Width = 140 }; var w = new TextBox { Text = template.Width.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), FlowDirection = FlowDirection.LeftToRight }; Label(wPanel, "عرض برگ (میلی‌متر)", w); top.Children.Add(wPanel);
        var hPanel = new StackPanel { Width = 140 }; var h = new TextBox { Text = template.Height.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), FlowDirection = FlowDirection.LeftToRight }; Label(hPanel, "ارتفاع برگ (میلی‌متر)", h); top.Children.Add(hPanel);
        templateControls.Children.Add(top);
        Action? commitField = null;
        commitDesigner = () =>
        {
            commitField?.Invoke();
            var newW = Number(w, 30, 420, "عرض برگ"); var newH = Number(h, 20, 297, "ارتفاع برگ");
            if (string.IsNullOrWhiteSpace(name.Text)) throw new InvalidDataException("نام قالب را وارد کنید.");
            if (template.Width != newW || template.Height != newH || template.Name != name.Text.Trim()) templateDirty = true;
            template.Width = newW; template.Height = newH; template.Name = name.Text.Trim();
        };
        templateControls.Children.Add(Actions(
            Btn("ذخیرهٔ قالب", () => { commitDesigner(); store.SaveTemplate(template); templateDirty = false; SetStatus("قالب ذخیره شد."); DesignerPage(); }, true),
            Btn("قالب تازه", () => { if (!KeepTemplate()) return; template = ChequeTemplate.Default(); template.Id = Guid.NewGuid().ToString("N"); template.Name = "قالب شخصی جدید"; templates.Add(template); store.SaveTemplate(template); DesignerPage(); }),
            Btn("ساخت کپی", () => { if (!KeepTemplate()) return; template = Json.Clone(template); template.Id = Guid.NewGuid().ToString("N"); template.Name += " • کپی"; templates.Add(template); store.SaveTemplate(template); DesignerPage(); }),
            Btn("ورود قالب", ImportTemplate), Btn("خروجی قالب", ExportTemplate)));
        p.Children.Add(Card(templateControls));
        var split = new Grid(); split.ColumnDefinitions.Add(new() { Width = new(290) }); split.ColumnDefinitions.Add(new() { Width = new(16) }); split.ColumnDefinitions.Add(new());
        var properties = new StackPanel(); split.Children.Add(Card(properties));
        var list = new ListBox { ItemsSource = template.Fields, DisplayMemberPath = "Label", Height = 190 };
        properties.Children.Add(T("فیلدهای قالب", 15, null, true)); properties.Children.Add(list);
        var kinds = new ComboBox { ItemsSource = Enum.GetValues<FieldKind>().Select(k => new KindOption(k)).ToList(), SelectedIndex = 0, DisplayMemberPath = "Label" }; properties.Children.Add(kinds);
        properties.Children.Add(Btn("افزودن فیلد", () =>
        {
            commitDesigner();
            if (template.Fields.Count >= 32) throw new InvalidDataException("حداکثر ۳۲ فیلد مجاز است.");
            var kind = ((KindOption)kinds.SelectedItem).Kind;
            var f = new FieldSpec { Kind = kind, X = 5, Y = 5, Width = Math.Min(60, template.Width - 10), Height = 10, Rtl = kind is not (FieldKind.AmountDigits or FieldKind.DateDigits or FieldKind.NationalId or FieldKind.Iban) };
            template.Fields.Add(f); templateDirty = true; list.Items.Refresh(); list.SelectedItem = f;
        }));
        properties.Children.Add(Btn("حذف فیلد انتخاب‌شده", () =>
        {
            if (list.SelectedItem is not FieldSpec f) return;
            if (template.Fields.Count <= 1) throw new InvalidDataException("قالب باید حداقل یک فیلد داشته باشد.");
            commitField = null; template.Fields.Remove(f); templateDirty = true; list.Items.Refresh(); list.SelectedIndex = 0;
        }));
        var editor = new StackPanel { Margin = new(0, 12, 0, 0) }; properties.Children.Add(editor);
        var view = new StackPanel(); Grid.SetColumn(view, 2); split.Children.Add(view);
        var preview = new Border { Background = new SolidColorBrush(Color.FromRgb(236, 241, 237)), CornerRadius = new(10), Padding = new(14), MinHeight = 290 };
        var imageToggle = new CheckBox { Content = "تصویر مرجع؛ فقط در پیش‌نمایش", IsChecked = true };
        FieldSpec? selected = null;
        var validation = T("", 12, Muted);
        view.Children.Add(Card(Stack(T("جای‌گذاری فیلدها", 16, null, true), T("کادر فیلد را بکشید؛ مشخصات دقیق را در کنار آن تنظیم کنید.", 11, Muted), imageToggle, preview,
            Actions(Btn("انتخاب تصویر مرجع", () => { commitDesigner(); ImportReference(); Refresh(); }), Btn("حذف تصویر مرجع", () => { template.ReferencePath = null; templateDirty = true; Refresh(); })))));
        view.Children.Add(Card(Stack(T("کنترل قالب", 15, null, true), validation,
            T("فاصلهٔ خانه، فاصلهٔ شروع هر رقم تا رقم بعدی است. عرض فیلد باید دست‌کم حاصل‌ضرب تعداد خانه‌ها در فاصلهٔ خانه باشد. ترتیب ارقام تاریخ از چپ: سال، ماه، روز.", 12, Muted),
            Btn("اعمال و بررسی مشخصات", () => { commitDesigner(); Refresh(); SetStatus("مشخصات اعمال شد؛ برای نگهداری دائمی، قالب را ذخیره کنید."); }))));
        p.Children.Add(split);
        bool changing = false;
        void Refresh()
        {
            preview.Child = Preview(true, imageToggle.IsChecked == true, f => { commitField = null; if (list.SelectedItem != f) list.SelectedItem = f; else Show(f); }, _ => Refresh(), selected?.Id, () => commitDesigner?.Invoke());
            var e = template.Validate(); validation.Text = e.Count == 0 ? "ابعاد و مشخصات قالب معتبرند. چاپ نهایی، جا شدن متن و حاشیهٔ چاپگر را نیز بررسی می‌کند." : string.Join("\n", e);
        }
        void Show(FieldSpec f)
        {
            editor.Children.Clear(); selected = f;
            var boxes = new Dictionary<string, TextBox>();
            TextBox Num(string label, double value)
            {
                var b = new TextBox { Text = value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), FlowDirection = FlowDirection.LeftToRight };
                Label(editor, label, b); boxes[label] = b; return b;
            }
            editor.Children.Add(T(f.Label, 15, null, true));
            var x = Num("فاصله از چپ (X)", f.X); var y = Num("فاصله از بالا (Y)", f.Y);
            var fw = Num("عرض فیلد", f.Width); var fh = Num("ارتفاع فیلد", f.Height);
            var size = Num("اندازهٔ قلم (پوینت)", f.FontSize); var rotation = Num("چرخش (درجه)", f.Rotation);
            var font = new ComboBox { ItemsSource = new[] { "Vazirmatn", "Tahoma", "Arial", "Segoe UI" }, SelectedItem = f.Font }; Label(editor, "قلم", font);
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
                f.Rtl = copy.Rtl; f.PersianDigits = copy.PersianDigits; f.Cells = copy.Cells; f.PadLeft = copy.PadLeft; f.Fill = copy.Fill; templateDirty = true;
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
