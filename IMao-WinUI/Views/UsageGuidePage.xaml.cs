using IMao_WinUI.Contracts.Services;
using IMao_WinUI.Helpers;
using IMao_WinUI.Models;
using IMao_WinUI.Services;
using IMao_WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.ComponentModel;

namespace IMao_WinUI.Views;
public sealed partial class UsageGuidePage : Page
{
    private readonly CoreHostService coreHost;
    private bool subscribed;
    private LegacyPointRecovery? recovery;
    public UsageGuideViewModel ViewModel { get; }
    public UsageGuidePage()
    {
        ViewModel = App.GetService<UsageGuideViewModel>();
        coreHost = App.GetService<CoreHostService>();
        InitializeComponent();
        VersionLabel.Text = App.GetService<SettingsViewModel>().VersionDescription;
        Loaded += (_, _) => { if (!subscribed) { coreHost.PropertyChanged += Changed; subscribed = true; } RenderBindings(); };
        Unloaded += (_, _) => { if (subscribed) { coreHost.PropertyChanged -= Changed; subscribed = false; } };
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(CoreHostService.Configuration)) RenderBindings(); }
    private void RenderBindings()
    {
        var c = coreHost.Configuration;
        string toggleEnabledKey = RuntimeConfiguration.HotkeyName(c.ToggleEnabledKey);
        string completeKey = RuntimeConfiguration.HotkeyName(c.NearestCompletionKey);
        string guideKey = RuntimeConfiguration.HotkeyName(c.CurrentTargetGuideKey);
        string manualRouteKey = RuntimeConfiguration.HotkeyName(c.ManualRouteKey);
        string skipKey = RuntimeConfiguration.HotkeyName(c.GuideSkipKey);
        string prevImgKey = RuntimeConfiguration.HotkeyName(c.GuidePreviousImageKey);
        string nextImgKey = RuntimeConfiguration.HotkeyName(c.GuideNextImageKey);

        DocKey_ToggleEnabled.Text = toggleEnabledKey;
        DocKey_Complete.Text = completeKey;
        DocKey_Guide.Text = guideKey;
        DocKey_ManualRoute.Text = manualRouteKey;
        DocKey_GuideSkip.Text = $"{skipKey} を0.6秒長押し";
        DocKey_GuideImages.Text = $"{prevImgKey} / {nextImgKey}";

        GuideShortcutDescription.Text = $"ガイドの切り替え：{guideKey}。近くの狭い範囲内にある最も近い未完了地点のガイドを開きます。範囲内に地点がなく、ルート案内中の場合は現在のルート目標のガイドを開きます。すぐ近くの地点のみ選択が必要で、もう一度押すと閉じます。";
        GuideSkipShortcutDescription.Text = $"攻略のスキップ：現在のナビ目標の攻略でのみ利用できます。キーボード・マウスでは攻略ウィンドウで {skipKey} を0.6秒長押しするか、「スキップ」ボタンをクリックしてください（ボタンはクリックのみで、長押しは不要です）。コントローラーでは Y を0.6秒長押しします（他の場所では Y はルートメニューのままです）。スキップはこのルートの進捗だけを変更し、地点の完了記録は変更しません。ルートページで取り消せます。";
        GuideCompletionShortcutDescription.Text = $"地点完了：{completeKey}。ゲームが前面の場合はミニマップ付近の地点を、ガイドが前面の場合は現在表示中の地点のみを処理します。候補が複数ある場合は先に選択が必要です。";
        GuideImageShortcutDescription.Text = $"画像の前へ：{prevImgKey}；次へ：{nextImgKey}。攻略の表示中は、ゲームでも攻略が前面でもページを切り替えられます。非表示のときは操作を受け付けません。画像の拡大：Enter（攻略ウィンドウで一度押すと拡大、もう一度押すと縮小）；拡大表示の終了：Enter または Esc（Esc は固定キーで変更できません）。コントローラーは攻略ウィンドウで X を押すと拡大し、拡大表示で B を押すと攻略に戻ります。";
    }

    // 切换左侧帮助文档章节目录并重置右侧阅读滚动位置
    private void DocNav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button clicked || clicked.Tag is not string sectionTag)
        {
            return;
        }

        var sections = new (Button Nav, FrameworkElement Panel, string Tag)[]
        {
            (DocNav_1, DocSection_1, "doc1"),
            (DocNav_2, DocSection_2, "doc2"),
            (DocNav_3, DocSection_3, "doc3"),
            (DocNav_4, DocSection_4, "doc4"),
            (DocNav_5, DocSection_5, "doc5"),
            (DocNav_6, DocSection_6, "doc6"),
        };

        Style? activeStyle = Application.Current.Resources.TryGetValue("IMaoSidebarNavActiveButtonStyle", out var a) ? a as Style : null;
        Style? normalStyle = Application.Current.Resources.TryGetValue("IMaoSidebarNavButtonStyle", out var n) ? n as Style : null;

        foreach (var (nav, panel, tag) in sections)
        {
            bool isSelected = string.Equals(tag, sectionTag, StringComparison.Ordinal);
            panel.Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
            if (activeStyle != null && normalStyle != null)
            {
                nav.Style = isSelected ? activeStyle : normalStyle;
            }
        }

        DocReaderScroll?.ChangeView(0, 0, null, true);
    }

    private void OpenFunctions_Click(object sender, RoutedEventArgs e) => App.GetService<INavigationService>().NavigateTo(typeof(FunctionViewModel).FullName!);
    private void OpenSettings_Click(object sender, RoutedEventArgs e) => App.GetService<INavigationService>().NavigateTo(typeof(SettingsViewModel).FullName!);

    // ---- 旧版本地数据修复 ------------------------------------------------------------------

    private LegacyPointRecovery Recovery => recovery ??= new LegacyPointRecovery(UserDataPaths.SavedPoints, AppContext.BaseDirectory);

    /// <summary>The scan result, with the checkbox that decides whether that row is recovered.</summary>
    private readonly List<(CheckBox Box, LegacyPointSource Source)> legacyRows = [];

    private IReadOnlyList<LocalAccount> KnownLedgers() => coreHost.LedgerCatalog?.Accounts ?? [];

    private void LegacyScan_Click(object sender, RoutedEventArgs e) => ShowLegacyScan(Recovery.Scan(KnownLedgers()));

    private void ShowLegacyScan(IReadOnlyList<LegacyPointSource> sources)
    {
        LegacyScanList.Children.Clear();
        legacyRows.Clear();
        int usable = sources.Count(source => source.Recoverable);
        int unusable = sources.Count - usable;
        if (sources.Count == 0)
        {
            LegacyScanSummary.Text = "旧版のローカルデータが見つかりません。現在の記録帳に修復は不要です。";
            UpdateLegacyRecoverButton();
            return;
        }
        string states = unusable > 0 ? $"復元可能 {usable} 件、識別不可 {unusable} 件" : $"{usable} か所すべて復元できます";
        LegacyScanSummary.Text = usable == 0
            ? $"旧データが {sources.Count} か所見つかりましたが、いずれも認識できませんでした：{states}。"
            : $"旧データが {sources.Count} 件見つかりました：{states}。復元する項目にチェックを入れて「データ復元」を押してください。復元では記録帳が新規追加されるだけで、これらのファイルは変更されません。";
        foreach (var source in sources) LegacyScanList.Children.Add(LegacyRow(source));
        UpdateLegacyRecoverButton();
    }

    /// <summary>
    /// The button is live only once the player has ticked something: nothing is ticked for them, so
    /// a button that looks ready would invite a click that then does nothing.
    /// </summary>
    private void UpdateLegacyRecoverButton() =>
        LegacyRecoverButton.IsEnabled = legacyRows.Any(row => row.Box.IsChecked == true);

    private FrameworkElement LegacyRow(LegacyPointSource source)
    {
        var box = new CheckBox
        {
            // Nothing is ticked for the player: a scan is not consent, and "恢复" has to be something
            // they chose row by row rather than something they forgot to untick.
            IsChecked = false,
            IsEnabled = source.Recoverable,
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Top
        };
        var details = new StackPanel { Spacing = 2 };
        details.Children.Add(LegacyText($"{source.DisplayName} · {LegacyKindLabel(source.Kind)} · " +
            $"{source.Points} 地点{LegacyRegions(source)} — {LegacyState(source)}", "IMaoBodyTextStyle"));
        // The name is what the player recognises; the id and the file are the evidence for it, so
        // they sit underneath rather than in the headline.
        details.Children.Add(LegacyText(
            (source.LedgerId.Length > 0 ? $"記録帳 id：{source.LedgerId}　" : "") + source.Path, "IMaoSecondaryTextStyle"));
        if (source.Problem.Length > 0) details.Children.Add(LegacyText(source.Problem, "IMaoSecondaryTextStyle"));
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(box, 0);
        Grid.SetColumn(details, 1);
        row.Children.Add(box);
        row.Children.Add(details);
        legacyRows.Add((box, source));
        box.Click += (_, _) => UpdateLegacyRecoverButton();
        return row;
    }

    private static string LegacyKindLabel(string kind) => kind switch
    {
        LegacyKind.SingleFile => "旧バージョン単一ファイル",
        LegacyKind.UnlistedProfile => "記録帳に登録されていない進捗ドキュメント",
        _ => "「削除」で移動された記録帳"
    };

    private static string LegacyState(LegacyPointSource source) => source.Recoverable ? "復元できます" : "認識できません";

    private static string LegacyRegions(LegacyPointSource source) => source.Regions.Count == 0 ? "" :
        "（" + string.Join(" · ", source.Regions.Select(region => $"{region.SceneName} {region.Count}")) + "）";

    private static TextBlock LegacyText(string text, string styleKey)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (Application.Current.Resources.TryGetValue(styleKey, out var style) && style is Style found) block.Style = found;
        return block;
    }

    private void LegacyRecover_Click(object sender, RoutedEventArgs e)
    {
        var catalog = coreHost.LedgerCatalog;
        if (catalog is null) { ShowLegacy(InfoBarSeverity.Warning, "記録帳ディレクトリの準備がまだ完了していません。しばらくしてから再試行してください。"); return; }
        var chosen = legacyRows.Where(row => row.Box.IsChecked == true).Select(row => row.Source).ToList();
        if (chosen.Count == 0)
        {
            ShowLegacy(InfoBarSeverity.Warning, "先に「旧データをスキャン」をクリックし、復元する項目を少なくとも1つ選択してください。");
            return;
        }
        try
        {
            var report = Recovery.Recover(catalog, chosen);
            ShowLegacyScan(Recovery.Scan(KnownLedgers()));
            string created = report.Recovered.Count == 0
                ? "復元できるデータがありません。"
                : "復元しました：" + string.Join("；", report.Recovered.Select(entry =>
                    $"記録帳「{entry.LedgerName}」（地点 {entry.Points} 件、{entry.Action}）"));
            string next = report.Recovered.Count == 0 ? "" :
                " 設定 → ローカル地点記録帳 でそれを選択すると、マップにこれらの地点が表示されます。KuroBBSアカウントを紐付けた後に同期されます。";
            string problems = report.Notes.Count == 0 ? "" : " 注意：" + string.Join(" ", report.Notes);
            ShowLegacy(report.Recovered.Count > 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning, created + next + problems);
        }
        catch (Exception error) { ShowLegacy(InfoBarSeverity.Error, "復元に失敗しました：" + error.Message); }
    }

    private void ShowLegacy(InfoBarSeverity severity, string message)
    {
        LegacyMessage.Severity = severity;
        LegacyMessage.Message = message;
        LegacyMessage.IsOpen = true;
        AppToast.Show(message, severity);
    }
}
