using IMao_WinUI.Contracts.Services;
using IMao_WinUI.Helpers;
using IMao_WinUI.Models;
using IMao_WinUI.Services;
using IMao_WinUI.Core.KuroSync;
using IMao_WinUI.Core.Updates;
using IMao_WinUI.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.ComponentModel;

namespace IMao_WinUI.Views;

public sealed partial class SettingsPage : Page
{
    private readonly CoreHostService coreHost;
    private readonly GamepadInputService gamepad;
    private bool restoringGamepad, savingGamepad;
    private bool saving;
    private bool subscribed;
    private bool restoringRuntime = true, savingRuntime;
    private readonly UpdateUiController updates;
    private readonly KuroProgressSyncService kuroSync;
    private readonly KuroAutoSyncService kuroAutoSync;
    private readonly KuroWebDavCredentialSyncService kuroWebDav;
    private readonly ILocalSettingsService kuroSettings;
    private KuroSyncComparison? kuroSyncComparison;
    private bool restoringKuroSync = true;
    private bool restoringKuroAutoSync = true;
    private bool kuroSyncShowSynced;
    private bool kuroSyncShowAll;
    private const string KuroSyncStateKey = KuroSyncSettings.State;
    private const string KuroSyncShowSyncedKey = KuroSyncSettings.ShowSynced;
    private const string KuroSyncShowAllKey = KuroSyncSettings.ShowAllRegions;
    private bool kuroSyncWorldExpanded;
    private bool restoringUpdates;
    private bool restoringRegions = true;
    /// <summary>Set while a trigger-range write is in flight, so the two boxes cannot race each other.</summary>
    private bool savingRange;
    public SettingsViewModel ViewModel { get; }
    private static readonly int[] SupportedKeys = Enumerable.Range(0, 124).Where(RuntimeConfiguration.IsSupportedHotkey).ToArray();

    public SettingsPage()
    {
        ViewModel = App.GetService<SettingsViewModel>();
        coreHost = App.GetService<CoreHostService>();
        gamepad = App.GetService<GamepadInputService>();
        updates = App.GetService<UpdateUiController>();
        kuroSync = App.GetService<KuroProgressSyncService>();
        kuroAutoSync = App.GetService<KuroAutoSyncService>();
        kuroWebDav = App.GetService<KuroWebDavCredentialSyncService>();
        kuroSettings = App.GetService<ILocalSettingsService>();
        InitializeComponent();
        RestoreRuntime();
        RenderUpdates();
        var choices = SupportedKeys.Select(RuntimeConfiguration.HotkeyName).ToArray();
        NearestCompletionKey.ItemsSource = choices;
        ManualRouteKey.ItemsSource = choices;
        CurrentTargetGuideKey.ItemsSource = choices;
        GuideSkipKey.ItemsSource = choices;
        GuidePreviousImageKey.ItemsSource = choices;
        GuideNextImageKey.ItemsSource = choices;
        ToggleEnabledKey.ItemsSource = choices;
        Loaded += (_, _) =>
        {
            if (!subscribed) { coreHost.PropertyChanged += CoreHost_PropertyChanged; gamepad.PropertyChanged += Gamepad_PropertyChanged; updates.PropertyChanged += Updates_Changed; kuroAutoSync.PropertyChanged += KuroAutoSync_Changed; subscribed = true; }
            RenderUpdates();
            RenderKuroAutoSync();
            RestoreBindings(); RestoreRuntime();
            // Probe once per session the first time the page is shown; after that the refresh button is the
            // only thing that spends requests, so opening settings twice is not two rounds of network calls.
            if (updates.ConnectivityCheckedAt is null) _ = updates.RefreshConnectivityAsync();
            RenderLocalAccounts();
            RenderSyncLedger();
            RestoreWebDavSettings();
            _ = RestoreKuroSyncAsync();
            _ = RestoreCloseWindowActionAsync();
            if (!string.IsNullOrWhiteSpace(RequestedCategory)) { ApplySettingsCategory(RequestedCategory!); RequestedCategory = null; }
        };
        Unloaded += (_, _) =>
        {
            if (subscribed) { coreHost.PropertyChanged -= CoreHost_PropertyChanged; gamepad.PropertyChanged -= Gamepad_PropertyChanged; updates.PropertyChanged -= Updates_Changed; kuroAutoSync.PropertyChanged -= KuroAutoSync_Changed; subscribed = false; }
        };
    }

