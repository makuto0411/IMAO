namespace IMao_WinUI.Models;

public sealed record RuntimeConfiguration
{
    // 坐标识别模式：0 = 默认通用（原生高清），1 = 云游戏增强（低码率压缩画面）。
    public int OcrProfile { get; init; } = 0;
    // Bumped when a stored default changes meaning, or when a new setting is introduced whose default a
    // stored file could not have chosen. Version 2 promoted the capture method; version 3 promoted the
    // overlay presentation to DirectComposition; version 4 takes that promotion back, because the
    // measurement behind it does not describe the presentation that shipped. Version 5 introduces the
    // guide skip key: a file written before it has no such field, so the default (G) is ours rather than
    // the player's and may be dropped when it collides with a binding they did choose. A file written
    // before a bump carries a value that was never a deliberate choice, so the store migrates it once
    // and a player who changes the setting afterwards is recorded with the current version and never
    // migrated again.
    // 版本 7 将性能与刷新档位精简为三档（0 = 流畅优先，1 = 均衡默认，2 = 自定义）；
    // 旧 v6 的低占用（2）迁移到均衡（1），旧 v6 的自定义（3）迁移到自定义（2）。
    // 版本 8 将默认叠加层呈现方式切换为 DirectComposition（1），并保留自动回退与手动切回分层窗口（0）。
    public const int CurrentSchemaVersion = 8;
    public int ConfigVersion { get; init; } = CurrentSchemaVersion;

    // 1 = Windows Graphics Capture: it never asks the game window to render into a device context, and
    // startup falls back to BitBlt (0) on its own when it cannot produce a first frame.
    public int CaptureWay { get; init; } = 1;
    // 叠加层呈现方式：0 = 分层窗口（兼容），1 = DirectComposition（默认，帧节奏更稳且失败时自动回退分层窗口）。
    public int OverlayPresentMode { get; init; } = 1;
    // 性能与刷新档位：0 = 流畅优先，1 = 均衡（默认），2 = 自定义。
    public int PerformanceProfile { get; init; } = 1;
    // 自定义档位下的采集帧率上限（FPS，5–60）。
    public int CaptureMaxFps { get; init; } = 20;
    // 自定义档位下的坐标 OCR 识别间隔（毫秒，50–1000）。
    public int OcrUpdateCycle { get; init; } = 150;
    public int MapUpdateCycle { get; init; } = 80;
    public int MinMapUpdateCycle { get; init; } = 80;
    public bool MapEnabled { get; init; } = true;
    public bool MinMapEnabled { get; init; } = true;
    public bool SavedPointsEnabled { get; init; } = true;
    public bool StatusBarEnabled { get; init; } = true;
    // The bar the big map gets, kept apart from the one above so the player can have either, both or
    // neither. The bar everywhere else - startup and the transitions included - is the one above.
    public bool MapStatusBarEnabled { get; init; } = true;
    // The minimal overlay has no bar, only a ball at the minimap's corner. Off by default: the minimal
    // style is meant to show the markers and nothing else unless the player asks for the state to be
    // visible in game.
    public bool StatusBallEnabled { get; init; }
    public bool AutoReplanEnabled { get; init; }
    public bool GapFillModeEnabled { get; init; }
    public int NearestCompletionKey { get; init; } = 90;
    public int ManualRouteKey { get; init; } = 81;
    public int CurrentTargetGuideKey { get; init; } = 119;
    // 攻略窗口内长按跳过当前导航目标（手柄对应长按 Y）。原生不做按键处理，只保存绑定、
    // 做冲突校验并同步给攻略窗口。
    public int GuideSkipKey { get; init; } = 71;
    public int GuidePreviousImageKey { get; init; } = 33;
    public int GuideNextImageKey { get; init; } = 34;
    // 工具总开关（手柄 LB+按下RS 是固定和弦，这是键盘那一半，默认 F9）。
    public int ToggleEnabledKey { get; init; } = 120;
    public bool GamepadEnabled { get; init; }
    public int GamepadControllerIndex { get; init; } = -1;
    public string GamepadDeviceId { get; init; } = "";
    public GamepadButtonLayout GamepadButtonLayout { get; init; } = GamepadButtonLayout.Auto;
    public GamepadButtons GamepadEntryButton { get; init; } = GamepadButtons.LB;
    // How far from the player arrow (in minimap screen pixels) the completion key and
    // the guide key look for the nearest point they act on. 15 is what the tool always
    // used; the two keys are measured separately because they do different things.
    public int CompletionRangePixels { get; init; } = 15;
    public int GuideRangePixels { get; init; } = 15;
    // How far from the player arrow a route target counts as reached by the farming mode
    // ("刷怪采集"). Deliberately wider than the two ranges above: a monster camp or a herb
    // cluster is several icons wide, and the mode is meant to mark the whole cluster as the
    // player arrives. Same unit, so the player tunes it the same way.
    public int FarmRangePixels { get; init; } = 30;
    public int MinimapStatusScalePercent { get; init; } = 100;
    public int MapStatusScalePercent { get; init; } = 100;
    public int ToolsScalePercent { get; init; } = 100;
    public int GuideScalePercent { get; init; } = 100;
    public int HintScalePercent { get; init; } = 100;
    public int MapMarkerScalePercent { get; init; } = 100;
    public int MinimapMarkerScalePercent { get; init; } = 100;
    public int HandPaletteScalePercent { get; init; } = 100;
    public int HandNodeScalePercent { get; init; } = 100;
    public int StatusBallScalePercent { get; init; } = 100;

