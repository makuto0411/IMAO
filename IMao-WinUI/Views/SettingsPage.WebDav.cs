#nullable enable
using IMao_WinUI.Core.KuroSync;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace IMao_WinUI.Views;

/// <summary>
/// 设置页的 WebDAV 库街区凭证同步分部类（可选功能，默认关闭）。
/// </summary>
public sealed partial class SettingsPage
{
    private bool restoringWebDav = true;
    private bool webDavBusy;
    private bool webDavExpanded;

    private void RestoreWebDavSettings()
    {
        restoringWebDav = true;
        try
        {
            var current = kuroWebDav.LoadSettings();
            WebDavSyncEnabled.IsOn = current.Enabled;
            WebDavBaseUrlBox.Text = current.BaseUrl;
            WebDavUsernameBox.Text = current.Username;
            WebDavPasswordBox.Password = current.Password;
            WebDavPassphraseBox.Password = current.Passphrase;
            // 配置项默认折叠，保持页面简洁；仅当已开启但尚未填完必填项时自动展开方便填写
            webDavExpanded = current.Enabled && !current.IsReady;
            ApplyWebDavHeaderAndFoldState(current);
        }
        finally { restoringWebDav = false; }
    }

    private void ApplyWebDavHeaderAndFoldState(KuroWebDavSettings current)
    {
        bool enabled = WebDavSyncEnabled.IsOn;
        WebDavExpandButton.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        WebDavQuickSyncButton.Visibility = enabled && current.IsReady && !webDavExpanded ? Visibility.Visible : Visibility.Collapsed;
        WebDavExpandButton.Content = webDavExpanded ? "設定を折りたたむ" : "設定を展開";
        WebDavConfigPanel.Visibility = enabled && webDavExpanded ? Visibility.Visible : Visibility.Collapsed;

        if (!enabled)
        {
            WebDavSummaryText.Text = "KuroBBSのログイン認証情報は、ご自身のWebDAV経由でのみ暗号化同期されます（メイン/サブアカウントはアカウントIDで分離）。地点の進捗は上記のKuroBBS同期を使用します。オフの間はリクエストを一切送信せず、既存の処理に影響しません。";
        }
        else if (current.IsReady && Uri.TryCreate(current.BaseUrl, UriKind.Absolute, out var uri))
        {
            WebDavSummaryText.Text = $"WebDAV認証情報同期が有効です（{uri.Host} · アカウント {current.Username}）。起動時や接続が切れた時に自動でセッションを維持します。通常は折りたたんだままで構いません。";
        }
        else
        {
            WebDavSummaryText.Text = "スイッチをオンにしました。展開してWebDAVアドレス、ユーザー名、アプリパスワード、同期暗号化パスフレーズを入力して保存してください。";
        }
    }

    private void WebDavExpand_Click(object sender, RoutedEventArgs e)
    {
        webDavExpanded = !webDavExpanded;
        ApplyWebDavHeaderAndFoldState(ReadWebDavDraft());
    }

    private KuroWebDavSettings ReadWebDavDraft(bool? enabledOverride = null) => new(
        enabledOverride ?? WebDavSyncEnabled.IsOn,
        WebDavBaseUrlBox.Text.Trim(),
        WebDavUsernameBox.Text.Trim(),
        WebDavPasswordBox.Password,
        WebDavPassphraseBox.Password);

    private void ShowWebDavMessage(InfoBarSeverity severity, string message)
    {
        if (!webDavExpanded)
        {
            // 折叠状态下点击快捷同步时，用全局浮动轻提示反馈结果，不强行撑开卡片
            IMao_WinUI.Helpers.AppToast.Show(message, severity);
            return;
        }
        WebDavMessage.Severity = severity;
        WebDavMessage.Message = message;
        WebDavMessage.Visibility = Visibility.Visible;
        WebDavMessage.IsOpen = true;
    }

    private void SetWebDavBusy(bool busy)
    {
        webDavBusy = busy;
        WebDavSaveButton.IsEnabled = !busy;
        WebDavTestButton.IsEnabled = !busy;
        WebDavSyncNowButton.IsEnabled = !busy;
        WebDavQuickSyncButton.IsEnabled = !busy;
    }

    private void WebDavSyncEnabled_Toggled(object sender, RoutedEventArgs e)
    {
        if (restoringWebDav) return;
        bool enabled = WebDavSyncEnabled.IsOn;
        var draft = ReadWebDavDraft(enabled);

        if (enabled)
        {
            // 刚打开开关时若尚未配置完成则自动展开，已配置则保持简洁折叠
            webDavExpanded = !draft.IsReady;
            ApplyWebDavHeaderAndFoldState(draft);
            if (draft.IsReady)
            {
                try { kuroWebDav.SaveSettings(draft); }
                catch { }
            }
            return;
        }

        // 关闭开关时立即落盘停用状态并折叠，确保彻底静默不再发请求
        webDavExpanded = false;
        ApplyWebDavHeaderAndFoldState(draft);
        try
        {
            var saved = kuroWebDav.LoadSettings();
            kuroWebDav.SaveSettings(saved with { Enabled = false });
            WebDavAccountsCard.Visibility = Visibility.Collapsed;
            WebDavMessage.IsOpen = false;
            WebDavMessage.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ShowWebDavMessage(InfoBarSeverity.Warning, $"無効化状態の保存に失敗しました：{ex.Message}");
        }
    }

