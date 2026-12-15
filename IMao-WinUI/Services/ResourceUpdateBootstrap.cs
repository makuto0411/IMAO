using System.Diagnostics;
using System.Text.Json;
using IMao_WinUI.Core.Updates;
using IMao_WinUI.Helpers;

namespace IMao_WinUI.Services;

internal static class ResourceUpdateBootstrap
{
    public static BuildInfo ReadBuildInfo()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "build-info.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<BuildInfo>(File.ReadAllText(path), UpdateJson.Options)
            ?? throw new InvalidDataException("プログラムバージョン情報が無効です。") : new BuildInfo();
    }

    public static ResourceSnapshotService CreateSnapshots(string? resourceStateRoot = null)
    {
        var info = ReadBuildInfo();
        string assets = Path.Combine(AppContext.BaseDirectory, "Assets");
        string descriptor = Path.Combine(assets, "Updates", "bundled-snapshot.json");
        ResourceSnapshot bundled;
        if (File.Exists(descriptor))
        {
            var relative = JsonSerializer.Deserialize<ResourceSnapshot>(File.ReadAllText(descriptor), UpdateJson.Options)
                ?? throw new InvalidDataException("内蔵リソースの一覧が無効です。");
            if (!relative.Bundled || relative.FormatVersion != 1 || relative.BaselineId != info.BaselineId)
                throw new InvalidDataException("内蔵リソースがプログラムバージョンと一致しません。完全なパッケージを再インストールしてください。");
            bundled = relative with
            {
                BaselineRoot = assets,
                MapDataRoot = ResolveBundledPath(assets, relative.MapDataRoot),
                MapIconRoot = string.IsNullOrEmpty(relative.MapIconRoot) ? "" : ResolveBundledPath(assets, relative.MapIconRoot),
                MapFeatureRoot = string.IsNullOrEmpty(relative.MapFeatureRoot) ? "" : ResolveBundledPath(assets, relative.MapFeatureRoot),
                Packages = relative.Packages.Select(p => p with { Directory = ResolveBundledPath(assets, p.Directory) }).ToList()
            };
        }
        else
        {
            // Legacy/development bundles stay usable; production packaging requires the descriptor.
            var packages = new List<SnapshotPackage>();
            string features = Path.Combine(assets, "FeaturesDatas");
            foreach (var kind in new[] { "tile", "candidate" })
            {
                string registry = Path.Combine(features, kind == "tile" ? "kuro-tile-packs.json" : "candidate-packs.json");
                if (!File.Exists(registry)) continue;
                using var document = JsonDocument.Parse(File.ReadAllText(registry));
                foreach (var entry in document.RootElement.GetProperty("packs").EnumerateArray())
                {
                    string name = entry.GetString() ?? "";
                    if (name.Length == 0 || name != Path.GetFileName(name) || name.Contains('.')) continue;
                    string directory = kind == "tile" ? Path.Combine(features, "KuroTilePacks", name) : Path.Combine(features, name);
                    string manifest = Path.Combine(directory, "manifest.json");
                    if (!File.Exists(manifest) || !File.Exists(Path.Combine(directory, "visual-index.imx"))) continue;
                    using var data = JsonDocument.Parse(File.ReadAllText(manifest));
                    if (kind == "tile" && (!data.RootElement.TryGetProperty("referenceVerification", out var reference) ||
                        !reference.TryGetProperty("passed", out var passed) || passed.ValueKind != JsonValueKind.True)) continue;
                    // New independent scenes require an explicitly generated and validated production descriptor.
                    if (data.RootElement.TryGetProperty("scene", out var scene) && scene.GetString() != "World") continue;
                    packages.Add(new() { Id = name, Version = "bundled", Kind = kind, Directory = directory });
                }
            }
            bundled = new() { SnapshotId = "bundled-" + info.AppVersion, BaselineId = info.BaselineId,
                BaselineRoot = assets, MapDataRoot = Path.Combine(assets, "KuroMap"), Bundled = true, Packages = packages };
        }
        string stateRoot = resourceStateRoot ?? ResourceUpdateStatePaths.Resolve(AppContext.BaseDirectory, UserDataPaths.Root);
        return new ResourceSnapshotService(stateRoot, bundled, info.AppVersion, PreflightAsync, Path.Combine(AppContext.BaseDirectory, "IMao-CoreHost.exe"));
    }

    public static UpdateService CreateUpdater(ResourceSnapshotService snapshots, MirrorChyanCredentialVault credentials)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Updates", "trusted-keys.json");
        TrustedUpdateKeys keys = new();
        string? initializationError = null;
        try
        {
            keys = JsonSerializer.Deserialize<TrustedUpdateKeys>(File.ReadAllText(path), UpdateJson.Options)
                ?? throw new InvalidDataException("更新用公開鍵リストが無効です。");
            if (keys.Keys is null || keys.Keys.Count == 0) throw new InvalidDataException("信頼できる公開用公開鍵が設定されていません。");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            keys = new();
            initializationError = "更新機能は現在利用できません。完全版パッケージを再インストールしてください：" + error.Message;
        }
        // The CDK is read on demand rather than cached: the player can change it in the settings page while the
        // program is running, and the next update attempt should use what is there then.
        return new UpdateService(ReadBuildInfo(), keys.Keys, snapshots, initializationError: initializationError, cdkProvider: credentials.Read);
    }

    private static string ResolveBundledPath(string assets, string relative)
    {
        if (Path.IsPathRooted(relative)) throw new InvalidDataException("内蔵リソースのパスは相対パスでなければなりません。");
        string result = Path.GetFullPath(Path.Combine(assets, relative));
        if (!result.StartsWith(Path.GetFullPath(assets) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("内蔵リソースパスが範囲外です。");
        return result;
    }

    private static async Task PreflightAsync(string snapshotPath, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var checkToken = timeout.Token;
        string expectedId = JsonSerializer.Deserialize<ResourceSnapshot>(await File.ReadAllTextAsync(snapshotPath, checkToken), UpdateJson.Options)?.SnapshotId
            ?? throw new InvalidDataException("候補リソースのスナップショットが無効です。");
        string exe = Path.Combine(AppContext.BaseDirectory, "IMao-CoreHost.exe");
        using var process = new Process { StartInfo = new ProcessStartInfo(exe)
        {
            WorkingDirectory = AppContext.BaseDirectory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        } };
        process.StartInfo.ArgumentList.Add("--check-resource-snapshot");
        process.StartInfo.ArgumentList.Add(snapshotPath);
        if (!process.Start()) throw new IOException("リソース検証プロセスを起動できません。");
        using var registration = checkToken.Register(() => { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } });
        Task<string> output = process.StandardOutput.ReadToEndAsync(checkToken);
        Task<string> error = process.StandardError.ReadToEndAsync(checkToken);
        try { await process.WaitForExitAsync(checkToken).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw new TimeoutException("リソースの事前確認が5分を超えました。ディスクの状態を確認して再試行してください。"); }
        string report = await output.ConfigureAwait(false), diagnostic = await error.ConfigureAwait(false);
        if (process.ExitCode != 0)
            throw new InvalidDataException("候補マップリソースが完全検証に合格しませんでした：" + (report + " " + diagnostic).Trim());
        // Require a positive machine-readable response, not only process exit status.
        bool ready = false;
        foreach (string line in report.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                using var json = JsonDocument.Parse(line);
                ready |= json.RootElement.TryGetProperty("resourcesReady", out var value) && value.ValueKind == JsonValueKind.True &&
                    json.RootElement.TryGetProperty("resourceSnapshotId", out var id) && id.GetString() == expectedId;
            }
            catch (JsonException) { }
        }
        if (!ready) throw new InvalidDataException("リソース検証プロセスが準備完了の確認を返しませんでした。");
    }
}
