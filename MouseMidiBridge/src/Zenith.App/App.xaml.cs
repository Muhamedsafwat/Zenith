using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Zenith.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AttachBindingTrace();
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
    }

    private static void AttachBindingTrace()
    {
#if DEBUG
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ZENITH");
            Directory.CreateDirectory(directory);
            PresentationTraceSources.Refresh();
            var listener = new TextWriterTraceListener(Path.Combine(directory, "binding.log"))
            {
                TraceOutputOptions = TraceOptions.None
            };
            PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        }
        catch
        {
            // Binding diagnostics are best effort.
        }
#endif
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog(e.Exception);
        MessageBox.Show(
            "ZENITH encountered an unexpected UI error and will keep running.\n\n" +
            e.Exception.Message +
            "\n\nA crash log was written to %APPDATA%\\ZENITH\\crash.log.",
            "ZENITH — unexpected error",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            WriteCrashLog(exception);
        }
    }

    private static void WriteCrashLog(Exception exception)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ZENITH");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "crash.log"),
                $"[{DateTimeOffset.Now:O}]{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Crash logging is best effort.
        }
    }
}