    private void WebDavSave_Click(object sender, RoutedEventArgs e)
    {
        var draft = ReadWebDavDraft();
        if (draft.Enabled && !draft.IsReady)
        {
            ShowWebDavMessage(InfoBarSeverity.Warning, "WebDAVアドレス、ユーザー名、アプリパスワード、同期暗号化パスフレーズをすべて入力してください。");
            return;
        }
        try
        {
            kuroWebDav.SaveSettings(draft);
            ApplyWebDavHeaderAndFoldState(draft);
            ShowWebDavMessage(InfoBarSeverity.Success, "WebDAV設定を安全に保存しました（パスワードと同期パスフレーズはこの端末のWindows DPAPIで暗号化済み）。");
        }
        catch (Exception ex)
        {
            ShowWebDavMessage(InfoBarSeverity.Error, $"設定の保存に失敗しました：{ex.Message}");
        }
    }

    private async void WebDavTest_Click(object sender, RoutedEventArgs e)
    {
        if (webDavBusy) return;
        var draft = ReadWebDavDraft(enabledOverride: true);
        if (!draft.IsReady)
        {
            ShowWebDavMessage(InfoBarSeverity.Warning, "WebDAVアドレス、ユーザー名、アプリパスワード、同期暗号化パスフレーズをすべて入力してください。");
            return;
        }
        SetWebDavBusy(true);
        try
        {
            var accounts = await kuroWebDav.TestConnectionAsync(draft);
            RenderWebDavAccounts(accounts);
            ShowWebDavMessage(InfoBarSeverity.Success,
                accounts.Count == 0
                    ? "WebDAV接続に成功しました。同期ディレクトリの準備が完了しました（クラウドにアカウント認証情報はまだありません）。"
                    : $"WebDAV接続に成功しました。クラウドにはすでに {accounts.Count} 件のKuroBBSアカウントの暗号化認証情報があります。");
        }
        catch (Exception ex)
        {
            ShowWebDavMessage(InfoBarSeverity.Error, $"接続テストに失敗しました：{ex.Message}");
        }
        finally { SetWebDavBusy(false); }
    }

    private async void WebDavSyncNow_Click(object sender, RoutedEventArgs e)
    {
        if (webDavBusy) return;
        var draft = ReadWebDavDraft();
        if (!draft.IsReady)
        {
            ShowWebDavMessage(InfoBarSeverity.Warning, "先にスイッチをオンにしてWebDAV設定をすべて入力してから同期してください。");
            return;
        }
        SetWebDavBusy(true);
        try
        {
            // 同步前先保存当前表单修改，避免用户改完忘了点保存
            kuroWebDav.SaveSettings(draft);
            var summary = await kuroWebDav.SyncAllAsync();
            RenderWebDavAccounts(summary.RemoteAccounts);
            // 同步后刷新本机记录本凭据状态，让左侧/上方立即感知到新拉下来的账号
            RenderSyncLedger();
            ShowWebDavMessage(InfoBarSeverity.Success,
                $"認証情報の同期が完了しました：クラウドから {summary.Pulled} 件取得、クラウドへ {summary.Pushed} 件アップロード、変更なし {summary.Unchanged} 件。");
        }
        catch (Exception ex)
        {
            ShowWebDavMessage(InfoBarSeverity.Error, $"認証情報の同期に失敗しました：{ex.Message}");
        }
        finally { SetWebDavBusy(false); }
    }

    private void WebDavCopyConfig_Click(object sender, RoutedEventArgs e)
    {
        var draft = ReadWebDavDraft(enabledOverride: true);
        if (!draft.IsReady)
        {
            ShowWebDavMessage(InfoBarSeverity.Warning, "先に4項目の設定をすべて入力してから、ブラウザ拡張機能用にコピーしてください。");
            return;
        }
        try
        {
            string encoded = KuroWebDavCrypto.EncodeConfigBundle(new KuroWebDavConfigBundle(
                draft.BaseUrl, draft.Username, draft.Password, draft.Passphrase));
            var package = new DataPackage();
            package.SetText(encoded);
            Clipboard.SetContent(package);
            ShowWebDavMessage(InfoBarSeverity.Informational,
                "ポータブル設定テキストをクリップボードにコピーしました（パスワードと合言葉を含みます。自分のブラウザ拡張機能やデバイスにのみ貼り付け、外部に渡さないでください）。");
        }
        catch (Exception ex)
        {
            ShowWebDavMessage(InfoBarSeverity.Error, $"設定テキストのコピーに失敗しました：{ex.Message}");
        }
    }

