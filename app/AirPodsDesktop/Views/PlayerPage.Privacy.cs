using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private void CopyMetadata_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null || _private || !App.Media.CanReveal || _metadataText.Length == 0)
        {
            Message.Text = "没有可复制的媒体信息";
            return;
        }
        Message.Text = PrivateClipboard.Copy(_metadataText)
            ? "已复制标题和艺人，不加入剪贴板历史" : "无法安全复制到剪贴板";
    }

    private string _metadataText = "";
    private void SetCopyable(string? title = null, string? artist = null)
    {
        _metadataText = _private || !App.Media.CanReveal || string.IsNullOrWhiteSpace(title)
            ? "" : string.IsNullOrWhiteSpace(artist) ? title : $"{title}  ·  {artist}";
        CopyTrack.IsEnabled = _metadataText.Length != 0;
        CopyTrack.Visibility = _private || !App.Media.CanReveal ? Visibility.Collapsed : Visibility.Visible;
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
        SetCopyable();
        if (hide)
        {
            Message.Text = "";
            NoteStatus.Text = "";
            if (ClearNotes.IsOpen) ClearNotes.Hide();
        }
        RefreshChapter();
        ApplyBookmarkPrivacy();
        _revision++;
        Privacy.Content = _private ? "显示曲目信息" : "隐藏曲目信息";
        ToolTipService.SetToolTip(Privacy, _private ? "仅在本页显示曲目与书签" : "仅在本页隐藏曲目与书签");
        CancelArt();
        LastCover.Source = Cover.Source = null;
        SetTint(SleeveTint.Sunset);
        Artist.Text = "";
        TrackName.Text = _private ? "曲目信息已隐藏" : (Sources.SelectedItem as Choice)?.Name ?? "暂无播放";
        if (!_private && Current is { } s) _ = MetadataAsync(s, _revision);
    }

}
