using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RepairCheck.App;
using RepairCheck.Core;

namespace RepairCheck.Tests;

[CollectionDefinition("alone", DisableParallelization = true)] public class Alone;

/// <summary>Presses the real buttons of a window that is never shown. Set REPAIRCHECK_PICTURES to a folder to keep pictures.</summary>
[Collection("alone")]
public class WindowTests
{
    [Fact]
    public void The_whole_way_through_the_app()
    {
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var folder = Directory.CreateTempSubdirectory("repaircheck-test");
            try { Walk(folder.FullName); }
            catch (Exception e) { problem = e; }
            finally { folder.Delete(true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "too slow");
        if (problem is not null) throw new Exception("window test", problem);
    }

    private static void Walk(string folder)
    {
        var app = new App.App();
        app.InitializeComponent();
        string record = Path.Combine(folder, "record.txt"), edited = Path.Combine(folder, "edited.txt"), report = Path.Combine(folder, "report.html");
        string? answer = null;
        var w = new MainWindow { AskSave = (_, _) => answer, AskOpen = _ => answer };
        w.Store.Now = w.Store.Now with { Theme = "light" };
        w.ShowWords();
        var stage = Stage(w);

        EasyToRead(Colours.Load(false));
        EasyToRead(Colours.Load(true));
        Assert.Equal(Colours.Load(false).Keys.Cast<string>().Order(), Colours.Load(true).Keys.Cast<string>().Order());

        // Cancelled: nothing happens.
        Press(w.BeforeButton, () => w.Busy.Visibility == Visibility.Collapsed);
        Assert.Equal(Visibility.Visible, w.HomeView.Visibility);
        Picture(stage, "home-small", 900, 704);
        Picture(stage, "home", 800);

        // A folder that does not exist gives a clear message.
        answer = Path.Combine(folder, "nowhere", "x.txt");
        Press(w.BeforeButton, () => w.HomeError.Visibility == Visibility.Visible);

        answer = record;
        Press(w.BeforeButton, () => w.ListView.Visibility == Visibility.Visible);
        Assert.True(File.Exists(record));
        Assert.Equal(Visibility.Collapsed, w.ReportButton.Visibility);
        w.CodeText.Text = "EXAM-PLE0-C0DE"; // the real code stays out of the picture
        Picture(stage, "saved", 1500);
        string code = SnapshotFile.Open(File.ReadAllText(record)).Code;

        File.WriteAllText(edited, File.ReadAllText(record).Replace("\"Ram\"", "\"Disk\""));
        answer = edited;
        Press(w.AfterButton, () => w.HomeError.Visibility == Visibility.Visible);
        Assert.Equal(Text.Get("file.Damaged"), w.HomeErrorText.Text);

        answer = record;
        Press(w.AfterButton, () => w.CodeView.Visibility == Visibility.Visible);
        w.CodeBox.Text = "0000-0000-0000";
        Press(w.CodeGo, () => w.CodeError.Visibility == Visibility.Visible);
        Picture(stage, "code", 800);
        w.CodeBox.Text = code.ToLowerInvariant();
        Press(w.CodeGo, () => w.ListView.Visibility == Visibility.Visible);
        Assert.Equal(Text.Get("result.none"), w.ListTitle.Text);
        Assert.Equal(Text.Get("notice.codeok"), w.TopNoticeText.Text);
        Picture(stage, "real-no-change", 1290);

        // The report holds the result and no number that could identify the laptop.
        answer = report;
        Press(w.ReportButton, () => File.Exists(report));
        var html = File.ReadAllText(report);
        if (Environment.GetEnvironmentVariable("REPAIRCHECK_PICTURES") is { Length: > 0 } keep) File.Copy(report, Path.Combine(keep, "report.html"), true);
        Assert.Contains(Text.Get("result.none"), html);
        foreach (var p in SnapshotFile.Open(File.ReadAllText(record)).Snapshot!.Parts)
            foreach (var id in p.Ids.Where(i => i.Key != "made" && Serials.IsUsable(i.Key, i.Value, p.Kind)))
                Assert.False(html.Contains(id.Value), "the report shows a number of: " + p.Kind);

        Press(w.ListBack, () => w.HomeView.Visibility == Visibility.Visible);
        Press(w.BuyButton, () => w.ListView.Visibility == Visibility.Visible);
        Assert.Equal(Visibility.Collapsed, w.TopNotice.Visibility);
        Picture(stage, "real-buy", 1200);

        w.ShowResult(Demo.Laptop(), Demo.LaptopWithSmallerRam(), "notice.demo");
        Assert.Equal(Text.Get("result.changed.many", 2), w.ListTitle.Text);
        Picture(stage, "simulated-ram-changed", 1230);
        Picture(stage, "result-small", 700, 704);
        w.ShowBuy(Demo.WornLaptop(), demo: true);
        Assert.Equal(Text.Get("buy.title.many", 2), w.ListTitle.Text);
        Picture(stage, "simulated-buy", 1180);

        // The other language, and back again.
        try
        {
            Press(w.LanguageButton, () => w.Root.FlowDirection == FlowDirection.RightToLeft);
            Assert.Equal("English", w.LanguageButton.Content);
            Picture(stage, "urdu-home", 800);
            w.ShowResult(Demo.Laptop(), Demo.LaptopWithSmallerRam(), "notice.demo");
            Picture(stage, "urdu-ram-changed", 1230);
            w.ShowBuy(Demo.WornLaptop(), demo: true);
            Picture(stage, "urdu-buy", 1180);
        }
        finally { Text.Use("en"); }

        // The same way through once more with made-up laptops; these pictures are the ones in the README.
        w.ShowWords();
        Press(w.ListBack, () => w.HomeView.Visibility == Visibility.Visible);
        Picture(stage, "tour-1-home", 860);
        w.ReadPc = Demo.Laptop;
        answer = Path.Combine(folder, "RepairCheck-2026-01-10-1530.txt");
        Press(w.BeforeButton, () => w.ListView.Visibility == Visibility.Visible);
        Picture(stage, "tour-2-saved", 1360);
        string demoCode = w.CodeText.Text;
        Press(w.ListBack, () => w.HomeView.Visibility == Visibility.Visible);
        w.ReadPc = Demo.LaptopWithSmallerRam;
        Press(w.AfterButton, () => w.CodeView.Visibility == Visibility.Visible);
        Picture(stage, "tour-3-code-empty", 800);
        w.CodeBox.Text = demoCode;
        Picture(stage, "tour-4-code", 800);
        Press(w.CodeGo, () => w.ListView.Visibility == Visibility.Visible);
        Assert.Equal(Text.Get("result.changed.many", 2), w.ListTitle.Text);
        Picture(stage, "tour-5-result", 1230);

        // A screen reader gets every word of a row and no icon characters.
        var spoken = Spoken(w.Root).ToList();
        Assert.Contains(Text.Get("status.Changed"), spoken);
        Assert.Contains(Text.Get("kind.Battery"), spoken);
        Assert.DoesNotContain(spoken, s => s.Any(c => c is >= '\uE000' and <= '\uF8FF'));

        // A contrast theme: only its own colours may be left. The colours of this PC are not touched.
        // The content stands on a stage here, not in its window, so the stage gets the same colours.
        void Paint(Action<ResourceDictionary> with) { with(app.Resources); with(stage.Resources); }
        Color yellow = Color.FromRgb(255, 255, 0), aqua = Color.FromRgb(0, 255, 255);
        void Show(string theme, Action check)
        {
            Press(w.ListBack, () => w.HomeView.Visibility == Visibility.Visible);
            Picture(stage, theme + "-home", 860);
            check();
            w.ShowResult(Demo.Laptop(), Demo.LaptopWithSmallerRam(), "notice.demo");
            Picture(stage, theme + "-result", 1230);
            check();
            w.ShowBuy(Demo.WornLaptop(), demo: true);
            Picture(stage, theme + "-buy", 1180);
            check();
        }
        Paint(t => Colours.Contrast(t, Colors.Black, yellow, aqua, Colors.Black));
        Show("contrast", () => Assert.Empty(Used(stage).Except([Colors.Black, yellow, aqua])));

        // Dark: the button changes it, it is remembered, and no light colour is left behind.
        w.Store.Now = w.Store.Now with { Theme = "light" };
        w.ShowTheme();
        w.ThemeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, w.ThemeButton));
        Assert.Equal("dark", w.Store.Now.Theme);
        Assert.Equal(Text.Get("theme.light"), w.ThemeButton.Content);
        Paint(t => Colours.Theme(t, dark: true));
        var dark = Colours.Load(true).Values.Cast<SolidColorBrush>().Select(b => b.Color).ToHashSet();
        Show("dark", () => Assert.Empty(Used(stage).Except(dark)));

