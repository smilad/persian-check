using ChequeNegar.Core;
using ChequeNegar.App;

var count = 0;
void Check(bool condition, string label) { count++; if (!condition) throw new Exception($"FAILED ({count}): {label}"); }
void Throws(Action a, string label) { try { a(); } catch (InvalidDataException) { Check(true, label); return; } throw new Exception("Expected rejection: " + label); }
var valid = new ChequeData { Payee = "شرکت نمونه", Amount = "1250000000", Date = "1405/09/21", Serial = "123" };
Check(Persian.Ascii("۰۱۲۳۴۵۶۷۸۹٠١٢٣٤٥٦٧٨٩") == "01234567890123456789", "both digit scripts");
Check(Persian.Digits("1405/09/21") == "۱۴۰۵/۰۹/۲۱", "Persian date digits");
foreach (var (input, n) in new[] { ("1", 1L), ("۱۲۳٬۴۵۶", 123456L), ("١٢٣,٤٥٦", 123456L), ("999999999999999999", 999999999999999999L), (" 2500 ", 2500L) }) Check(Persian.TryAmount(input, out var v) && v == n, "amount " + input);
foreach (var bad in new[] { "", "0", "-1", "+1", "1.5", "۱٫۵", "12,34", "1,234٬567", "1 000", "1e6", "1_000", "1234,567", "1000000000000000000", "NaN", "۱۲\n۳" }) Check(!Persian.TryAmount(bad, out _), "invalid amount " + bad);
foreach (var (n, words) in new[] { (0L, "صفر"), (1L, "یک"), (19L, "نوزده"), (21L, "بیست و یک"), (101L, "صد و یک"), (250L, "دویست و پنجاه"), (1000L, "یک هزار"), (1001001L, "یک میلیون و یک هزار و یک"), (1250000000L, "یک میلیارد و دویست و پنجاه میلیون"), (1000000000000L, "یک تریلیون") }) Check(Persian.Words(n) == words, "amount words " + n);
Check(Persian.Words(999999999999999999).EndsWith("نهصد و نود و نه"), "maximum amount renders");
foreach (var date in new[] { "1403/12/30", "۱۴۰۵/۰۹/۲۱", "1405/1/1", "1405/06/31" }) Check(Persian.TryDate(date, out _, out _, out _), "valid date " + date);
foreach (var date in new[] { "1404/12/30", "1405/07/31", "1405/13/01", "1405/00/01", "1405/01/00", "۱۴۰۵/۱/۳۲", "1405-01-01", "abc/01/01", "1405/+1/01", "9999/01/01" }) Check(!Persian.TryDate(date, out _, out _, out _), "invalid date " + date);
Check(Persian.DateDigits("۱۴۰۵/۹/۲۱") == "14050921", "date cell order");
Check(Persian.DateWords("1405/09/21") == "بیست و یک آذر یک هزار و چهارصد و پنج", "Persian date words");
Check(valid.Validate().Count == 0, "valid cheque");
Check(new ChequeData { Payee = "\u202eنام", Amount = "1", Date = valid.Date }.Validate().Count > 0, "bidi override rejected");
Check(new ChequeData { Payee = "نام\nنام", Amount = "1", Date = valid.Date }.Validate().Count > 0, "linebreak rejected");
var t = ChequeTemplate.Default();
Check(t.Validate().Count == 0, "default template valid");
var longFeed = DirectFeed.From(t, FeedEdge.LongEdgeFirst, false);
var shortFeed = DirectFeed.From(t, FeedEdge.ShortEdgeFirst, false);
Check(longFeed == new DirectFeed(170, 85, 0), "long edge spans the tray guides");
Check(shortFeed == new DirectFeed(85, 170, 90), "short edge spans the tray guides");
Check(DirectFeed.From(t, FeedEdge.LongEdgeFirst, true) == longFeed with { Rotation = 180 }, "long edge feed reversed");
Check(DirectFeed.From(t, FeedEdge.ShortEdgeFirst, true) == shortFeed with { Rotation = 270 }, "short edge feed reversed");
Check(DirectFeed.From(new ChequeTemplate { Width = 85, Height = 170 }, FeedEdge.LongEdgeFirst, false) == new DirectFeed(170, 85, 90), "portrait template still feeds with its long edge across");
Check(longFeed.MatchesMedia(169.8, 85.2) && !longFeed.MatchesMedia(85, 170) && !longFeed.MatchesMedia(210, 297), "validate driver-reported size and orientation");
Check(Json.Read<ChequeData>("{}").Feed == FeedEdge.PrinterProfile, "older drafts default to the printer profile");
var plan = PrintPlan.Build(t, valid);
var dateField = t.Fields.First(f => f.Kind == FieldKind.DateDigits);
Check(string.Concat(plan.Where(r => r.FieldId == dateField.Id).Select(r => r.Text)) == "۱۴۰۵۰۹۲۱", "date glyphs kept left to right");
var amountField = t.Fields.First(f => f.Kind == FieldKind.AmountDigits);
var digits = plan.Where(r => r.FieldId == amountField.Id).ToList();
Check(string.Concat(digits.Select(r => r.Text)) == "--------۱۲۵۰۰۰۰۰۰۰", "amount cell padding");
Check(digits.Zip(digits.Skip(1)).All(p => p.Second.X > p.First.X), "digits occupy increasing X");
Check(digits.All(r => !r.Rtl), "cells never inherit RTL");
t.ReferencePath = "C:/private-bank-image.png";
Check(Json.Write(PrintPlan.Build(t, valid)) == Json.Write(plan), "reference never enters print plan");
Check(!typeof(TextRun).GetProperties().Any(p => p.Name.Contains("Image") || p.Name.Contains("Path")), "text-only print contract");
var shortCells = Json.Clone(t); shortCells.Fields.First(f => f.Kind == FieldKind.AmountDigits).CellCount = 3;
Throws(() => PrintPlan.Build(shortCells, valid), "overflow digits blocked");
var hidden = Json.Clone(t); hidden.Fields.First(f => f.Kind == FieldKind.AmountWords).Visible = false;
Throws(() => PrintPlan.Build(hidden, valid), "missing essential field blocked");
var outside = Json.Clone(t); outside.Fields[0].X = 999;
Check(outside.Validate().Count > 0, "out of bounds field");
var badPitch = Json.Clone(t); badPitch.Fields[0].CellPitch = 19;
Check(badPitch.Validate().Count > 0, "cell pitch bounded");
var wrongKind = Json.Clone(t); wrongKind.Fields[0].Kind = (FieldKind)999;
Check(wrongKind.Validate().Count > 0, "unknown field kind");
var nan = Json.Clone(t); nan.Width = double.NaN;
Check(nan.Validate().Count > 0, "non-finite dimensions");
var version = Json.Clone(t); version.SchemaVersion = 2;
Check(version.Validate().Count > 0, "schema version checked");
foreach (var rotation in new[] { 0, 90, 180, 270 })
{
    var c = new PrinterProfile { OffsetX = 3, OffsetY = 4, ScaleX = 100, ScaleY = 100, Rotation = rotation };
    var corners = new[] { new MmPoint(0, 0), new MmPoint(170, 0), new MmPoint(170, 85), new MmPoint(0, 85) }.Select(p => PrintPlan.Transform(p, 170, 85, c)).ToList();
    Check(corners.Min(p => p.X) == 3 && corners.Min(p => p.Y) == 4, "rotation keeps origin " + rotation);
    Check(corners.Max(p => p.X) == 3 + (rotation is 90 or 270 ? 85 : 170), "rotation width " + rotation);
}
var scaled = PrintPlan.Transform(new(10, 20), 170, 85, new() { OffsetX = -2, OffsetY = 3, ScaleX = 110, ScaleY = 90 });
Check(scaled == new MmPoint(9, 21), "anisotropic calibration");
Check(!new PrinterProfile { ScaleX = double.NaN }.IsValid && !new PrinterProfile { Rotation = 45 }.IsValid, "invalid printer profile");
var path = Path.Combine(Path.GetTempPath(), "ChequeNegar-tests-" + Guid.NewGuid().ToString("N"));
try
{
    using (var db = new Storage(path))
    {
        Check(db.Templates().Count == 1, "initial template persisted");
        var saved = db.Templates()[0]; saved.Name = "آزمون ' SQL"; db.SaveTemplate(saved);
        Check(db.Templates()[0].Name == saved.Name, "template update preserves quotes");
        var profile = new PrinterProfile { PrinterName = "Test Printer", OffsetX = -1.2, OffsetY = 5, ScaleX = 99.5 };
        db.SaveProfile(profile); Check(db.Profile("Test Printer").OffsetX == -1.2, "profile persists");
        valid.Payee = "نام ' نمونه"; valid.Feed = FeedEdge.LongEdgeFirst; valid.ReverseFeed = true;
        var id = db.SaveHistory(valid, t, profile, "پیش‌نویس");
        t.Fields[0].X += 2; valid.Payee = "تغییر";
        var item = db.History("").Single();
        Check(item.Payee == "نام ' نمونه", "history immutable data snapshot");
        Check(Json.Read<ChequeData>(item.DataJson) is { Feed: FeedEdge.LongEdgeFirst, ReverseFeed: true }, "feed orientation restored with saved cheque");
        Check(Json.Read<ChequeTemplate>(item.TemplateJson).Fields[0].X == 113, "history immutable template snapshot");
        Check(db.History("نمونه").Count == 1 && db.History("' OR 1=1--").Count == 0, "parameterized search");
        db.UpdateState(id, "ارسال‌شده به چاپگر"); Check(db.History("")[0].State == "ارسال‌شده به چاپگر", "print state updated");
        db.Backup(Path.Combine(path, "backup.db")); Check(File.Exists(Path.Combine(path, "backup.db")), "online SQLite backup");
    }
    using (var reopened = new Storage(path)) Check(reopened.History("").Count == 1 && reopened.Profile("Test Printer").ScaleX == 99.5, "database survives restart");
}
finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(path, true); }
Console.WriteLine($"PASS: {count} assertions (Persian amounts/dates, cells, print exclusion, geometry, SQLite persistence).");
