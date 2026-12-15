using IMao_WinUI.Models;
using IMao_WinUI.Services;
using IMao_WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.ComponentModel;
using System.Diagnostics;
using Windows.ApplicationModel.DataTransfer;

namespace IMao_WinUI.Views;

public sealed partial class DiagnosticsPage : Page
{
    private readonly CoreHostService coreHost;
    private bool subscribed;
    private bool captureCommandBusy;
    private bool awaitingCaptureStatus;
    private string captureError = "";

    public DiagnosticsViewModel ViewModel { get; }

    public DiagnosticsPage()
    {
        ViewModel = App.GetService<DiagnosticsViewModel>();
        coreHost = App.GetService<CoreHostService>();
        InitializeComponent();
        Diagnostics_LogList.ItemsSource = coreHost.RecentLogs;
        Loaded += DiagnosticsPage_Loaded;
        Unloaded += DiagnosticsPage_Unloaded;
    }

    private async void DiagnosticsPage_Loaded(object sender, RoutedEventArgs e)
    {
        awaitingCaptureStatus = false;
        if (!subscribed)
        {
            coreHost.StatusChanged += CoreHost_StatusChanged;
            coreHost.PropertyChanged += CoreHost_PropertyChanged;
            subscribed = true;
        }
        UpdateStatus(coreHost.Status);
        try { await coreHost.EnsureStartedAsync(); }
        catch (Exception error) { captureError = "接続に失敗しました：" + error.Message; }
        UpdateStatus(coreHost.Status);
    }

    private void DiagnosticsPage_Unloaded(object sender, RoutedEventArgs e)
    {
        if (!subscribed) return;
        coreHost.StatusChanged -= CoreHost_StatusChanged;
        coreHost.PropertyChanged -= CoreHost_PropertyChanged;
        subscribed = false;
    }

    private void CoreHost_StatusChanged(object? sender, CoreRuntimeStatus status)
    {
        awaitingCaptureStatus = false;
        UpdateStatus(status);
    }

