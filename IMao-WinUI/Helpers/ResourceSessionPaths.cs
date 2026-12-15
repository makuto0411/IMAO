using IMao_WinUI.Core.Updates;

namespace IMao_WinUI.Helpers;

/// <summary>Fixed before any map-dependent service is constructed; never changed during a session.</summary>
internal static class ResourceSessionPaths
{
    public static ResourceSnapshotService? Snapshots { get; private set; }
    public static string MapDataRoot => Snapshots?.Current.MapDataRoot ?? Path.Combine(AppContext.BaseDirectory, "Assets", "KuroMap");
    /// <summary>An empty snapshot root means the icons are still inside the map-data root.</summary>
    public static string MapIconRoot => Snapshots?.Current.MapIconRoot is { Length: > 0 } root ? root : MapDataRoot;
    public static void Initialize(ResourceSnapshotService snapshots)
    {
        if (Snapshots is not null) throw new InvalidOperationException("リソースセッションはすでに初期化されています。再起動後に切り替えてください。");
        Snapshots = snapshots;
    }
}
