using CommunityToolkit.WinUI.Controls;
using IMao_WinUI.Models;
using IMao_WinUI.Services;
using IMao_WinUI.Views.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.IO;
using Windows.Storage.Streams;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.System;
using Windows.UI.ViewManagement;

namespace IMao_WinUI.Views;

// One visible focus owner for both tools. The game overlay owns only the canvas.
internal sealed class MapToolsWindow : Window
{
    private readonly Grid root = new() { Padding = new Thickness(18), RowSpacing = 10 };
    private const string GapFillDescription = "現在のフィルターのうち、探知機で発見できないことが確認済みの地点のみを表示します。取りこぼしチェックの地点はBilibiliの投稿者「又肝又氪ya」によるものです。ぜひフォローして更新を催促してください。";
    private readonly Button gapFillButton;
    private readonly Grid body = new();
    private readonly ContentControl bodyHost = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly TextBlock title = new() { FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock notice = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxLines = 3 };
    private readonly TextBlock summary = new() { FontSize = 18, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock routeStatus = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap };
    private readonly WrapPanel routeButtons = new() { HorizontalSpacing = 8, VerticalSpacing = 8 };
    private readonly WrapPanel home = new() { HorizontalSpacing = 12, VerticalSpacing = 12 };
    private readonly StackPanel route = new() { Spacing = 12 };
    private readonly StackPanel routes = new() { Spacing = 10 };
    private readonly TextBlock routesCurrent = new() { FontSize = 18, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock routesCurrentKinds = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel routesCurrentKindsIcons = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
    private readonly WrapPanel routesHeader = new() { HorizontalSpacing = 8, VerticalSpacing = 8 };
    private readonly CheckBox routesAutoRotate = new() { Content="自動ローテーション（完了後に次のルートをナビゲート）", Tag="autoRotate" };
    private readonly WrapPanel routesCollections = new() { HorizontalSpacing = 8, VerticalSpacing = 8 };
    private readonly TextBlock routesEmpty = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock routesFilter = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox routesName = new() { PlaceholderText = "手描きルート名", MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock routesHand = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap };
    private readonly WrapPanel routesHandButtons = new() { HorizontalSpacing = 8, VerticalSpacing = 8 };
    private readonly List<(Button Row, SavedAutomaticRoute Route)> savedRows = [];
    private IReadOnlyList<Button> SavedRowButtons => savedRows.Select(entry => entry.Row).ToArray();
    private readonly ScrollViewer homeScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ScrollViewer routeScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ScrollViewer routesScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly FilterControl filter;
    private readonly FilterSelectionService filters;
    private readonly CoreHostService core;
    private readonly Func<string, Task> command;
    private readonly Func<string, string> formatButtons;
    private readonly GamepadNavigationList navigation = new();
    private readonly Button back, close;
    private readonly GamepadWindowChrome chrome;
    private RoutePlanningState state = new();
    private string buttonSignature = "";
    private bool closed, failedReturn, busy;
    private long animationGeneration;
    private RectInt32 finalBounds;
    private readonly OverlayScaleHost scaleHost;
    private double effectiveScale = 1;
    private nint game;
    public string Page { get; private set; } = "home";
    public string CanvasTool { get; private set; } = "pan";
    public bool IsAnimating { get; private set; }
    public bool IsClosed => closed;
    public bool CanInteract => !closed && !busy && !IsAnimating;
    public nint Handle { get; }
    public event Action? GeometryChanged;
    /// <summary>诊断出口：记录方向选择实际看到的几何候选（由控制器写进 gamepad 日志）。</summary>
    internal Action<string>? DirectionDiagnostic { get; set; }

    public MapToolsWindow(FilterSelectionService filters, CoreHostService core, Func<string, Task> command,
        string initialPage = "home", Func<string, string>? formatButtons = null)
    {
        this.filters = filters;
        this.core = core;
        this.command = command;
        this.formatButtons = formatButtons ?? (text => text);
        routesAutoRotate.Click += async (_,_)=>await command("autoRotate");
        Title = "マップツール · IMao";
        Handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        chrome = new GamepadWindowChrome(this);
        // This utility is not a taskbar/main-window entry and has no main-window owner.
        var exStyle = GetWindowLongPtr(Handle, -20).ToInt64();
        SetWindowLongPtr(Handle, -20, (nint)((exStyle | 0x80) & ~0x40000));
        GamepadWindowChrome.ApplyTheme(root);
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var header = new Grid { ColumnSpacing = 10 };
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        back = MakeButton("‹", "back", "前の階層に戻る");
        back.Width = 42;
        close = MakeButton("×", "close", "閉じてゲームに戻る");
        close.Width = 42;
        Grid.SetColumn(title, 1); Grid.SetColumn(close, 2);
        title.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(back); header.Children.Add(title); header.Children.Add(close);
        root.Children.Add(header);
        bodyHost.Content = body;
        Grid.SetRow(bodyHost, 1); root.Children.Add(bodyHost);
        Grid.SetRow(notice, 2); root.Children.Add(notice);
        notice.Foreground = GamepadWindowChrome.Brush("IMaoMutedBrush", 0xA4B8C8);
        filter = new FilterControl(filters) { CompactMode = true, FormatGamepadButtons = this.formatButtons };
        gapFillButton = MakeButton("取りこぼしチェック：オフ", "gapFill");
        gapFillButton.MinHeight = 32; gapFillButton.FontSize = 14; gapFillButton.Padding = new Thickness(10, 4, 10, 4);
        filter.AdditionalFilterButton = gapFillButton;
        filter.InvokeAdditionalFilterButton = async () => { if (CanInteract) await command("gapFill"); };
        route.Children.Add(summary); route.Children.Add(routeStatus); route.Children.Add(routeButtons);
        homeScroll.Content = home; routeScroll.Content = route; routesScroll.Content = routes;
        var routeCard = MakeButton("パス自動計画", "page:route");
        var filterCard = MakeButton("地点フィルター", "page:filter");
        foreach (var card in new[] { routeCard, filterCard })
        {
            card.Width = 254; card.Height = 82; card.FontSize = 21;
            card.Background = GamepadWindowChrome.Brush("IMaoSurfaceBrush", 0x19222E);
            home.Children.Add(card);
        }
        root.KeyDown += async (_, e) =>
        {
            if (e.Key == VirtualKey.Escape && !e.Handled)
            { e.Handled = true; if (CanInteract && !TryBackWithinControl()) await command("back"); }
        };
        root.PreviewKeyDown += (_, e) => { if ((int)e.Key is >= 195 and <= 218) e.Handled = true; };
        scaleHost = new OverlayScaleHost(root, 300, 200);
        Content = new Border { CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(1),
            BorderBrush = GamepadWindowChrome.Brush("IMaoBorderBrush", 0x304052), Child = scaleHost };
        AppWindow.Changed += (_, args) =>
        {
            if (!closed && (args.DidPositionChange || args.DidSizeChange)) GeometryChanged?.Invoke();
        };
        Closed += (_, _) => { closed = true; ++animationGeneration; chrome.Dispose(); };
        ShowPage(initialPage);
    }

    private Button MakeButton(string label, string key, string? accessible = null, bool enabled = true)
    {
        var button = new Button { Content = label, Tag = key, MinHeight = 40, FontSize = 18, IsEnabled = enabled,
            Padding = new Thickness(14, 6, 14, 6), CornerRadius = new CornerRadius(9) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, accessible ?? label);
        button.Click += async (_, _) => { if (CanInteract || failedReturn) await command(key); };
        return button;
    }

    internal async Task<ContentDialogResult> ShowResetDailyDialogAsync(AutomaticRoute current)
    {
        var dialog=new ContentDialog { XamlRoot=root.XamlRoot,Title="地点の完了状態をリセットしますか？",
            Content=new TextBlock { Text=$"ルート「{current.Name}」の以下の地点の完了状態をリセットしますか？\n\n範囲には現在のルート内の次のものが含まれます：{string.Join("、", current.ResetGroups.Select(group => $"{group.Count} 个{group.Name}"))}。",
                FontSize=14,TextWrapping=TextWrapping.Wrap,MaxWidth=440 },
            PrimaryButtonText="リセット",CloseButtonText="キャンセル",DefaultButton=ContentDialogButton.Close };
        handFarmDialog=dialog;handFarmChoice=1;
        Grid.SetRowSpan(dialog, 3); root.Children.Add(dialog);
        try{return await dialog.ShowAsync(ContentDialogPlacement.InPlace);}
        finally{root.Children.Remove(dialog);if(ReferenceEquals(handFarmDialog,dialog))handFarmDialog=null;}
    }

    internal ContentDialog CreateHandFarmDialog() => new()
    {
        XamlRoot = root.XamlRoot,
        Title = "このルートでモンスター周回収集モードを有効にしますか？",
        Content = new TextBlock
        {
            Text = "ナビ中は、現在の目標に近づいて少し留まると自動で完了になり、次の目標を案内します。手動で1つずつマークする必要はありません。このモードがゲーム内の戦闘や拾得操作を代行することはありません。",
            FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxWidth = 420
        },
        PrimaryButtonText = "オンにして描画", SecondaryButtonText = "有効化せずに描く",
        CloseButtonText = "キャンセル", DefaultButton = ContentDialogButton.Primary
    };

    private ContentDialog? handFarmDialog;
    private int handFarmChoice;
    internal bool HandFarmDialogOpen => handFarmDialog is not null;

    internal async Task<ContentDialogResult> ShowHandFarmDialogAsync()
    {
        var dialog=CreateHandFarmDialog();handFarmDialog=dialog;handFarmChoice=0;
        Grid.SetRowSpan(dialog, 3); root.Children.Add(dialog);
        try { return await dialog.ShowAsync(ContentDialogPlacement.InPlace); }
        finally { root.Children.Remove(dialog); if(ReferenceEquals(handFarmDialog,dialog))handFarmDialog=null; }
    }

    internal void HandleHandFarmGamepad(GamepadAction action)
    {
        if(handFarmDialog is not { } dialog)return;
        if(action==GamepadAction.Back){dialog.Hide();return;}
        var labels=new[]{dialog.PrimaryButtonText,dialog.SecondaryButtonText,dialog.CloseButtonText}.Where(text=>!string.IsNullOrEmpty(text)).ToArray();
        var buttons=DialogButtons(dialog).Where(b=>b.Content is string text&&labels.Contains(text)).ToArray();
        if(buttons.Length!=labels.Length)return; // The template is not loaded yet; wait for the next press.
        if(action is GamepadAction.Left or GamepadAction.Up)handFarmChoice=Math.Max(0,handFarmChoice-1);
        if(action is GamepadAction.Right or GamepadAction.Down)handFarmChoice=Math.Min(labels.Length-1,handFarmChoice+1);
        var focused=FocusManager.GetFocusedElement(root.XamlRoot);
        if(action==GamepadAction.Accept&&focused is Button focus&&buttons.Contains(focus))
            handFarmChoice=Array.IndexOf(labels,(string)focus.Content);
        var selected=buttons.Single(b=>Equals(b.Content,labels[handFarmChoice]));
        selected.Focus(FocusState.Keyboard);
        if(action==GamepadAction.Accept&&new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(selected)
            .GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Invoke) is Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider invoke)
            invoke.Invoke();
    }

