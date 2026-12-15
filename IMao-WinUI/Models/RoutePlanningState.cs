using System.Text.Json;
using System.Text.Json.Serialization;

namespace IMao_WinUI.Models;
// The native core owns ordering, completion and persistence. These snapshots are display-only.
public sealed record RoutePlanningState
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    public string ProfileId { get; init; } = "local";
    public int SceneId { get; init; }
    public string SceneName { get; init; } = "";
    public bool Enabled { get; init; }
    public string Tool { get; init; } = "pan";
    public bool Computing { get; init; }
    public bool AutoReplanEnabled { get; init; }
    public bool AutoReplanComputing { get; init; }
    public string AutoReplanStatus { get; init; } = "disabled";
    /// <summary>
    /// 刷怪采集模式当前是否开着。它是**路线自己的设置**（随路线文件保存，见
    /// <c>AutoRoute::Plan::farmMode</c>），运行状态随导航结束而关：所以载入一条刷怪路线
    /// 会自动把它打开，而它不会跨导航留到别的路线上。
    /// </summary>
    public bool GapFillModeEnabled { get; init; }
    public bool GapFillCatalogAvailable { get; init; }
    public int GapFillVisibleCount { get; init; }
    public string GapFillCatalogError { get; init; } = "";
    public bool FarmMode { get; init; }
    public ulong OrderRevision { get; init; }
    public RouteStop? PreviousTarget { get; init; }
    public ulong Revision { get; init; }
    public ulong Generation { get; init; }
    public string Message { get; init; } = "ゲームの大地図を開いてから地点選択を開始してください。キーボード／マウスでは下部中央の丸いボタン、コントローラーでは LB を押します。";
    public int SelectedCount { get; init; }
    public int HiddenCount { get; init; }
    public RouteStart Start { get; init; } = new();
    public RouteStop[] Selected { get; init; } = [];
    public AutomaticRoute? Preview { get; init; }
    public AutomaticRoute? Active { get; init; }
    public string NavigationStatus { get; init; } = "paused";
    public RouteStop? CurrentTarget { get; init; }
    /// <summary>
    /// The route the list page shows at the top: the active route, or — when nothing is active —
    /// the preview the player has generated but not started. Saving and deleting act on this one.
    /// </summary>
    public AutomaticRoute? CurrentRoute { get; init; }
    /// <summary>True when <see cref="CurrentRoute"/> is a generated preview rather than the active route.</summary>
    public bool CurrentRouteIsPreview { get; init; }
    /// <summary>True while the player is drawing a route by hand and every click records a point.</summary>
    public bool HandDrawnActive { get; init; }
    /// <summary>
    /// True when a drawing was left (Escape) but not saved yet. The list offers to save or discard
    /// it, which is the whole reason leaving must keep the points.
    /// </summary>
    public bool HandDrawnPending { get; init; }
    /// <summary>How many points the hand-drawn drawing holds so far.</summary>
    public int HandDrawnCount { get; init; }
    public ulong HandRevision { get; init; }
    public bool HandCanUndo { get; init; }
    public bool HandCanCommit { get; init; }
    public string HandEditingRouteId { get; init; } = "";
    public string HandEditingRouteName { get; init; } = "";
    public HandRouteEditorState HandEditor { get; init; } = new();
    public bool HandDrawnTypeChoosing { get; init; }
    public string HandCategory { get; init; } = "daily";
    public string HandIcon { get; init; } = "number";
    /// <summary>
    /// Which collection a newly saved route will be filed under, and the collections that exist for
    /// this record book. Both come from the core, which owns the index: the default collection is
    /// emitted like any other row so nothing on this side has to know how it is special.
    /// </summary>
    public ulong CollectionOrderRevision { get; init; }
    public string CurrentCollection { get; init; } = "default";
    public RouteCollection[] Collections { get; init; } = [];
    /// <summary>
    /// What the last <c>importInspect</c> found, or null when no package is waiting on a decision.
    /// The file's kind, its collection name and the collection it would collide with all live here:
    /// the shell never opens a route package itself.
    /// </summary>
    public RouteBundleTransfer? Transfer { get; init; }
    public SavedAutomaticRoute[] SavedRoutes { get; init; } = [];

    public static RoutePlanningState FromJson(JsonElement data) =>
        data.Deserialize<RoutePlanningState>(JsonOptions) ?? throw new JsonException("自動ルート状態が空です");

    public string NavigationLabel => NavigationStatus switch
    {
        "waitingForLocation" => "同じシーンでの有効な位置特定を待っています",
        "navigating" => "ナビ中",
        "finished" => "ルートの目標はすべて処理済みです",
        _ => "一時停止中"
    };

    /// <summary>
    /// 路线是否处于"指引中"。只有这时才允许把攻略回退到路线当前目标：
    /// 路线暂停/结束后，"当前目标"不再是玩家正在跟着走的下一个点，凭它弹出一份攻略
    /// 会让玩家莫名其妙（实机反馈）。`waitingForLocation` 也算指引中——进大地图会清掉
    /// 玩家定位，但那条路线仍在指引，这正是大地图上按攻略键要能用的原因。
    /// </summary>
    public static bool IsGuiding(string? navigationStatus) =>
        navigationStatus is "navigating" or "waitingForLocation";

    public bool Guiding => IsGuiding(NavigationStatus);

    public string AutoReplanLabel => !AutoReplanEnabled ? "リアルタイム計画をオフにしました" : AutoReplanComputing ? "ルートを調整しています" : AutoReplanStatus switch
    {
        "waitingForLocation" => "信頼できる位置特定を待っています",
        "paused" => "リアルタイム計画を一時停止しました",
        "saveFailed" => "保存に失敗しました。元のルートを保持します",
        "nearTarget" => "現在の目標に近づきました",
        "editing" => "地点選択中はリアルタイム計画を一時停止",
        "confirmingTarget" => "より適した目標を確認しています",
        "cooldown" => "新しい目標へ進む",
        _ => "リアルタイム計画を有効にしました"
    };
}

