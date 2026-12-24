using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using RepairCheck.Core;

namespace RepairCheck.App;

public partial class MainWindow : Window
{
    private Opened? _opened;
    private string _savedPath = "";

    /// <summary>Ask where to save or what to open. Replaced in the tests, which never show a window.</summary>
    internal Func<string, string, string?> AskSave;
    internal Func<string, string?> AskOpen;
    internal Func<Snapshot> ReadPc = HardwareReader.Read;

    public MainWindow() : this(new SettingsStore(null)) { }

    internal MainWindow(SettingsStore store)
    {
        Store = store;
        InitializeComponent();
        // Many laptops leave less than 800 points of height.
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        AskSave = (filter, name) => new SaveFileDialog { Filter = filter, FileName = name } is var d && d.ShowDialog(this) == true ? d.FileName : null;
        AskOpen = filter => new OpenFileDialog { Filter = filter } is var d && d.ShowDialog(this) == true ? d.FileName : null;
        Restart = () =>
        {
            Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = false })?.Dispose();
            Application.Current.Shutdown();
        };
        SourceInitialized += (_, _) => Colours.TitleBar(this, IsDark);
        ShowWords();
    }

    internal void ShowWords()
    {
        Root.FlowDirection = Text.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        LanguageButton.Content = Text.NameOf(NextLanguage);
        ShowTheme();
        Credit.Text = Text.Get("credit", Text.Ltr("M. Husnan"));
        VersionText.Text = Text.Get("version", Text.Ltr(Version.ToString(3)));
        UpdateCheck.Content = Text.Get("update.check");
        UpdateAuto.Content = Text.Get("update.auto");
        UpdateAuto.IsChecked = Store.Now.LookForUpdates;
        UpdateGo.Content = Text.Get("update.go");
        UpdateNews.Content = Text.Get("update.news");
        UpdateStop.Content = Text.Get("update.stop");
        if (_found is not null && _fetching is null && UpdateNotice.Visibility == Visibility.Visible) Offer();
        else if (_fetching is null) UpdateNotice.Visibility = Visibility.Collapsed;
        Title = Text.Get("app.name");
        AppName.Text = Text.Get("app.name");
        Lead.Text = Text.Get("app.lead");
        BeforeText.Text = Text.Get("home.before");
        BeforeSub.Text = Text.Get("home.before.sub");
        AfterText.Text = Text.Get("home.after");
        AfterSub.Text = Text.Get("home.after.sub");
        BuyText.Text = Text.Get("home.buy");
        BuySub.Text = Text.Get("home.buy.sub");
        foreach (var (button, name, more) in new[] { (BeforeButton, BeforeText, BeforeSub), (AfterButton, AfterText, AfterSub), (BuyButton, BuyText, BuySub) })
        {
            AutomationProperties.SetName(button, name.Text);
            AutomationProperties.SetHelpText(button, more.Text);
        }
        LimitsHead.Text = Text.Get("home.limits");
        Limit1.Text = Text.Get("home.limit1");
        Limit2.Text = Text.Get("home.limit2");
        Limit3.Text = Text.Get("home.limit3");
        CodeLead.Text = Text.Get("code.lead");
        CodeLabel.Content = Text.Get("code.label");
        CodeGo.Content = Text.Get("code.go");
        CodeSkip.Content = Text.Get("code.skip");
        CodeBack.Content = ListBack.Content = Text.Get("back");
        Step1.Text = Text.Get("saved.step1");
        Step1Sub.Text = Text.Get("saved.step1.sub");
        Step2.Text = Text.Get("saved.step2");
        Step2Sub.Text = Text.Get("saved.step2.sub");
        FolderButton.Content = Text.Get("saved.folder");
        PartsHead.Text = Text.Get("saved.parts");
    }

    // ---- before repair ----

    private async void Before_Click(object sender, RoutedEventArgs e)
    {
        ShowOnly(HomeView);
        var snapshot = await Working("busy.read", ReadPc);
        if (AskSave(Text.Get("save.filter"), $"RepairCheck-{snapshot.Taken:yyyy-MM-dd-HHmm}.txt") is not { } path) return;
        var opened = await Working("busy.read", () =>
        {
            try
            {
                // Read it back: "saved" must mean that it can be opened again.
                File.WriteAllText(path, SnapshotFile.Write(snapshot));
                return OpenFile(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        });
        if (opened?.Snapshot is not { } saved) { HomeProblem("saved.failed"); return; }

        _savedPath = path;
        ListTitle.Text = Text.Get("saved.title");
        ListSub.Text = Text.Get("saved.file", Text.Ltr(Path.GetFileName(_savedPath)));
        ListDates.Text = Reminder.Text = "";
        CodeText.Text = opened.Code;
        CopyButton.Content = Text.Get("saved.copy");
        Rows.ItemsSource = Enum.GetValues<PartKind>()
            .SelectMany(kind => saved.Of(kind).Cast<Part?>().DefaultIfEmpty().Select(part => RowView.Recorded(saved, kind, part))).ToList();
        External.Text = Outside(saved.ExternalDisks, saved.ExternalScreens, saved.ExternalGraphics);
        TopNotice.Visibility = Visibility.Collapsed;
        SavedSteps.Visibility = Visibility.Visible;
        ShowList(canReport: false);
    }

    private void Folder_Click(object sender, RoutedEventArgs e) => Process.Start("explorer.exe", $"/select,\"{_savedPath}\"");

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(CodeText.Text);
            CopyButton.Content = Text.Get("saved.copied");
        }
        catch (COMException) { } // another program holds the clipboard; the button simply keeps its name
    }

    // ---- after repair ----

    private async void After_Click(object sender, RoutedEventArgs e)
    {
        ShowOnly(HomeView);
        if (AskOpen(Text.Get("open.filter")) is not { } path) return;
        var opened = await Working("busy.read", () =>
        {
            try { return OpenFile(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        });
        if (opened is null) { HomeProblem("file.unreadable"); return; }
        if (opened.Snapshot is null) { HomeProblem("file." + opened.Problem); return; }

        _opened = opened;
        CodeTitle.Text = Text.Get("code.title", When(opened.Snapshot.Taken));
        CodeBox.Text = "";
        CodeError.Visibility = Visibility.Collapsed;
        ShowOnly(CodeView);
        CodeBox.Focus();
    }

    private void CodeBox_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) CodeGo_Click(sender, e); }

    private async void CodeGo_Click(object sender, RoutedEventArgs e)
    {
        if (_opened is null) return;
        if (!SnapshotFile.CodesMatch(_opened.Code, CodeBox.Text))
        {
            CodeErrorText.Text = Text.Get(CodeBox.Text.Trim().Length == 0 ? "code.empty" : "code.wrong");
            CodeError.Visibility = Visibility.Visible;
            Announce(CodeErrorText);
            return;
        }
        await CompareNow("notice.codeok");
    }

    private async void CodeSkip_Click(object sender, RoutedEventArgs e) => await CompareNow("notice.nocode");

    private async Task CompareNow(string notice)
    {
        if (_opened?.Snapshot is not { } before) return;
        ShowResult(before, await Working("busy.compare", ReadPc), notice);
    }

    internal void ShowResult(Snapshot before, Snapshot after, string notice)
    {
        var rows = Comparer.Compare(before, after);
        int Count(params RowStatus[] s) => rows.Count(r => s.Contains(r.Status));
        int different = Count(RowStatus.Changed, RowStatus.Missing), serial = Count(RowStatus.Same), model = Count(RowStatus.SameModel);
        ListTitle.Text = different switch
        {
            1 => Text.Get("result.changed.one"),
            > 1 => Text.Get("result.changed.many", different),
            _ => Text.Get(serial + model == 0 ? "result.nothing" : "result.none"),
        };
        ListSub.Text = Text.Get("result.counts", serial, model, Count(RowStatus.NotKnown));
        ListDates.Text = Text.Get("result.dates", When(before.Taken), When(after.Taken));
        // What needs attention comes first; within that, the usual order.
        Rows.ItemsSource = rows.OrderBy(r => r.Status is RowStatus.Changed or RowStatus.Missing ? 0 : 1).Select(RowView.Of).ToList();
        External.Text = Outside(Math.Max(before.ExternalDisks, after.ExternalDisks), Math.Max(before.ExternalScreens, after.ExternalScreens),
            Math.Max(before.ExternalGraphics, after.ExternalGraphics));
        Reminder.Text = different > 0 ? Text.Get("home.limit3") : "";

        bool otherLaptop = rows.Any(r => r is { Kind: PartKind.Laptop, Status: RowStatus.Changed });
        bool calm = notice == "notice.codeok" && !otherLaptop;
        TopNoticeText.Text = otherLaptop ? Text.Get(notice) + " " + Text.Get("notice.laptop") : Text.Get(notice);
        TopNoticeText.SetResourceReference(TextBlock.ForegroundProperty, calm ? "Green" : "Amber");
        TopNotice.SetResourceReference(Border.BackgroundProperty, calm ? "GreenBg" : "AmberBg");
        TopNotice.Visibility = Visibility.Visible;
        SavedSteps.Visibility = Visibility.Collapsed;
        ShowList(canReport: true);
    }

    // ---- before buying ----

    private async void Buy_Click(object sender, RoutedEventArgs e)
    {
        ShowOnly(HomeView);
        ShowBuy(await Working("busy.read", ReadPc));
    }

    internal void ShowBuy(Snapshot snapshot, bool demo = false)
    {
        var rows = BuyCheck.Look(snapshot);
        int look = rows.Count(r => r.Finding == Finding.Look);
        bool nothingRead = rows.All(r => r.Finding == Finding.NotKnown || r.Part is null);
        ListTitle.Text = nothingRead ? Text.Get("buy.title.unknown") : look switch { 0 => Text.Get("buy.title.none"), 1 => Text.Get("buy.title.one"), _ => Text.Get("buy.title.many", look) };
        ListSub.Text = Text.Get("buy.sub");
        ListDates.Text = Text.Get("buy.date", When(snapshot.Taken));
        Rows.ItemsSource = rows.OrderBy(r => r.Finding == Finding.Look ? 0 : 1).Select(RowView.ToBuy).ToList();
        External.Text = Outside(snapshot.ExternalDisks, snapshot.ExternalScreens, snapshot.ExternalGraphics);
        Reminder.Text = Text.Get("buy.limits");
        TopNoticeText.Text = Text.Get("notice.demo");
        TopNoticeText.SetResourceReference(TextBlock.ForegroundProperty, "Amber");
        TopNotice.SetResourceReference(Border.BackgroundProperty, "AmberBg");
        TopNotice.Visibility = demo ? Visibility.Visible : Visibility.Collapsed;
        SavedSteps.Visibility = Visibility.Collapsed;
        ShowList(canReport: true);
    }

    private void Report_Click(object sender, RoutedEventArgs e)
    {
        if (AskSave(Text.Get("report.filter"), $"Repair Check report {DateTime.Now:yyyy-MM-dd}.html") is not { } path) return;
        var intro = new List<string> { ListSub.Text, ListDates.Text };
        if (TopNotice.Visibility == Visibility.Visible) intro.Insert(0, TopNoticeText.Text);
        var version = Version.ToString(3);
        try
        {
            File.WriteAllText(path, Report.Html(ListTitle.Text, intro, Rows.Items.Cast<RowView>().Select(r => r.ForReport()), [External.Text, Reminder.Text], version));
            ReportButton.Content = Text.Get("report.saved");
            ReportProblem.Text = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ReportProblem.Text = Text.Get("report.failed"); Announce(ReportProblem); }
    }

    private void ShowList(bool canReport)
    {
        ReportButton.Visibility = canReport ? Visibility.Visible : Visibility.Collapsed;
        ReportButton.Content = Text.Get("report.save");
        ReportProblem.Text = "";
        ShowOnly(ListView);
    }

    // ---- helpers ----

    private static Opened OpenFile(string path) =>
        new FileInfo(path).Length > SnapshotFile.MaxBytes ? new Opened(FileProblem.NotOurs) : SnapshotFile.Open(File.ReadAllText(path));

    private static string When(DateTimeOffset time) => Text.Ltr(time.ToLocalTime().ToString("d MMM yyyy, HH:mm"));

    private static string Outside(int disks, int screens, int graphics)
    {
        var list = new[] { ("external.disk", disks), ("external.screen", screens), ("external.graphics", graphics) }
            .Where(x => x.Item2 > 0).Select(x => Text.Get(x.Item1, x.Item2)).ToList();
        return list.Count == 0 ? "" : Text.Get("result.external", string.Join(Text.Get("list.comma"), list));
    }

    private async Task<T> Working<T>(string text, Func<T> work)
    {
        BusyText.Text = Text.Get(text);
        Busy.Visibility = Visibility.Visible;
        Announce(BusyText);
        HomeView.IsEnabled = CodeView.IsEnabled = ListView.IsEnabled = false;
        try { return await Task.Run(work); }
        finally
        {
            HomeView.IsEnabled = CodeView.IsEnabled = ListView.IsEnabled = true;
            Busy.Visibility = Visibility.Collapsed;
        }
    }

    private void HomeProblem(string key)
    {
        HomeErrorText.Text = Text.Get(key);
        HomeError.Visibility = Visibility.Visible;
        Announce(HomeErrorText);
    }

    private void Home_Click(object sender, RoutedEventArgs e) => ShowOnly(HomeView);

    private void ShowOnly(UIElement view)
    {
        HomeError.Visibility = Visibility.Collapsed;
        foreach (var v in new[] { HomeView, CodeView, ListView }) v.Visibility = v == view ? Visibility.Visible : Visibility.Collapsed;
        ListView.ScrollToTop();
        // Keyboard and screen reader users continue where the new page starts.
        if (view == ListView) ListTitle.Focus();
        else if (view == HomeView) BeforeButton.Focus();
    }

    /// <summary>Lets a screen reader say a message that has just appeared.</summary>
    private static void Announce(TextBlock text) =>
        (UIElementAutomationPeer.FromElement(text) ?? UIElementAutomationPeer.CreatePeerForElement(text))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
}
