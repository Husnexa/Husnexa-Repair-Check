using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using RepairCheck.Core;

namespace RepairCheck.App;

/// <summary>Theme, language, and the notice about a newer version.</summary>
public partial class MainWindow
{
    internal static Version Version { get; } = typeof(MainWindow).Assembly.GetName().Version!;
    internal SettingsStore Store { get; }
    internal Updater Updater = new(Version);
    internal string Exe = Environment.ProcessPath!;
    /// <summary>Starts the new version and closes this one. Replaced in the tests.</summary>
    internal Action Restart;
    private NewVersion? _found;
    private CancellationTokenSource? _fetching;

    // ---- theme and language ----

    internal bool IsDark => Store.Now.Theme is { } chosen ? chosen == "dark" : Colours.WindowsIsDark;

    internal void ShowTheme()
    {
        Colours.Use(Application.Current.Resources, IsDark);
        Rows.Items.Refresh();
        Colours.TitleBar(this, IsDark);
        ThemeButton.Content = Text.Get(IsDark ? "theme.light" : "theme.dark");
        // With a contrast theme the colours are the user's own.
        ThemeButton.Visibility = SystemParameters.HighContrast ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        Store.Now = Store.Now with { Theme = IsDark ? "light" : "dark" };
        ShowTheme();
    }

    /// <summary>Offers the next language; with two languages that is simply the other one.</summary>
    private static string NextLanguage => Text.Languages[(Text.Languages.ToList().IndexOf(Text.Language) + 1) % Text.Languages.Count];

    private void Language_Click(object sender, RoutedEventArgs e)
    {
        Text.Use(NextLanguage);
        Store.Now = Store.Now with { Language = Text.Language };
        ShowOnly(HomeView);
        ShowWords();
    }

    // ---- a newer version ----

    /// <summary>Once after the start. Being offline is normal and says nothing.</summary>
    internal async Task StartAsync()
    {
        string now = Version.ToString(3), before = Store.Now.LastRun;
        if (before != now) Store.Now = Store.Now with { LastRun = now };
        if (Version.TryParse(before, out var old) && old < new Version(now)) ShowUpdate(Text.Get("update.done", now), NoticeKind.Message);
        await Updater.RemoveOldAsync(Exe);
        if (Store.Now.LookForUpdates) await LookAsync();
    }

    /// <summary>Null when GitHub could not be reached, otherwise whether something newer is there.</summary>
    internal async Task<bool?> LookAsync()
    {
        NewVersion? found;
        try { found = await Updater.LookAsync(); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { return null; }
        if (found is null) return false;
        if (_fetching is null) { _found = found; Offer(); }
        return true;
    }

    private enum NoticeKind { Message, Offer, Fetching }

    private void Offer() => ShowUpdate(Text.Get("update.ready", Text.Ltr(_found!.Text), Text.Ltr(Version.ToString(3))), NoticeKind.Offer);

    private void ShowUpdate(string text, NoticeKind kind)
    {
        UpdateText.Text = text;
        UpdateGo.Visibility = UpdateNews.Visibility = kind == NoticeKind.Offer ? Visibility.Visible : Visibility.Collapsed;
        UpdateLater.Visibility = kind == NoticeKind.Fetching ? Visibility.Collapsed : Visibility.Visible;
        UpdateLater.Content = Text.Get(kind == NoticeKind.Offer ? "update.later" : "update.close");
        UpdateStop.Visibility = UpdateBar.Visibility = kind == NoticeKind.Fetching ? Visibility.Visible : Visibility.Collapsed;
        UpdateNotice.Visibility = Visibility.Visible;
        Announce(UpdateText);
    }

    private async void UpdateCheck_Click(object sender, RoutedEventArgs e)
    {
        UpdateCheck.IsEnabled = false;
        ShowUpdate(Text.Get("update.looking"), NoticeKind.Message);
        var newer = await LookAsync();
        if (newer != true) ShowUpdate(Text.Get(newer is null ? "update.offline" : "update.none", Text.Ltr(Version.ToString(3))), NoticeKind.Message);
        UpdateCheck.IsEnabled = true;
    }

    private void UpdateAuto_Click(object sender, RoutedEventArgs e) => Store.Now = Store.Now with { LookForUpdates = UpdateAuto.IsChecked == true };
    private void UpdateLater_Click(object sender, RoutedEventArgs e) => UpdateNotice.Visibility = Visibility.Collapsed;
    private void UpdateStop_Click(object sender, RoutedEventArgs e) => _fetching?.Cancel();

    private void UpdateNews_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(_found!.Page) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception) { } // no browser
    }

    private async void UpdateGo_Click(object sender, RoutedEventArgs e) => await UpdateAsync();

    internal async Task UpdateAsync()
    {
        if (_fetching is not null || _found is not { } found) return;
        using var stop = _fetching = new CancellationTokenSource();
        UpdateBar.Value = 0;
        ShowUpdate(Text.Get("update.getting", Text.Ltr(found.Text)), NoticeKind.Fetching);
        try
        {
            await Updater.InstallAsync(found, Exe, new Progress<double>(p => UpdateBar.Value = p), stop.Token);
            Restart();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { Offer(); }
        catch (Exception x) when (x is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception or OperationCanceledException)
        {
            ShowUpdate(Text.Get("update.failed"), NoticeKind.Message);
            UpdateGo.Visibility = UpdateNews.Visibility = Visibility.Visible; // try again, or fetch it by hand
        }
        finally { _fetching = null; }
    }
}
