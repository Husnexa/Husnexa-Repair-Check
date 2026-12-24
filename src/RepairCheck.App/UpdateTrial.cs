#if DEBUG
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using RepairCheck.Core;

namespace RepairCheck.App;

/// <summary>
/// Plays a whole update without GitHub: the folder in REPAIRCHECK_TRIAL holds GitHub's answer and the new file.
/// The window stays off the screen, and "log.txt" tells which versions ran. Not part of the released app.
/// </summary>
internal sealed class UpdateTrial : HttpMessageHandler
{
    public static string? Folder { get; } = Environment.GetEnvironmentVariable("REPAIRCHECK_TRIAL");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop)
    {
        string file = Path.Combine(Folder!, r.RequestUri!.ToString() == Updater.Latest ? "latest.json" : "new-" + Path.GetFileName(r.RequestUri.LocalPath));
        return Task.FromResult(File.Exists(file) ? new HttpResponseMessage { Content = new StreamContent(File.OpenRead(file)) } : new(HttpStatusCode.NotFound));
    }

    public static async void Run()
    {
        void Log(string text) => File.AppendAllText(Path.Combine(Folder!, "log.txt"), text + "\n");
        var w = new MainWindow(new SettingsStore(Path.Combine(Folder!, "state")))
        {
            Updater = new Updater(MainWindow.Version, new UpdateTrial()),
            Left = -9000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false,
        };
        Application.Current.MainWindow = w;
        w.Show();
        Log($"started {MainWindow.Version.ToString(3)}, before {w.Store.Now.LastRun}");
        await w.StartAsync();
        Log($"notice: {(w.UpdateNotice.IsVisible ? w.UpdateText.Text : "none")}, old file left: {File.Exists(w.Exe + ".old")}");
        if (w.UpdateGo.IsVisible) await w.UpdateAsync();
        else Application.Current.Shutdown();
    }
}
#endif