        // The notice about a new version, with a made-up GitHub.
        Press(w.ListBack, () => w.HomeView.Visibility == Visibility.Visible);
        w.Exe = Path.Combine(folder, "RepairCheck.exe");
        File.WriteAllText(w.Exe, "old");
        bool restarted = false;
        w.Restart = () => restarted = true;
        w.Updater = new Updater(MainWindow.Version, new UpdateTests.FakeGitHub(null));
        Press(w.UpdateCheck, () => w.UpdateText.Text == Text.Get("update.offline"));
        w.Updater = new Updater(MainWindow.Version, new UpdateTests.FakeGitHub(UpdateTests.Answer("v1.0.0")));
        Press(w.UpdateCheck, () => w.UpdateText.Text == Text.Get("update.none", "1.0.0"));
        w.Updater = new Updater(MainWindow.Version, new UpdateTests.FakeGitHub(UpdateTests.Answer("v9.1.0")));
        Press(w.UpdateCheck, () => w.UpdateGo.Visibility == Visibility.Visible);
        Assert.Equal(Text.Get("update.ready", "9.1.0", "1.0.0"), w.UpdateText.Text);
        Picture(stage, "dark-update", 900);
        w.Store.Now = w.Store.Now with { Theme = "light" };
        w.ShowTheme();
        Paint(t => Colours.Theme(t, dark: false));
        Picture(stage, "light-update", 900);
        Picture(stage, "light-update-small", 900, 704);
        Press(w.UpdateGo, () => restarted);
        Assert.True(new FileInfo(w.Exe).Length > 100_000);
        try
        {
            Press(w.LanguageButton, () => w.Root.FlowDirection == FlowDirection.RightToLeft);
            Assert.Equal("ur", w.Store.Now.Language);
            Picture(stage, "urdu-home", 900);
        }
        finally { Text.Use("en"); }
    }

    private static void Press(ButtonBase button, Func<bool> done)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        var until = DateTime.UtcNow.AddSeconds(25);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, button.Name + " did not finish");
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(10);
        }
    }

    /// <summary>Text must be easy to read in both themes: at least 4.5 to 1, the usual rule.</summary>
    private static void EasyToRead(ResourceDictionary colours)
    {
        static double Light(Color c)
        {
            static double Part(byte v) => v / 255.0 is var x && x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        }
        foreach (var (ink, back) in new[]
        {
            ("Ink", "Page"), ("Ink", "Surface"), ("Ink", "Hover"), ("Ink2", "Page"), ("Ink2", "Surface"), ("Ink2", "Hover"), ("Accent", "Surface"), ("OnBlue", "Blue"), ("OnBlue2", "Blue"), ("OnBlue", "BlueDown"),
            ("OnBlue2", "BlueDown"), ("Green", "GreenBg"), ("Red", "RedBg"), ("Red", "Page"), ("Grey", "GreyBg"), ("Amber", "AmberBg"),
        })
        {
            double a = Light(((SolidColorBrush)colours[ink]).Color), b = Light(((SolidColorBrush)colours[back]).Color);
            Assert.True((Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05) >= 4.5, $"{ink} on {back}");
        }
    }

    private static IEnumerable<string> Spoken(DependencyObject o)
    {
        if (o is UIElement { Visibility: not Visibility.Visible }) yield break;
        if (o is TextBlock t && System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(t) is { } peer) yield return peer.GetName();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            foreach (var s in Spoken(VisualTreeHelper.GetChild(o, i))) yield return s;
    }

    /// <summary>Every colour the app itself sets on what is visible.</summary>
    private static IEnumerable<Color> Used(DependencyObject o)
    {
        if (o is UIElement { Visibility: not Visibility.Visible }) yield break;
        Brush?[] brushes = o switch
        {
            Border b => [b.Background, b.BorderBrush],
            TextBlock t => [t.Foreground, t.Background],
            _ => [],
        };
        foreach (var brush in brushes.OfType<SolidColorBrush>().Where(b => b.Color.A > 0)) yield return brush.Color;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            foreach (var c in Used(VisualTreeHelper.GetChild(o, i))) yield return c;
    }

    private static Border Stage(MainWindow w)
    {
        var content = (UIElement)w.Content;
        w.Content = null;
        var stage = new Border { Child = content, UseLayoutRounding = true };
        stage.SetResourceReference(Border.BackgroundProperty, "Page");
        stage.SetResourceReference(TextElement.ForegroundProperty, "Ink");
        TextElement.SetFontFamily(stage, w.FontFamily);
        TextElement.SetFontSize(stage, w.FontSize);
        return stage;
    }

    private static void Refresh(DependencyObject o)
    {
        (o as UIElement)?.InvalidateMeasure();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Refresh(VisualTreeHelper.GetChild(o, i));
    }

    private static void Picture(Border stage, string name, int height, int width = 940)
    {
        // A window that is on screen does this by itself when words change.
        Refresh(stage);
        for (int i = 0; i < 2; i++)
        {
            stage.Measure(new Size(width, height));
            stage.Arrange(new Rect(0, 0, width, height));
            stage.UpdateLayout();
        }
        if (Environment.GetEnvironmentVariable("REPAIRCHECK_PICTURES") is not { Length: > 0 } folder) return;
        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(stage);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        png.Save(file);
    }
}
