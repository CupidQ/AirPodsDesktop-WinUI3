using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage
{

    private DispatcherTimer? _sampleTimer;
    private (short Minimum, ulong Bound) _filters;

    private void CheckBroadcasts_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Core.IsScannerRunning) return;
        if (_sampleTimer?.IsEnabled == true) { ClearDiagnosis(); return; }
        CheckBroadcasts.Content = "结束检查并清除";
        Native.apd_sample_broadcasts(1);
        var settings = App.Core.GetRadioSettings();
        _filters = (settings.RssiMin, settings.BoundDeviceAddress);
        Diagnosis.Visibility = Visibility.Visible;
        MotionFx.Arrive(Diagnosis, y: 6);
        if (_sampleTimer == null)
        {
            _sampleTimer = new() { Interval = TimeSpan.FromSeconds(1) };
            _sampleTimer.Tick += (_, _) => PollDiagnosis();
        }
        _sampleTimer.Start();
        PollDiagnosis();
    }

    private void PollDiagnosis()
    {
        if (Native.apd_get_sample(out var data) != 1) { _sampleTimer?.Stop(); return; }
        ShowDiagnosis(data);
        if (data.Finished)
        {
            MotionFx.Fade(Finding);
            CheckBroadcasts.Content = "重新检查 30 秒";
            Native.apd_sample_broadcasts(0);
            _sampleTimer?.Stop();
        }
    }

    private void ShowDiagnosis(ScanSample sample)
    {
        if (Finding.Text != sample.Summary) Finding.Text = sample.Summary;
        if (SampleCounts.Text != sample.Counts) SampleCounts.Text = sample.Counts;
        InspectFilter.Visibility = sample.Matched == 0 && (sample.Weak > 0 || sample.Outside > 0)
            ? Visibility.Visible : Visibility.Collapsed;
        InspectFilter.Content = sample.Weak > 0 ? "查看信号门槛" : "查看地址锁定";
        _weak = sample.Weak > 0;
        CheckProgress.Value = sample.Elapsed;
        ElapsedCheck.Text = sample.Finished ? "30 秒检查完成" : $"正在接收   ·   还剩 {30 - sample.Elapsed} 秒";
    }

    private void ClearDiagnosis()
    {
        if (Diagnosis.Visibility != Visibility.Visible) return;
        _sampleTimer?.Stop();
        Native.apd_sample_broadcasts(0);
        _filters = default;
        Diagnosis.Visibility = Visibility.Collapsed;
        Finding.Text = SampleCounts.Text = ElapsedCheck.Text = "";
        CheckBroadcasts.Content = "检查 30 秒广播";
    }

    private bool _weak;
    private void InspectFilter_Click(object sender, RoutedEventArgs e) =>
        Reveal(_weak ? RangeDetails : AddressDetails);
}