    private async void WebDavPasteConfig_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var view = Clipboard.GetContent();
            if (!view.Contains(StandardDataFormats.Text))
            {
                ShowWebDavMessage(InfoBarSeverity.Warning, "クリップボードにテキストがありません。");
                return;
            }
            string text = await view.GetTextAsync();
            if (!KuroWebDavCrypto.TryDecodeConfigBundle(text, out var bundle, out string error))
            {
                ShowWebDavMessage(InfoBarSeverity.Warning, error);
                return;
            }
            WebDavBaseUrlBox.Text = bundle.BaseUrl;
            WebDavUsernameBox.Text = bundle.Username;
            WebDavPasswordBox.Password = bundle.Password;
            WebDavPassphraseBox.Password = bundle.Passphrase;
            ShowWebDavMessage(InfoBarSeverity.Success, "ポータブル設定テキストを入力しました。「設定を保存」または「接続テスト」をクリックしてください。");
        }
        catch (Exception ex)
        {
            ShowWebDavMessage(InfoBarSeverity.Error, $"クリップボードの読み取りに失敗しました：{ex.Message}");
        }
    }

    private void RenderWebDavAccounts(IReadOnlyList<KuroWebDavAccountSummary> accounts)
    {
        WebDavAccountsGrid.Children.Clear();
        WebDavAccountsGrid.RowDefinitions.Clear();
        WebDavAccountsGrid.ColumnDefinitions.Clear();
        if (accounts.Count == 0)
        {
            WebDavAccountsCard.Visibility = Visibility.Collapsed;
            return;
        }

        WebDavAccountsCard.Visibility = Visibility.Visible;
        WebDavAccountsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        WebDavAccountsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        WebDavAccountsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        WebDavAccountsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        for (int row = 0; row < accounts.Count; ++row)
        {
            var item = accounts[row];
            WebDavAccountsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            string label = string.IsNullOrWhiteSpace(item.DisplayName)
                ? $"アカウント {item.AccountId}"
                : $"{item.DisplayName}（{item.AccountId}）";
            var title = new TextBlock
            {
                Text = label,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(title, row);
            Grid.SetColumn(title, 0);
            WebDavAccountsGrid.Children.Add(title);

            var version = new TextBlock
            {
                Text = $"v{item.Version} · {FormatDeviceName(item.SourceDevice)}",
                VerticalAlignment = VerticalAlignment.Center,
                Style = (Style)Application.Current.Resources["IMaoSecondaryTextStyle"]
            };
            Grid.SetRow(version, row);
            Grid.SetColumn(version, 1);
            WebDavAccountsGrid.Children.Add(version);

            var updated = new TextBlock
            {
                Text = item.UpdatedAtUtc.ToLocalTime().ToString("MM-dd HH:mm"),
                VerticalAlignment = VerticalAlignment.Center,
                Style = (Style)Application.Current.Resources["IMaoSecondaryTextStyle"]
            };
            Grid.SetRow(updated, row);
            Grid.SetColumn(updated, 2);
            WebDavAccountsGrid.Children.Add(updated);

            var removeBtn = new Button
            {
                Content = "クラウドを消去",
                Tag = item.AccountId,
                Style = (Style)Application.Current.Resources["IMaoSecondaryButtonStyle"],
                Padding = new Thickness(10, 4, 10, 4)
            };
            removeBtn.Click += WebDavDeleteRemoteAccount_Click;
            Grid.SetRow(removeBtn, row);
            Grid.SetColumn(removeBtn, 3);
            WebDavAccountsGrid.Children.Add(removeBtn);
        }
    }

    private async void WebDavDeleteRemoteAccount_Click(object sender, RoutedEventArgs e)
    {
        if (webDavBusy || sender is not Button { Tag: string accountId }) return;
        var dialog = new ContentDialog
        {
            Title = "WebDAVクラウド認証情報を消去",
            Content = $"WebDAV から KuroBBS アカウント {accountId} のクラウド暗号化認証情報を削除しますか？このPCに保存済みの認証情報や地点記録は削除されません。",
            PrimaryButtonText = "クラウドを消去",
            CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        SetWebDavBusy(true);
        try
        {
            await kuroWebDav.DeleteRemoteAccountAsync(accountId);
            var remaining = await kuroWebDav.ListRemoteAccountsAsync();
            RenderWebDavAccounts(remaining);
            ShowWebDavMessage(InfoBarSeverity.Success, $"WebDAV からアカウント {accountId} のクラウド認証情報を削除しました。");
        }
        catch (Exception ex)
        {
            ShowWebDavMessage(InfoBarSeverity.Error, $"クラウド認証情報の消去に失敗しました：{ex.Message}");
        }
        finally { SetWebDavBusy(false); }
    }

    private static string FormatDeviceName(string source) => source switch
    {
        "pc" => "PC版",
        "browser" => "ブラウザ拡張機能",
        "pocket" => "モバイル版",
        _ => string.IsNullOrWhiteSpace(source) ? "不明なデバイス" : source
    };
}
