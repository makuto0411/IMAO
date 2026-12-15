namespace IMao_WinUI.Helpers;

/// <summary>
/// Display-only Japanese names for values that arrive in Chinese from KuroBBS map
/// data. The underlying data values are never rewritten: they remain the keys used
/// for matching, ordering and synchronization. Unknown values pass through as-is.
/// </summary>
internal static class JapaneseDisplayNames
{
    private static readonly Dictionary<string, string> Exact = new(StringComparer.Ordinal)
    {
        // Filter categories (official catalog names)
        ["收集物"] = "収集物",
        ["探索"] = "探索",
        ["采集物"] = "採集物",
        ["敌人"] = "敵",
        ["强敌"] = "強敵",
        ["挑战"] = "挑戦",
        ["NPC及服务点"] = "NPC・サービス地点",
        ["补充分类"] = "補充分類",
        ["カテゴリ"] = "分類",
        ["角色"] = "キャラクター",
        ["武器"] = "武器",
        // Regions / areas
        ["オープンワールド"] = "オープンワールド",
        ["瑝瓏"] = "瑝瓏",
        ["今州"] = "今州",
        ["夢州"] = "夢州",
        ["ブラックショア"] = "ブラックショア",
        ["ブラックショア諸島"] = "ブラックショア諸島",
        ["テティスの底"] = "テティスの底",
        ["リナシータ"] = "リナシータ",
        ["ラグーナ"] = "ラグーナ",
        ["拉古那城"] = "ラグーナ城",
        ["セブン・ヒルズ"] = "セブン・ヒルズ",
        ["ロイ氷原"] = "ロイ氷原",
        ["ラハイロイ"] = "ラハイロイ",
        ["黯原"] = "黯原",
        ["隠海試験場"] = "隠海実験場",
        // Common floor/layer words
        ["地面"] = "地上",
        ["地下"] = "地下",
        ["上层"] = "上層",
        ["下层"] = "下層",
        ["中层"] = "中層",
        ["顶层"] = "最上層",
        ["底层"] = "最下層",
    };

    // Ordered longest-first so compound names are replaced before their parts.
    private static readonly (string Zh, string Ja)[] Fragments =
    [
        ("ブラックショア諸島", "ブラックショア諸島"),
        ("テティスの底", "テティスの底"),
        ("隠海試験場", "隠海実験場"),
        ("ロイ氷原", "ロイ氷原"),
        ("リナシータ", "リナシータ"),
        ("拉古那城", "ラグーナ城"),
        ("ブラックショア", "ブラックショア"),
        ("ラグーナ", "ラグーナ"),
        ("ラハイロイ", "ラハイロイ"),
        ("瑝瓏", "瑝瓏"),
        ("セブン・ヒルズ", "セブン・ヒルズ"),
        ("夢州", "夢州"),
        ("今州", "今州"),
        ("地下", "地下"),
        ("上层", "上層"),
        ("下层", "下層"),
        ("中层", "中層"),
        ("顶层", "最上層"),
        ("底层", "最下層"),
        ("地面", "地上"),
        ("区域", "エリア"),
        ("层", "層"),
    ];

    public static string For(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        if (Exact.TryGetValue(value, out string? exact)) return exact;
        string result = value;
        foreach ((string zh, string ja) in Fragments)
            result = result.Replace(zh, ja, StringComparison.Ordinal);
        return result;
    }
}