    private void CoreHost_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CoreHostService.IsConnected)) UpdateCaptureStatus(coreHost.Status);
    }

    private void UpdateStatus(CoreRuntimeStatus status)
    {
        Diagnostics_StatusTitle.Text = status.DisplayState;
        Diagnostics_StatusDetail.Text = status.Message;
        Diagnostics_CoreVersion.Text = $"CoreHost：{status.CoreVersion} · プロトコル v1";
        Diagnostics_OcrBackend.Text = status.OcrBackend?.DisplayText ?? "OCR：コアが実際のバックエンドを報告するのを待っています";
        Diagnostics_Status.Severity = status.CoreState switch
        {
            "faulted" => InfoBarSeverity.Error,
            "recovering" or "waitingForGame" => InfoBarSeverity.Warning,
            "running" => InfoBarSeverity.Success,
            _ => InfoBarSeverity.Informational
        };
        UpdateCaptureStatus(status);
    }

    private void UpdateCaptureStatus(CoreRuntimeStatus status)
    {
        DiagnosticCaptureStatus? capture = status.DiagnosticCapture;
        bool available = coreHost.IsConnected && status.CoreState is not ("faulted" or "connecting" or "stopped") && capture is not null;
        bool recording = available && capture!.State == "recording";
        bool draining = available && capture!.State == "draining";
        bool supported = capture?.State is "idle" or "recording" or "draining" or "completed" or "failed";
        if (!available) awaitingCaptureStatus = false;
        bool busy = captureCommandBusy || awaitingCaptureStatus;
        Diagnostics_CaptureStart.IsEnabled = available && supported && !recording && !draining && !busy;
        Diagnostics_CaptureStop.IsEnabled = recording && !busy;
        Diagnostics_CaptureOpen.IsEnabled = !string.IsNullOrWhiteSpace(coreHost.LastDiagnosticCaptureDirectory);
        Diagnostics_CaptureProgress.IsIndeterminate = draining;
        Diagnostics_CaptureProgress.Value = available && capture!.DurationMs > 0
            ? Math.Clamp(100.0 * (capture.CaptureElapsedMs ?? capture.ElapsedMs) / capture.DurationMs, 0, 100) : 0;
        Diagnostics_CaptureStatus.Severity = InfoBarSeverity.Informational;
        string title;
        string detail;
        if (!available || !supported)
        {
            title = "収集は現在利用できません";
            detail = coreHost.IsConnected && capture is null
                ? "現在のコアは短時間の完全キャプチャ状態を提供していません。プログラムのバージョンを確認してください。"
                : "コアが未接続か状態を利用できないため、キャプチャが継続中か確認できません。";
        }
        else
        {
            long remainingSeconds = (long)Math.Ceiling(Math.Max(0.0, (double)capture!.DurationMs - (capture.CaptureElapsedMs ?? capture.ElapsedMs)) / 1000);
            title = capture.State switch
            {
                "recording" => $"収集中 · 残り {remainingSeconds / 60:00}:{remainingSeconds % 60:00}",
                "draining" => "保存中です。しばらくお待ちください",
                "completed" when capture.MissingImages > 0 => "キャプチャ終了、一部の画面は保存されていません",
                "completed" => "キャプチャが完了しました",
                "failed" => "キャプチャに失敗しました",
                _ => "まだ収集を開始していません"
            };
            detail = capture.State == "idle" ? "開始をクリックしたあと、ゲーム内で問題を再現してください。"
                : $"画面を {capture.SavedImages} 枚保存しました（{capture.DiskBytes / (1024.0 * 1024):F0} MB 使用）。受信中に保存できなかったものが {capture.MissingImages} 枚あります。";
            if (capture.State == "draining") detail += " 保存完了後に、取得フォルダ全体を送信してください。";
            if (capture.State == "completed") detail += " 収集フォルダー全体を送ってください。";
            if (capture.State != "idle" && capture.CaptureElapsedMs is long recordedMs)
                detail += $" {recordedMs / 1000.0:F1} 秒を記録しました。保存待ちデータのピークは {capture.PeakQueuedBytes / (1024.0 * 1024):F0} MB です。";
            if (!string.IsNullOrWhiteSpace(capture.Error))
            {
                if (capture.Error == "bounded evidence queue capacity exceeded")
                    detail += " 保存速度が取得速度に一時的に追いつかず、保存待ちデータが上限に達しました。";
                detail += $" {(capture.CaptureElapsedMs ?? capture.ElapsedMs) / 1000.0:F1} 秒の時点で受信を停止したため、それ以降の画面は取得されておらず、上記の枚数に含まれません。保存済みの内容は調査に使用できます。詳細：{capture.Error}";
            }
            Diagnostics_CaptureStatus.Severity = capture.State == "failed" ? InfoBarSeverity.Error
                : capture.MissingImages > 0 ? InfoBarSeverity.Warning
                : capture.State == "completed" ? InfoBarSeverity.Success : InfoBarSeverity.Informational;
        }
        if (busy && available) detail += " コアが操作を確認するのを待っています。";
        if (!string.IsNullOrWhiteSpace(captureError))
        {
            detail += " " + captureError;
            Diagnostics_CaptureStatus.Severity = InfoBarSeverity.Error;
        }
        Diagnostics_CaptureStatus.Title = title;
        Diagnostics_CaptureStatus.Message = detail;
    }

    private async void CaptureStart_Click(object sender, RoutedEventArgs e) => await SetCaptureAsync(true);
    private async void CaptureStop_Click(object sender, RoutedEventArgs e) => await SetCaptureAsync(false);

    private async Task SetCaptureAsync(bool enabled)
    {
        if (captureCommandBusy) return;
        captureCommandBusy = true;
        captureError = "";
        awaitingCaptureStatus = true;
        UpdateCaptureStatus(coreHost.Status);
        try { await coreHost.SetDiagnosticsCaptureAsync(enabled); }
        catch (Exception error)
        {
            awaitingCaptureStatus = false;
            captureError = (enabled ? "収集を開始できませんでした：" : "キャプチャを停止できませんでした：") + error.Message;
        }
        finally
        {
            captureCommandBusy = false;
            UpdateCaptureStatus(coreHost.Status);
        }
    }

    private void CaptureOpen_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string directory = coreHost.LastDiagnosticCaptureDirectory;
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                throw new DirectoryNotFoundException("収集フォルダーが存在しないか、移動されています");
            Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true, Verb = "open" });
        }
        catch (Exception error)
        {
            captureError = "取得フォルダを開けません：" + error.Message;
            UpdateCaptureStatus(coreHost.Status);
        }
    }

    private void Diagnostics_OverlayHiddenToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle) _ = coreHost.SetOverlayHiddenAsync(toggle.IsOn);
    }

    private void Diagnostics_HoldPresentToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle) _ = coreHost.SetHoldOverlayPresentAsync(toggle.IsOn);
    }

    private void Diagnostics_IsolationBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        // A cleared NumberBox reports NaN; treat that as "no isolation" rather than sending a mask.
        if (double.IsNaN(args.NewValue)) return;
        _ = coreHost.SetIsolationSwitchesAsync((int)args.NewValue);
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e) => OpenDirectory(coreHost.LogDirectory);
    private void OpenCrashes_Click(object sender, RoutedEventArgs e) => OpenDirectory(coreHost.CrashDirectory);

    private void CopySummary_Click(object sender, RoutedEventArgs e)
    {
        CoreRuntimeStatus status = coreHost.Status;
        DataPackage package = new();
        package.SetText($"IMao Core {status.CoreVersion}\n状態：{status.DisplayState}\nゲーム画面：{status.GameState}\n位置特定：{status.Localization} {status.Quality}\nミニマップマーカー：{status.MinimapMarkers}\n全体マップマーカー：{status.MapMarkers}\n説明：{status.Message}\nログ：{coreHost.LogDirectory}");
        Clipboard.SetContent(package);
    }

    private static void OpenDirectory(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" });
    }
}