    public int MarkerMergeOverlapPercent { get; init; } = 50;

    /// <summary>
    /// 参与冲突校验的全部快捷键。校验、界面保存与"新增绑定"的迁移都读这一份列表，
    /// 以后再加绑定就只改这里一处（旧写法在校验与设置页各抄一遍字段名）。
    /// </summary>
    public static int[] HotkeyFields(RuntimeConfiguration value) => new[]
    {
        value.NearestCompletionKey, value.ManualRouteKey, value.CurrentTargetGuideKey, value.GuideSkipKey,
        value.GuidePreviousImageKey, value.GuideNextImageKey, value.ToggleEnabledKey
    };

    public void Validate()
    {
        if (MinimapStatusScalePercent is < 50 or > 200) throw new ArgumentException("MinimapStatus の拡大率は50–200%の範囲でなければなりません");
        if (MapStatusScalePercent is < 50 or > 200) throw new ArgumentException("MapStatus の拡大率は 50–200% の範囲にしてください");
        if (ToolsScalePercent is < 50 or > 200) throw new ArgumentException("Toolsの拡大率は50–200%の範囲でなければなりません");
        if (GuideScalePercent is < 50 or > 200) throw new ArgumentException("Guide の拡大率は50–200%の範囲でなければなりません");
        if (HintScalePercent is < 50 or > 200) throw new ArgumentException("Hintの拡大率は50–200%の範囲でなければなりません");
        if (MapMarkerScalePercent is < 50 or > 200) throw new ArgumentException("MapMarker の拡大率は50–200%の範囲でなければなりません");
        if (MinimapMarkerScalePercent is < 50 or > 200) throw new ArgumentException("MinimapMarker の拡大率は 50–200% の範囲にしてください");
        if (HandPaletteScalePercent is < 50 or > 200) throw new ArgumentException("HandPalette の拡大率は 50–200% の範囲にしてください");
        if (HandNodeScalePercent is < 50 or > 200) throw new ArgumentException("HandNode の拡大率は50–200%の範囲でなければなりません");
        if (StatusBallScalePercent is < 50 or > 200) throw new ArgumentException("StatusBall の拡大率は 50–200% の範囲にしてください");
        if (MarkerMergeOverlapPercent is < 1 or > 100)
            throw new ArgumentException("アイコン統合の重なりしきい値は 1–100 の範囲にしてください");
        if (CaptureWay is < 0 or > 1) throw new ArgumentException("スクリーンショット方式が無効です");
        if (OverlayPresentMode is < 0 or > 1) throw new ArgumentException("オーバーレイの表示方式が無効です");
        if (OcrProfile is < 0 or > 1) throw new ArgumentException("座標認識モードが無効です");
        if (PerformanceProfile is < 0 or > 2) throw new ArgumentException("パフォーマンスと更新の段階が無効です");
        if (CaptureMaxFps is < 5 or > 60) throw new ArgumentException("収集フレームレート上限は 5–60 FPS の範囲にしてください");
        if (OcrUpdateCycle is < 50 or > 1000) throw new ArgumentException("座標OCR認識間隔は50–1000ミリ秒の範囲でなければなりません");
        if (MapUpdateCycle is < 16 or > 1000 || MinMapUpdateCycle is < 16 or > 1000)
            throw new ArgumentException("更新間隔は16–1000ミリ秒の範囲でなければなりません");
        if (GamepadDeviceId is null || GamepadDeviceId.Length > 1024 || !Enum.IsDefined(GamepadButtonLayout))
            throw new ArgumentException("コントローラー機器またはヒントレイアウトが無効です");
        if (GamepadControllerIndex is < -1 or > 3)
            throw new ArgumentException("コントローラー番号は自動選択または1–4でなければなりません");
        if (CompletionRangePixels is < 5 or > 120 || GuideRangePixels is < 5 or > 120 || FarmRangePixels is < 5 or > 120)
            throw new ArgumentException("トリガー範囲は5–120ピクセルの範囲でなければなりません");
        if (GamepadEntryButton is not (GamepadButtons.LB or GamepadButtons.RB))
            throw new ArgumentException("コントローラーアシスタントの入口は LB または RB のみ対応しています");
        var keys = HotkeyFields(this);
        if (keys.Any(key => !IsSupportedHotkey(key)))
            throw new ArgumentException("ショートカットには英字、数字、F1–F12、PageUp、PageDown、または無効を指定できます。M はマップ状態の補助、F10 は診断スクリーンショットに使用するため割り当てできません。");
        var enabledKeys = keys.Where(key => key != 0).ToArray();
        if (enabledKeys.Distinct().Count() != enabledKeys.Length)
            throw new ArgumentException("有効なショートカットキーは重複できません。各機能に異なるキーを選んでください。");
    }

