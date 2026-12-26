using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private void CopyMetadata_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null || _private || !Studio.Catalog.Enabled("mediaInfo")) { Message.Text = "没有可复制的媒体信息"; return; }
        try
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText($"{TrackName.Text}  ·  {Artist.Text}");
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            Message.Text = "已复制标题和艺人";
        }
        catch { Message.Text = "剪贴板不可用"; }
    }

    private bool _private;

    internal void EndTemporaryReveal()
    {
        if (!_private && !App.Media.ShowByDefault) SetPrivacy(true);
    }
    private void Privacy_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Media.CanReveal) return;
        SetPrivacy(!_private);
    }

    internal void EnforcePrivacy()
    {
        Privacy.IsEnabled = App.Media.CanReveal;
        Privacy.Visibility = Privacy.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        SetPrivacy(!App.Media.ShowByDefault);
    }

    private void SetPrivacy(bool hide)
    {
        _private = hide;
        if (hide)
        {
            Message.Text = "";
            NoteStatus.Text = "";
            ClearNotes.Hide();
        }
        RefreshChapter();
        ApplyBookmarkPrivacy();
        _revision++;
        Privacy.Content = _private ? "显示曲目信息" : "隐藏曲目信息";
        LastCover.Source = Cover.Source = null;
        Artist.Text = "";
        TrackName.Text = _private ? "曲目信息已隐藏" : (Sources.SelectedItem as Choice)?.Name ?? "暂无播放";
        if (!_private && Current is { } s) _ = MetadataAsync(s, _revision);
    }

}