public sealed record RouteStart
{
    public bool Valid { get; init; }
    public int SceneId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public string Source { get; init; } = "";
    public long ConfirmedUnixMs { get; init; }
    public ulong Generation { get; init; }
}

public sealed record RouteStop
{
    public string StopKind { get; init; } = "catalog";
    public string RouteId { get; init; } = "";
    public string FreeCategory { get; init; } = "daily";
    public string FreeIcon { get; init; } = "number";
    public bool IsFree => StopKind == "free";
    public string Key { get; init; } = "";
    public int StateId { get; init; }
    public string PointId { get; init; } = "";
    public string NameId { get; init; } = "";
    public string Name { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }
    public int CountryId { get; init; }
    public string FloorId { get; init; } = "";
    public string Level { get; init; } = "";
    public bool Completed { get; init; }
    public bool Skipped { get; init; }
    public int Order { get; init; }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? (string.IsNullOrWhiteSpace(NameId) ? PointId : NameId) : Name;
    public string FloorLabel => string.IsNullOrWhiteSpace(Level) ? "不明" : Level;
    public string Description => IsFree ? $"{DisplayName} · {(FreeCategory == "collectible" ? "一次性收集，完成长期保留" : "每日凌晨 04:00 刷新")}" :
        $"{DisplayName} · フロア：{FloorLabel} · ID {PointId}";
    public string StatusLabel => Completed ? "完了済み" : Skipped ? "スキップ済み" : "未訪問";
    public string ListLabel => $"{(Order > 0 ? $"{Order}. " : "")}{Description} · {StatusLabel}";
}

public sealed record RouteResetGroup
{
    public string Name { get; init; } = "";
    public int Count { get; init; }
}

public sealed record AutomaticRoute
{
    public RouteResetGroup[] ResetGroups { get; init; } = [];
    public int RefreshableCount { get; init; }
    public bool FilterByRoute { get; init; } = true;
    public bool HandDrawn { get; init; }
    public string Collection { get; init; } = "default";
    public string RouteCategory { get; init; } = "daily";
    public bool LegacyHandDrawn { get; init; }
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public int SceneId { get; init; }
    public string SceneName { get; init; } = "";
    public RouteStart Start { get; init; } = new();
    public RouteStop[] Stops { get; init; } = [];
    public double PlanarLength { get; init; }
}

