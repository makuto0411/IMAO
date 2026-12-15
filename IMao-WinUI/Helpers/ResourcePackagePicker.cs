namespace IMao_WinUI.Helpers;

internal static class ResourcePackagePicker
{
    // Native common dialog also works when the overlay is run elevated.
    public static string? Pick(nint owner) => NativeFileDialog.Open(owner,
        "マップリソースオフラインパック (*.zip)\0*.zip\0\0", "メンテナーが公開したマップリソースのオフラインパッケージを選択");
}
