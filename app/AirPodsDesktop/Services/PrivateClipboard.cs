using Windows.ApplicationModel.DataTransfer;

namespace AirPodsDesktop.Services;

internal static class PrivateClipboard
{
    public static bool Copy(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        try
        {
            var data = new DataPackage();
            data.SetText(text);
            return Clipboard.SetContentWithOptions(data, new ClipboardContentOptions
            {
                IsAllowedInHistory = false,
                IsRoamable = false
            });
        }
        catch { return false; }
    }
}