/// <summary>
/// One point type a route visits, as the core describes it: the identifier the map filter and the
/// icon manifest use, the name the game shows, and the icon file the map itself draws. The core
/// resolves these because the icon manifest knows far more types than the filter catalogue does —
/// resolving on this side would leave most route rows with no icon at all.
/// </summary>
public sealed record RouteKindSummary
{
    public string NameId { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>
    /// Absolute path of the icon the map draws for this type. The name is spelled out because the
    /// serializer matches properties to keys by name: "icon" would not otherwise reach "IconPath",
    /// and the loss is silent — the row simply shows text instead of an icon.
    /// </summary>
    [JsonPropertyName("icon")]
    public string? IconPath { get; init; }
    public string Label => string.IsNullOrWhiteSpace(Name) ? NameId : Name;
    public string IconUri
    {
        get
        {
            if (IconPath is not { Length: > 0 } path) return "";
            // Absolute Windows paths need the two-argument Uri constructor: Uri.TryCreate with
            // UriKind.Absolute rejects them, which silently turns every icon into plain text.
            try { return new Uri(path).AbsoluteUri; }
            catch (UriFormatException) { return ""; }
        }
    }
    public bool HasIcon => IconUri.Length > 0;
}

public sealed record SavedAutomaticRoute
{
    public string RouteCategory { get; init; } = "daily";
    public bool LegacyHandDrawn { get; init; }
    public string FreePointSummary { get; init; } = "";
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public int SceneId { get; init; }
    public string SceneName { get; init; } = "";
    /// <summary>
    /// Which collection the route is filed under, as the core resolved it. A file that names a
    /// collection the index does not know arrives here already mapped onto the default one, so a
    /// corrupt or hand-edited route stays visible instead of falling out of every list at once.
    /// </summary>
    public string Collection { get; init; } = "default";
    /// <summary>How many points the route visits, free points included.</summary>
    public int StopCount { get; init; }
    /// <summary>The distinct point types it visits, in the order they first appear.</summary>
    public RouteKindSummary[] Kinds { get; init; } = [];
    /// <summary>True when the player drew this route by hand rather than planning it.</summary>
    public bool HandDrawn { get; init; }
    /// <summary>The file could not be read; the row stays visible so it can still be deleted.</summary>
    public bool Corrupt { get; init; }
    public string Label => $"{(string.IsNullOrWhiteSpace(Name) ? Id : Name)} · {SceneName}";
    /// <summary>
    /// Row title. <see cref="Current"/> marks the route the list opens on — the one being followed, or the
    /// generated preview — and the dot is the only cue for "this is the one you are on". It is set while
    /// rendering rather than derived, because a single row cannot see the state that holds both routes.
    /// </summary>
    public string DisplayLabel => (Current ? "● " : "") + (string.IsNullOrWhiteSpace(Name) ? Id : Name);
    [JsonIgnore] public bool Current { get; set; }
    /// <summary>Ticked in the batch bar. Only meaningful while the list is in batch mode.</summary>
    [JsonIgnore] public bool Selected { get; set; }
    /// <summary>Whether the list is in batch mode, so the row shows a checkbox instead of plain text.</summary>
    [JsonIgnore] public bool Batch { get; set; }
    public string KindLabel => Kinds.Length == 0 ? (HandDrawn ? "自由地点" : "地点の種類なし")
        : string.Join("、", Kinds.Select(kind => kind.Label));
    public string DetailLabel => $"{StopCount} 地点 · {(string.IsNullOrWhiteSpace(SceneName) ? "未知地图" : SceneName)} · " +
        (HandDrawn ? "手描き · " + (LegacyHandDrawn ? "旧形式互換" : RouteCategory=="collectible" ? "收集物" : "収集物以外") + (FreePointSummary.Length>0 ? " · " + FreePointSummary : "") : "自動") + (Corrupt ? " · ファイル破損" : "");
}

/// <summary>
/// One collection as the route list shows it. The default collection arrives like any other row —
/// it is only special in that the core always reports it and never lets it be renamed or deleted.
/// </summary>
public sealed record RouteCollection
{
    public bool AutoRotate { get; init; }
    public ulong OrderRevision { get; init; }
    public string Id { get; init; } = "default";
    public string Name { get; init; } = "";
    public int RouteCount { get; init; }
    /// <summary>The collection a newly saved route lands in.</summary>
    public bool Current { get; init; }
    /// <summary>The default collection: always present, never renamable, never deletable.</summary>
    public bool System { get; init; }
    [JsonIgnore] public bool Selected { get; set; }
    public string DisplayLabel => (Current ? "● " : "") + Name;
    public string DetailLabel => System ? $"{RouteCount} 件 · デフォルト" : $"{RouteCount} 件";
    /// <summary>Whether this row can be renamed or deleted at all, which the buttons ask before acting.</summary>
    public bool Editable => !System;
}

/// <summary>The collection an imported package would land on that already has its name.</summary>
public sealed record RouteBundleConflict
{
    public string CollectionId { get; init; } = "";
    public string Name { get; init; } = "";
    public int RouteCount { get; init; }
}

/// <summary>
/// What the core found inside a route package, before anything was written. <see cref="Kind"/> is
/// <c>collection</c> or <c>routes</c> and decides which question the player is asked.
/// </summary>
public sealed record RouteBundleTransfer
{
    public string Kind { get; init; } = "routes";
    public string Path { get; init; } = "";
    public string CollectionName { get; init; } = "";
    public int RouteCount { get; init; }
    /// <summary>Routes in the package that could not be read, so a partial import is never silent.</summary>
    public int Skipped { get; init; }
    /// <summary>The collection whose name is already taken, or null when the name is free.</summary>
    public RouteBundleConflict? Conflict { get; init; }

    public bool IsCollection => Kind == "collection";
    /// <summary>How many routes the import would actually write.</summary>
    public int ImportableCount => Math.Max(0, RouteCount - Skipped);
    /// <summary>The name the package would arrive under, for the sentence the player is shown.</summary>
    public string PackageLabel => IsCollection && CollectionName.Length > 0 ? $"コレクション「{CollectionName}」" : "ルートパック";
    public string SkippedLabel => Skipped > 0 ? $"（ほかに {Skipped} 件は読み取れないためスキップします）" : "";
}

public sealed record HandRouteNodeState
{
    public string Id { get; init; } = "";
    public RouteStop Point { get; init; } = new();
}
public sealed record HandRouteEdgeState
{
    public string From { get; init; } = "";
    public string To { get; init; } = "";
}
public sealed record HandRouteEditorState
{
    public HandRouteNodeState[] Nodes { get; init; } = [];
    public HandRouteEdgeState[] Edges { get; init; } = [];
}