    private static IEnumerable<Button> DialogButtons(DependencyObject parent)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);++i) {
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is Button button)yield return button;
            foreach(var nested in DialogButtons(child))yield return nested;
        }
    }

    public void Prepare(nint gameWindow)
    {
        game = gameWindow;
        LayoutForGame();
        // Begin at the launcher's anchor. Registration and activation precede expansion.
        ApplyBounds(LauncherBounds());
        ShowWindow(Handle, 4);
    }

    public void ShowPage(string page)
    {
        Page = page is "route" or "filter" or "routes" ? page : "home";
        CanvasTool = "pan"; buttonSignature = ""; navigation.Reset();
        body.Children.Clear();
        title.Text = Page switch { "route" => "パス自動計画", "filter" => "地点フィルター", "routes" => "ルートリスト", _ => "マップツール" };
        notice.Text = Page switch
        {
            "filter" => "チェックすると即時保存 · 左スティックで選択 · A 決定 · B 戻る",
            "routes" => "ルートを1つ選択して適用 · A 確認 · B 戻る",
            _ => "ツールを選択 · 左スティックで選択 · A 決定 · B ゲームに戻る"
        };
        notice.Text = formatButtons(notice.Text);
        if (Page == "filter") body.Children.Add(filter);
        else body.Children.Add(Page switch { "home" => homeScroll, "routes" => routesScroll, _ => routeScroll });
        RenderRoute(state);
        if (Page == "routes") RenderRoutes(state);
        LayoutForGame();
        DispatcherQueue.TryEnqueue(FocusCurrent);
    }

    public void SetCanvas(string tool)
    {
        CanvasTool = tool;
        routeButtons.Visibility = tool == "pan" ? Visibility.Visible : Visibility.Collapsed;
        summary.Text = tool == "pan" ? summary.Text : tool switch
        { "point" => "単一地点選択", "box" => "矩形選択", "lasso" => "自由なげなわ", _ => "開始地点を指定" };
        routeStatus.Text = tool == "pan" ? routeStatus.Text : tool == "point"
            ? "左スティックでカーソル移動 · A 地点切替 · B ルートツールバーに戻る"
            : "左スティックでカーソル移動 · Aを長押しして描画、離すと確定\nマウスでマップ範囲を直接ドラッグすることもできます · B キャンセル";
        if (tool == "pan") RenderRoute(state);
        routeStatus.Text = formatButtons(routeStatus.Text);
        LayoutForGame();
    }

    public void SetBusy(bool value)
    {
        busy = value;
        bodyHost.IsEnabled = !value && !IsAnimating && !failedReturn;
    }

    public void SetNotice(string message) => notice.Text = message;

    public void SetReturnFailed(string message)
    {
        failedReturn = true; busy = false;
        bodyHost.IsEnabled = false; notice.Text = message;
        back.Content = "↩";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(back, "ゲームに戻るのを再試行");
        back.Focus(FocusState.Programmatic);
    }

    public void RenderRoute(RoutePlanningState next)
    {
        state = next;
        filter.Attribution = next.GapFillModeEnabled
            ? "取りこぼし補完の地点は Bilibili の投稿者「又肝又氪ya」から取得しています。フォローと更新の応援を歓迎します。" : "";
        gapFillButton.Content = next.GapFillModeEnabled ? "漏れ補完：オン" : "取りこぼしチェック：オフ";
        gapFillButton.Background = GamepadWindowChrome.Brush(next.GapFillModeEnabled ? "IMaoAccentBrush" : "IMaoSurfaceBrush", next.GapFillModeEnabled ? 0x63D8E8u : 0x19222Eu);
        gapFillButton.Foreground = GamepadWindowChrome.Brush(next.GapFillModeEnabled ? "IMaoCanvasBrush" : "IMaoTextBrush", next.GapFillModeEnabled ? 0x10151Du : 0xE7F0F7u);
        ToolTipService.SetToolTip(gapFillButton, GapFillDescription);
        filter.AdditionalStatus = !next.GapFillModeEnabled ? "" : !next.GapFillCatalogAvailable
            ? "取りこぼしチェックのリストを利用できないため、通常の地点を非表示にしました。このモードをオフにすると表示が戻ります。"
            : next.GapFillVisibleCount == 0 ? "現在のフィルターでは、収録済みの取りこぼし補完地点がありません" : "";
        if (Page != "route" || CanvasTool != "pan") return;        summary.Text = next.Enabled ? $"選択済み {next.SelectedCount} 地点 · 視野外 {next.HiddenCount} 地点" :
            next.Active is { } active ? $"{active.Name} · {next.NavigationLabel}" : "地点を選んで、探索ルートを計画しましょう";
        routeStatus.Text = next.Enabled
            ? next.Start.Valid ? "開始地点を確認しました · 範囲選択または投げ縄選択で地点を追加できます" : "起点がまだ確定していません。起点を指定するか、ゲームに戻って位置を特定してください"
            : next.CurrentTarget is { } target ? $"現在の目標：{target.DisplayName} · {next.AutoReplanLabel}" : "既存のナビと新しいルートのプレビューはそれぞれ保持されます";
        var entries = new List<(string Key, string Label, bool Enabled, bool Primary)>();
        void Add(string key, string label, bool enabled = true, bool primary = false) => entries.Add((key, label, enabled, primary));
        if (next.Enabled)
        {
            Add("tool:pan", "マップを移動"); Add("tool:point", "単一地点選択"); Add("tool:box", "矩形選択"); Add("tool:lasso", "自由なげなわ"); Add("tool:start", "開始地点を指定");
            Add("addVisible", "現在の表示範囲に追加"); Add("undo", "元に戻す"); Add("clear", "クリア", next.SelectedCount > 0);
            Add("generate", "プレビューを生成", !next.Computing && next.Start.Valid && next.SelectedCount > 0, true);
            Add("activate", "ガイド開始", !next.Computing && next.Preview is not null, true); Add("end", "地点選択を終了");
        }
        else
        {
            Add(next.SelectedCount > 0 ? "tool:edit" : "new", next.SelectedCount > 0 ? "地点選択を続ける" : "地点選択を開始", true, next.Active is null);
            if (next.SelectedCount > 0 || next.Active is not null) Add("new", "ルートを新規作成");
        }
        if (next.Active is not null)
        {
            Add(next.NavigationStatus is "navigating" or "waitingForLocation" ? "pause" : "resume",
                next.NavigationStatus is "navigating" or "waitingForLocation" ? "ナビを一時停止" : "案内を続ける", next.CurrentTarget is not null);
            // 「当前目标攻略」的门槛必须与它背后的行为**同源**：打开路线目标的攻略要求路线正在指引
            // （见 MarkerGuideCoordinator 的 RouteIsGuiding）。以前这里只看"有没有当前目标"，于是
            // 路线暂停时按钮是亮的，按下去只换来一句"没有正在导航的路线目标"——按钮亮着却什么都不干。
            Add("guide", "現在の目標のガイド", next.Guiding && next.CurrentTarget is not null);
            Add("skip", "目標をスキップ", next.CurrentTarget is not null); Add("undoSkip", "スキップを取り消す", next.Active.Stops.Any(s => s.Skipped));
            Add("replan", "再計画", !next.Computing); Add("stop", "ナビゲーションを終了");
        }
        // 刷怪采集 is a property of the route being followed, so it can only be switched while
        // there is one. It stays visible without a route (greyed out) so the player can see the
        // control exists before starting one.
        Add("farm", next.FarmMode ? "敵周回採取：オン" : "敵周回収集：オフ", next.Active is not null, next.FarmMode);
        Add("autoReplan", next.AutoReplanEnabled ? "リアルタイム計画：オン" : "リアルタイム計画：オフ", true, next.AutoReplanEnabled);
        Add("routes", "ルートリスト", true, false);
        string signature = string.Join('|', entries.Select(e => e.Key));
        if (signature != buttonSignature)
        {
            buttonSignature = signature;
            routeButtons.Children.Clear();
            foreach (var entry in entries) routeButtons.Children.Add(MakeButton(entry.Label, entry.Key));
        }
        for (int i = 0; i < entries.Count; i++)
        {
            var button = (Button)routeButtons.Children[i]; var entry = entries[i];
            button.Content = entry.Label; button.IsEnabled = entry.Enabled;
            button.Background = GamepadWindowChrome.Brush(entry.Primary ? "IMaoAccentBrush" : "IMaoSurfaceBrush", entry.Primary ? 0x63D8E8u : 0x19222Eu);
            button.Foreground = GamepadWindowChrome.Brush(entry.Primary ? "IMaoCanvasBrush" : "IMaoTextBrush", entry.Primary ? 0x10151Du : 0xE7F0F7u);
        }
        if (!failedReturn) notice.Text = next.Computing ? "ルートを計算中です。しばらくお待ちください…" :
            !string.IsNullOrWhiteSpace(next.Message) ? next.Message : "左スティックで選択 · A 決定 · B 前の階層に戻る";
        RebuildNavigation();
        notice.Text = formatButtons(notice.Text);
    }

    /// <summary>
    /// The route list: the current route at the top (with the actions that make sense for it) and
    /// every saved route below, each row showing what the route is made of.
    /// </summary>
    public void RenderRoutes(RoutePlanningState next, bool routeFilterActive = false,
        string filteredRouteName = "", int filteredKindCount = 0)
    {
        state = next;
        if (Page != "routes" || CanvasTool != "pan") return;
        routesHeader.Children.Clear();
        routesCurrentKindsIcons.Children.Clear();
        routes.Children.Clear();
        savedRows.Clear();

        var current = next.CurrentRoute;
        routesCurrent.Text = current is { } route
            ? $"現在のルート：{(string.IsNullOrWhiteSpace(route.Name) ? route.Id : route.Name)}" +
              (next.CurrentRouteIsPreview ? "（未開始のプレビュー）" : "")
            : "現在のルート：まだルートがありません。先にプレビューを生成するか、大地図で手描きしてください。";
        if (current is not null)
        {
            // A route that is already saved carries type descriptors resolved by the core, so the
            // row for the current route is the same row the list shows. A preview has never been
            // written to disk and a drawing is not finished, so both fall back to the bare
            // identifiers they hold.
            var kinds = next.SavedRoutes.FirstOrDefault(saved => saved.Id == current.Id)?.Kinds ?? [];
            routesCurrentKinds.Text = current.Stops.Length == 0 ? "" :
                $"{current.Stops.Length} 地点 · {DescribeKinds(kinds)}";
            foreach (var kind in kinds) AddKindBadge(routesCurrentKindsIcons, kind);
            if (next.CurrentRouteIsPreview) routesHeader.Children.Add(MakeButton("このルートを保存", "saveCurrent"));
            else routesHeader.Children.Add(MakeButton("このルートを削除", "deleteCurrent"));
        }
        routesHeader.Children.Add(MakeButton("リストを更新", "list"));
        routesHeader.Children.Add(MakeButton("ルート計画に戻る", "page:route"));
        var editable = !next.CurrentRouteIsPreview && current is not null &&
            next.SavedRoutes.Any(saved => saved.Id == current.Id && saved.HandDrawn && !saved.Corrupt) &&
            !next.HandDrawnActive && !next.HandDrawnPending;
        routesHeader.Children.Add(MakeButton("ルートを変更", "edit:" + (current?.Id ?? ""),
            "現在選択中の手描きルートを変更", editable));

        routesHeader.Children.Add(MakeButton("完了状態をリセット", "resetDaily", "現在のルート内の指定地点の完了状態をリセット",
            current is { RefreshableCount: > 0 } && !next.CurrentRouteIsPreview && !next.HandDrawnActive && !next.HandDrawnPending && !next.Computing));

        routes.Children.Add(routesCurrent);
        if (routeFilterActive)
        {
            routesFilter.Text = $"ナビ中は「{(filteredRouteName.Length > 0 ? filteredRouteName : "这条路线")}”で使用する " +
                $"{filteredKindCount} 種類の地点；ナビゲーションを終了すると、元のフィルターに自動で戻ります。" +
                "フリーポイントにはアイコンがなく、常に番号付きの小さい円で表示されます。";
            routes.Children.Add(routesFilter);
        }
        if (current is not null)
        {
            routes.Children.Add(routesCurrentKinds);
            routes.Children.Add(routesCurrentKindsIcons);
            routes.Children.Add(routesHeader);
        }
        else routes.Children.Add(routesHeader);

        var separator = new TextBlock { Text = "保存済みのルート", FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        routes.Children.Add(separator);
        if (next.SavedRoutes.Length == 0)
        {
            routesEmpty.Text = "保存済みのルートはまだありません。プレビュー生成後に「このルートを保存」するか、全体マップで手描きしてください。";
            routes.Children.Add(routesEmpty);
        }
        // Which collection the player is in is the thing that decides where the next save lands, so it
        // sits above the list rather than behind a filter button, and the list itself shows that
        // collection: a row from somewhere else would make "保存到当前合集" mean nothing.
        routes.Children.Add(new TextBlock { Text = "コレクション", FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        routesCollections.Children.Clear();
        foreach (var collection in next.Collections)
        {
            var chip = MakeButton(collection.Name + (collection.RouteCount > 0 ? $"（{collection.RouteCount}）" : ""),
                "collection:" + collection.Id, $"{collection.Name}、ルート {collection.RouteCount} 件" +
                (collection.Current ? "、現在のコレクション" : formatButtons("、Aで入る")));
            chip.Background = GamepadWindowChrome.Brush(collection.Current ? "IMaoAccentBrush" : "IMaoSurfaceBrush",
                collection.Current ? 0x63D8E8u : 0x19222Eu);
            chip.Foreground = GamepadWindowChrome.Brush(collection.Current ? "IMaoCanvasBrush" : "IMaoTextBrush",
                collection.Current ? 0x10151Du : 0xE7F0F7u);
            routesCollections.Children.Add(chip);
        }
        routes.Children.Add(routesCollections);
        routesAutoRotate.IsChecked=next.Collections.FirstOrDefault(c=>c.Id==next.CurrentCollection)?.AutoRotate??false;
        routes.Children.Add(routesAutoRotate);
        var mine = next.SavedRoutes.Where(saved => saved.Collection == next.CurrentCollection).ToArray();
        var elsewhere = next.SavedRoutes.Length - mine.Length;
        separator.Text = $"「{CurrentCollectionName(next)}」内のルート（{mine.Length} 件）" +
            (elsewhere > 0 ? $" · 他のコレクションにあと {elsewhere} 件" : "");
        if (next.SavedRoutes.Length > 0 && mine.Length == 0)
        {
            routesEmpty.Text = "このコレクションにはまだルートがありません。別のコレクションでルートをクリックして案内を開始するか、現在のプレビューに「このルートを保存」を使ってください。";
            routes.Children.Add(routesEmpty);
        }
        foreach (var saved in mine)
        {
            var row = BuildSavedRow(saved, current?.Id == saved.Id);
            savedRows.Add((row, saved));
            routes.Children.Add(row);
        }

        // Drawing by hand starts here and continues on the big map: click a spot, or press the key,
        // to record a point.
        routes.Children.Add(new TextBlock { Text = "手描きルート", FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        routesHand.Text = next.HandDrawnActive
            ? $"{(next.HandEditingRouteId.Length>0?"ルートを変更":"手绘")}：キャンバスには地点が {next.HandDrawnCount} 件あります。クリックして地点を作成または選択し、地点を長押しして別の地点へドラッグすると接続できます。" +
              "Ctrl+Zで編集を元に戻します。地点にホバーしてBackspaceを2回押すと削除。Escで編集を終了し、下書きを保持します。"
            : next.HandDrawnPending
                ? $"編集下書きには地点が {next.HandDrawnCount} 件あります。編集の継続、保存、破棄ができます。未接続の地点は残りますが、案内には参加しません。"
                : $"ルートの種類を選んで全体マップに戻ります。クリックで地点を作成し、地点を押したままドラッグすると方向付きの線が引けます。{HotkeyLabel} でも地点を追加できます。" +
                  "数字は接続順にリアルタイム更新されます。収集物以外のアイコンは全体マップ左側で選択してください。";
        routesName.IsReadOnly=next.HandEditingRouteId.Length>0;
        if(routesName.IsReadOnly)routesName.Text=next.HandEditingRouteName;
        routes.Children.Add(routesHand);
        routes.Children.Add(routesName);
        routesHandButtons.Children.Clear();
        if (next.HandDrawnActive)
        {
            routesHandButtons.Children.Add(MakeButton("最近の編集を元に戻す", "handUndo", null, next.HandCanUndo));
            routesHandButtons.Children.Add(MakeButton("手描きを終了", "handFinish"));
        }
        else if (next.HandDrawnPending)
        {
            routesHandButtons.Children.Add(MakeButton("描画を続ける", "handStart"));
            // The button says where the drawing will land: "保存到当前合集" is only true if the player
            // can see which collection that is at the moment they press it.
            routesHandButtons.Children.Add(MakeButton(next.HandEditingRouteId.Length>0?"変更を保存":$"「{CurrentCollectionName(next)}」に保存", "handCommit", null, next.HandCanCommit));
            routesHandButtons.Children.Add(MakeButton(next.HandEditingRouteId.Length>0?"変更を破棄":"今回の手描きを破棄", "handDiscard"));
        }
        else
        {
            routesHandButtons.Children.Add(MakeButton("収集物ルートを描く", "handStart:collectible"));
            routesHandButtons.Children.Add(MakeButton("収集物以外のルートを描画", "handStart:daily"));
        }
        routes.Children.Add(routesHandButtons);
        RebuildNavigation();
    }

    /// <summary>The key the player presses to record a point, as the settings show it.</summary>
    private string HotkeyLabel => RuntimeConfiguration.HotkeyName(core.Configuration.ManualRouteKey);

    /// <summary>The current collection's name, as the buttons that save into it should say it.</summary>
    private static string CurrentCollectionName(RoutePlanningState state) =>
        state.Collections.FirstOrDefault(collection => collection.Current)?.Name ?? "既定のコレクション";

    /// <summary>The hand-drawn route's name as typed in the list page.</summary>
    public string HandRouteName => routesName.Text ?? "";

    private Button BuildSavedRow(SavedAutomaticRoute saved, bool current)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock
        {
            Text = (current ? "● " : "") + (string.IsNullOrWhiteSpace(saved.Name) ? saved.Id : saved.Name),
            FontSize = 17, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock { Text = saved.DetailLabel, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        foreach (var kind in saved.Kinds) AddKindBadge(badges, kind);
        if (saved.Kinds.Length == 0)
            badges.Children.Add(new TextBlock { Text = saved.HandDrawn ? "自由地点 · " + (saved.RouteCategory=="collectible"?"收集物":"毎日更新") : "地点の種類なし", FontSize = 13 });
        stack.Children.Add(badges);
        var row = new Button
        {
            Content = stack, Tag = "switch:" + saved.Id, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left, MinHeight = 40, Padding = new Thickness(14, 8, 14, 8),
            CornerRadius = new CornerRadius(9), IsEnabled = !saved.Corrupt
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, saved.Label + " " + saved.DetailLabel);
        row.Click += async (_, _) => { if (CanInteract || failedReturn) await command("switch:" + saved.Id); };
        return row;
    }

    /// <summary>
    /// A point type as the route list shows it: the icon the map filter uses for the same
    /// identifier, plus its display name. A type with no icon (or an identifier the catalogue does
    /// not know) still shows its name, so a row never looks empty.
    /// </summary>
    private void AddKindBadge(Panel host, RouteKindSummary kind)
    {
        var badge = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        if (kind.HasIcon)
        {
            var icon = LoadIcon(kind.IconPath!);
            if (icon is not null) badge.Children.Add(new Image { Source = icon, Width = 22, Height = 22, Stretch = Stretch.Uniform });
            else KindDiagnostic?.Invoke($"icon-load-failed nameId={kind.NameId} path={kind.IconPath}");
        }
        else if (kind.NameId.Length > 0) KindDiagnostic?.Invoke($"no-icon nameId={kind.NameId} name={kind.Name}");
        badge.Children.Add(new TextBlock { Text = kind.Label, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        host.Children.Add(badge);
    }

    /// <summary>
    /// Reads an icon file into an image. The bytes are read here rather than handing the image a
    /// file URI: the shell runs without a package identity, where the image loader has no
    /// filesystem access to grant, and a failed load is silent — the badge would just show text.
    /// </summary>
    private static BitmapImage? LoadIcon(string path)
    {
        if (iconCache.TryGetValue(path, out var cached)) return cached;
        BitmapImage? image = null;
        try
        {
            using var stream = File.OpenRead(path);
            image = new BitmapImage();
            image.SetSource(stream.AsRandomAccessStream());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            image = null;
        }
        iconCache[path] = image;
        return image;
    }

    private static readonly Dictionary<string, BitmapImage?> iconCache = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Where a badge reports why it showed text instead of an icon.</summary>
    internal Action<string>? KindDiagnostic { get; set; }

    /// <summary>Resolves point-type identifiers to the names and icons the filter uses.</summary>
    private static string DescribeKinds(IReadOnlyList<RouteKindSummary> kinds) =>
        kinds.Count == 0 ? "絞り込める地点の種類がありません" : string.Join("、", kinds.Select(kind => kind.Label));

    public bool TryBackWithinControl() => Page == "filter" && filter.HandleGamepad(GamepadAction.Back);
    public async Task HandleGamepadAsync(GamepadAction action)
    {
        if (!CanInteract) return;
        if (action == GamepadAction.Back)
        { if (!TryBackWithinControl()) await command("back"); return; }
        if (failedReturn)
        { if (action == GamepadAction.Accept) await command("close"); return; }
        if (Page == "filter") { filter.HandleGamepad(action); return; }
        RebuildNavigation();
        if (navigation.Count == 0) return;
        if (action == GamepadAction.Accept) { await command(navigation.CurrentKey); return; }
        int delta = action is GamepadAction.Left or GamepadAction.Up ? -1 : action is GamepadAction.Right or GamepadAction.Down ? 1 : 0;
        if (delta != 0)
        {
            // Navigate by visual row where possible; retain deterministic fallback before layout.
            // 选择规则本身放在 GamepadDirectionSelection 里（纯函数，有单测），这里只负责测量几何。
            var current = (Control)navigation.CurrentControl!;
            var origin = current.TransformToVisual(root).TransformPoint(new(0, 0));
            double cx = origin.X + current.ActualWidth / 2, cy = origin.Y + current.ActualHeight / 2;
            var offsets = new List<(double X, double Y)>();
            for (int i = 0; i < navigation.Count; i++)
            {
                var button = (Control)navigation[i].Control;
                var point = button.TransformToVisual(root).TransformPoint(new(0, 0));
                offsets.Add((point.X + button.ActualWidth / 2 - cx, point.Y + button.ActualHeight / 2 - cy));
            }
            var fromKey = navigation.CurrentKey;
            var chosen = GamepadDirectionSelection.Select(offsets, action, navigation.Index);
            navigation.Select(chosen >= 0 ? chosen : navigation.Index + delta);
            // 诊断：把"这一页到底有没有那个方向的相邻按钮"写进日志，避免只能靠猜。
            // 必须带上 label：两个按钮可以共用同一个指令键（都是 new），只记键会把"移过去了"
            // 和"没动"写成同一行，正是这次误判的由来。
            DirectionDiagnostic?.Invoke(
                $"page={Page} action={action} index={navigation.Index} label='{Label(navigation.CurrentControl)}' " +
                $"from='{fromKey}' to='{navigation.CurrentKey}' " +
                $"geometricNeighbour={chosen >= 0} usedIndexFallback={chosen < 0} " +
                $"offsets=[{string.Join(" ", offsets.Select(offset => "(" + (int)Math.Round(offset.X) + "," + (int)Math.Round(offset.Y) + ")"))}]");
            FocusCurrent();
        }
    }

    private static string Label(object? control) => control is ContentControl button ? button.Content?.ToString() ?? "" : "";

    private void RebuildNavigation()
    {
        var entries = new List<GamepadNavigationList.Entry>();
        // The route list is vertical, so only the container's own buttons take part in the
        // navigation ring; the rows are reached with up/down, which is what the scroll viewer
        // already does when a row button holds focus.
        var children = Page switch
        {
            "home" => home.Children,
            "routes" => routesHeader.Children,
            _ => routeButtons.Children
        };
        foreach (var button in children.OfType<Button>().Where(b => b.IsEnabled && b.Visibility == Visibility.Visible))
            entries.Add(new(button, (string)button.Tag));
        if (Page == "routes")
        {
            entries.Add(new(routesAutoRotate,"autoRotate"));
            // The collection chips take part in the ring too: choosing a collection is the one thing
            // on this page that changes what the next save does.
            foreach (var button in routesCollections.Children.OfType<Button>()
                         .Where(b => b.IsEnabled && b.Visibility == Visibility.Visible))
                entries.Add(new(button, (string)button.Tag));
            foreach (var button in routesHandButtons.Children.OfType<Button>().Where(b=>b.IsEnabled))entries.Add(new(button,(string)button.Tag));
            foreach (var button in SavedRowButtons.Where(b => b.IsEnabled && b.Visibility == Visibility.Visible))
                entries.Add(new(button, (string)button.Tag));
        }
        entries.Add(new(back, "back")); entries.Add(new(close, "close"));
        navigation.Rebuild(entries);
    }

    public void FocusCurrent()
    {
        if (closed || IsAnimating || failedReturn) return;
        if (Page == "filter") { filter.FocusGamepad(); return; }
        RebuildNavigation();
        for (int i = 0; i < navigation.Count; i++)
        {
            var button = (Control)navigation[i].Control;
            button.BorderThickness = new Thickness(i == navigation.Index ? 2 : 1);
            button.BorderBrush = GamepadWindowChrome.Brush(i == navigation.Index ? "IMaoAccentBrush" : "IMaoBorderBrush", i == navigation.Index ? 0x63D8E8u : 0x304052u);
        }
        if (navigation.Count > 0)
        {
            var button = (Control)navigation.CurrentControl!;
            button.Focus(FocusState.Programmatic); button.StartBringIntoView();
        }
    }

    public bool LayoutForGame()
    {
        if (game == 0 || !GetClientRect(game, out var rect)) return false;
        var origin = new PointNative();
        if (!ClientToScreen(game, ref origin)) return false;
        double scale = effectiveScale = OverlayUiScale.Effective(GetDpiForWindow(game), rect.Right, rect.Bottom, core.Configuration.ToolsScalePercent);
        scaleHost.SetScale(scale);
        double availableWidth = Math.Max(1, rect.Right / scale - 32);
        double width = Math.Min(Page == "home" ? 600 : 1000, availableWidth);
        double wantedHeight = CanvasTool != "pan" ? 190 : Page switch
        {
            "home" => width < 560 ? 320 : 225,
            "filter" => 520,
            // The list is the one page that is meant to be big: it holds the collection bar, the
            // current route, every saved route of the collection and the controls that act on them.
            "routes" => 700,
            _ => 370
        };
        double height = Math.Min(wantedHeight, Math.Max(1, rect.Bottom / scale - 96));
        int w = Math.Clamp((int)Math.Round(width * scale), 1, Math.Max(1, rect.Right));
        int bottomInset = Math.Min((int)Math.Round(24 * scale), Math.Max(0, rect.Bottom / 4));
        int h = Math.Clamp((int)Math.Round(height * scale), 1, Math.Max(1, rect.Bottom - bottomInset));
        var next = new RectInt32(origin.X + (rect.Right - w) / 2, origin.Y + rect.Bottom - bottomInset - h, w, h);
        bool changed = !next.Equals(finalBounds);
        finalBounds = next;
        if (!IsAnimating && !closed && changed) ApplyBounds(next);
        return changed;
    }

    private RectInt32 LauncherBounds()
    {
        if (!GetClientRect(game, out var viewport)) return finalBounds;
        var origin = new PointNative();
        if (!ClientToScreen(game, ref origin)) return finalBounds;
        double scale = Math.Max(0.001, Math.Min(effectiveScale, Math.Min(viewport.Right / 56.0, viewport.Bottom / 80.0)));
        int diameter = Math.Max(1, (int)Math.Round(56 * scale));
        return new RectInt32(origin.X + (viewport.Right - diameter) / 2,
            origin.Y + viewport.Bottom - (int)Math.Round(24 * scale) - diameter, diameter, diameter);
    }
    private void ApplyBounds(RectInt32 rect)
    {
        AppWindow.MoveAndResize(rect);
        GeometryChanged?.Invoke();
    }

    public object PhysicalBounds()
    {
        GetWindowRect(Handle, out var rect);
        return new { left = rect.Left, top = rect.Top, right = rect.Right, bottom = rect.Bottom };
    }

    public async Task AnimateAsync(bool expanding, CancellationToken token)
    {
        long generation = ++animationGeneration;
        IsAnimating = true; bodyHost.IsEnabled = false;
        bool animations = new UISettings().AnimationsEnabled;
        int duration = animations ? expanding ? 180 : 160 : 0;
        var large = finalBounds;
        var small = LauncherBounds();
        long start = Environment.TickCount64;
        try
        {
            do
            {
                token.ThrowIfCancellationRequested();
                if (closed || generation != animationGeneration) return;
                double t = duration == 0 ? 1 : Math.Clamp((Environment.TickCount64 - start) / (double)duration, 0, 1);
                double eased = 1 - Math.Pow(1 - t, 3);
                double progress = expanding ? eased : 1 - eased;
                int Mix(int a, int b) => (int)Math.Round(a + (b - a) * progress);
                ApplyBounds(new(Mix(small.X, large.X), Mix(small.Y, large.Y), Mix(small.Width, large.Width), Mix(small.Height, large.Height)));
                root.Opacity = Math.Clamp(progress * 2, 0, 1);
                if (t >= 1) break;
                await Task.Delay(16, token);
            } while (true);
        }
        finally
        {
            if (generation == animationGeneration && !closed)
            {
                IsAnimating = false; root.Opacity = 1;
                bodyHost.IsEnabled = !busy && !failedReturn;
                if (expanding) { ApplyBounds(finalBounds); FocusCurrent(); }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct PointNative { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref PointNative point);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
}
