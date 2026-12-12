using ChequeNegar.Core;
using System.IO;
using Microsoft.Data.Sqlite;

namespace ChequeNegar.App;

public sealed record HistoryItem(long Id, string SavedAt, string Payee, string Amount, string Date, string Serial, string State, string Printer, string DataJson, string TemplateJson, string ProfileJson)
{
    public string AmountDisplay => Persian.Digits(Amount) + " ریال";
    public string DateDisplay => Persian.Digits(Date);
    public string TimeDisplay => DateTimeOffset.TryParse(SavedAt, out var time) ? Persian.Digits(time.ToLocalTime().ToString("yyyy/MM/dd HH:mm")) : SavedAt;
}

public sealed class Storage : IDisposable
{
    public string DirectoryPath { get; }
    public string DatabasePath => Path.Combine(DirectoryPath, "chequenegar.db");
    private readonly SqliteConnection connection;
    public Storage(string directory)
    {
        DirectoryPath = directory;
        Directory.CreateDirectory(directory);
        Directory.CreateDirectory(Path.Combine(directory, "references"));
        connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, Mode = SqliteOpenMode.ReadWriteCreate, DefaultTimeout = 5 }.ToString());
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; CREATE TABLE IF NOT EXISTS templates(id TEXT PRIMARY KEY,json TEXT NOT NULL); CREATE TABLE IF NOT EXISTS profiles(name TEXT PRIMARY KEY,json TEXT NOT NULL); CREATE TABLE IF NOT EXISTS history(id INTEGER PRIMARY KEY AUTOINCREMENT,saved TEXT NOT NULL,payee TEXT NOT NULL,amount TEXT NOT NULL,date TEXT NOT NULL,serial TEXT NOT NULL,state TEXT NOT NULL,printer TEXT NOT NULL,data_json TEXT NOT NULL,template_json TEXT NOT NULL,profile_json TEXT NOT NULL); PRAGMA user_version=1;";
        cmd.ExecuteNonQuery();
        if (Templates().Count == 0) SaveTemplate(ChequeTemplate.Default());
    }
    public List<ChequeTemplate> Templates()
    {
        using var cmd = connection.CreateCommand(); cmd.CommandText = "SELECT json FROM templates ORDER BY rowid";
        using var r = cmd.ExecuteReader(); var result = new List<ChequeTemplate>();
        while (r.Read()) result.Add(Json.Read<ChequeTemplate>(r.GetString(0)));
        return result;
    }
    public void SaveTemplate(ChequeTemplate template)
    {
        var errors = template.Validate();
        if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
        using var cmd = connection.CreateCommand(); cmd.CommandText = "INSERT INTO templates(id,json) VALUES($id,$json) ON CONFLICT(id) DO UPDATE SET json=$json";
        cmd.Parameters.AddWithValue("$id", template.Id); cmd.Parameters.AddWithValue("$json", Json.Write(template)); cmd.ExecuteNonQuery();
    }
    public PrinterProfile Profile(string printer)
    {
        using var cmd = connection.CreateCommand(); cmd.CommandText = "SELECT json FROM profiles WHERE name=$name"; cmd.Parameters.AddWithValue("$name", printer);
        var json = cmd.ExecuteScalar() as string;
        return json is null ? new PrinterProfile { PrinterName = printer } : Json.Read<PrinterProfile>(json);
    }
    public void SaveProfile(PrinterProfile profile)
    {
        if (!profile.IsValid || string.IsNullOrWhiteSpace(profile.PrinterName)) throw new InvalidDataException("پروفایل چاپگر معتبر نیست.");
        using var cmd = connection.CreateCommand(); cmd.CommandText = "INSERT INTO profiles(name,json) VALUES($name,$json) ON CONFLICT(name) DO UPDATE SET json=$json";
        cmd.Parameters.AddWithValue("$name", profile.PrinterName); cmd.Parameters.AddWithValue("$json", Json.Write(profile)); cmd.ExecuteNonQuery();
    }
    public long SaveHistory(ChequeData data, ChequeTemplate template, PrinterProfile profile, string state)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "INSERT INTO history(saved,payee,amount,date,serial,state,printer,data_json,template_json,profile_json) VALUES($saved,$payee,$amount,$date,$serial,$state,$printer,$data,$template,$profile); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$saved", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$payee", data.Payee); cmd.Parameters.AddWithValue("$amount", Persian.TryAmount(data.Amount, out var n) ? n.ToString() : data.Amount);
        cmd.Parameters.AddWithValue("$date", data.Date); cmd.Parameters.AddWithValue("$serial", data.Serial); cmd.Parameters.AddWithValue("$state", state); cmd.Parameters.AddWithValue("$printer", profile.PrinterName);
        cmd.Parameters.AddWithValue("$data", Json.Write(data)); cmd.Parameters.AddWithValue("$template", Json.Write(template)); cmd.Parameters.AddWithValue("$profile", Json.Write(profile));
        return (long)(cmd.ExecuteScalar() ?? 0L);
    }
    public void UpdateState(long id, string state)
    {
        using var cmd = connection.CreateCommand(); cmd.CommandText = "UPDATE history SET state=$state WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$state", state); cmd.ExecuteNonQuery();
    }
    public List<HistoryItem> History(string query)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id,saved,payee,amount,date,serial,state,printer,data_json,template_json,profile_json FROM history WHERE instr(payee,$q)>0 OR instr(serial,$q)>0 OR instr(date,$q)>0 OR instr(amount,$q)>0 ORDER BY id DESC LIMIT 2000";
        cmd.Parameters.AddWithValue("$q", Persian.Normalize(Persian.Ascii(query)));
        using var r = cmd.ExecuteReader(); var items = new List<HistoryItem>();
        while (r.Read()) items.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10)));
        return items;
    }
    public void Backup(string path)
    {
        if (Path.GetFullPath(path).Equals(Path.GetFullPath(DatabasePath), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("محل پشتیبان باید با پایگاه دادهٔ اصلی متفاوت باشد.");
        using var dest = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()); dest.Open(); connection.BackupDatabase(dest);
    }
    public void Dispose() => connection.Dispose();
}
