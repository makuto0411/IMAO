using System.Text.Json.Serialization;

namespace IMao_WinUI.Models;

public sealed class CoreRuntimeStatus
{
    [JsonPropertyName("ocrBackend")]
    public OcrBackendStatus? OcrBackend { get; init; }

    [JsonPropertyName("diagnosticCapture")]
    public DiagnosticCaptureStatus? DiagnosticCapture { get; init; }

    [JsonPropertyName("resourceSnapshotId")]
    public string ResourceSnapshotId { get; init; } = "";

    [JsonPropertyName("resourcesReady")]
    public bool ResourcesReady { get; init; }

    [JsonPropertyName("sequence")]
    public long Sequence { get; init; }

    [JsonPropertyName("coreVersion")]
    public string CoreVersion { get; init; } = "-";

    [JsonPropertyName("coreState")]
    public string CoreState { get; init; } = "connecting";

    [JsonPropertyName("gameState")]
    public string GameState { get; init; } = "unknown";

    [JsonPropertyName("localization")]
    public string Localization { get; init; } = "waiting";

    [JsonPropertyName("quality")]
    public string Quality { get; init; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; init; } = "コアに接続しています";

    [JsonPropertyName("minimapMarkers")]
    public int MinimapMarkers { get; init; }

    [JsonPropertyName("mapMarkers")]
    public int MapMarkers { get; init; }

    [JsonPropertyName("frameMilliseconds")]
    public int FrameMilliseconds { get; init; }

    [JsonPropertyName("lastGoodAgeMilliseconds")]
    public int LastGoodAgeMilliseconds { get; init; }

    [JsonPropertyName("minimapRawKeypoints")]
    public int MinimapRawKeypoints { get; init; }

    [JsonPropertyName("minimapRetainedKeypoints")]
    public int MinimapRetainedKeypoints { get; init; }

    [JsonPropertyName("minimapDynamicMaskPercent")]
    public int MinimapDynamicMaskPercent { get; init; }

    [JsonPropertyName("gameFocused")]
    public bool GameFocused { get; init; }

    [JsonPropertyName("statusBarEnabled")]
    public bool StatusBarEnabled { get; init; } = true;

    [JsonPropertyName("mapStatusBarEnabled")]
    public bool MapStatusBarEnabled { get; init; } = true;

    [JsonPropertyName("statusBallEnabled")]
    public bool StatusBallEnabled { get; init; }

    // 只有 CoreHost 确认叠加已经启动后，首页才切换到“停止”。
    // 资源加载或纯管道连接不能被误显示为“正在运行”。
    public bool IsRunning => CoreState is "running" or "startingOverlay" or "stopping";

    public string DisplayState => CoreState switch
    {
        "connecting" => "コアに接続しています",
        "ready" => "コアの準備完了",
        "waitingForGame" => "ゲームウィンドウを待っています",
        "startingOverlay" => "オーバーレイを起動しています",
        "loading" => "リソースを読み込み中",
        "running" => "実行中",
        "recovering" => "位置特定を復旧しています",
        "stopping" => "停止しています",
        "stopped" => "コアを停止しました",
        "faulted" => "コア障害",
        _ => CoreState
    };
}

public sealed class OcrBackendStatus
{
    [JsonPropertyName("requested")]
    public string Requested { get; init; } = "";
    [JsonPropertyName("backend")]
    public string Backend { get; init; } = "waiting";
    [JsonPropertyName("adapter")]
    public int Adapter { get; init; }
    [JsonPropertyName("fallback")]
    public string Fallback { get; init; } = "";

    public string DisplayText => Backend switch
    {
        "waiting" => "座標認識：初期化待ち",
        "failed" => $"座標認識：利用不可 · {Fallback}",
        _ => Requested == "cloud" ? "座標認識：クラウドゲーム強化（準備完了）" : "座標認識：デフォルト汎用（準備完了）"
    };
}

public sealed class DiagnosticCaptureStatus
{
    [JsonPropertyName("state")]
    public string State { get; init; } = "idle";
    [JsonPropertyName("directory")]
    public string Directory { get; init; } = "";
    [JsonPropertyName("elapsedMs")]
    public long ElapsedMs { get; init; }
    [JsonPropertyName("captureElapsedMs")]
    public long? CaptureElapsedMs { get; init; }
    [JsonPropertyName("peakQueuedBytes")]
    public long PeakQueuedBytes { get; init; }
    [JsonPropertyName("acceptedImages")]
    public long AcceptedImages { get; init; }
    [JsonPropertyName("durationMs")]
    public long DurationMs { get; init; } = 180000;
    [JsonPropertyName("savedImages")]
    public long SavedImages { get; init; }
    [JsonPropertyName("missingImages")]
    public long MissingImages { get; init; }
    [JsonPropertyName("queuedBytes")]
    public long QueuedBytes { get; init; }
    [JsonPropertyName("diskBytes")]
    public long DiskBytes { get; init; }
    [JsonPropertyName("error")]
    public string Error { get; init; } = "";
}
