using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ChequeNegar.App;

public partial class App : Application
{
    private Mutex? mutex;
    private Storage? storage;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnError;
        if (e.Args.Length > 0 && e.Args[0] == "--self-test")
        {
            var output = Path.GetFullPath(e.Args.Length > 1 ? e.Args[1] : "smoke-output");
            Directory.CreateDirectory(output);
            storage = new Storage(Path.Combine(output, "smoke-data"));
            var window = new MainWindow(storage); MainWindow = window; window.Show();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                try { window.RunSmoke(output); File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: Windows WPF startup, embedded Persian font, overflow/margin checks, print reference exclusion, per-cheque layout and history, and XPS orientation and alignment. No printer jobs submitted.\n"); Shutdown(0); }
                catch (Exception ex) { File.WriteAllText(Path.Combine(output, "result.txt"), ex.ToString()); Shutdown(1); }
            });
            return;
        }
        mutex = new Mutex(true, "Local\\ChequeNegar.Desktop.v1", out var created);
        if (!created) { MessageBox.Show("چک‌نگار از قبل باز است.", "چک‌نگار"); Shutdown(); return; }
        try
        {
            storage = new Storage(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChequeNegar"));
            MainWindow = new MainWindow(storage); MainWindow.Show();
        }
        catch (Exception ex) { MessageBox.Show("راه‌اندازی برنامه انجام نشد.\n" + ex.Message, "چک‌نگار"); Shutdown(1); }
    }
    private void OnError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        MessageBox.Show("عملیات انجام نشد.\n" + e.Exception.Message, "چک‌نگار", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    protected override void OnExit(ExitEventArgs e) { storage?.Dispose(); mutex?.Dispose(); base.OnExit(e); }
}