    public static bool IsSupportedHotkey(int key) => key is 0 or 33 or 34 || key is >= 48 and <= 57 ||
        (key is >= 65 and <= 90 && key != 77) || (key is >= 112 and <= 123 && key != 121);

    public static string HotkeyName(int key) => key switch
    {
        0 => "無効",
        33 => "PageUp",
        34 => "PageDown",
        >= 48 and <= 57 or >= 65 and <= 90 => ((char)key).ToString(),
        >= 112 and <= 123 => "F" + (key - 111),
        _ => "不明なキー"
    };

    /// <summary>
    /// 返回当前档位在界面上展示的生效摘要说明，便于玩家直观理解各场景的实际采集与识别频率。
    /// </summary>
    public string DescribePerformanceProfile() => PerformanceProfile switch
    {
        0 => "全体マップ 60 fps（4K 30 fps、ドラッグ校正 400 ms）· ミニマップ 30 fps（校正 200 ms、OCR 100 ms）",
        1 => "全体マップ 30 fps（4K 20 fps、ドラッグ補正 500 ms）· ミニマップ 20 fps（補正 250 ms、OCR 150 ms）",
        _ => $"カスタム：ピクセル結合上限 {CaptureMaxFps} fps · 全体マップ前面 {MapUpdateCycle} ms · ミニマップ校正 {MinMapUpdateCycle} ms · OCR {OcrUpdateCycle} ms"
    };

    internal Dictionary<string, object?> ToPayload() => new()
    {
        ["minimapStatusScalePercent"] = MinimapStatusScalePercent,
        ["mapStatusScalePercent"] = MapStatusScalePercent,
        ["toolsScalePercent"] = ToolsScalePercent,
        ["guideScalePercent"] = GuideScalePercent,
        ["hintScalePercent"] = HintScalePercent,
        ["mapMarkerScalePercent"] = MapMarkerScalePercent,
        ["minimapMarkerScalePercent"] = MinimapMarkerScalePercent,
        ["handPaletteScalePercent"] = HandPaletteScalePercent,
        ["handNodeScalePercent"] = HandNodeScalePercent,
        ["statusBallScalePercent"] = StatusBallScalePercent,
        ["captureWay"] = CaptureWay, ["overlayPresentMode"] = OverlayPresentMode,
        ["performanceProfile"] = PerformanceProfile,
        ["captureMaxFps"] = CaptureMaxFps,
        ["ocrUpdateCycle"] = OcrUpdateCycle,
        ["mapUpdateCycle"] = MapUpdateCycle,
        ["minMapUpdateCycle"] = MinMapUpdateCycle, ["mapEnabled"] = MapEnabled,
        ["minMapEnabled"] = MinMapEnabled, ["savedPointsEnabled"] = SavedPointsEnabled,
        ["statusBarEnabled"] = StatusBarEnabled, ["mapStatusBarEnabled"] = MapStatusBarEnabled,
        ["statusBallEnabled"] = StatusBallEnabled,
        ["autoReplanEnabled"] = AutoReplanEnabled,
        ["gapFillModeEnabled"] = GapFillModeEnabled,
        ["nearestCompletionKey"] = NearestCompletionKey,
        ["manualRouteKey"] = ManualRouteKey, ["currentTargetGuideKey"] = CurrentTargetGuideKey,
        ["guideSkipKey"] = GuideSkipKey,
        ["guidePreviousImageKey"] = GuidePreviousImageKey, ["guideNextImageKey"] = GuideNextImageKey,
        ["toggleEnabledKey"] = ToggleEnabledKey,
        ["completionRangePixels"] = CompletionRangePixels, ["guideRangePixels"] = GuideRangePixels,
        ["farmRangePixels"] = FarmRangePixels,
        ["markerMergeOverlapPercent"] = MarkerMergeOverlapPercent
    };
}