    private void CoreHost_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CoreHostService.Configuration)) { RenderBindings(); RestoreGamepad(); RestoreRuntime(); }
        else if (e.PropertyName == nameof(CoreHostService.Status)) { RestoreRuntime(); if (RegionList is not null) RenderRegions(); }
    }

    private void Updates_Changed(object? sender, PropertyChangedEventArgs e) => RenderUpdates();
    private void RenderUpdates()
    {
        restoringUpdates = true;
        try
        {
            UpdateVersions.Text = $"プログラム {updates.ProgramVersion}  ·  マップリソース {updates.ResourceVersion}";
            // One line, not two: a source that starts being named after the first check would otherwise make the
            // card grow a row the moment it has something to say.
            UpdateLastChecked.Text = $"前回の確認：{updates.LastCheckedText}"
                + (updates.UpdateSourceText.Length > 0 ? "　·　" + updates.UpdateSourceText : "");
            AutomaticUpdateCheck.IsOn = updates.AutoCheckEnabled;
            CheckUpdatesButton.IsEnabled = ImportResourcesButton.IsEnabled = !updates.Busy;
            InstallResourcesButton.IsEnabled = !updates.Busy && updates.ResourceAvailable;
            RollbackResourcesButton.IsEnabled = !updates.Busy && updates.CanRollback && !updates.HasPending;
            RepairUpdateStateButton.Visibility = updates.CanRepairState ? Visibility.Visible : Visibility.Collapsed;
            RepairUpdateStateButton.IsEnabled = !updates.Busy;
            DownloadProgramButton.Visibility = updates.AppUpdateAvailable ? Visibility.Visible : Visibility.Collapsed;
            DownloadProgramButton.Content = updates.ProgramDownloadText;
            DownloadProgramButton.IsEnabled = !updates.Busy && !updates.ProgramPending && !updates.ProgramDownloadBlocked;
            // Disabled rather than turned into "プログラムのダウンロードページを開く": under the mirror source the release page is an
            // address the player chose this source to avoid, so a missing CDK has to be named, not routed around.
            ToolTipService.SetToolTip(DownloadProgramButton, updates.ProgramDownloadBlocked
                ? "Mirror酱のダウンロードにはCDKが必要です。下に入力するか、ダウンロード元をGitHubに変更してください。"
                : null);
            // Only ever shown for the one state it resolves: the mirror answered with a version the signed
            // catalog has already moved past, so there is nothing to download from where the player is.
            SwitchDownloadSourceButton.Visibility = updates.MirrorBehind ? Visibility.Visible : Visibility.Collapsed;
            SwitchDownloadSourceButton.IsEnabled = !updates.Busy;
            RestartProgramButton.Visibility = updates.ProgramPending ? Visibility.Visible : Visibility.Collapsed;
            RestartProgramButton.IsEnabled = !updates.Busy;
            RollbackProgramButton.Visibility = updates.CanRollbackProgram ? Visibility.Visible : Visibility.Collapsed;
            RollbackProgramButton.IsEnabled = !updates.Busy;
            CancelUpdateButton.Visibility = updates.Busy ? Visibility.Visible : Visibility.Collapsed;
            ResourceUpdateProgress.Visibility = updates.Busy ? Visibility.Visible : Visibility.Collapsed;
            ResourceUpdateProgress.IsIndeterminate = updates.ProgressIndeterminate;
            ResourceUpdateProgress.Value = updates.ProgressPercent;
            // "下载来源" and "正在进行" are written here rather than in the view model so both cards that draw a
            // bar keep the same wording, and the source row collapses entirely when the operation has no
            // transport to name (installing map resources, for instance).
            var sourceLine = updates.Busy && updates.ProgressSource.Length > 0 ? "ダウンロード元：" + updates.ProgressSource : "";
            ResourceUpdateSource.Text = sourceLine;
            ResourceUpdateSource.Visibility = sourceLine.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var stageLine = updates.ProgressText.Length > 0 ? "進行中：" + updates.ProgressText : "";
            ResourceUpdateProgressText.Text = stageLine;
            ResourceUpdateProgressText.Visibility = stageLine.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ResourceUpdateNotes.Text = updates.Notes;
            ResourceUpdateNotes.Visibility = string.IsNullOrEmpty(updates.Notes) ? Visibility.Collapsed : Visibility.Visible;
            ResourceUpdateMessage.Severity = updates.Failed ? InfoBarSeverity.Warning : updates.HasPending ? InfoBarSeverity.Success : InfoBarSeverity.Informational;
            ResourceUpdateMessage.Message = updates.ProgramPending && !updates.Failed ? "プログラムの更新準備が完了しました。「終了して更新」をクリックするか、あとで再起動できます。" : updates.HasPending && !updates.Failed ? "リソースの準備が完了しました。ソフトウェアを終了して開き直すと有効になります。" : updates.Message;
            RenderMirrorChyan();
            RenderDownloadSource();
            RenderConnectivity();
            RenderRegions();
        }
        finally { restoringUpdates = false; }
    }

    /// <summary>
    /// Rebuilds the per-region rows from what is installed plus the selection. Rows are built in code
    /// because the list of regions is a property of the installation, not of a fixed layout.
    /// </summary>
    private void RenderRegions(bool force = false)
    {
        // A failure while building the region list must not take the settings page, or the program, down with
        // it: the rest of the page is still usable, and the reason ends up in the log.
        try { RenderRegionsCore(force); }
        catch (Exception error)
        {
            AppendStartupLog("region-render-failed " + error);
            ClearRegionRows();
            RegionSummary.Text = "";
            RegionHint.Visibility = Visibility.Collapsed;
            RegionMessage.IsOpen = true;
            RegionMessage.Severity = InfoBarSeverity.Error;
            RegionMessage.Message = "エリアリストの描画に失敗しました：" + error.Message;
        }
    }

    private static void AppendStartupLog(string line)
    {
        try
        {
            string directory = Path.Combine(Helpers.UserDataPaths.Root, "Logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "startup.log"), $"{DateTimeOffset.UtcNow:O} {line}{Environment.NewLine}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// One region's row, kept between renders so a redraw only rewrites the text and the switch instead of
    /// tearing the list down and building it again. Rebuilding on every property change is what made the
    /// switches flicker while a check or an install was running.
    /// </summary>
    private sealed class RegionRow
    {
        public required TextBlock Name { get; init; }
        public required TextBlock Detail { get; init; }
        public required ToggleSwitch Toggle { get; init; }
        /// <summary>删除 or 下载, decided on every render: a region can be removed and re-downloaded while the row stays.</summary>
        public required Button Action { get; init; }
        /// <summary>What this row currently describes, so its button knows which operation it is offering.</summary>
        public RegionEntry? Entry { get; set; }
    }

    private readonly Dictionary<string, RegionRow> regionRows = new(StringComparer.Ordinal);
    private readonly List<string> regionRowOrder = [];
    /// <summary>
    /// One country's collapsible group, kept between renders exactly like the rows inside it: a group the
    /// player collapsed stays collapsed while a check or an install rewrites the list.
    /// </summary>
    private sealed class RegionGroup
    {
        public required Expander Expander { get; init; }
        public required TextBlock Summary { get; init; }
        public required StackPanel Rows { get; init; }
    }

    private readonly Dictionary<string, RegionGroup> regionGroups = new(StringComparer.Ordinal);
    /// <summary>What the player opened or closed, by country. Rebuilding the groups must not reopen them.</summary>
    private readonly Dictionary<string, bool> regionGroupExpanded = new(StringComparer.Ordinal);
    // A region whose switch the player just moved. While the operation that follows is running, the stored
    // selection does not yet describe what the player asked for, so the switch must not be snapped back.
    private readonly HashSet<string> pendingRegionSwitches = new(StringComparer.Ordinal);
    private IReadOnlyList<RegionEntry>? regionEntries;
    private DateTimeOffset regionEntriesAt = DateTimeOffset.MinValue;
    private static readonly TimeSpan RegionEntriesLifetime = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// The region list, recomputed no more often than it can meaningfully change. Sizes are read from disk,
    /// so recomputing on every property change of the update controller made the list stutter while the core
    /// was loading packs or a download was reporting progress.
    /// </summary>
    private IReadOnlyList<RegionEntry> CurrentRegionEntries(bool force)
    {
        if (regionEntries is not null && !force)
        {
            // During an install the sizes change continuously and the numbers are not worth re-reading for
            // every progress tick; the list is refreshed once the operation finishes.
            if (updates.Busy || DateTimeOffset.UtcNow - regionEntriesAt < RegionEntriesLifetime) return regionEntries;
        }
        regionEntries = updates.Regions();
        regionEntriesAt = DateTimeOffset.UtcNow;
        return regionEntries;
    }

    private void RenderRegionsCore(bool force)
    {
        // The list comes from what is installed plus the selection file, so it is complete on the first
        // frame. A check only tells us whether a newer copy can be downloaded, which is why nothing here
        // waits for one.
        var entries = CurrentRegionEntries(force);
        restoringRegions = true;
        try
        {
            // The core reports what it is doing while it loads the region packs, which is the slowest part
            // of a start and otherwise looks like nothing is happening.
            var status = coreHost.Status;
            RegionCoreState.Text = status.ResourcesReady
                ? ""
                : $"コア：{status.DisplayState}（{status.Message}）";
            RegionCoreState.Visibility = string.IsNullOrEmpty(RegionCoreState.Text) ? Visibility.Collapsed : Visibility.Visible;
            if (entries.Count == 0)
            {
                ClearRegionRows();
                RegionSummary.Text = "";
                RegionHint.Text = "エリアマップリソースが見つかりません。「更新を確認」をクリックするか、プログラムを再インストールしてください。";
                RegionHint.Visibility = Visibility.Visible;
                RenderRegionProgress();
                return;
            }

            var enabled = entries.Count(entry => entry.Selected);
            long local = entries.Where(entry => entry.State is RegionState.Bundled or RegionState.Downloaded).Sum(entry => entry.Size);
            long downloaded = entries.Where(entry => entry.State == RegionState.Downloaded).Sum(entry => entry.Size);
            var missing = entries.Where(entry => entry.State == RegionState.NotInstalled).ToList();
            long pending = missing.Where(entry => entry.Selected).Sum(entry => entry.Size);
            RegionSummary.Text = $"有効 {enabled} / {entries.Count} エリア  ·  ローカルコピー合計 {FormatBytes(local)}"
                + (downloaded > 0 ? $"（うちダウンロード済み {FormatBytes(downloaded)}）" : "")
                + (pending > 0 ? $"  ·  有効化済みで未インストールの {FormatBytes(pending)} は、行末の「ダウンロード」で取得できます" : "");
            RegionHint.Text = "「無効化」ではそのエリアの読み込みを止めるだけで、ファイルは残り、再度有効化するとすぐに反映されます。「削除」ではローカルコピーをディスクから削除して空き容量を増やします。あとで「ダウンロード」を押せば再取得できます。"
                + (missing.Count > 0 ? " 未インストールのエリアは行末が「ダウンロード」です。" : "");
            RegionHint.Visibility = Visibility.Visible;

            // A row is only built once. Rows are reused for as long as the same regions are listed; a region
            // appearing, disappearing or moving to another country is the only thing that changes the
            // structure of the list.
            if (regionRowOrder.Count != entries.Count || !entries.Select(RegionRowKey).SequenceEqual(regionRowOrder, StringComparer.Ordinal))
                BuildRegionRows(entries);

            // Totals per country, so a collapsed group still says what it holds.
            var groups = new Dictionary<string, (int Enabled, int Total, long Local)>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                var row = regionRows[entry.PackageId];
                row.Name.Text = entry.Name;
                row.Detail.Text = DescribeRegion(entry);
                // A switch the player just moved keeps its position until the operation it started reports
                // back; otherwise the first progress tick would visibly snap it back to the old value.
                if (!pendingRegionSwitches.Contains(entry.PackageId) && row.Toggle.IsOn != entry.Selected) row.Toggle.IsOn = entry.Selected;
                // Turning a region off always works, and so does turning on anything whose bytes are here. A
                // region that is neither installed nor offered by the update channel could only fail, so the
                // switch waits for a check instead of failing after the player moved it.
                row.Toggle.IsEnabled = !updates.Busy &&
                    (entry.Selected || entry.State != RegionState.NotInstalled || entry.Downloadable);
                row.Entry = entry;
                UpdateRegionAction(row.Action, entry);
                string key = RegionGroupKey(entry);
                var totals = groups.GetValueOrDefault(key);
                groups[key] = (totals.Enabled + (entry.Selected ? 1 : 0), totals.Total + 1,
                    totals.Local + (entry.State is RegionState.Bundled or RegionState.Downloaded ? entry.Size : 0));
            }
            foreach (var (country, group) in regionGroups)
            {
                var totals = groups.GetValueOrDefault(country);
                group.Summary.Text = totals.Total == 0 ? "" : $"有効 {totals.Enabled} / {totals.Total}"
                    + (totals.Local > 0 ? $"  ·  このPC {FormatBytes(totals.Local)}" : "");
            }
            RenderRegionProgress();
        }
        finally { restoringRegions = false; }
    }

    /// <summary>
    /// Builds the row objects for the current region list, replacing any previous ones. Rows are grouped
    /// under the Kuro country they belong to, in the order the catalog sorted them, each group collapsible:
    /// that is how the official map lists regions, and it keeps thirteen rows from filling the page.
    /// </summary>
    private void BuildRegionRows(IReadOnlyList<RegionEntry> entries)
    {
        // Remember what the player opened or closed before the groups go away: rebuilding the structure
        // must not reopen a country they collapsed.
        foreach (var (country, previous) in regionGroups) regionGroupExpanded[country] = previous.Expander.IsExpanded;
        ClearRegionRows();
        foreach (var entry in entries)
        {
            string country = RegionGroupKey(entry);
            if (!regionGroups.TryGetValue(country, out var group)) regionGroups[country] = group = BuildRegionGroup(country);
            group.Rows.Children.Add(BuildRegionRow(entry));
            regionRowOrder.Add(RegionRowKey(entry));
        }
    }

    private static string RegionGroupKey(RegionEntry entry) => entry.Country.Length > 0 ? entry.Country : "その他のエリア";
    private static string RegionRowKey(RegionEntry entry) => RegionGroupKey(entry) + "\u001f" + entry.PackageId;

    /// <summary>One country's group: a header that stays readable while collapsed, and the rows beneath it.</summary>
    private RegionGroup BuildRegionGroup(string country)
    {
        var name = new TextBlock { Text = country, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        if (Application.Current.Resources.TryGetValue("IMaoSecondaryTextStyle", out var style) && style is Style textStyle)
            summary.Style = textStyle;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(name);
        header.Children.Add(summary);
        var rows = new StackPanel { Spacing = 6 };
        var expander = new Expander
        {
            Header = header,
            Content = rows,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            // Collapsed by default: thirteen rows at once is what made the list hard to read, and a
            // country header still says what it holds. What the player opens or closes is remembered
            // for the rest of the session.
            IsExpanded = regionGroupExpanded.GetValueOrDefault(country, false),
        };
        RegionList.Children.Add(expander);
        return new RegionGroup { Expander = expander, Summary = summary, Rows = rows };
    }

    private Grid BuildRegionRow(RegionEntry entry)
    {
        var label = new TextBlock { Text = entry.Name, VerticalAlignment = VerticalAlignment.Center };
        var detail = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        if (Application.Current.Resources.TryGetValue("IMaoSecondaryTextStyle", out var style) && style is Style textStyle)
            detail.Style = textStyle;
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(label);
        text.Children.Add(detail);
        var toggle = new ToggleSwitch
        {
            IsOn = entry.Selected,
            OnContent = "有効",
            OffContent = "無効化済み",
            Tag = entry.PackageId,
            VerticalAlignment = VerticalAlignment.Center,
        };
        toggle.Toggled += RegionToggle_Toggled;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(toggle);
        // One button per row whose job depends on the state: it deletes bytes that are here and downloads
        // the ones that are not. Building it once and deciding on every render is what keeps a reused row
        // from keeping a button that no longer applies.
        var action = new Button { Tag = entry.PackageId, VerticalAlignment = VerticalAlignment.Center };
        if (Application.Current.Resources.TryGetValue("IMaoSecondaryButtonStyle", out var buttonStyle) && buttonStyle is Style secondary)
            action.Style = secondary;
        action.Click += RegionAction_Click;
        actions.Children.Add(action);
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 0);
        Grid.SetColumn(actions, 1);
        row.Children.Add(text);
        row.Children.Add(actions);
        regionRows[entry.PackageId] = new RegionRow { Name = label, Detail = detail, Toggle = toggle, Action = action };
        return row;
    }

    /// <summary>
    /// Decides what the row's action button offers right now: 下载 for a region whose bytes are not on this
    /// machine, 删除 for one that has a local copy. The button is always there for a missing region and only
    /// disabled until a check has confirmed the region can be fetched, so the interface shows what is
    /// possible instead of leaving the space empty.
    /// </summary>
    private void UpdateRegionAction(Button action, RegionEntry entry)
    {
        bool missing = entry.State == RegionState.NotInstalled;
        bool delete = entry.State is RegionState.Bundled or RegionState.Downloaded;
        action.Visibility = missing || delete ? Visibility.Visible : Visibility.Collapsed;
        action.Content = missing ? "ダウンロード" : "削除";
        action.IsEnabled = !updates.Busy && (missing ? entry.Downloadable : entry.Deletable);
        ToolTipService.SetToolTip(action, missing
            ? entry.Downloadable
                ? $"このエリア（約 {FormatBytes(entry.Size)}）をダウンロードして有効化します。ソフトを終了して再起動すると反映されます。"
                : "先に上の「更新を確認」を押して、更新チャンネルからこのエリアを取得できることを確認するとダウンロードできます。"
            : entry.Deletable
                ? $"ディスク上のローカルコピーを削除して {FormatBytes(entry.Size)} を空けます。後で「ダウンロード」をクリックすれば再取得できます。"
                : "このエリアにはローカルコピーがありません。");
    }

    private void ClearRegionRows()
    {
        RegionList.Children.Clear();
        regionRows.Clear();
        regionRowOrder.Clear();
        regionGroups.Clear();
    }

    private void RenderRegionProgress()
    {
        RegionProgress.Visibility = updates.Busy ? Visibility.Visible : Visibility.Collapsed;
        // Same two rules as the card above, so both bars behave the same way: a stage without a measurable unit
        // shows the bar as working rather than at zero, and the stage line carries the same wording.
        RegionProgress.IsIndeterminate = updates.ProgressIndeterminate;
        RegionProgress.Value = updates.ProgressPercent;
        var stageLine = updates.ProgressText.Length > 0 ? "進行中：" + updates.ProgressText : "";
        RegionProgressText.Text = stageLine;
        RegionProgressText.Visibility = stageLine.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        RegionMessage.IsOpen = updates.Failed;
        RegionMessage.Severity = InfoBarSeverity.Warning;
        RegionMessage.Message = updates.Failed ? updates.Message : "";
    }

    /// <summary>
    /// The second line of a region row: what the local copy is and how big it is. A region that is only
    /// available for download reports the download size instead, so every row shows a number.
    /// </summary>
    private static string DescribeRegion(RegionEntry entry)
    {
        if (entry.State == RegionState.NotInstalled)
            return entry.Downloadable ? $"未インストール · ダウンロード約 {FormatBytes(entry.Size)}" : "未インストール";
        return $"{StateText(entry.State)} · {FormatBytes(entry.Size)}";
    }

    private static string StateText(RegionState state) => state switch
    {
        RegionState.Bundled => "内蔵",
        RegionState.Downloaded => "ダウンロード済み",
        _ => "未ダウンロード",
    };

    private static string FormatBytes(long bytes) => bytes >= 1048576
        ? $"{bytes / 1048576.0:F1} MB"
        : bytes > 0 ? $"{bytes / 1024.0:F0} KB" : "0 MB";

    /// <summary>
    /// Applies one region's switch. Enabling downloads it when nothing local carries it; disabling stops
    /// loading it without touching the files.
    /// </summary>
    private async void RegionToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (restoringRegions || !IsLoaded || sender is not ToggleSwitch toggle || toggle.Tag is not string packageId) return;
        // Hold the switch where the player put it for the duration of the operation, then re-read the
        // selection: if the operation failed, this is what snaps the switch back.
        pendingRegionSwitches.Add(packageId);
        try { await (toggle.IsOn ? updates.EnableRegionAsync(packageId) : updates.DisableRegionAsync(packageId)); }
        catch (Exception error) { updates.ShowError(error); }
        finally { pendingRegionSwitches.Remove(packageId); RenderRegions(force: true); }
    }

    /// <summary>
    /// The row's one action button. A region whose bytes are here is deleted; one that is only available from
    /// the channel is downloaded and turned on, which is what the player asking for it means. Downloading no
    /// longer requires knowing to toggle the switch off and on again.
    /// </summary>
    private async void RegionAction_Click(object sender, RoutedEventArgs e)
    {
        if (restoringRegions || sender is not Button button || button.Tag is not string packageId) return;
        if (!regionRows.TryGetValue(packageId, out var row) || row.Entry is not { } entry) return;
        try
        {
            if (entry.State == RegionState.NotInstalled) await updates.EnableRegionAsync(packageId);
            else await updates.DeleteRegionAsync(packageId);
        }
        catch (Exception error) { updates.ShowError(error); }
        finally { RenderRegions(force: true); }
    }
    private async void AutomaticUpdateCheck_Toggled(object sender, RoutedEventArgs e)
    { if (!restoringUpdates && IsLoaded) await updates.SetAutoCheckAsync(AutomaticUpdateCheck.IsOn); }
    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await updates.CheckAsync();
    private async void InstallResources_Click(object sender, RoutedEventArgs e) => await updates.InstallAsync();
    private async void ImportResources_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = IMao_WinUI.Helpers.ResourcePackagePicker.Pick(WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            if (path is not null) await updates.ImportAsync(path);
        }
        catch (Exception error) { updates.ShowError(error); }
    }
    private async void RollbackResources_Click(object sender, RoutedEventArgs e) => await updates.RollbackAsync();
    private async void RepairUpdateState_Click(object sender, RoutedEventArgs e) => await updates.RepairAsync();
    private async void DownloadProgram_Click(object sender, RoutedEventArgs e) => await updates.DownloadProgramAsync(ConfirmWholePackageAsync);

    /// <summary>
    /// MirrorChyan builds its incremental package on demand, so the first answer for a version pair is the
    /// whole archive. Ours is close to a gigabyte, which is worth a question rather than a surprise.
    /// </summary>
    private async Task<bool> ConfirmWholePackageAsync(string question)
    {
        var dialog = new ContentDialog
        {
            Title = "完全版パッケージをダウンロード",
            Content = question,
            PrimaryButtonText = "ダウンロードを続行",
            CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    /// <summary>
    /// The CDK is never put back into the control. The page says whether one is stored and what its last four
    /// characters are, so an empty box always means "leave what is there alone".
    /// </summary>
    private void RenderMirrorChyan()
    {
        MirrorChyanCdkState.Text = updates.CdkStateText;
        MirrorChyanCdkBox.IsEnabled = SaveCdkButton.IsEnabled = ClearCdkButton.IsEnabled = !updates.Busy;
        ClearCdkButton.IsEnabled = !updates.Busy && updates.CdkConfigured;
    }

    /// <summary>
    /// Which of the two sources is selected, written into the two radio buttons. Restoring them happens inside
    /// the render, so the flag stops a redraw from being read back as the player clicking a source - the same
    /// shape the automatic-check switch uses, and here it also keeps a stored choice from being rewritten on
    /// every repaint. No summary line: the pair says which one is on, and the CDK line below says whether that
    /// choice can actually download anything.
    /// </summary>
    private void RenderDownloadSource()
    {
        SourceGitHubOption.IsEnabled = SourceMirrorOption.IsEnabled = !updates.Busy;
        SourceGitHubOption.IsChecked = updates.DownloadSource == UpdateDownloadSource.GitHub;
        SourceMirrorOption.IsChecked = updates.DownloadSource == UpdateDownloadSource.MirrorChyan;
    }

    private async void DownloadSourceOption_Checked(object sender, RoutedEventArgs e)
    {
        if (restoringUpdates || !IsLoaded) return;
        var source = ReferenceEquals(sender, SourceMirrorOption) ? UpdateDownloadSource.MirrorChyan : UpdateDownloadSource.GitHub;
        if (source == updates.DownloadSource) return;
        await updates.SelectDownloadSourceAsync(source);
        RenderUpdates();
    }

    private async void SwitchDownloadSource_Click(object sender, RoutedEventArgs e)
    {
        await updates.SwitchToGitHubAsync();
        RenderUpdates();
    }

    /// <summary>
    /// Renders the download-source chips from the last probe. A chip has three states, which is why a probe's
    /// reachability is nullable: reachable, not reachable, and "the question does not apply yet" - a mirror that
    /// answers but has no CDK configured is neither a success nor a failure. The chip of the source in use is
    /// outlined, because which one is selected is a different question from whether it answers.
    /// </summary>
    private void RenderConnectivity()
    {
        var probes = updates.Connectivity;
        RenderProbe(probes.FirstOrDefault(probe => probe.Name == "GitHub"), GitHubSourceChip, GitHubSourceMark, GitHubSourceStatus, !updates.UsesMirror);
        RenderProbe(probes.FirstOrDefault(probe => probe.Name == "Mirror酱"), MirrorSourceChip, MirrorSourceMark, MirrorSourceStatus, updates.UsesMirror);
        RefreshConnectivityButton.IsEnabled = !updates.ProbingConnectivity;
        ConnectivitySummary.Text = updates.ProbingConnectivity ? "2つのダウンロード元に接続できるかテスト中…"
            : updates.ConnectivityCheckedAt is { } at
                ? $"接続チェック：{at:HH:mm:ss}　·　接続のみテストし、内容はダウンロードしません"
                : "右側の更新ボタンをクリックすると、2つのダウンロード元に接続できるかテストできます。何もダウンロードされません。";
    }

    private void RenderProbe(SourceProbe? probe, Border chip, FontIcon mark, TextBlock status, bool inUse)
    {
        chip.BorderBrush = ThemedBrush(inUse ? "IMaoAccentBrush" : "IMaoBorderBrush");
        if (probe is null)
        {
            mark.Visibility = Visibility.Collapsed;
            ApplyChipStatus(status, "未検出", "IMaoSecondaryTextBrush");
            ToolTipService.SetToolTip(chip, (inUse ? "現在のダウンロード元です。" : "") + "まだ検出していません。");
            return;
        }
        if (probe.Reachable is not bool reachable)
        {
            mark.Visibility = Visibility.Collapsed;
            ApplyChipStatus(status, "CDK未入力", "IMaoSecondaryTextBrush");
        }
        else
        {
            mark.Visibility = Visibility.Visible;
            mark.Glyph = reachable ? "\uE73E" : "\uE711";
            mark.Foreground = ThemedBrush(reachable ? "IMaoSuccessBrush" : "IMaoDangerBrush");
            ApplyChipStatus(status, reachable ? "使用可能" : "接続できません", reachable ? "IMaoSuccessBrush" : "IMaoDangerBrush");
        }
        ToolTipService.SetToolTip(chip, (inUse ? "現在のダウンロード元です。" : "") + probe.Detail);
    }

    private static void ApplyChipStatus(TextBlock status, string text, string brushKey)
    {
        status.Text = text;
        status.Foreground = ThemedBrush(brushKey);
    }

    private static Brush ThemedBrush(string key) => (Brush)Application.Current.Resources[key];

    private async void RefreshConnectivity_Click(object sender, RoutedEventArgs e)
    {
        await updates.RefreshConnectivityAsync();
        RenderUpdates();
    }

    private void SaveCdk_Click(object sender, RoutedEventArgs e)
    {
        updates.SaveCdk(MirrorChyanCdkBox.Password);
        // The value lives in the encrypted store now; keeping a copy in a control would only be one more place
        // it could end up in a screenshot or a crash dump.
        MirrorChyanCdkBox.Password = string.Empty;
        RenderUpdates();
        // The Mirror酱 chip is about whether that service can serve *this* installation, so a new key changes
        // the answer and the row is re-probed rather than left showing the old one.
        _ = updates.RefreshConnectivityAsync();
    }

    private void ClearCdk_Click(object sender, RoutedEventArgs e)
    {
        updates.ClearCdk();
        MirrorChyanCdkBox.Password = string.Empty;
        RenderUpdates();
        _ = updates.RefreshConnectivityAsync();
    }

    private void OpenMirrorChyan_Click(object sender, RoutedEventArgs e) => updates.OpenMirrorPage();
    private async void RestartProgram_Click(object sender, RoutedEventArgs e) => await updates.RestartProgramAsync();
    private async void RollbackProgram_Click(object sender, RoutedEventArgs e) => await updates.RollbackProgramAsync();
    private void CancelUpdate_Click(object sender, RoutedEventArgs e) => updates.Cancel();

    private GamepadButtonLayout displayedGamepadLayout;
    private void Gamepad_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        GamepadStatus.Text = gamepad.StatusMessage;
        if (displayedGamepadLayout != gamepad.ButtonLayout && !savingGamepad) RestoreGamepad();
    }

    private void RefreshGamepads_Click(object sender, RoutedEventArgs e) => RestoreGamepad();
    private async void GamepadLayout_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (IsLoaded && !restoringGamepad && GamepadLayout.SelectedIndex >= 0) await SaveGamepadAsync(); }

    private void RestoreGamepad()
    {
        restoringGamepad = true;
        try
        {
            GamepadEnabled.IsOn = coreHost.Configuration.GamepadEnabled;
            var devices = gamepad.GetDevices();
            GamepadDevice.Items.Clear();
            GamepadDevice.Items.Add(new ComboBoxItem { Content = "自動選択（XInputを優先、次にネイティブPS）", Tag = "" });
            for (int index = 0; index < 4; index++)
                GamepadDevice.Items.Add(new ComboBoxItem { Content = devices.FirstOrDefault(d => d.Handle == index)?.Name ?? $"Xbox / XInput {index + 1}（未接続）", Tag = "" });
            foreach (var device in devices.Where(d => d.Handle >= 4))
                GamepadDevice.Items.Add(new ComboBoxItem { Content = device.Name, Tag = device.Id });
            string selectedId = coreHost.Configuration.GamepadDeviceId;
            if (selectedId.Length > 0 && !devices.Any(d => d.Id == selectedId))
                GamepadDevice.Items.Add(new ComboBoxItem { Content = "選択済みのPSコントローラー（未接続）", Tag = selectedId });
            GamepadDevice.SelectedIndex = selectedId.Length == 0 ? coreHost.Configuration.GamepadControllerIndex + 1 :
                Enumerable.Range(5, GamepadDevice.Items.Count - 5).First(i => (string)((ComboBoxItem)GamepadDevice.Items[i]).Tag == selectedId);
            GamepadLayout.SelectedIndex = (int)coreHost.Configuration.GamepadButtonLayout;
            GamepadInstructions.Text = "全体マップ：LBをタップでマップツールパネル、RBで地点アシスタントを開きます。左スティックまたは方向キーで選択、Aで決定、Bで1階層戻り、最上位ではゲームに戻ります。" +
                "ゲームの白いカーソル円をマーカーに合わせてRBを押すと、円内の地点が優先表示されます。Aで詳細表示、Aを0.6秒長押しで選択地点を完了。重なった地点が複数ある場合は先に1つ選んでください。" +
                "範囲選択または投げ縄選択を選んだ後、左スティックでカーソルを移動し、Aを押したままドラッグ、Aを離すと選択が完了してツールバーに戻ります。\n" +
                "フィールド：先にLB、次にBで近くの地点を完了。先にLB、次にXで近くのガイドを開きます。すべて離した後に1回実行されます。完了候補が複数ある場合は常に先に選択し、Aは選択した地点のみ完了します。" +
                "ガイドでは、現在のフィルター内にある近くの未完了地点のみを調べます。独立ガイド内では LB/RB で画像を切り替え、右スティックでスクロール、X で画像を拡大、B でゲームのフォーカスに戻ります。A を0.6秒長押しすると現在の地点を完了し、Y を長押しすると現在の目標をスキップし、LS でゲームとガイドのフォーカスを切り替えます。アシスタント詳細では B で一覧に戻ります。フィルター検索の文字入力にはキーボードを使用します。";
            GamepadInstructions.Text = gamepad.FormatButtons(GamepadInstructions.Text);
            displayedGamepadLayout = gamepad.ButtonLayout;
            GamepadStatus.Text = gamepad.StatusMessage;
        }
        finally { restoringGamepad = false; }
    }

    private async void GamepadEnabled_Toggled(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && !restoringGamepad) await SaveGamepadAsync();
    }

    private async void GamepadDevice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded && !restoringGamepad && GamepadDevice.SelectedIndex >= 0) await SaveGamepadAsync();
    }

    private async Task SaveGamepadAsync()
    {
        if (savingGamepad) return;
        savingGamepad = true; GamepadEnabled.IsEnabled = GamepadDevice.IsEnabled = GamepadLayout.IsEnabled = false;
        gamepad.SetConfigurationPending(true);
        try
        {
            bool requestedEnabled = GamepadEnabled.IsOn;
            int requestedDevice = GamepadDevice.SelectedIndex < 5 ? GamepadDevice.SelectedIndex - 1 : -1;
            string requestedId = (GamepadDevice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            var requestedLayout = (GamepadButtonLayout)Math.Max(0, GamepadLayout.SelectedIndex);
            bool ok = await coreHost.ConfigureAsync(gamepadEnabled: requestedEnabled,
                gamepadControllerIndex: requestedDevice, gamepadDeviceId: requestedId, gamepadButtonLayout: requestedLayout);
            bool saved = coreHost.Configuration.GamepadEnabled == requestedEnabled &&
                coreHost.Configuration.GamepadControllerIndex == requestedDevice &&
                coreHost.Configuration.GamepadDeviceId == requestedId && coreHost.Configuration.GamepadButtonLayout == requestedLayout;
            GamepadMessage.Severity = ok ? InfoBarSeverity.Success : InfoBarSeverity.Warning;
            GamepadMessage.Message = ok ? "コントローラー設定を保存しました。ゲームの大地図を開くと試せます。" :
                saved ? "設定を保存しました。コアの接続状態は概要をご確認ください。" : "コントローラー設定を保存できませんでした：" + coreHost.LastFault;
            GamepadMessage.IsOpen = true;
        }
        catch (Exception ex)
        { GamepadMessage.Severity = InfoBarSeverity.Error; GamepadMessage.Message = ex.Message; GamepadMessage.IsOpen = true; }
        finally { gamepad.SetConfigurationPending(false); savingGamepad = false; GamepadEnabled.IsEnabled = GamepadDevice.IsEnabled = GamepadLayout.IsEnabled = true; RestoreGamepad(); }
    }

    private void RestoreBindings()
    {
        var configuration = coreHost.Configuration;
        NearestCompletionKey.SelectedIndex = Array.IndexOf(SupportedKeys, configuration.NearestCompletionKey);
        ManualRouteKey.SelectedIndex = Array.IndexOf(SupportedKeys, configuration.ManualRouteKey);
        CurrentTargetGuideKey.SelectedIndex = Array.IndexOf(SupportedKeys, configuration.CurrentTargetGuideKey);
        GuideSkipKey.SelectedIndex = Array.IndexOf(SupportedKeys, configuration.GuideSkipKey);
        GuidePreviousImageKey.SelectedIndex = Array.IndexOf(SupportedKeys, configuration.GuidePreviousImageKey);
        GuideNextImageKey.SelectedIndex = Array.IndexOf(SupportedKeys, configuration.GuideNextImageKey);
        ToggleEnabledKey.SelectedIndex = Array.IndexOf(SupportedKeys, configuration.ToggleEnabledKey);
        RenderBindings();
        RestoreGamepad();
    }

    private void RenderBindings()
    {
        var configuration = coreHost.Configuration;
        CurrentBindings.Text = $"保存済みの割り当て：地点の完了 {RuntimeConfiguration.HotkeyName(configuration.NearestCompletionKey)}；" +
            $"手描き端点 {RuntimeConfiguration.HotkeyName(configuration.ManualRouteKey)}；ガイドフローティング表示の切り替え {RuntimeConfiguration.HotkeyName(configuration.CurrentTargetGuideKey)}；" +
            $"攻略内での長押しスキップ {RuntimeConfiguration.HotkeyName(configuration.GuideSkipKey)}；" +
            $"ガイド前の画像 {RuntimeConfiguration.HotkeyName(configuration.GuidePreviousImageKey)}；次の画像 {RuntimeConfiguration.HotkeyName(configuration.GuideNextImageKey)}；" +
            gamepad.FormatButtons($"探索の開始/停止 {RuntimeConfiguration.HotkeyName(configuration.ToggleEnabledKey)}（コントローラー：LB+Start）。");

    }

    private async void SaveShortcuts_Click(object sender, RoutedEventArgs e)
    {
        if (NearestCompletionKey.SelectedIndex >= 0 && ManualRouteKey.SelectedIndex >= 0 && CurrentTargetGuideKey.SelectedIndex >= 0 &&
            GuideSkipKey.SelectedIndex >= 0 &&
            GuidePreviousImageKey.SelectedIndex >= 0 && GuideNextImageKey.SelectedIndex >= 0 && ToggleEnabledKey.SelectedIndex >= 0)
            await SaveBindingsAsync(SupportedKeys[NearestCompletionKey.SelectedIndex], SupportedKeys[ManualRouteKey.SelectedIndex],
                SupportedKeys[CurrentTargetGuideKey.SelectedIndex], SupportedKeys[GuideSkipKey.SelectedIndex],
                SupportedKeys[GuidePreviousImageKey.SelectedIndex],
                SupportedKeys[GuideNextImageKey.SelectedIndex], SupportedKeys[ToggleEnabledKey.SelectedIndex]);
    }

    private async void ResetShortcuts_Click(object sender, RoutedEventArgs e)
    {
        var defaults = new RuntimeConfiguration();
        await SaveBindingsAsync(defaults.NearestCompletionKey, defaults.ManualRouteKey, defaults.CurrentTargetGuideKey,
            defaults.GuideSkipKey, defaults.GuidePreviousImageKey, defaults.GuideNextImageKey, defaults.ToggleEnabledKey);
    }

    private async Task SaveBindingsAsync(int nearest, int manual, int guide, int guideSkip, int previousImage, int nextImage, int toggleEnabled)
    {
        if (saving) return;
        saving = true;
        SaveShortcuts.IsEnabled = ResetShortcuts.IsEnabled = false;
        try
        {
            bool accepted = await coreHost.ConfigureAsync(nearestCompletionKey: nearest, manualRouteKey: manual, currentTargetGuideKey: guide,
                guideSkipKey: guideSkip,
                guidePreviousImageKey: previousImage, guideNextImageKey: nextImage, toggleEnabledKey: toggleEnabled);
            ShortcutMessage.Severity = accepted ? InfoBarSeverity.Success : InfoBarSeverity.Error;
            ShortcutMessage.Message = accepted ? "ショートカットを保存して適用しました。再起動後も復元されます。" :
                (string.IsNullOrWhiteSpace(coreHost.LastFault) ? "ショートカットを適用できませんでした。コアの接続状態を確認してください。" : coreHost.LastFault);
            ShortcutMessage.IsOpen = true;
            RestoreBindings();
        }
        catch (Exception exception)
        {
            ShortcutMessage.Severity = InfoBarSeverity.Error;
            ShortcutMessage.Message = "ショートカットキーの保存に失敗しました：" + exception.Message;
            ShortcutMessage.IsOpen = true;
        }
        finally { saving = false; SaveShortcuts.IsEnabled = ResetShortcuts.IsEnabled = true; }
    }

    private void OpenFunctions_Click(object sender, RoutedEventArgs e) =>
        App.GetService<INavigationService>().NavigateTo(typeof(FunctionViewModel).FullName!);

    private void RestoreRuntime()
    {
        RestoreOverlayScales();
        restoringRuntime = true;
        ComboBox_OcrProfile.SelectedIndex = coreHost.Configuration.OcrProfile;
        OcrBackendState.Text = coreHost.Status.OcrBackend?.DisplayText ?? "座標認識：初期化待ち";
        var value = coreHost.Configuration;
        ComboBox_CaptureMethod.SelectedIndex = value.CaptureWay;
        ComboBox_CaptureMethod.IsEnabled = !coreHost.Status.IsRunning;
        ComboBox_PresentMethod.SelectedIndex = value.OverlayPresentMode;
        // Like the capture method, this is read when an overlay session starts, so it only makes sense
        // to change it while nothing is running.
        ComboBox_PresentMethod.IsEnabled = !coreHost.Status.IsRunning;
        ComboBox_PerformanceProfile.SelectedIndex = value.PerformanceProfile;
        PerformanceProfileSummary.Text = value.DescribePerformanceProfile();
        CustomPacingPanel.Visibility = value.PerformanceProfile == 2 ? Visibility.Visible : Visibility.Collapsed;
        CaptureMaxFpsBox.Value = value.CaptureMaxFps;
        UpdateMinMapItemDataCycle.Value = value.MinMapUpdateCycle;
        UpdateMapItemDataCycle.Value = value.MapUpdateCycle;
        OcrUpdateCycleBox.Value = value.OcrUpdateCycle;
        Setting_MinMapShowItem.IsOn = value.MinMapEnabled;
        Setting_MapShowItem.IsOn = value.MapEnabled;
        Setting_SetVisibleSavedPoints.IsOn = value.SavedPointsEnabled;
        ToggleSwitch_StatusBar.IsOn = value.StatusBarEnabled;
        ToggleSwitch_MapStatusBar.IsOn = value.MapStatusBarEnabled;
        ToggleSwitch_StatusBall.IsOn = value.StatusBallEnabled;
        AutomaticReplan.IsOn = value.AutoReplanEnabled;
        CompletionRangePixels.Value = value.CompletionRangePixels;
        GuideRangePixels.Value = value.GuideRangePixels;
        FarmRangePixels.Value = value.FarmRangePixels;
        MarkerMergeOverlapPercent.Value = value.MarkerMergeOverlapPercent;
        restoringRuntime = false;
    }
    private void OcrProfile_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (restoringRuntime || !IsLoaded || ComboBox_OcrProfile.SelectedIndex < 0) return;
        bool saved = coreHost.SaveOcrProfile(ComboBox_OcrProfile.SelectedIndex);
        OcrPerformanceMessage.Severity = saved ? InfoBarSeverity.Informational : InfoBarSeverity.Error;
        OcrPerformanceMessage.Message = saved ? "保存しました。トレイから完全に終了し、ソフトウェアを開き直すと有効になります。" : coreHost.LastFault;
        OcrPerformanceMessage.IsOpen = true;
        RestoreRuntime();
    }

    private async Task SaveRuntimeAsync(Func<Task<bool>> update)
    {
        if (restoringRuntime || savingRuntime || !IsLoaded) return;
        savingRuntime = true; RuntimeSettings.IsEnabled = false;
        try
        {
            bool applied = await update();
            RuntimeMessage.Severity = applied ? InfoBarSeverity.Success : InfoBarSeverity.Warning;
            RuntimeMessage.Message = applied ? "設定を保存して適用しました。" : "設定状態：" + coreHost.LastFault;
            RuntimeMessage.IsOpen = !applied;
        }
        catch (Exception error) { RuntimeMessage.Message = error.Message; RuntimeMessage.Severity = InfoBarSeverity.Error; RuntimeMessage.IsOpen = true; }
        finally { savingRuntime = false; RuntimeSettings.IsEnabled = true; RestoreRuntime(); }
    }
    private async void CaptureMethod_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (ComboBox_CaptureMethod.SelectedIndex >= 0) await SaveRuntimeAsync(() => coreHost.ConfigureAsync(captureWay: ComboBox_CaptureMethod.SelectedIndex)); }
    private async void PresentMethod_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (ComboBox_PresentMethod.SelectedIndex >= 0) await SaveRuntimeAsync(() => coreHost.ConfigureAsync(overlayPresentMode: ComboBox_PresentMethod.SelectedIndex)); }
    private async void PerformanceProfile_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (ComboBox_PerformanceProfile.SelectedIndex >= 0) await SaveRuntimeAsync(() => coreHost.ConfigureAsync(performanceProfile: ComboBox_PerformanceProfile.SelectedIndex)); }
    private async void CaptureMaxFpsBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    { if (double.IsFinite(e.NewValue) && e.NewValue is >= 5 and <= 60) await SaveRuntimeAsync(() => coreHost.ConfigureAsync(captureMaxFps: (int)e.NewValue)); }
    private async void UpdateMinMapItemDataCycle_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    { if (double.IsFinite(e.NewValue) && e.NewValue is >= 16 and <= 1000) await SaveRuntimeAsync(() => coreHost.ConfigureAsync(minMapUpdateCycle: (int)e.NewValue)); }
    private async void UpdateMapItemDataCycle_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    { if (double.IsFinite(e.NewValue) && e.NewValue is >= 16 and <= 1000) await SaveRuntimeAsync(() => coreHost.ConfigureAsync(mapUpdateCycle: (int)e.NewValue)); }
    private async void OcrUpdateCycleBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    { if (double.IsFinite(e.NewValue) && e.NewValue is >= 50 and <= 1000) await SaveRuntimeAsync(() => coreHost.ConfigureAsync(ocrUpdateCycle: (int)e.NewValue)); }
    private async void CompletionRange_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    { if (double.IsFinite(e.NewValue) && e.NewValue is >= 5 and <= 120) await SaveRangeAsync(() => coreHost.ConfigureAsync(completionRangePixels: (int)e.NewValue)); }
    private async void GuideRange_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    { if (double.IsFinite(e.NewValue) && e.NewValue is >= 5 and <= 120) await SaveRangeAsync(() => coreHost.ConfigureAsync(guideRangePixels: (int)e.NewValue)); }
    private async void FarmRange_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    { if (double.IsFinite(e.NewValue) && e.NewValue is >= 5 and <= 120) await SaveRangeAsync(() => coreHost.ConfigureAsync(farmRangePixels: (int)e.NewValue)); }
    private async void MarkerMergeOverlap_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    { if (double.IsFinite(e.NewValue) && e.NewValue is >= 1 and <= 100) await SaveRangeAsync(() => coreHost.ConfigureAsync(markerMergeOverlapPercent: (int)e.NewValue)); }

    /// <summary>
    /// Saves one trigger range and reports the result in the 操作优化 card. The range is
    /// read by the core the moment the next key press is handled, so there is nothing to
    /// restart; the failure case is a rejected configure, which is worth saying out loud.
    /// </summary>
    private async Task SaveRangeAsync(Func<Task<bool>> update)
    {
        if (restoringRuntime || savingRange || !IsLoaded) return;
        savingRange = true;
        CompletionRangePixels.IsEnabled = GuideRangePixels.IsEnabled = FarmRangePixels.IsEnabled = MarkerMergeOverlapPercent.IsEnabled = false;
        try
        {
            bool applied = await update();
            RangeMessage.Severity = applied ? InfoBarSeverity.Success : InfoBarSeverity.Warning;
            RangeMessage.Message = applied ? "設定を保存しました。すぐに反映されます。" : "設定が適用されていません：" + coreHost.LastFault;
            RangeMessage.IsOpen = !applied;
        }
        catch (Exception error) { RangeMessage.Severity = InfoBarSeverity.Error; RangeMessage.Message = error.Message; RangeMessage.IsOpen = true; }
        finally
        {
            savingRange = false;
            CompletionRangePixels.IsEnabled = GuideRangePixels.IsEnabled = FarmRangePixels.IsEnabled = MarkerMergeOverlapPercent.IsEnabled = true;
            RestoreRuntime();
        }
    }
    private async void ToggleSwitch_MinMapShowItem(object sender, RoutedEventArgs e) => await SaveRuntimeAsync(() => coreHost.ConfigureAsync(minMapEnabled: Setting_MinMapShowItem.IsOn));
    private async void ToggleSwitch_MapShowItem(object sender, RoutedEventArgs e) => await SaveRuntimeAsync(() => coreHost.ConfigureAsync(mapEnabled: Setting_MapShowItem.IsOn));
    private async void ToggleSwitch_SetVisibleSavedPoints(object sender, RoutedEventArgs e) => await SaveRuntimeAsync(() => coreHost.ConfigureAsync(savedPointsEnabled: Setting_SetVisibleSavedPoints.IsOn));
    private async void ToggleSwitch_StatusBar_Toggled(object sender, RoutedEventArgs e) => await SaveRuntimeAsync(() => coreHost.ConfigureAsync(statusBarEnabled: ToggleSwitch_StatusBar.IsOn));
    private async void ToggleSwitch_MapStatusBar_Toggled(object sender, RoutedEventArgs e) => await SaveRuntimeAsync(() => coreHost.ConfigureAsync(mapStatusBarEnabled: ToggleSwitch_MapStatusBar.IsOn));
    private async void ToggleSwitch_StatusBall_Toggled(object sender, RoutedEventArgs e) => await SaveRuntimeAsync(() => coreHost.ConfigureAsync(statusBallEnabled: ToggleSwitch_StatusBall.IsOn));
    private async void AutomaticReplan_Toggled(object sender, RoutedEventArgs e) => await SaveRuntimeAsync(() => coreHost.ConfigureAsync(autoReplanEnabled: AutomaticReplan.IsOn));
    private void OpenPoints_Click(object sender, RoutedEventArgs e) => OpenDirectory(IMao_WinUI.Helpers.UserDataPaths.SavedPoints);

    // ---- 本地点位记录本 --------------------------------------------------------------

    /// <summary>Set while the table is being rebuilt, so filling it cannot look like a player click.</summary>
    private bool renderingLocalAccounts;

    /// <summary>The record book synchronization writes to: the one the map shows, when it is bound.</summary>
    private string CurrentSyncLedger() => coreHost.ActiveLocalAccount is { IsBound: true } active ? active.Id : "";

    private void ShowLocalAccount(InfoBarSeverity severity, string message)
    {
        LocalAccountMessage.Severity = severity;
        LocalAccountMessage.Message = message;
        LocalAccountMessage.IsOpen = true;
        IMao_WinUI.Helpers.AppToast.Show(message, severity);
    }

    private void RefreshLedgerSurfaces()
    {
        RenderLocalAccounts();
        RenderSyncLedger();
    }

    /// <summary>
    /// One table for every record book: the radio in the first column picks the one the map
    /// shows, and the three buttons add, edit and remove. What the code needs — the id as a
    /// file name, the binding, the progress, when it was last used — is a column instead of a
    /// paragraph.
    /// </summary>
    private void RenderLocalAccounts()
    {
        renderingLocalAccounts = true;
        try
        {
            LocalAccountGrid.Children.Clear();
            LocalAccountGrid.ColumnDefinitions.Clear();
            LocalAccountGrid.RowDefinitions.Clear();
            var catalog = coreHost.LedgerCatalog;
            if (catalog is null)
            {
                AddLocalAccountRow(new TextBlock { Text = "記録帳リストは使用できません。" });
                return;
            }
            LocalAccountImportButton.Visibility = File.Exists(Path.Combine(UserDataPaths.SavedPoints, "account_1.json"))
                ? Visibility.Visible : Visibility.Collapsed;
            foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
                LocalAccountGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            var headers = new[] { "", "名前", "Kuro ID", "完了済み" };
            AddLocalAccountRow(headers
                .Select(text => (FrameworkElement)new TextBlock
                {
                    Text = text, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
                }).ToArray());
            string activeId = catalog.ActiveId;
            foreach (var account in catalog.Accounts)
            {
                var (completed, _, _) = catalog.Describe(account.Id);
                var pick = new RadioButton
                {
                    GroupName = "LocalRecordBook", Tag = account.Id, IsChecked = account.Id == activeId,
                    MinWidth = 0, Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center
                };
                pick.Checked += LocalAccountPick_Checked;
                AddLocalAccountRow(pick,
                    LocalAccountCell(account.Name, wrap: true),
                    LocalAccountCell(account.IsBound ? account.KuroAccountId : "—"),
                    LocalAccountCell(completed.ToString()));
            }
        }
        finally { renderingLocalAccounts = false; }
    }

    private void AddLocalAccountRow(params FrameworkElement[] cells)
    {
        int row = LocalAccountGrid.RowDefinitions.Count;
        LocalAccountGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int column = 0; column < cells.Length; ++column)
        {
            Grid.SetRow(cells[column], row);
            Grid.SetColumn(cells[column], column);
            LocalAccountGrid.Children.Add(cells[column]);
        }
    }

    private static TextBlock LocalAccountCell(string text, bool wrap = false) => new()
    {
        Text = text,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        VerticalAlignment = VerticalAlignment.Center
    };

    private void RenderSyncLedger()
    {
        var active = coreHost.ActiveLocalAccount;
        if (active is null)
        {
            KuroSyncLedger.Text = "利用可能なローカルの地点記録帳がありません。";
            KuroSyncPreviewButton.IsEnabled = false;
            return;
        }
        if (!active.IsBound)
        {
            KuroSyncLedger.Text = $"現在の記録帳：{active.Name}。まだKuroBBSアカウントが紐付けられていないため同期できません。" +
                "上の表で「変更」をクリックし、ブラウザ拡張機能に表示されるアカウントを「KuroBBS アカウント連携」に入力してください。";
            KuroSyncPreviewButton.IsEnabled = false;
            return;
        }
        // Typing the account in by hand is the only way a record book gets bound, so whether
        // this machine actually holds that account's credential is said here rather than left
        // to a failed preview that would send the player back to reconnect a working extension.
        var status = kuroSync.DescribeCredential(active.Id);
        KuroSyncLedger.Text = $"現在の記録帳：{active.Name}。KuroBBSアカウント {active.KuroAccountId} に紐付け済み；" +
            "プレビューと適用はこの記録帳にのみ作用します。" + status.Message;
        KuroSyncPreviewButton.IsEnabled = true;
    }

    /// <summary>
    /// Asks before pointing a record book at another account. Rebinding is allowed — an account id
    /// is typed by hand and typos happen — but it also drops this record book's cloud baseline, and
    /// that must not happen by accident.
    /// <para>
    /// The wording deliberately stops there. Naming the baseline ("this book remembers which points
    /// the cloud had") reads, to a player, like a warning that their KuroBbs progress — or, if the
    /// old id belongs to somebody else, <em>that</em> account's progress — is about to be deleted. It is
    /// not: only a local comparison baseline is dropped, no cloud data is touched, and every local
    /// completion survives. Nothing a player has to act on depends on knowing that, so the dialog
    /// says what the player needs and no more. See Docs/LocalAccounts_20260926.md section 8.1.
    /// </para>
    /// </summary>
    private async Task<bool> ConfirmRebindAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "KuroBBSアカウントを変更",
            Content = "この記録帳に紐付けられたKuroBBSアカウントを変更しますか？記録帳の既存の地点データに影響はありません。",
            PrimaryButtonText = "変更",
            CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    /// <summary>
    /// Drops the cloud baseline of a record book, one region at a time. With no baseline every
    /// region takes the "establishing" path on the next sync, which keeps every local completion
    /// and simply queues it for the new account instead of reading its absence as a withdrawal.
    /// </summary>
    private async Task<string> ResetSyncBaselineAsync(string id)
    {
        var catalog = coreHost.LedgerCatalog;
        if (catalog is null) return "";
        var states = catalog.SyncStateIds(id);
        if (states.Count == 0) return "";
        int reset = 0;
        try
        {
            foreach (int stateId in states)
            {
                await coreHost.ExecuteMarkerAsync("markerSetSyncState",
                    new { profileId = id, stateId, initialized = false, enabled = false });
                ++reset;
            }
        }
        catch (Exception error)
        {
            return $"クラウドの基準は {reset}/{states.Count} エリアのみリセットされました（{error.Message}）。もう一度「変更」をクリックして保存すると続行できます。";
        }
        return $"{reset} エリアのクラウド基準をリセットしました。次回同期時に新しいアカウントで再構築されます。";
    }

    /// <summary>Picking a row switches the record book the map shows. Nothing else ever does.</summary>
    private async void LocalAccountPick_Checked(object sender, RoutedEventArgs e)
    {
        if (renderingLocalAccounts || sender is not RadioButton { Tag: string id } || id.Length == 0) return;
        if (coreHost.ActiveLocalAccount?.Id == id) return;
        try
        {
            await coreHost.ExecuteMarkerAsync("markerSelectProfile", new { profileId = id });
            kuroSyncComparison = null;
            RefreshLedgerSurfaces();
            ShowLocalAccount(InfoBarSeverity.Success, $"記録帳「{coreHost.ActiveLocalAccount?.Name}」に切り替えました。マップには今後その記録が表示されます。");
        }
        catch (Exception error) { ShowLocalAccount(InfoBarSeverity.Error, error.Message); }
    }

    private async void LocalAccountCreate_Click(object sender, RoutedEventArgs e)
    {
        var catalog = coreHost.LedgerCatalog;
        if (catalog is null) return;
        if (await AskLocalAccountAsync("記録帳を追加", "", "", "追加") is not { } answer) return;
        if (!catalog.TryCreate(answer.Name, answer.Binding, out var created, out string error) || created is null)
        {
            ShowLocalAccount(InfoBarSeverity.Warning, error);
            return;
        }
        try { await coreHost.ExecuteMarkerAsync("markerSelectProfile", new { profileId = created.Id }); }
        catch (Exception failure) { ShowLocalAccount(InfoBarSeverity.Error, failure.Message); }
        RefreshLedgerSurfaces();
        var createdStatus = created.IsBound ? kuroSync.DescribeCredential(created.Id) : null;
        ShowLocalAccount(createdStatus is { Usable: false } ? InfoBarSeverity.Warning : InfoBarSeverity.Success,
            $"記録帳「{created.Name}」を追加して切り替えました。現在は空です。すぐにマークを始めるか、旧記録をインポートできます。" +
            (createdStatus?.Message ?? ""));
    }

    private async void LocalAccountEdit_Click(object sender, RoutedEventArgs e)
    {
        var catalog = coreHost.LedgerCatalog;
        var active = catalog?.Active;
        if (catalog is null || active is null) return;
        if (await AskLocalAccountAsync("記録帳を変更", active.Name, active.KuroAccountId, "保存") is not { } answer) return;
        string previousBinding = active.KuroAccountId;
        string nextBinding = answer.Binding;
        // Only a value that can actually be an account is worth confirming: an unusable one is
        // refused by TryBind below with its own message, and asking first would describe a change
        // that then never happens (a player who copied "kuro_10383865" out of the popup saw exactly
        // that).
        bool rebinding = previousBinding.Length > 0 && nextBinding != previousBinding &&
            LocalAccountCatalog.IsValidKuroAccount(nextBinding);
        if (rebinding && !await ConfirmRebindAsync()) return;
        if (!catalog.TryBind(active.Id, nextBinding, out string error)) { ShowLocalAccount(InfoBarSeverity.Warning, error); return; }
        if (!catalog.TryRename(active.Id, answer.Name, out error))
        {
            catalog.TryBind(active.Id, previousBinding, out _);
            ShowLocalAccount(InfoBarSeverity.Warning, error);
            return;
        }
        // Only after the binding actually changed: resetting the baseline of a record book the
        // player renamed (or whose second edit failed) would throw away a baseline for nothing.
        string reset = rebinding ? await ResetSyncBaselineAsync(active.Id) : "";
        RefreshLedgerSurfaces();
        var status = kuroSync.DescribeCredential(active.Id);
        ShowLocalAccount(status.Usable ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
            $"記録帳“{answer.Name}”を保存しました。ファイル名は変わらず、地点記録とルートに影響はありません。" + reset);
    }

    /// <summary>One dialog for adding and editing, so the two cannot drift apart.</summary>
    private async Task<(string Name, string Binding)?> AskLocalAccountAsync(string title, string name, string binding, string accept)
    {
        var nameBox = new TextBox { Header = "名前", Text = name, PlaceholderText = "例：サブアカウント" };
        var bindingBox = new TextBox { Header = "KuroBBSアカウントを紐付け（空欄可）", Text = binding, PlaceholderText = "例 10383865" };
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(nameBox);
        content.Children.Add(bindingBox);
        content.Children.Add(new TextBlock
        {
            Text = "拡張機能に表示されるアカウント ID（数字のみ）を入力してください。KuroBBS アカウント1つにつき連携できる記録帳は1つまでです。",
            TextWrapping = TextWrapping.Wrap
        });
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = accept,
            CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;
        return (nameBox.Text, LocalAccountCatalog.NormalizeKuroAccount(bindingBox.Text));
    }

    private async void LocalAccountDelete_Click(object sender, RoutedEventArgs e)
    {
        var catalog = coreHost.LedgerCatalog;
        var active = catalog?.Active;
        if (catalog is null || active is null) return;
        var dialog = new ContentDialog
        {
            Title = "記録帳を削除",
            Content = $"記録帳“{active.Name}”の地点記録とルートは SavedPoints\\deleted に移動して保持されます。いつでも手動で取り戻せます。" +
                "KuroBBSの認証情報はアカウントに属し、記録帳には付きません（削除する場合は「KuroBBS接続を解除」を使用してください）。その後マップは別の記録帳に切り替わります。",
            PrimaryButtonText = "削除",
            CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        if (!catalog.TryDelete(active.Id, out string error, out string archive))
        { ShowLocalAccount(InfoBarSeverity.Warning, error); return; }
        var next = catalog.Active;
        try { await coreHost.ExecuteMarkerAsync("markerSelectProfile", new { profileId = next.Id }); }
        catch (Exception failure) { ShowLocalAccount(InfoBarSeverity.Error, failure.Message); }
        RefreshLedgerSurfaces();
        string parked = archive.Length > 0 ? archive : "地点記録とルートは SavedPoints\\deleted に移動して保持されています。いつでも手動で戻せます";
        ShowLocalAccount(InfoBarSeverity.Success, $"記録帳「{active.Name}」を削除しました：{parked}。現在の記録帳は「{next.Name}」です。");
    }

    private async void LocalAccountImport_Click(object sender, RoutedEventArgs e)
    {
        var active = coreHost.ActiveLocalAccount;
        LocalAccountImportButton.IsEnabled = false;
        try
        {
            var data = await coreHost.ImportLegacyPointsAsync();
            int Count(string name) => data.TryGetProperty(name, out var value) && value.TryGetInt32(out int count) ? count : 0;
            int imported = Count("imported"), already = Count("alreadyCompleted"), skipped = Count("skipped");
            RefreshLedgerSurfaces();
            string detail = $"旧地点 {imported} 件を記録帳「{active?.Name}」にインポートしました（{already} 件は既存" +
                (skipped > 0 ? $"、{skipped} 件は利用可能な識別情報がないためスキップされました" : "") + "）。";
            ShowLocalAccount(InfoBarSeverity.Success, imported > 0
                ? detail + (active is { IsBound: true } ? "次回の同期でそれらを KuroBBS に書き戻します。" : "KuroBBSアカウントを紐付けると、同期時にそれらがKuroBBSへ書き戻されます。")
                : detail);
        }
        catch (Exception error) { ShowLocalAccount(InfoBarSeverity.Error, error.Message); }
        finally { LocalAccountImportButton.IsEnabled = true; }
    }

    private void LocalAccountDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        var catalog = coreHost.LedgerCatalog;
        if (catalog is null) return;
        try
        {
            string path = catalog.WriteDiagnostics();
            ShowLocalAccount(InfoBarSeverity.Success,
                $"記録帳の診断結果をエクスポートしました：{path}。各記録帳の地点数、連携、認証情報の状態を一覧し、認証情報そのものは含みません；" +
                "「地点が消えたようだ」といった問題のときは、このファイルをそのまま送れます。");
        }
        catch (Exception error) { ShowLocalAccount(InfoBarSeverity.Error, error.Message); }
    }

    // ---- 库街区点位进度同步 ----------------------------------------------------------

    private async void KuroSyncPreview_Click(object sender, RoutedEventArgs e)
    {
        string profile = CurrentSyncLedger();
        if (profile.Length == 0) { ShowKuroSync(InfoBarSeverity.Warning, "先に現在の記録帳を KuroBBS アカウントと連携してください。同期は現在の記録帳にのみ適用されます。"); return; }
        int stateId = SelectedKuroSyncStateId();
        KuroSyncPreviewButton.IsEnabled = false;
        var progress = CreateSyncProgress();
        KuroSyncComparison? plan = null;
        try
        {
            plan = await kuroSync.PreviewAsync(profile, stateId == 0 ? null : stateId, progress);
            kuroSyncComparison = plan;
            await SaveKuroSyncStateAsync(stateId);
        }
        catch (Exception error)
        {
            kuroSyncComparison = null;
            ShowKuroSync(InfoBarSeverity.Error, error.Message);
            return;
        }
        finally
        {
            KuroSyncPreviewButton.IsEnabled = CurrentSyncLedger().Length > 0;
            HideSyncProgress();
        }

        // 在居中弹窗中展示预览差异，避免拉长右侧设置卡片；用户确认后再执行应用同步
        if (plan is not null && await ShowKuroSyncPreviewDialogAsync(profile, plan))
        {
            await ApplyKuroSyncAsync(profile, plan);
        }
    }

    private async Task ApplyKuroSyncAsync(string profile, KuroSyncComparison comparison)
    {
        KuroSyncPreviewButton.IsEnabled = false;
        var progress = CreateSyncProgress();
        try
        {
            var result = await kuroSync.ApplyAsync(profile, comparison, progress);
            kuroSyncComparison = null;
            kuroAutoSync.NotifyManualSync();
            string pushed = result.Pushed > 0 ? $"ローカルマーカー {result.Pushed} 件を KuroBBS に送信し、" : "ローカルマーカーの送信は不要で、";
            ShowKuroSync(InfoBarSeverity.Success, $"同期が完了しました：{pushed}KuroBBSから {result.Fetched} 件を取得しました。ローカルには未送信が {result.PendingLocal} 件あります。もう一度「同期プレビュー」を押すと最新の差分を確認できます。");
        }
        catch (Exception error)
        {
            ShowKuroSync(InfoBarSeverity.Error, error.Message);
        }
        finally
        {
            KuroSyncPreviewButton.IsEnabled = CurrentSyncLedger().Length > 0;
            HideSyncProgress();
        }
    }

    /// <summary>
    /// The progress bar for a manual pass. This is the one place a player waits a long time — a
    /// record book that has never synchronized writes every pending completion to Kuro one request
    /// at a time — so the bar counts points there and animates while a single cloud read is in
    /// flight. The automatic pass reports through its own status line instead, because it runs
    /// while the player is looking at the map rather than at this page.
    /// </summary>
    private IProgress<KuroSyncProgress> CreateSyncProgress() => new SyncProgressReporter(DispatcherQueue, ApplySyncProgress);

    private void ApplySyncProgress(KuroSyncProgress progress)
    {
        KuroSyncProgressPanel.Visibility = Visibility.Visible;
        KuroSyncProgressBar.IsIndeterminate = progress.IsIndeterminate;
        if (progress.IsIndeterminate)
        {
            KuroSyncProgressText.Text = progress.Stage;
            return;
        }
        KuroSyncProgressBar.Minimum = 0;
        KuroSyncProgressBar.Maximum = progress.Total;
        KuroSyncProgressBar.Value = progress.Done;
        KuroSyncProgressText.Text = $"{progress.Stage}（{progress.Done}/{progress.Total}）";
    }

    private void HideSyncProgress()
    {
        KuroSyncProgressPanel.Visibility = Visibility.Collapsed;
        KuroSyncProgressBar.IsIndeterminate = false;
        KuroSyncProgressBar.Value = 0;
        KuroSyncProgressText.Text = "";
    }

    /// <summary>
    /// Marshals a pass's progress onto the interface thread. A <see cref="Progress{T}"/> would rely
    /// on a captured synchronization context, which is not guaranteed on this thread; the page's
    /// dispatcher is, and the pass reports from whatever thread the store answered on.
    /// </summary>
    private sealed class SyncProgressReporter(DispatcherQueue? queue, Action<KuroSyncProgress> apply) : IProgress<KuroSyncProgress>
    {
        public void Report(KuroSyncProgress value)
        {
            if (queue is null || queue.HasThreadAccess) apply(value);
            else queue.TryEnqueue(() => apply(value));
        }
    }

    private void KuroSyncOpen_Click(object sender, RoutedEventArgs e) => OpenDirectory(IMao_WinUI.Helpers.UserDataPaths.KuroSync);

    private void KuroAutoSync_Changed(object? sender, PropertyChangedEventArgs e)
    {
        // An automatic pass writes to the same profile the preview was taken from,
        // so any cached plan is stale once it reports a result.
        if (e.PropertyName == nameof(KuroAutoSyncService.LastResult)) InvalidateKuroSyncPlan();
        RenderKuroAutoSync();
    }

    private void RenderKuroAutoSync()
    {
        restoringKuroAutoSync = true;
        try { KuroSyncAutoSync.IsOn = kuroAutoSync.IsEnabled; }
        finally { restoringKuroAutoSync = false; }
        KuroAutoSyncStatus.Text = kuroAutoSync.Status;
    }

    private async void KuroSyncAutoSync_Toggled(object sender, RoutedEventArgs e)
    {
        if (restoringKuroAutoSync) return;
        await kuroAutoSync.SetEnabledAsync(KuroSyncAutoSync.IsOn);
        RenderKuroAutoSync();
    }

    private async void KuroSyncDisconnect_Click(object sender, RoutedEventArgs e)
    {
        string profile = CurrentSyncLedger();
        if (profile.Length == 0) { ShowKuroSync(InfoBarSeverity.Warning, "現在の記録帳にはまだKuroBBSアカウントが紐付けられていません。"); return; }
        var dialog = new ContentDialog
        {
            Title = "KuroBBSとの接続を解除",
            Content = $"この端末に保存されたKuroBBS認証情報（アカウント {coreHost.ActiveLocalAccount?.KuroAccountId}）を削除します。" +
                "ローカルの地点進捗、ルート、設定に影響はありません。切断後に再度同期するには、ブラウザ拡張機能で再接続が必要です。",
            PrimaryButtonText = "切断",
            CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        kuroSync.Disconnect(profile);
        ShowKuroSync(InfoBarSeverity.Success, $"記録帳 {profile} のこの端末のKuroBBS認証情報を削除しました。ローカルの進捗は変更されていません。");
        RenderKuroBridgeStatus();
        RefreshLedgerSurfaces();
    }

    private void KuroBridgeRegister_Click(object sender, RoutedEventArgs e)
    {
        var status = KuroBridgeRegistration.EnsureRegistered();
        KuroBridgeStatus.Text = status.Detail;
    }

    private void RenderKuroBridgeStatus() => KuroBridgeStatus.Text = KuroBridgeRegistration.Inspect().Detail;
    private void KuroSyncState_SelectionChanged(object sender, SelectionChangedEventArgs e) => InvalidateKuroSyncPlan();

    private void InvalidateKuroSyncPlan()
    {
        if (restoringKuroSync) return;
        kuroSyncComparison = null;
    }

    private void ShowKuroSync(InfoBarSeverity severity, string message)
    {
        KuroSyncMessage.Severity = severity;
        KuroSyncMessage.Message = message;
        KuroSyncMessage.Visibility = Visibility.Collapsed;
        KuroSyncMessage.IsOpen = false;
        IMao_WinUI.Helpers.AppToast.Show(message, severity);
    }

    private int SelectedKuroSyncStateId() =>
        KuroSyncState.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int stateId) ? stateId : 0;

    private async Task RestoreKuroSyncAsync()
    {
        restoringKuroSync = true;
        try
        {
            RenderSyncLedger();
            kuroSyncShowSynced = await kuroSettings.ReadSettingAsync<bool?>(KuroSyncShowSyncedKey) ?? false;
            kuroSyncShowAll = await kuroSettings.ReadSettingAsync<bool?>(KuroSyncShowAllKey) ?? false;
            int saved = await kuroSettings.ReadSettingAsync<int?>(KuroSyncStateKey) ?? 0;
            string error = await LoadKuroSyncStatesAsync(saved);
            if (error.Length > 0) ShowKuroSync(InfoBarSeverity.Warning, $"現在KuroBBSのエリアリストを読み取れません：{error}");
            RenderKuroBridgeStatus();
        }
        catch (Exception) { }
        finally { restoringKuroSync = false; }
    }

    /// <summary>同步目标以当前记录本为准，此处仅持久化视图筛选偏好。</summary>
    private async Task SaveKuroSyncStateAsync(int stateId)
    {
        await kuroSettings.SaveSettingAsync(KuroSyncStateKey, stateId);
        await kuroSettings.SaveSettingAsync(KuroSyncShowSyncedKey, kuroSyncShowSynced);
        await kuroSettings.SaveSettingAsync(KuroSyncShowAllKey, kuroSyncShowAll);
    }

    /// <summary>The region list comes from the published map states, so it cannot drift from upstream.</summary>
    private async Task<string> LoadKuroSyncStatesAsync(int selectedTag)
    {
        var items = new List<ComboBoxItem> { new() { Content = "全エリア", Tag = 0 } };
        string error = "";
        try
        {
            foreach (var region in await kuroSync.GetStatesAsync())
                items.Add(new ComboBoxItem { Content = $"{region.Name}（{region.StateId}）", Tag = region.StateId });
        }
        catch (Exception exception) { error = exception.Message; }
        KuroSyncState.ItemsSource = items;
        KuroSyncState.SelectedItem = items.FirstOrDefault(item => (int)(item.Tag ?? 0) == selectedTag) ?? items[0];
        return error;
    }

    /// <summary>
    /// 以与 IMao 深海夜空暖金主题完全统一的居中弹窗展示库街区点位预览差异。
    /// 返回 true 表示用户点击了「应用同步」。
    /// </summary>
    private async Task<bool> ShowKuroSyncPreviewDialogAsync(string profile, KuroSyncComparison comparison)
    {
        static Brush GetBrush(string key, Windows.UI.Color fallback) =>
            Application.Current.Resources.TryGetValue(key, out var v) && v is Brush b ? b : new SolidColorBrush(fallback);

        var surfaceBrush = GetBrush("IMaoSurfaceBrush", Windows.UI.Color.FromArgb(255, 17, 23, 34));
        var raisedBrush = GetBrush("IMaoRaisedSurfaceBrush", Windows.UI.Color.FromArgb(255, 23, 31, 46));
        var deepInsetBrush = GetBrush("IMaoDeepInsetBrush", Windows.UI.Color.FromArgb(255, 11, 15, 23));
        var borderBrush = GetBrush("IMaoBorderBrush", Windows.UI.Color.FromArgb(255, 34, 44, 60));
        var borderStrongBrush = GetBrush("IMaoBorderStrongBrush", Windows.UI.Color.FromArgb(255, 48, 64, 82));
        var accentBrush = GetBrush("IMaoAccentBrush", Windows.UI.Color.FromArgb(255, 229, 193, 123));
        var accentSoftBrush = GetBrush("IMaoAccentSoftBrush", Windows.UI.Color.FromArgb(31, 229, 193, 123));
        var accentBorderBrush = GetBrush("IMaoAccentBorderBrush", Windows.UI.Color.FromArgb(68, 229, 193, 123));
        var cyanBrush = GetBrush("IMaoCyanBrush", Windows.UI.Color.FromArgb(255, 86, 212, 200));
        var successBrush = GetBrush("IMaoSuccessBrush", Windows.UI.Color.FromArgb(255, 76, 201, 155));
        var warningBrush = GetBrush("IMaoWarningBrush", Windows.UI.Color.FromArgb(255, 234, 179, 84));
        var dangerBrush = GetBrush("IMaoDangerBrush", Windows.UI.Color.FromArgb(255, 238, 107, 107));
        var textBrush = GetBrush("IMaoTextBrush", Windows.UI.Color.FromArgb(255, 242, 239, 233));
        var secondaryBrush = GetBrush("IMaoSecondaryTextBrush", Windows.UI.Color.FromArgb(255, 154, 166, 184));
        var mutedBrush = GetBrush("IMaoMutedTextBrush", Windows.UI.Color.FromArgb(255, 104, 117, 136));
        var toggleStyle = Application.Current.Resources.TryGetValue("IMaoCompactToggleStyle", out var ts) && ts is Style compact ? compact : null;

        // 1. 顶部自定义标题栏：标题 + 记录本名称 + 右侧状态胶囊
        var titleGrid = new Grid { ColumnSpacing = 12 };
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        titleLeft.Children.Add(new TextBlock
        {
            Text = "KuroBBS 同期プレビュー",
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = textBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        titleLeft.Children.Add(new Border
        {
            Background = raisedBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 2, 8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = coreHost.ActiveLocalAccount?.Name ?? profile,
                FontSize = 12,
                Foreground = secondaryBrush
            }
        });
        Grid.SetColumn(titleLeft, 0);
        titleGrid.Children.Add(titleLeft);

        string badgeText;
        Brush badgeDot, badgeBg, badgeBorder, badgeFg;
        if (comparison.ToCancel > 0)
        {
            badgeText = $"取り消し変更 {comparison.ToCancel} 件を含む";
            badgeDot = warningBrush;
            badgeFg = warningBrush;
            badgeBg = accentSoftBrush;
            badgeBorder = accentBorderBrush;
        }
        else if (!comparison.NeedsApply)
        {
            badgeText = "完全に一致しています";
            badgeDot = successBrush;
            badgeFg = successBrush;
            badgeBg = new SolidColorBrush(Windows.UI.Color.FromArgb(28, 76, 201, 155));
            badgeBorder = new SolidColorBrush(Windows.UI.Color.FromArgb(72, 76, 201, 155));
        }
        else
        {
            badgeText = $"受信待ち {comparison.ToFetch} · 送信待ち {comparison.ToUpload}";
            badgeDot = accentBrush;
            badgeFg = accentBrush;
            badgeBg = accentSoftBrush;
            badgeBorder = accentBorderBrush;
        }
        var badgeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        badgeRow.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 7, Height = 7, Fill = badgeDot, VerticalAlignment = VerticalAlignment.Center });
        badgeRow.Children.Add(new TextBlock { Text = badgeText, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = badgeFg });
        var statusBadge = new Border
        {
            Background = badgeBg,
            BorderBrush = badgeBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = badgeRow
        };
        Grid.SetColumn(statusBadge, 1);
        titleGrid.Children.Add(statusBadge);

        // 2. 四格横向数字概览卡片
        Border BuildMetricCard(string label, int value, Brush valueBrush)
        {
            var stack = new StackPanel { Spacing = 2 };
            stack.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Foreground = secondaryBrush });
            stack.Children.Add(new TextBlock
            {
                Text = value.ToString(),
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = valueBrush
            });
            return new Border
            {
                Background = raisedBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Child = stack
            };
        }

        var metricsGrid = new Grid { ColumnSpacing = 10 };
        for (int i = 0; i < 4; ++i) metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var mLocal = BuildMetricCard("ローカルで完了済み", comparison.LocalCompleted, textBrush);
        var mCloud = BuildMetricCard("KuroBBSで完了済み", comparison.CloudCompleted, textBrush);
        var mPush = BuildMetricCard("送信待ち", comparison.ToUpload, comparison.ToUpload > 0 ? accentBrush : mutedBrush);
        var mPull = BuildMetricCard("取得待ち", comparison.ToFetch, comparison.ToFetch > 0 ? cyanBrush : mutedBrush);
        Grid.SetColumn(mLocal, 0);
        Grid.SetColumn(mCloud, 1);
        Grid.SetColumn(mPush, 2);
        Grid.SetColumn(mPull, 3);
        metricsGrid.Children.Add(mLocal);
        metricsGrid.Children.Add(mCloud);
        metricsGrid.Children.Add(mPush);
        metricsGrid.Children.Add(mPull);

        // 3. 仅在有“取消风险”或“云端为空”时显示一条克制的定制提示条
        Border? noticeBanner = null;
        if (comparison.ToCancel > 0 || comparison.CloudCompleted == 0)
        {
            bool isCancel = comparison.ToCancel > 0;
            string noticeText = isCancel
                ? $"注意：ローカルで完了済みの地点 {comparison.ToCancel} 件は KuroBBS 側で取り消されています。「同期を適用」をクリックすると取り消しも同期されます。取り消したくない場合は、先にこのダイアログを閉じてください。"
                : "KuroBBSには現在完了済み地点がありません。エラーではありません。" + (comparison.LocalCompleted > 0 ? "「同期を適用」をクリックすると、ローカルで完了した地点をKuroBBSにプッシュできます。" : "");
            noticeBanner = new Border
            {
                Background = isCancel ? new SolidColorBrush(Windows.UI.Color.FromArgb(26, 238, 107, 107)) : accentSoftBrush,
                BorderBrush = isCancel ? new SolidColorBrush(Windows.UI.Color.FromArgb(80, 238, 107, 107)) : accentBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8),
                Child = new TextBlock
                {
                    Text = noticeText,
                    FontSize = 12.5,
                    Foreground = isCancel ? dangerBrush : accentBrush,
                    TextWrapping = TextWrapping.Wrap
                }
            };
        }

        // 4. 轻量表格工具栏（左侧“区域明细”，右侧两个紧凑无框开关）
        var showSyncedToggle = new ToggleSwitch { IsOn = kuroSyncShowSynced };
        var showAllToggle = new ToggleSwitch { IsOn = kuroSyncShowAll };
        if (toggleStyle is not null)
        {
            showSyncedToggle.Style = toggleStyle;
            showAllToggle.Style = toggleStyle;
        }

        StackPanel BuildInlineSwitch(string text, ToggleSwitch sw)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = text, FontSize = 12.5, Foreground = secondaryBrush, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(sw);
            return sp;
        }

        var toolbarGrid = new Grid { Margin = new Thickness(2, 2, 2, 0) };
        toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tableHeading = new TextBlock
        {
            Text = "エリア詳細",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = textBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        var switchStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center };
        switchStrip.Children.Add(BuildInlineSwitch("同期済み数を表示", showSyncedToggle));
        switchStrip.Children.Add(BuildInlineSwitch("差分のないエリアを表示", showAllToggle));
        Grid.SetColumn(tableHeading, 0);
        Grid.SetColumn(switchStrip, 1);
        toolbarGrid.Children.Add(tableHeading);
        toolbarGrid.Children.Add(switchStrip);

        // 5. 深色内嵌表格卡片（右侧预留 16px 滚动条安全槽道，避免悬浮滚动条遮挡最右列数字）
        var tableGrid = new Grid { ColumnSpacing = 18, RowSpacing = 0 };
        var emptyHint = new TextBlock
        {
            Text = "すべてのエリアの地点進捗が一致しているため、同期は不要です。各エリアの統計を見る場合は、右上の「差分のないエリアを表示」を開いてください。",
            FontSize = 12.5,
            Foreground = secondaryBrush,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 14, 0, 14),
            Visibility = Visibility.Collapsed
        };

        var tableContainer = new StackPanel
        {
            Spacing = 0,
            Padding = new Thickness(14, 10, 18, 10)
        };
        tableContainer.Children.Add(tableGrid);
        tableContainer.Children.Add(emptyHint);

        var tableScroll = new ScrollViewer
        {
            MaxHeight = 330,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = tableContainer
        };
        var tableCard = new Border
        {
            Background = deepInsetBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(0),
            Child = tableScroll
        };

        var footerText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = mutedBrush,
            TextWrapping = TextWrapping.Wrap
        };

        Microsoft.UI.Xaml.Media.Animation.Storyboard? activeResizeAnim = null;

        void RefreshTable(bool animate)
        {
            double fromHeight = tableCard.ActualHeight;
            RenderKuroSyncComparison(comparison, profile, tableGrid, emptyHint, footerText, () => RefreshTable(animate: true));

            if (!animate || fromHeight <= 1) return;

            // 计算重绘后的自然高度并平滑过渡，避免开关切换时弹窗高度突兀跳变
            double availableWidth = tableCard.ActualWidth > 2 ? tableCard.ActualWidth - 2 : 618;
            tableContainer.Measure(new Windows.Foundation.Size(availableWidth, double.PositiveInfinity));
            double targetHeight = Math.Min(330, Math.Max(48, tableContainer.DesiredSize.Height)) + 2;
            if (Math.Abs(targetHeight - fromHeight) < 1) return;

            activeResizeAnim?.Stop();
            tableCard.Height = fromHeight;

            var sb = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
            var heightAnim = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
            {
                From = fromHeight,
                To = targetHeight,
                Duration = new Duration(TimeSpan.FromMilliseconds(220)),
                EnableDependentAnimation = true,
                EasingFunction = new Microsoft.UI.Xaml.Media.Animation.CubicEase
                {
                    EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseOut
                }
            };
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(heightAnim, tableCard);
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(heightAnim, "Height");
            sb.Children.Add(heightAnim);

            var fadeAnim = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
            {
                From = 0.65,
                To = 1.0,
                Duration = new Duration(TimeSpan.FromMilliseconds(180)),
                EasingFunction = new Microsoft.UI.Xaml.Media.Animation.CubicEase
                {
                    EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseOut
                }
            };
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(fadeAnim, tableContainer);
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fadeAnim, "Opacity");
            sb.Children.Add(fadeAnim);

            sb.Completed += (_, _) =>
            {
                // 动画完成后恢复自适应高度，避免窗口缩放时被锁死
                if (activeResizeAnim == sb) tableCard.Height = double.NaN;
            };
            activeResizeAnim = sb;
            sb.Begin();
        }

        showSyncedToggle.Toggled += async (_, _) =>
        {
            kuroSyncShowSynced = showSyncedToggle.IsOn;
            await kuroSettings.SaveSettingAsync(KuroSyncShowSyncedKey, kuroSyncShowSynced);
            RefreshTable(animate: false);
        };
        showAllToggle.Toggled += async (_, _) =>
        {
            kuroSyncShowAll = showAllToggle.IsOn;
            await kuroSettings.SaveSettingAsync(KuroSyncShowAllKey, kuroSyncShowAll);
            RefreshTable(animate: true);
        };

        RefreshTable(animate: false);

        var root = new StackPanel { Spacing = 12, MinWidth = 620 };
        root.Children.Add(metricsGrid);
        if (noticeBanner is not null) root.Children.Add(noticeBanner);
        root.Children.Add(toolbarGrid);
        root.Children.Add(tableCard);
        root.Children.Add(footerText);

        var dialog = new ContentDialog
        {
            Title = titleGrid,
            Content = root,
            CloseButtonText = comparison.NeedsApply ? "キャンセル" : "閉じる",
            // 无差异时不把“关闭”标为刺眼的金色主按钮，保持柔和次级风格
            DefaultButton = comparison.NeedsApply ? ContentDialogButton.Primary : ContentDialogButton.None,
            Background = surfaceBrush,
            BorderBrush = borderStrongBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            XamlRoot = XamlRoot
        };
        if (comparison.NeedsApply) dialog.PrimaryButtonText = "同期を適用";
        dialog.Resources["ContentDialogMaxWidth"] = 740.0;
        dialog.Resources["ContentDialogBackground"] = surfaceBrush;
        dialog.Resources["ContentDialogTopOverlay"] = surfaceBrush;
        dialog.Resources["ContentDialogSeparatorBorderBrush"] = borderBrush;

        return await dialog.ShowAsync() == ContentDialogResult.Primary && comparison.NeedsApply;
    }

    /// <summary>
    /// 渲染弹窗内的点位对比表。按语义对非零变更列着色，关闭「显示无差异区域」且无差异时隐藏明细。
    /// </summary>
    private void RenderKuroSyncComparison(
        KuroSyncComparison comparison,
        string profile,
        Grid targetGrid,
        TextBlock emptyHint,
        TextBlock footerText,
        Action rerender)
    {
        targetGrid.Children.Clear();
        targetGrid.ColumnDefinitions.Clear();
        targetGrid.RowDefinitions.Clear();

        var headers = new List<string> { "範囲", "ローカル", "送信待ち", "取り消し予定", "クラウド", "取得待ち" };
        if (kuroSyncShowSynced) headers.Add("同期済み");
        for (int column = 0; column < headers.Count; ++column)
            targetGrid.ColumnDefinitions.Add(new ColumnDefinition
            { Width = column == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

        bool allRegions = SelectedKuroSyncStateId() == 0;
        if (allRegions)
        {
            var all = comparison.Regions.OrderBy(region => region.StateId).ToList();
            var differing = all.Where(region => region.HasDifference).ToList();
            if (!kuroSyncShowAll && differing.Count == 0)
            {
                targetGrid.Visibility = Visibility.Collapsed;
                emptyHint.Visibility = Visibility.Visible;
            }
            else
            {
                targetGrid.Visibility = Visibility.Visible;
                emptyHint.Visibility = Visibility.Collapsed;
                AddKuroSyncRow(targetGrid, headers.ToArray(), numeric: true, header: true);
                var shown = kuroSyncShowAll ? all : differing;
                string label = kuroSyncShowAll ? "全エリア" : $"差異のあるエリア（{differing.Count}）";
                AddKuroSyncRow(targetGrid, Cells(label,
                        shown.Sum(region => region.LocalCompleted), shown.Sum(region => region.ToUpload),
                        shown.Sum(region => region.ToCancel), shown.Sum(region => region.CloudCompleted),
                        shown.Sum(region => region.ToFetch), shown.Sum(region => region.BothCompleted)),
                    numeric: true, header: false, em: true);
                foreach (var region in shown)
                {
                    var parts = RegionParts(region);
                    AddKuroSyncRow(targetGrid, Cells(RegionName(region), region.LocalCompleted, region.ToUpload, region.ToCancel,
                            region.CloudCompleted, region.ToFetch, region.BothCompleted),
                        numeric: true, header: false,
                        scope: BuildKuroSyncScope(region, parts, rerender),
                        detail: parts.Length > 1 && kuroSyncWorldExpanded ? "含む：" + string.Join("、", parts) : null);
                }
            }
        }
        else
        {
            targetGrid.Visibility = Visibility.Visible;
            emptyHint.Visibility = Visibility.Collapsed;
            AddKuroSyncRow(targetGrid, headers.ToArray(), numeric: true, header: true);
            foreach (var region in comparison.Regions)
                AddKuroSyncRow(targetGrid, Cells(RegionName(region), region.LocalCompleted, region.ToUpload, region.ToCancel,
                        region.CloudCompleted, region.ToFetch, region.BothCompleted),
                    numeric: true, header: false);
        }

        var footer = new List<string>
        {
            "送信待ち＝KuroBBSへ書き戻す必要があるローカルの状態変更です。取得待ち＝KuroBBSで完了済みで、ローカルにまだ同期されていない地点です。"
        };
        if (comparison.PendingLocal > 0) footer.Add($"現在のローカルアップロード待ちキューは合計 {comparison.PendingLocal} 件です。");
        if (comparison.Unmapped > 0)
        {
            string report = kuroSync.WriteUnmappedReport(profile, comparison);
            footer.Add($"ほかにKuroBBSの地点 {comparison.Unmapped} 件がローカルカタログと一致しませんでした（詳細：{report}）。");
        }
        footerText.Text = string.Join(" ", footer);

        string[] Cells(string scope, int local, int toUpload, int toCancel, int cloud, int toFetch, int both)
        {
            var cells = new List<string> { scope, local.ToString(), toUpload.ToString(), toCancel.ToString(), cloud.ToString(), toFetch.ToString() };
            if (kuroSyncShowSynced) cells.Add(both.ToString());
            return cells.ToArray();
        }
    }

    /// <summary>State 8 为大世界，官方名称包含其子区域列表。</summary>
    private static string RegionName(KuroSyncRegionComparison region) => JapaneseDisplayNames.For(region.StateId == 8 ? "オープンワールド" : region.Name);

    private static string[] RegionParts(KuroSyncRegionComparison region) =>
        region.StateId == 8 ? region.Name.Split('、', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Array.Empty<string>();

    private FrameworkElement BuildKuroSyncScope(KuroSyncRegionComparison region, string[] parts, Action rerender)
    {
        var label = new TextBlock { Text = RegionName(region), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (parts.Length <= 1) return label;
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(label);
        var toggle = new HyperlinkButton
        {
            Content = kuroSyncWorldExpanded ? "折りたたむ" : "展開",
            Padding = new Thickness(4, 0, 4, 0),
            MinHeight = 0,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        toggle.Click += (_, _) => { kuroSyncWorldExpanded = !kuroSyncWorldExpanded; rerender(); };
        panel.Children.Add(toggle);
        return panel;
    }

    private static void AddKuroSyncRow(Grid targetGrid, IReadOnlyList<string> cells, bool numeric, bool header, bool em = false, FrameworkElement? scope = null, string? detail = null)
    {
        static Brush GetBrush(string key, Windows.UI.Color fallback) =>
            Application.Current.Resources.TryGetValue(key, out var v) && v is Brush b ? b : new SolidColorBrush(fallback);

        var borderBrush = GetBrush("IMaoBorderBrush", Windows.UI.Color.FromArgb(255, 34, 44, 60));
        var raisedBrush = GetBrush("IMaoRaisedSurfaceBrush", Windows.UI.Color.FromArgb(255, 23, 31, 46));
        var accentBrush = GetBrush("IMaoAccentBrush", Windows.UI.Color.FromArgb(255, 229, 193, 123));
        var cyanBrush = GetBrush("IMaoCyanBrush", Windows.UI.Color.FromArgb(255, 86, 212, 200));
        var dangerBrush = GetBrush("IMaoDangerBrush", Windows.UI.Color.FromArgb(255, 238, 107, 107));
        var textBrush = GetBrush("IMaoTextBrush", Windows.UI.Color.FromArgb(255, 242, 239, 233));
        var secondaryBrush = GetBrush("IMaoSecondaryTextBrush", Windows.UI.Color.FromArgb(255, 154, 166, 184));
        var mutedBrush = GetBrush("IMaoMutedTextBrush", Windows.UI.Color.FromArgb(255, 104, 117, 136));

        int row = targetGrid.RowDefinitions.Count;
        targetGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // 合计行用微亮圆角背景突出，表头下方画 1px 细分割线
        if (em)
        {
            var rowBg = new Border
            {
                Background = raisedBrush,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(-6, 3, -6, 3)
            };
            Grid.SetRow(rowBg, row);
            Grid.SetColumn(rowBg, 0);
            Grid.SetColumnSpan(rowBg, cells.Count);
            targetGrid.Children.Add(rowBg);
        }

        var cellMargin = header ? new Thickness(0, 0, 0, 8) : new Thickness(0, 6, 0, 6);
        for (int column = 0; column < cells.Count; ++column)
        {
            if (column == 0 && scope is not null)
            {
                scope.Margin = cellMargin;
                Grid.SetRow(scope, row);
                Grid.SetColumn(scope, 0);
                targetGrid.Children.Add(scope);
                continue;
            }
            string cellText = cells[column];
            Brush fg = header ? secondaryBrush : textBrush;
            if (!header && numeric && column > 0 && int.TryParse(cellText, out int num))
            {
                if (num == 0) fg = mutedBrush;
                else if (column == 2) fg = accentBrush;     // 待推送：暖金
                else if (column == 3) fg = dangerBrush;     // 将被取消：柔红
                else if (column == 5) fg = cyanBrush;       // 待拉取：青色
            }
            var block = new TextBlock
            {
                Text = cellText,
                FontSize = header ? 12 : 13,
                Foreground = fg,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = numeric && column > 0 ? TextAlignment.Right : TextAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = cellMargin
            };
            if (header || em || (numeric && column is 2 or 3 or 5 && cellText != "0"))
                block.FontWeight = FontWeights.SemiBold;
            Grid.SetRow(block, row);
            Grid.SetColumn(block, column);
            targetGrid.Children.Add(block);
        }

        if (header)
        {
            int sepRow = targetGrid.RowDefinitions.Count;
            targetGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var sep = new Border { Height = 1, Background = borderBrush, Margin = new Thickness(0, 0, 0, 4) };
            Grid.SetRow(sep, sepRow);
            Grid.SetColumn(sep, 0);
            Grid.SetColumnSpan(sep, cells.Count);
            targetGrid.Children.Add(sep);
        }

        if (detail is null) return;
        int detailRow = targetGrid.RowDefinitions.Count;
        targetGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var text = new TextBlock
        {
            Text = detail,
            FontSize = 11.5,
            Foreground = mutedBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6)
        };
        Grid.SetRow(text, detailRow);
        Grid.SetColumn(text, 0);
        Grid.SetColumnSpan(text, cells.Count);
        targetGrid.Children.Add(text);
    }
    private void OpenRoutes_Click(object sender, RoutedEventArgs e) => OpenDirectory(IMao_WinUI.Helpers.UserDataPaths.SavedRoutes);
    private static void OpenDirectory(string path)
    { if (Directory.Exists(path)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" }); }
    private void ApplyWindowCompatibility_Click(object sender, RoutedEventArgs e)
    {
        bool ok = IMao_WinUI.Helpers.BitBltRegistryHelper.TryDisableSwapEffectUpgrade(out var error);
        RuntimeMessage.Severity = ok ? InfoBarSeverity.Success : InfoBarSeverity.Error;
        RuntimeMessage.Message = ok ? "Windows ウィンドウ互換設定を適用しました。" : error;
        RuntimeMessage.IsOpen = true;
    }
    private void RestoreWindowCompatibility_Click(object sender, RoutedEventArgs e)
    {
        bool ok = IMao_WinUI.Helpers.BitBltRegistryHelper.TryRestoreSwapEffectUpgrade(out var error);
        RuntimeMessage.Severity = ok ? InfoBarSeverity.Success : InfoBarSeverity.Error;
        RuntimeMessage.Message = ok ? "Windows のグラフィックス既定設定を復元しました。ゲームを再起動すると反映されます。" : error;
        RuntimeMessage.IsOpen = true;
    }

    // 允许从总览页深链直达指定设置工作台（如 "sync" 或 "display"）
    public static string? RequestedCategory { get; set; }

    private async Task RestoreCloseWindowActionAsync()
    {
        CloseWindowActionBox.IsEnabled = false;
        try { CloseWindowActionBox.SelectedIndex = (int)await WindowCloseSettings.ReadAsync(kuroSettings); }
        catch (Exception error) { coreHost.ReportUserError("ウィンドウを閉じる設定を読み取れません：" + error.Message); }
        finally { CloseWindowActionBox.IsEnabled = true; }
    }

    private async void CloseWindowAction_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || !CloseWindowActionBox.IsEnabled || CloseWindowActionBox.SelectedIndex < 0) return;
        CloseWindowActionBox.IsEnabled = false;
        try { await WindowCloseSettings.SaveAsync(kuroSettings, (WindowCloseAction)CloseWindowActionBox.SelectedIndex); }
        catch (Exception error)
        {
            coreHost.ReportUserError("ウィンドウを閉じる設定を保存できませんでした：" + error.Message);
            await RestoreCloseWindowActionAsync();
        }
        finally { CloseWindowActionBox.IsEnabled = true; }
    }

    private void SettingsCategory_Click(object sender, RoutedEventArgs e) =>
        ApplySettingsCategory((sender as Button)?.Tag as string ?? "sync");

    public void ApplySettingsCategory(string key)
    {
        bool showAll = key == "all";
        SettingsGroup_Display.Visibility = showAll || key == "display" ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroup_Input.Visibility = showAll || key == "input" ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroup_Sync.Visibility = showAll || key == "sync" ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroup_Updates.Visibility = showAll || key == "updates" ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroup_System.Visibility = showAll || key == "system" ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroup_Other.Visibility = showAll || key == "other" ? Visibility.Visible : Visibility.Collapsed;

        var primaryStyle = Application.Current.Resources["IMaoPrimaryButtonStyle"] as Style;
        var secondaryStyle = Application.Current.Resources["IMaoSecondaryButtonStyle"] as Style;
        foreach (var child in SettingsCategoryBar.Children)
        {
            if (child is Button button)
            {
                bool active = Equals(button.Tag as string, key);
                if (primaryStyle is not null && secondaryStyle is not null)
                {
                    button.Style = active ? primaryStyle : secondaryStyle;
                }
            }
        }
    }
}
