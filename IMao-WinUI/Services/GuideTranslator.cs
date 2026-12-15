using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IMao_WinUI.Helpers;

namespace IMao_WinUI.Services;

/// <summary>
/// Machine-translates KuroBBS guide text (point names and descriptions) from
/// Chinese to Japanese for display. Only the guide text itself is sent to the
/// translation endpoint — no account, session or cookie data. Results are
/// cached on disk; any failure falls back to the original Chinese text.
/// Set environment variable IMAO_DISABLE_GUIDE_TRANSLATION=1 to opt out.
/// </summary>
internal static class GuideTranslator
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Dictionary<string, string>? cache;

    private static bool Disabled =>
        Environment.GetEnvironmentVariable("IMAO_DISABLE_GUIDE_TRANSLATION") == "1";

    private static string CachePath => Path.Combine(UserDataPaths.Root, "guide-translation-cache-ja.json");

    public static bool LooksChinese(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        bool han = false;
        foreach (char c in text)
        {
            if (c is >= '぀' and <= 'ヿ') return false; // already Japanese kana
            if (c is >= '㐀' and <= '鿿') han = true;
        }
        return han;
    }

    public static async Task<string> TranslateAsync(string text, CancellationToken token)
    {
        if (Disabled || !LooksChinese(text)) return text;
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        await Gate.WaitAsync(token);
        try
        {
            cache ??= LoadCache();
            if (cache.TryGetValue(key, out string? hit)) return hit;
        }
        finally { Gate.Release(); }

        string? translated = await RequestAsync(text, token);
        if (string.IsNullOrWhiteSpace(translated)) return text;

        await Gate.WaitAsync(token);
        try
        {
            cache ??= LoadCache();
            cache[key] = translated;
            SaveCache(cache);
        }
        finally { Gate.Release(); }
        return translated;
    }

    private static async Task<string?> RequestAsync(string text, CancellationToken token)
    {
        try
        {
            var builder = new StringBuilder();
            foreach (string chunk in Chunk(text, 1200))
            {
                string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=zh-CN&tl=ja&dt=t&q="
                    + Uri.EscapeDataString(chunk);
                using HttpResponseMessage response = await Http.GetAsync(url, token);
                if (!response.IsSuccessStatusCode) return null;
                string json = await response.Content.ReadAsStringAsync(token);
                using JsonDocument document = JsonDocument.Parse(json);
                // Response shape: [[["translated","original",...],...],...]
                foreach (JsonElement segment in document.RootElement[0].EnumerateArray())
                {
                    if (segment.ValueKind == JsonValueKind.Array && segment.GetArrayLength() > 0
                        && segment[0].ValueKind == JsonValueKind.String)
                        builder.Append(segment[0].GetString());
                }
            }
            return builder.Length > 0 ? builder.ToString() : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
            or JsonException or InvalidOperationException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static IEnumerable<string> Chunk(string text, int size)
    {
        for (int i = 0; i < text.Length; i += size)
            yield return text.Substring(i, Math.Min(size, text.Length - i));
    }

    private static Dictionary<string, string> LoadCache()
    {
        try
        {
            if (File.Exists(CachePath))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(CachePath))
                    ?? new Dictionary<string, string>();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return new Dictionary<string, string>();
    }

    private static void SaveCache(Dictionary<string, string> value)
    {
        try
        {
            Directory.CreateDirectory(UserDataPaths.Root);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(value));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
