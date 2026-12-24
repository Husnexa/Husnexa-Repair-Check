using System.Globalization;
using System.IO;
using System.Windows;
using RepairCheck.Core;

namespace RepairCheck.App;

public partial class App : Application
{
    /// <summary>"--demo same", "--demo ram" and "--demo buy" open a simulated result, marked as such in the window. "--language ur" can come first.</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, problem) =>
        {
            problem.Handled = true;
            MessageBox.Show(Text.Get("app.error"), Text.Get("app.name"));
        };
#if DEBUG
        if (UpdateTrial.Folder is not null) { UpdateTrial.Run(); return; }
#endif
        var store = new SettingsStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Husnexa", "Repair Check"));
        var rest = e.Args;
        string language = store.Now.Language ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (rest is ["--language", var asked, .. var more]) (language, rest) = (asked, more);
        Text.Use(language);
        var window = new MainWindow(store);
        MainWindow = window;
        SystemParameters.StaticPropertyChanged += (_, change) => { if (change.PropertyName == nameof(SystemParameters.HighContrast)) window.ShowTheme(); };
        window.Show();
        if (rest is ["--demo", "buy"]) window.ShowBuy(Demo.WornLaptop(), demo: true);
        else if (rest is ["--demo", var which])
            window.ShowResult(Demo.Laptop(), which == "ram" ? Demo.LaptopWithSmallerRam() : Demo.Laptop() with { Taken = Demo.Laptop().Taken.AddDays(4) }, "notice.demo");
        else _ = window.StartAsync();
    }
}
