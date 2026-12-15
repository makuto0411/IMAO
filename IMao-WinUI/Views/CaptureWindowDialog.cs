using IMao_WinUI.Helpers;
using IMao_WinUI.Models;
using IMao_WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace IMao_WinUI.Views;

internal static class CaptureWindowDialog
{
    public static async Task ShowAsync(XamlRoot root, CoreHostService core)
    {
        var windows = new ComboBox { Header = "クラウド鳴潮があるブラウザウィンドウ", HorizontalAlignment = HorizontalAlignment.Stretch };
        var preview = new Image { MaxHeight = 330, Stretch = Stretch.Uniform };
        var message = new TextBlock { Text = "ブラウザでクラウド鳴潮のゲーム画面を開いてから、ウィンドウを選択してください。全画面でも通常ウィンドウでもゲーム領域を自動認識できます。", TextWrapping = TextWrapping.Wrap };
        var refresh = new Button { Content = "ウィンドウ一覧を更新" };
        var content = new StackPanel { Spacing = 12, Width = 680 };
        content.Children.Add(message);content.Children.Add(windows);content.Children.Add(refresh);content.Children.Add(preview);
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "ゲームウィンドウを選択", Content = content,
            PrimaryButtonText = "このウィンドウを使用", SecondaryButtonText = "ローカルクライアントを使用", CloseButtonText = "キャンセル",
            IsPrimaryButtonEnabled = false
        };
        dialog.Resources["ContentDialogMaxWidth"] = 760d;
        BrowserCaptureSelection? selected = null;
        int generation = 0;
        bool closed = false;
        void Reload() { generation++; selected = null; preview.Source = null;dialog.IsPrimaryButtonEnabled = false;windows.ItemsSource = BrowserWindows.Enumerate(); }
        refresh.Click += (_, _) => Reload();
        windows.SelectionChanged += async (_, _) =>
        {
            int current = ++generation; selected = null; preview.Source = null; dialog.IsPrimaryButtonEnabled = false;
            if (windows.SelectedItem is not BrowserWindows.Entry entry) return;
            message.Text = "ゲーム画面の範囲を自動認識しています…";
            try
            {
                var data = await core.ExecuteMarkerAsync("markerCaptureWindowPreview", new { captureTarget = entry.Selection.ToPayload() });
                if (closed || current != generation) return;
                byte[] png = Convert.FromBase64String(data.GetProperty("png").GetString()!);
                using var stream = new InMemoryRandomAccessStream();
                using (var writer = new DataWriter(stream.GetOutputStreamAt(0))) { writer.WriteBytes(png); await writer.StoreAsync(); }
                stream.Seek(0);
                var bitmap = new BitmapImage(); await bitmap.SetSourceAsync(stream);
                if (closed || current != generation) return;
                preview.Source = bitmap;selected = entry.Selection;dialog.IsPrimaryButtonEnabled = true;
                message.Text = $"自動認識したゲーム領域：{data.GetProperty("width").GetInt32()} × {data.GetProperty("height").GetInt32()}。ウィンドウのサイズ変更や全画面切替後は自動で再認識するため、範囲選択は不要です。";
            }
            catch (Exception error) { if (!closed && current == generation) message.Text = "プレビューは現在使用できません：" + error.Message; }
        };
        Reload();
        var result = await dialog.ShowAsync();closed = true;generation++;
        if (result == ContentDialogResult.Primary && selected is not null) core.SelectCaptureTarget(selected);
        else if (result == ContentDialogResult.Secondary) core.SelectCaptureTarget(null);
    }
}
