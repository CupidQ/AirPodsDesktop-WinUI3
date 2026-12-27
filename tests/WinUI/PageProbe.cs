using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace AirPodsDesktop
{
    public sealed partial class MainWindow
    {
        private async Task ProbeKeyboard()
        {
            if (_shortcuts.Select(b => (b.Key, b.Modifiers)).Distinct().Count() != _shortcuts.Count ||
                _shortcuts.Count != RootGrid.KeyboardAccelerators.Count ||
                !_shortcuts.Any(b => b.Gesture == "Ctrl+Alt+V"))
                throw new InvalidOperationException("Keyboard accelerator list diverged");
            var dialog = HelpDialog(about: false);
            var help = (StackPanel)dialog.Content;
            var query = (TextBox)help.Children[0];
            var count = (TextBlock)help.Children[1];
            var pending = dialog.ShowAsync();
            await Task.Delay(380);
            try
            {
                query.Text = "ctrl + alt + v";
                await Task.Delay(140);
                if (!count.Text.StartsWith("1 ")) throw new InvalidOperationException("Shortcut help filter");
                query.Text = "不存在的操作";
                await Task.Delay(140);
                if (!count.Text.Contains("没有匹配")) throw new InvalidOperationException("Shortcut search empty state");
                if (!query.IsLoaded || query.ActualWidth < 100) throw new InvalidOperationException("Shortcut dialog is clipped");
            }
            finally
            {
                dialog.Hide();
                await pending;
                await Task.Delay(300);
            }
            if (!Transport.Focus(FocusState.Keyboard)) throw new InvalidOperationException("Playback button unavailable");
            MoveRegion(true);
            await Task.Delay(100);
            var target = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(RootGrid.XamlRoot) as DependencyObject;
            if (!Inside(target, ContentFrame)) throw new InvalidOperationException("F6 did not reach page");
            MoveRegion(false);
            if (Transport.FocusState == FocusState.Unfocused) throw new InvalidOperationException("F6 did not reach transport");
            MoveRegion(true);
            if (!ReferenceEquals(target, Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(RootGrid.XamlRoot)))
                throw new InvalidOperationException("F6 lost preceding control");
        }

        private async Task ProbeAbout()
        {
            var dialog = HelpDialog(about: true);
            var panel = (StackPanel)dialog.Content;
            var pending = dialog.ShowAsync();
            try
            {
                await Task.Delay(400);
                var text = ((Grid)((Border)panel.Children[0]).Child).Children.OfType<StackPanel>().Single();
                var version = text.Children.OfType<TextBlock>().First();
                var links = panel.Children.OfType<StackPanel>().Single().Children.OfType<HyperlinkButton>().ToArray();
                if (!version.IsLoaded || version.ActualWidth < 100 || version.Text != App.VersionLabel ||
                    links.Length != 2 || links.Any(link => !link.IsLoaded || link.NavigateUri?.Host != "github.com"))
                    throw new InvalidOperationException("Support links or version unavailable");
            }
            finally
            {
                dialog.Hide();
                await pending;
                await Task.Delay(300);
            }
        }

        private void ProbeRetry()
        {
            var original = App.Options;
            try
            {
                App.ApplyPreferences(original with { RetryScanning = true });
                App.Core.SimulateScan(true);
                App.Core.SimulateScan(false, 2);
                if (!_retry.Waiting || !_tray.WaitingToRetry || RetrySchedule.Visibility != Visibility.Visible ||
                    !RetrySchedule.Text.Contains("1 / 3"))
                    throw new InvalidOperationException("Missing retry feedback");
                App.ApplyPreferences(original with { RetryScanning = false });
                if (_retry.Waiting || RetrySchedule.Visibility == Visibility.Visible)
                    throw new InvalidOperationException("Disabling recovery must discard the pending plan");
                App.ApplyPreferences(original with { RetryScanning = true });
                App.Core.SimulateScan(true);
                App.Core.SimulateScan(false, 3);
                DismissScanner_Click(this, new RoutedEventArgs());
                if (_retry.Waiting || _tray.WaitingToRetry || RetrySchedule.Visibility != Visibility.Collapsed)
                    throw new InvalidOperationException("Retry not cancelled");
                App.Core.SimulateScan(true);
                App.Core.SimulateScan(false, 7);
                if (_retry.Waiting) throw new InvalidOperationException("User-disabled Bluetooth must stay off");
            }
            finally { App.ApplyPreferences(original); }
        }

        // Compiled only in the non-shipping UI probe build. No scanner or control commands.
        internal async void ProbePages()
        {
            string report = Path.Combine(AppContext.BaseDirectory, "ui-test.txt");
            File.WriteAllText(report, "");
            void Note(string message) => File.AppendAllText(report, message + Environment.NewLine);
            try
            {
                string? uiVersion = typeof(App).Assembly.GetName().Version?.ToString(3);
                if (uiVersion != App.Core.CoreVersion)
                    throw new InvalidOperationException($"Version mismatch between app {uiVersion} and core {App.Core.CoreVersion}");
                Note($"APD_UI version={uiVersion}");
                await Task.Delay(160);
                ProbeRetry();
                Note("APD_UI retry_cancel");
                App.Core.ProbeRapidChanges();
                Note("APD_UI scan_order");
                App.Core.SimulateScan(true);
                App.Core.SimulateScan(false, 1);
                await Task.Delay(520);
                if (ContentFrame.Content is Views.DevicePage errorPage) errorPage.CheckSearch(false, true);
                if (ScanProblem.Visibility != Visibility.Visible || !ScanError.Text.Contains("适配器"))
                    throw new InvalidOperationException("Radio unavailable recovery is not visible");
                Note("APD_UI radio_unavailable");
                var fake = new DeviceInfo(9, "AirPods Pro 2", new(80, false, true), new(70, false, true),
                    new(60, false, false, true), -54);
                if (ContentFrame.Content is not Views.DevicePage home) throw new InvalidOperationException("No device page");
                App.Core.SimulateScan(true);
                if (ScanProblem.Visibility != Visibility.Collapsed)
                    throw new InvalidOperationException("Radio failure persisted after recovery");
                home.CheckSearch(false, false);
                await Task.Delay(260);
                await RenderPreview("search");
                home.CheckBeforeDiscovery();
                var firstUse = System.Diagnostics.Stopwatch.StartNew();
                home.RenderSample(fake);
                Note($"APD_UI discovery_sync_ms={firstUse.Elapsed.TotalMilliseconds:F2}");
                home.CheckSearch(true, false);
                UpdateTrayTooltip(fake);
                await Task.Delay(850);
                Sleep_Click(new MenuFlyoutItem { Tag = "30" }, new RoutedEventArgs());
                await Task.Delay(150);
                CheckBarBounds(true);
                if (!CancelSleep.IsEnabled || !SleepMenu.Text.Contains('·'))
                    throw new InvalidOperationException("Sleep status did not reach the menu");
                if (_sleep is not { Target: not null } pinned || !SleepShorten.IsEnabled || !SleepExtend.IsEnabled)
                    throw new InvalidOperationException("Missing sleep target or adjustment controls");
                AdjustSleep_Click(SleepExtend, new RoutedEventArgs());
                if (_sleep?.Deadline != pinned.Deadline + 300000) throw new InvalidOperationException("Sleep extension lost time");
                AdjustSleep_Click(SleepShorten, new RoutedEventArgs());
                if (_sleep != pinned) throw new InvalidOperationException("Sleep minute adjustment changed target");
                Sleep_Click(new MenuFlyoutItem { Tag = "0" }, new RoutedEventArgs());
                if (_sleep != null || CancelSleep.IsEnabled || SleepStatus.Text.Length != 0)
                    throw new InvalidOperationException("Sleep cancellation left an active badge");
                await SetSleepAsync(12, true);
                if (_sleep is not { Target: null } system || !SleepDetails.Text.Contains("系统"))
                    throw new InvalidOperationException("System follow timer incorrectly bound");
                OpenSleepEditor();
                await Task.Delay(260);
                if (_sleepEditor?.Content is not ScrollViewer { Content: Views.SleepEditor editor } || !_sleepEditor.IsOpen)
                    throw new InvalidOperationException("Sleep editor failed to show");
                editor.ProbeDuration();
                _sleepEditor.Hide();
                await Task.Delay(260);
                if (_sleep != system) throw new InvalidOperationException("Dismissal reset the timer");
                await SetSleepAsync(0);
                Note("APD_UI sleep_timer");
                await Task.Delay(150);
                CheckBarBounds(true);
                await RenderPreview("bar");
                home.ProbePowerLayout();
                Note("APD_UI power_heading");
                await Task.Delay(450);
                await RenderPreview("device");
                var originalTheme = RootGrid.RequestedTheme;
                RootGrid.RequestedTheme = ElementTheme.Light;
                await Task.Delay(200);
                home.CheckBatteryTheme();
                var originalPaint = ((Microsoft.UI.Xaml.Media.SolidColorBrush)Transport.Background).Color;
                RootGrid.RequestedTheme = ElementTheme.Dark;
                await Task.Delay(460);
                await RenderPreview("night");
                home.CheckBatteryTheme();
                if (!MotionFx.HighContrast && originalPaint ==
                    ((Microsoft.UI.Xaml.Media.SolidColorBrush)Transport.Background).Color)
                    throw new InvalidOperationException("Primary transport did not respond to theme change");
                Note("APD_UI theme_transition");
                RootGrid.RequestedTheme = originalTheme;
                if (App.Core.ScanStatus.Code != 0 || _retry.Waiting || _tray.WaitingToRetry)
                    throw new InvalidOperationException("Stale radio error or retry after theme change");
                var appearanceBefore = App.Options;
                try
                {
                    App.ApplyPreferences(appearanceBefore with { NativeMeter = true, LargeNumbers = true });
                    home.CheckMeterChoice();
                }
                finally { App.ApplyPreferences(appearanceBefore); }
                await home.ProbeBatteryCells(fake);
                await home.ProbeDiagnosis();
                Note("APD_UI scan_sample");
                await home.ProbeNearby();
                Note("APD_UI nearby_sources");
                int writes = 0;
                var output = new OutputVolume(request =>
                {
                    if (request.Level.HasValue || request.Mute.HasValue)
                        Interlocked.Increment(ref writes);
                    return new(new(new("mock", .35f, false), "测试输出", 2, 101), null);
                }, role => new([
                    new(new(new("mock", .66f, false, "s1"), "测试输出"), "音乐", true, false, 0),
                    new(new(new("mock", .25f, false, "s2"), "测试输出"), "音乐", false, false, 0)
                ], null));
                var volume = new Views.VolumePanel(output);
                var flyout = new Flyout { Content = volume };
                flyout.ShowAt(VolumeButton);
                await volume.ProbePreview();
                await volume.ProbeMixer();
                flyout.Hide();
                if (writes != 0) throw new InvalidOperationException("Preview submitted a volume change");
                Note("APD_UI volume_preview");
                await ProbeKeyboard();
                Note("APD_UI keyboard_regions");
                await ProbeAbout();
                Note("APD_UI about");
                await ProbeNoticeQueue();
                App.Core.SimulateScan(false);
                home.CheckSearch(false, false);
                home.CheckStopped();
                foreach (var item in NavView.MenuItems.Concat(NavView.FooterMenuItems).OfType<NavigationViewItem>())
                {
                    if (item.Visibility == Visibility.Collapsed || item.Tag is not string tag) continue;
                    SelectPage(tag);
                    await Task.Delay(550);
                    if (ContentFrame.Content is not Page page || page.GetType().Name != tag + "Page" ||
                        !page.IsLoaded || page.ActualWidth < 100 || page.ActualHeight < 100)
                        throw new InvalidOperationException("Failed to load " + tag);
                    if (Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(ContentFrame) != PageName(item))
                        throw new InvalidOperationException("Navigation and accessibility title disagree");
                    if (page is Views.LogsPage logs)
                    {
                        await logs.ProbeLogs(() => RenderPreview("logs"));
                        Note("APD_UI diagnostic_privacy");
                    }
                    if (page is Views.ControlPage controls)
                    {
                        await controls.ProbeControl(name => RenderPreview(name));
                        Note("APD_UI control_selection");
                        Note("APD_UI control_modes");
                    }
                    if (page is Views.HistoryPage history) await history.ProbeTrend(fake);
                    if (page is Views.PlayerPage player)
                    {
                        player.CheckNoSource();
                        await RenderPreview("empty-player");
                        await player.CheckStage();
                        var systemGlyph = TransportGlyph.Glyph;
                        TransportGlyph.Glyph = "\uE769"; // The staged track is playing.
                        try { await RenderPreview("player"); }
                        finally { TransportGlyph.Glyph = systemGlyph; }
                        await player.ProbeNotes();
                        Note("APD_UI chapter_groups");
                        Note("APD_UI bookmarks");
                        await player.ProbeArt();
                        Note("APD_UI artwork_pixels");
                        var settings = App.Options;
                        HideMedia();
                        NowPlaying_Click(Transport, new RoutedEventArgs());
                        await Task.Delay(280);
                        if (!NowPlayingPanel.IsOpen || _mediaClock.IsEnabled || !MediaTitle.Text.Contains("隐藏") ||
                            RevealPanel.Visibility == Visibility.Visible || PlaybackProgress.Visibility == Visibility.Visible)
                            throw new InvalidOperationException("Protected popup attempted a media read");
                        NowPlayingPanel.Hide();
                        await Task.Delay(280);
                        if (MediaTitle.Text.Length != 0 || MediaArtist.Text.Length != 0 || TimeCode.Text.Length != 0)
                            throw new InvalidOperationException("Popup retained metadata");
                        player.CheckPlayerPrivacy();
                        HideMedia();
                        if (!App.Media.Shield || App.Options != settings || !ShieldMedia.IsChecked)
                            throw new InvalidOperationException("Temporary privacy did not stay local");
                        ApplyMediaVisibility(false);
                        RenderPreviewFrame(new(new("日落之后", "示例艺人"),
                            new(default, TimeSpan.FromMinutes(4), TimeSpan.FromSeconds(90), default, TimeSpan.FromMinutes(4), 1.25),
                            "正在播放", true, new(false, true, true)));
                        if (TimeCode.Text != "1:30 / 4:00" || PlaybackProgress.Value != 37.5 ||
                            PanelPrevious.IsEnabled || !PanelNext.IsEnabled || !PanelToggle.IsEnabled ||
                            !PanelState.Text.Contains("×") || PanelSkip.Visibility != Visibility.Visible)
                            throw new InvalidOperationException("Preview controls not observing frame capabilities");
                        RenderPreviewFrame(MediaFrame.Missing);
                        if (PanelSkip.Visibility == Visibility.Visible || PanelToggle.IsEnabled ||
                            !string.IsNullOrEmpty(TimeCode.Text)) throw new InvalidOperationException("Stale preview after player closed");
                        NowPlaying_Closed(this, new object());
                        Note("APD_UI media_frames");
                        Note("APD_UI media_privacy");
                        Note("APD_UI player_layout");
                    }
                    if (page is Views.BatteryPage battery) await battery.ProbeAlerts();
                    if (page is Views.FocusPage session)
                    {
                        session.ProbePresets();
                        await Task.Delay(480);
                        await RenderPreview("focus");
                        session.ProbeFocusTiming();
                        await session.ProbeRunningFocus(() => RenderPreview("focus-live"));
                        session.ProbeReview();
                        Note("APD_UI focus_review");
                        Note("APD_UI focus_timing");
                    }
                    if (page is Views.BatteryPage) await RenderPreview("preferences");
                    if (page is Views.StudioPage tools) await tools.ProbeLibrary(fake);
                    if (page is Views.ComponentsPage modules) await modules.ProbeComponents();
                    if (page is Views.StylePage themes)
                    {
                        await themes.ProbeThemeTrial();
                        Note("APD_UI theme_trial");
                    }
                    if (page is Views.StylePage style) await style.ProbeRecovery();
                    if (page is Views.StylePage custom) await custom.ProbeStyle();
                    if (page is Views.StylePage) Note("APD_UI composition_batch_and_interrupt");
                    if (page is Views.StylePage) await RenderPreview("style");
                    Note($"APD_UI {tag} {page.ActualWidth}x{page.ActualHeight}");
                }
                SelectPage("Device");
                await Task.Delay(480);
                var priorLayout = CurrentBounds;
                ArrangeWindow_Click(new MenuFlyoutItem { Tag = "Left" }, new RoutedEventArgs());
                await Task.Delay(220);
                if (!UndoLayout.IsEnabled || !CurrentBounds.TitleVisible(WorkArea(CurrentScreen)))
                    throw new InvalidOperationException("Window layout could not be recovered");
                ArrangeWindow_Click(new MenuFlyoutItem { Tag = "Left" }, new RoutedEventArgs());
                UndoArrange_Click(this, new RoutedEventArgs());
                await Task.Delay(220);
                if (UndoLayout.IsEnabled || !CurrentBounds.Near(priorLayout))
                    throw new InvalidOperationException($"Undo {priorLayout} produced {CurrentBounds}");
                Note("APD_UI window_restore");
                LayoutMenu_Opening(this, new object());
                firstUse.Restart();
                ToggleMini();
                Note($"APD_UI mini_sync_ms={firstUse.Elapsed.TotalMilliseconds:F2}");
                await Task.Delay(620);
                CheckBarBounds(false);
                if ((MorePrevious.Visibility == Visibility.Visible) == (PreviousTrack.Visibility == Visibility.Visible) ||
                    (MoreScan.Visibility == Visibility.Visible) == (ScanToggle.Visibility == Visibility.Visible))
                    throw new InvalidOperationException("Missing or duplicate overflow commands");
                Note("APD_UI transport_overflow");
                if (MiniPanel == null || MiniPanel.ActualHeight < 80) throw new InvalidOperationException("Mini panel not visible");
                if (MiniVolume.Visibility != Show(Studio.Catalog.Enabled("volume")))
                    throw new InvalidOperationException("Mini preferences not applied");
                Note("APD_UI mini_first_open");
                await ProbeMiniCells(fake);
                Dock_Click(new MenuFlyoutItem { Tag = "RB" }, new RoutedEventArgs());
                await Task.Delay(160);
                CheckDock();
                await ProbeMiniModes();
                CheckDock();
                await ProbeNarrowMini();
                CheckDock();
                Note("APD_UI mini_density");
                Note("APD_UI mini_dock");
                Note("APD_UI mini_modes");
                Note("APD_UI compact_battery");
                ToggleMini();
                await Task.Delay(620);
                if (_dockCorner != null || _lastDocked != null || !CurrentBounds.Near(priorLayout))
                    throw new InvalidOperationException($"Mini restore {priorLayout} produced {CurrentBounds}");
                if (PlatformView.Snapshot(Microsoft.UI.Windowing.DisplayArea.FindAll()).Length == 0)
                    throw new InvalidOperationException("No display reported by Windows");
                Note("APD_UI windows_display_list");
                LayoutMenu_Opening(this, new object());
                if ((NextScreen.Visibility == Visibility.Visible) != (NextDisplay() != null))
                    throw new InvalidOperationException("Stale display menu");
                if (_exiting || !RootGrid.IsLoaded || _restoreBounds.HasValue || DialogOpen())
                    throw new InvalidOperationException("UI probe did not return to the main window");
                var options = App.Options;
                var serialized = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(options, PreferenceJson.Default.DesktopPreferences);
                var decoded = System.Text.Json.JsonSerializer.Deserialize(serialized, PreferenceJson.Default.DesktopPreferences)!;
                if (decoded.LowThreshold != options.LowThreshold || decoded.DelayMs != options.DelayMs ||
                    decoded.Schema != options.Schema || decoded.CaseAlert != options.CaseAlert)
                    throw new InvalidOperationException("Preference metadata drift");
                var profile = AppearanceProfile.Capture("配置", options);
                if (LayoutTransfer.Import(LayoutTransfer.Export(profile, true)).Values.Count != profile.Values.Count)
                    throw new InvalidOperationException("Layout lost a field");
                Note("APD_UI serialization");
                Note("APD_UI settled_shell");
                Note("APD_UI_PASSED");
            }
            catch (Exception ex) { Note("APD_UI_FAILED " + ex); }
            finally { _exiting = true; Close(); }
        }

        private async Task ProbeNarrowMini()
        {
            var original = App.Options;
            try
            {
                App.ApplyPreferences(original with { MiniSize = 1, BarDensity = 1 });
                await Task.Delay(350);
                CheckBarBounds(false);
                var edge = MiniRestore.TransformToVisual(RootGrid).TransformPoint(default).X + MiniRestore.ActualWidth;
                if (edge > RootGrid.ActualWidth + 1 || MiniRestore.ActualWidth < 30)
                    throw new InvalidOperationException("Compact restore action clipped");
                await RenderPreview("mini-small");
                if (MiniPowerTab.IsChecked != true || MiniHeading.Visibility != Visibility.Visible)
                    throw new InvalidOperationException("Selected tab or heading missing at compact width");
                var originalTheme = RootGrid.RequestedTheme;
                try
                {
                    RootGrid.RequestedTheme = ElementTheme.Dark;
                    await Task.Delay(370);
                    await RenderPreview("mini-night");
                }
                finally { RootGrid.RequestedTheme = originalTheme; }
            }
            finally { App.ApplyPreferences(original); }
            await Task.Delay(380);
        }

        private void CheckDock()
        {
            var area = WorkArea(CurrentScreen);
            var b = CurrentBounds;
            if (_dockCorner != "RB" || !b.Near(b.Dock(area, "RB", RootGrid.XamlRoot.RasterizationScale)))
                throw new InvalidOperationException($"Docking lost at {b} on {area}");
        }

        private void ProbeMiniFocus()
        {
            var timer = App.Timer;
            var saved = (timer.WearOnly, timer.Quiet, timer.PauseMedia, timer.Journal);
            try
            {
                timer.Record(false);
                timer.Quiet = timer.WearOnly = true;
                timer.PauseMedia = false;
                timer.Start(1, 0, 2, 2);
                if (MiniResumeWithoutWear.Visibility != Visibility.Visible)
                    throw new InvalidOperationException("Missing wear escape in mini mode");
                timer.SetWearRequirement(false, 500, false);
                timer.Adjust(-5);
                timer.Tick(1500, true);
                if (MiniSkipBreak.Visibility != Visibility.Visible || MiniResumeWithoutWear.Visibility == Visibility.Visible)
                    throw new InvalidOperationException("Break action missing");
                MiniSkipBreak_Click(this, new RoutedEventArgs());
                if (timer.Round != 2 || MiniSkipBreak.Visibility == Visibility.Visible)
                    throw new InvalidOperationException("Stale mini break action");
            }
            finally
            {
                (timer.WearOnly, timer.Quiet, timer.PauseMedia) = (saved.WearOnly, saved.Quiet, saved.PauseMedia);
                timer.Record(saved.Journal);
                timer.ResetTotals();
                timer.Stop();
            }
        }

        private async Task ProbeMiniModes()
        {
            int generation = _miniVersion;
            MiniView_Click(MiniPowerTab, new RoutedEventArgs());
            if (generation != _miniVersion) throw new InvalidOperationException("Active tab recreated the window");
            MiniView_Click(MiniFocusTab, new RoutedEventArgs());
            await Task.Delay(290);
            if (MiniFocus.Visibility != Visibility.Visible || MiniFocusTab.IsChecked != true ||
                MiniCells.Visibility == Visibility.Visible || MiniClock.Text.Length == 0)
                throw new InvalidOperationException("Mini focus view not ready");
            ProbeMiniFocus();
            await RenderPreview("mini-focus");
            App.Playback.PreviewFixture = new(new("日落之后", "示例艺人"),
                new(default, TimeSpan.FromSeconds(240), TimeSpan.FromSeconds(120), default, TimeSpan.FromSeconds(240), 1),
                "正在播放", true);
            CycleMini();
            await Task.Delay(300);
            if (MiniMediaTab.IsChecked != true || MiniMediaFrame.Visibility != Visibility.Visible ||
                MiniSeekControls.Visibility != Visibility.Visible || MiniPosition.Value != 50 ||
                MiniTitle.Text != "日落之后" || MiniMediaTime.Text != "2:00 / 4:00")
                throw new InvalidOperationException("Mini player or clock incorrect");
            MiniTimeSwitch_Click(this, new RoutedEventArgs());
            if (MiniMediaTime.Text != "还需 2:00") throw new InvalidOperationException("Wrong mini time projection");
            MiniTimeSwitch_Click(this, new RoutedEventArgs());
            var end = MiniSeekControls.TransformToVisual(MiniMediaFrame).TransformPoint(default).X + MiniSeekControls.ActualWidth;
            if (end > MiniMediaFrame.ActualWidth + 1 || MiniTimeSwitch.ActualWidth < 50)
                throw new InvalidOperationException("Time or media actions clipped");
            await RenderPreview("mini-player");
            HideMedia();
            if (MiniTitle.Text != "媒体信息已隐藏" || MiniMediaTime.Text.Length != 0 ||
                MiniPosition.Visibility == Visibility.Visible || MiniPosition.Value != 0 ||
                MiniTimeSwitch.Visibility == Visibility.Visible || ToolTipService.GetToolTip(MiniTitle) != null ||
                ToolTipService.GetToolTip(MiniByline) != null || ToolTipService.GetToolTip(MiniTimeSwitch) != null ||
                MiniSeekControls.Visibility == Visibility.Visible) throw new InvalidOperationException("Mini privacy not applied");
            ApplyMediaVisibility(false);
            App.Playback.PreviewFixture = null;
            CycleMini();
            await Task.Delay(300);
            if (MiniPanel.Visibility == Visibility.Visible || ExitStrip.Visibility != Visibility.Visible ||
                Transport.ActualWidth < 34 || _miniMode != 1)
                throw new InvalidOperationException("Strip cannot be restored");
            CheckBarBounds(false);
            double top = TransportGrid.TransformToVisual(BottomBar).TransformPoint(default).Y;
            if (Math.Abs(2 * top + TransportGrid.ActualHeight - BottomBar.ActualHeight) > 4 ||
                Grid.GetRow(BottomBar) != 1 || Grid.GetRowSpan(BottomBar) != 2)
                throw new InvalidOperationException($"Transport not centered in strip {top}, {TransportGrid.ActualHeight}, {BottomBar.ActualHeight}");
            if (MiniTimeSwitch.Visibility != Visibility.Collapsed || _miniTimeline.Available ||
                MiniTitle.Text.Length > 0 || ToolTipService.GetToolTip(MiniTitle) != null)
                throw new InvalidOperationException("Strip retained a media preview");
            await RenderPreview("mini-strip");
            CycleMini();
            await Task.Delay(300);
            if (Grid.GetRow(BottomBar) != 2 || Grid.GetRowSpan(BottomBar) != 1 ||
                MiniPowerTab.IsChecked != true || _miniMode != 0 || MiniMediaTime.Text.Length != 0 ||
                ExitStrip.Visibility == Visibility.Visible) throw new InvalidOperationException("Did not return to battery mode");
        }

        private async Task ProbeMiniCells(DeviceInfo fake)
        {
            UpdateTrayTooltip(null, force: true);
            if (MiniDiscovery.Visibility != Visibility.Visible || MiniCells.Visibility == Visibility.Visible ||
                MiniDiscover.Content?.ToString() != "开始扫描")
                throw new InvalidOperationException("Stale battery while the scanner is stopped");
            UpdateTrayTooltip(fake, force: true);
            await Task.Delay(460);
            if (_miniCells == null || _miniCells.Length != 3 || MiniCells.Children.Count != 3 ||
                MiniCells.Visibility != Visibility.Visible || MiniDiscovery.Visibility == Visibility.Visible)
                throw new InvalidOperationException("Missing compact meters");
            _miniCells[0].CheckReading("80%", false);
            _miniCells[1].CheckReading("70%", false);
            _miniCells[2].CheckReading("60%", false);
            foreach (var tile in _miniCells) tile.CheckCompactGeometry();
            await RenderPreview("mini");
            var anchor = MiniRestore.TransformToVisual(MiniHeader).TransformPoint(default).X;
            if (anchor + MiniRestore.ActualWidth > MiniHeader.ActualWidth + 1 ||
                MiniMediaTab.ActualWidth < 32 || MiniPowerTab.IsChecked != true)
                throw new InvalidOperationException("Mini navigation is clipped");
            var original = App.Options;
            try
            {
                App.ApplyPreferences(original with { InvertEars = true, LargeNumbers = true });
                UpdateTrayTooltip(fake with { Left = new(20, true, false), Right = new(-1, false, false) }, force: true);
                await Task.Delay(180);
                _miniCells[0].CheckReading("20%", true);
                _miniCells[1].CheckReading("—", false);
                foreach (var tile in _miniCells) tile.CheckCompactGeometry();
                if (Grid.GetColumn(_miniCells[0]) != 1 || Grid.GetColumn(_miniCells[1]) != 0)
                    throw new InvalidOperationException("Mini view ignored left/right order");
            }
            finally { App.ApplyPreferences(original); }
            UpdateTrayTooltip(fake, force: true);
            await _miniCells[0].ProbeDetails();
        }

        private async Task ProbeNoticeQueue()
        {
            Notify(NoticeKind.Lid, "示例", "打开充电盒");
            Notify(NoticeKind.LowBattery, "电量偏低", "左耳 10%");
            await Task.Delay(250);
            if (BatteryNotice.Visibility != Visibility.Visible || NoticeTitle.Text != "示例" || PendingNotices.Text != "+1")
                throw new InvalidOperationException("Notice was overwritten");
            CloseNotice_Click(this, new RoutedEventArgs());
            if (NoticeDetail.Text != "左耳 10%" || _notices.Count != 0) throw new InvalidOperationException("Missing next notice");
            MuteFor(15);
            Notify(NoticeKind.Break, "休息", "示例");
            if (BatteryNotice.Visibility != Visibility.Collapsed || _notices.Current != null)
                throw new InvalidOperationException("Muted notice escaped");
            MuteFor(0);
        }

        private void CheckBarBounds(bool centered)
        {
            static double X(FrameworkElement element, UIElement parent) =>
                element.TransformToVisual(parent).TransformPoint(default).X;
            var left = X(Transport, TransportGrid);
            var right = X(MoreButton, TransportGrid) + MoreButton.ActualWidth;
            if (left < -1 || right > TransportGrid.ActualWidth + 1 || Transport.ActualWidth < 34)
                throw new InvalidOperationException("Transport clipped");
            if (centered && _bar?.Center == true &&
                Math.Abs(left + Transport.ActualWidth / 2 - TransportGrid.ActualWidth / 2) > 2)
                throw new InvalidOperationException("Transport is not centered");
        }

        private void CheckThemePixels(byte[] raw, int width, int height)
        {
            if (MotionFx.HighContrast) return;
            // Read empty patches of the left gutter and the strip. No font or GPU pixel-perfect assertions.
            foreach (var fraction in new[] { .61, .96 })
            {
                var samples = new List<int>();
                int top = (int)(fraction * height);
                for (int row = top; row < top + 5; row++)
                for (int x = 2; x < 10; x++)
                {
                    int i = (row * width + x) * 4;
                    if (raw[i + 3] >= 190) samples.Add((raw[i] + raw[i + 1] + raw[i + 2]) / 3);
                }
                if (samples.Count == 0) continue;
                samples.Sort();
                var median = samples[samples.Count / 2];
                if (RootGrid.ActualTheme == ElementTheme.Dark ? median > 110 : median < 150)
                    throw new InvalidOperationException($"Unexpected {RootGrid.ActualTheme} shell at {fraction}: {median}");
            }
        }

        private async Task RenderPreview(string name)
        {
            // Only the in-process XAML tree, using synthetic battery readings.
            var image = new RenderTargetBitmap();
            await image.RenderAsync(RootGrid, name.StartsWith("mini") ? (int)RootGrid.ActualWidth : 860, 0);
            if (image.PixelWidth == 0 || image.PixelHeight == 0) throw new InvalidOperationException("Empty app frame");
            var pixels = await image.GetPixelsAsync();
            var raw = pixels.ToArray();
            if (name is "bar" or "night") CheckThemePixels(raw, image.PixelWidth, image.PixelHeight);
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                (uint)image.PixelWidth, (uint)image.PixelHeight, 96, 96, raw);
            await encoder.FlushAsync();
            stream.Seek(0);
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            var bytes = new byte[(int)stream.Size];
            await reader.LoadAsync((uint)bytes.Length);
            reader.ReadBytes(bytes);
            File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, name + ".png"), bytes);
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class DevicePage
    {
        internal void RenderSample(DeviceInfo item) => Render(item);

        internal void ProbePowerLayout()
        {
            if (_renderedState is not { } sample) throw new InvalidOperationException("Sample missing");
            Render(sample with { Left = sample.Left with { IsCharging = true } });
            if (ChargeSummary.Visibility != Visibility.Visible || !ChargeSummary.Text.Contains("充电中") ||
                Grid.GetColumn(ChargeSummary) != 1 || Grid.GetRow(ChargeSummary) != 0)
                throw new InvalidOperationException("Charging state overlaps heading");
            Render(sample);
            if (ChargeSummary.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Stale charging status");
        }

        internal void CheckMeterChoice() => LeftTile.CheckLargeGauge();

        internal void CheckBatteryTheme()
        {
            if (StatusBadgeText.Foreground is not Microsoft.UI.Xaml.Media.SolidColorBrush badge)
                throw new InvalidOperationException("Missing brand color");
            LeftTile.CheckColor(badge.Color);
            RightTile.CheckColor(badge.Color);
            CaseTile.CheckColor(badge.Color);
        }

        internal async Task ProbeBatteryCells(DeviceInfo sample)
        {
            await LeftTile.ProbeDetails();
            Render(sample with { Left = new(-1, false, false) });
            LeftTile.CheckReading("—", false);
            Render(sample with { Left = new(0, false, true) });
            LeftTile.CheckReading("0%", false);
            Render(sample with { Left = new(100, true, false) });
            LeftTile.CheckReading("100%", true);
            LeftTile.Clear();
            Render(null);
            Render(sample);
        }

        internal async Task ProbeNearby()
        {
            AddressDetails.IsExpanded = true;
            await Task.Delay(240);
            var current = App.Core.GetSettings();
            Discover_Click(this, new RoutedEventArgs());
            var one = new RadioSource(101, 8, -61, true, false, 2);
            var two = one with { Token = 102, Seen = 1, Signal = -51 };
            RenderSources(new(20, [one, two]));
            var first = _sources[101].Button;
            if (SourceRows.Children.Count != 2 || _sources[102].Button.IsEnabled || !first.IsEnabled)
                throw new InvalidOperationException("Unexpected selection state");
            RenderSources(new(19, [one with { Signal = -35 }, two with { Seen = 3, LidChanged = true }]));
            if (SourceRows.Children[0] != first || !_sources[102].Button.IsEnabled ||
                !_sources[102].Detail.Text.Contains("开合"))
                throw new InvalidOperationException("Source focus or lid indication lost");
            RenderSources(new(18, [two]));
            if (_sources.ContainsKey(101) || _sources[102].Number != 2)
                throw new InvalidOperationException("Stale source kept or renumbered");
            AddressDetails.IsExpanded = false;
            await Task.Delay(540);
            if (SourceRows.Children.Count != 0 || App.Core.Picking || App.Core.GetSettings() != current)
                throw new InvalidOperationException("Selection persisted without confirmation");
        }

        internal async Task ProbeDiagnosis()
        {
            if (GuideContent != null) throw new InvalidOperationException("Setup wizard loaded before opening");
            Guide.IsExpanded = true;
            await Task.Delay(350);
            if (GuideContent == null || StepJump.Items.Count != GuideSteps.Length || !GuideNext.IsEnabled)
                throw new InvalidOperationException("First open did not populate the setup wizard");
            StepJump.SelectedIndex = 1;
            if (_guideStep != 1 || Family.Visibility != Visibility.Visible || !GuideTitle.Text.Contains("配对"))
                throw new InvalidOperationException("Setup wizard cannot jump to pairing");
            Guide.IsExpanded = false;
            await Task.Delay(350);
            Guide.IsExpanded = true;
            await Task.Delay(350);
            if (_guideStep != 1 || StepJump.Items.Count != GuideSteps.Length)
                throw new InvalidOperationException("Setup state lost on reopen");
            Guide.IsExpanded = false;
            Troubleshooting.IsExpanded = true;
            await Task.Delay(200);
            CheckBroadcasts_Click(this, new RoutedEventArgs());
            if (Native.apd_get_sample(out _) != 1 || _sampleTimer?.IsEnabled != true)
                throw new InvalidOperationException("Sample did not start");
            ShowDiagnosis(new ScanSample { Elapsed = 13, Weak = 3, StrongestWeak = -88 });
            if (CheckProgress.Value != 13 || !Finding.Text.Contains("-88") ||
                InspectFilter.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Wrong filter advice");
            Troubleshooting.IsExpanded = false;
            await Task.Delay(500);
            if (Native.apd_get_sample(out _) != 0 || _sampleTimer.IsEnabled || Finding.Text != "")
                throw new InvalidOperationException("Sample retained after closing");
        }

        internal void CheckStopped()
        {
            if (_action != SearchAction.Start || StatusBadgeText.Text != "已暂停" ||
                _waitTimer.IsEnabled || Signal.Visibility != Visibility.Collapsed ||
                BindDeviceButton.IsEnabled || ChargeTip.IsOpen || BalanceTip.IsOpen)
                throw new InvalidOperationException("Stale readings after stopping");
        }

        internal void CheckBeforeDiscovery()
        {
            var full = App.Core.GetSettings();
            if (App.Core.GetRadioSettings().WithStartup(full.AutoStart) != full)
                throw new InvalidOperationException("Device view and settings read different radio parameters");
            if (BatteryTiles != null) throw new InvalidOperationException("Battery cards were created before discovery");
        }

        internal void CheckSearch(bool connected, bool failed)
        {
            if ((SearchCard.Visibility == Visibility.Visible) == connected ||
                (PowerHeading.Visibility == Visibility.Visible) != connected ||
                (BatteryTiles?.Visibility == Visibility.Visible) != connected)
                throw new InvalidOperationException("Battery and discovery views conflict");
            if (!connected && (SearchHeadline.Text.Length == 0 || failed != (StatusBadgeText.Text == "扫描中断")))
                throw new InvalidOperationException("Discovery action does not match radio state");
            if (connected && _waitTimer.IsEnabled) throw new InvalidOperationException("Wait timer retained");
        }
    }
}

namespace AirPodsDesktop.Services
{
    public sealed partial class CoreBridge
    {
        internal void ProbeRapidChanges()
        {
            int notices = 0;
            void Count(object? source, EventArgs args) => notices++;
            ScannerFailed += Count;
            try
            {
                _scan.RequestStart();
                int old = _scan.Serial;
                ScanTransition?.Invoke();
                _scan.RequestStop();
                StartedScan(old);
                if (IsScannerRunning) throw new InvalidOperationException("Cancelled scanner started");
                CompleteScan(old, 7);
                CompleteScan(old, -2);
                if (notices != 1 || ScanStatus.Code != 7) throw new InvalidOperationException("Duplicate abort");
                _scan.RequestStart();
                StartedScan(_scan.Serial);
                CompleteScan(old, 1);
                if (!IsScannerRunning) throw new InvalidOperationException("Older scanner stopped a new one");
                CompleteScan(_scan.Serial, 0);
            }
            finally { ScannerFailed -= Count; }
        }

        internal void SimulateScan(bool active, int code = 0)
        {
            if (active)
            {
                _scan.RequestStart();
                StartedScan(_scan.Serial);
            }
            else CompleteScan(_scan.Serial, code);
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class StudioPage
    {
        internal async Task ProbeLibrary(DeviceInfo sample)
        {
            if (Library.Items.Count is 0 or > 8) throw new InvalidOperationException("Invalid common tools");
            Open(new(Key: "设备 · 连接检查"));
            if (Heading.Text != "连接检查") throw new InvalidOperationException("Tool shortcut failed");
            var now = DateTimeOffset.Now;
            App.History.Clear();
            App.History.Observe(sample, now);
            App.History.Sample(now);
            App.History.Sample(now.AddSeconds(1));
            Open(new(Key: "信号分析 · 稳定性"));
            await RunSelected();
            if (_chartRows.Length != 2 || Chart.Visibility != Visibility.Visible ||
                !Result.Text.Contains("2 点") || !Result.Text.Contains("标准差"))
                throw new InvalidOperationException("Chart and measurement did not share a sample window");
            App.History.Clear();
            await RunSelected();
            if (_chartRows.Length != 0 || Chart.Visibility == Visibility.Visible ||
                PlotLayer.Children.Count != 0 || !Result.Text.Contains("尚无采样"))
                throw new InvalidOperationException("Chart retained cleared readings");
            App.History.Observe(null, now);
            Open(new(Group: "充电检查"));
            if (Library.Items.Count == 0 || Library.Items.OfType<Studio.Tool>().Any(t => t.Group != "充电检查"))
                throw new InvalidOperationException("Tool category failed");
            ClearFilter_Click(this, new RoutedEventArgs());
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class HistoryPage
    {
        internal async Task ProbeTrend(DeviceInfo sample)
        {
            var start = DateTimeOffset.Now.AddMinutes(-4);
            for (int i = 0; i < 200; i++)
            {
                if (i is >= 40 and <= 60) continue;
                var now = start.AddSeconds(i);
                var left = sample.Left with { Percent = i == 70 ? -1 : i < 75 ? 80 : 70 };
                App.History.Observe(sample with { Left = left }, now);
                App.History.Sample(now);
            }
            App.History.Observe(null, DateTimeOffset.Now);
            TrendCard.IsExpanded = true;
            await Task.Delay(350);
            ReadTrend();
            if (_points.Length < 2 || _points[^1].Segment != 3 || TrendPlot.Children.Count < 2)
                throw new InvalidOperationException("Missing graph segments");
            Minimum_Click(this, new RoutedEventArgs());
            ComparePoint_Click(this, new RoutedEventArgs());
            Maximum_Click(this, new RoutedEventArgs());
            if (!Comparison.Text.Contains("中断")) throw new InvalidOperationException("Joined a chart gap");
            Metric.SelectedIndex = 5;
            if (!Readout.Text.Contains("dBm")) throw new InvalidOperationException("Chart channel failed");
            App.History.Clear();
            ReadTrend();
            if (_points.Length > 0 || Readout.Text.Length > 0) throw new InvalidOperationException("Chart not cleared");
            TrendCard.IsExpanded = false;
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class VolumePanel
    {
        internal async Task ProbeMixer()
        {
            Role.SelectedIndex = 2;
            for (int i = 0; i < 50 && (_busy || Applications.Items.Count == 0); i++) await Task.Delay(40);
            if (Applications.Items.Count != 2 || _device != null)
                throw new InvalidOperationException("Unexpected mixer selection");
            Applications.SelectedIndex = 1;
            if (_device?.Stamp.Session != "s2" || Preview.Value != 25)
                throw new InvalidOperationException("Wrong audio session selected");
            var master = _master;
            Preview.Value = 94;
            ConfirmLouder.IsChecked = true;
            BindMixer(_device.Stamp);
            if (Preview.Value != 94 || ConfirmLouder.IsChecked == true ||
                !RiskDetails.Text.Contains("94%") || !RiskDetails.Text.Contains("35%") || !EditingTarget.Text.Contains("音乐"))
                throw new InvalidOperationException("Mixer refresh did not preserve preview or release approval");
            _master = null;
            Preview.Value = 50;
            if (Apply.IsEnabled || !Status.Text.Contains("系统音量"))
                throw new InvalidOperationException("Unsafe mixer preview while master unavailable");
            Preview.Value = 10;
            if (!Apply.IsEnabled || ConfirmLouder.IsChecked == true)
                throw new InvalidOperationException("Safe mixer lowering suppressed");
            _master = master;
            Reset_Click(this, new RoutedEventArgs());
            ActiveOnly.IsChecked = true;
            FilterSessions_Click(this, new RoutedEventArgs());
            if (_device != null || Applications.Items.Count != 1)
                throw new InvalidOperationException("Mixer retained a hidden session");
            if (EditingTarget.Text.Length != 0 || RiskDetails.Text.Length != 0 || ConfirmLouder.IsChecked == true)
                throw new InvalidOperationException("Hidden session retained a stale approval");
            Role.SelectedIndex = 0;
            for (int i = 0; i < 50 && _busy; i++) await Task.Delay(40);
            if (_device?.Stamp.Level != 35 || _device.Stamp.Session != null)
                throw new InvalidOperationException("Master volume not restored");
        }

        internal async Task ProbePreview()
        {
            for (int i = 0; i < 40 && (!IsLoaded || _device == null || _busy); i++) await Task.Delay(50);
            if (_device?.Stamp.Level != 35) throw new InvalidOperationException("Volume panel failed to load");
            Preview.Value = 90;
            if (!ResetPreview.IsEnabled) throw new InvalidOperationException("Cannot discard the preview");
            if (!Apply.IsEnabled || ConfirmLouder.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Missing large increase warning");
            Reset_Click(this, new RoutedEventArgs());
            if (Apply.IsEnabled || Preview.Value != 35)
                throw new InvalidOperationException("Reset did not restore the preview");
            Preview.Value = 0;
            if (StepDown.IsEnabled || !StepUp.IsEnabled) throw new InvalidOperationException("Low bound");
            Preview.Value = 100;
            if (StepUp.IsEnabled || !StepDown.IsEnabled) throw new InvalidOperationException("High bound");
            Reset_Click(this, new RoutedEventArgs());
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class ComponentsPage
    {
        internal async Task ProbeComponents()
        {
            var modules = Studio.Catalog.Modules;
            var ids = modules.Select(m => m.Id).ToHashSet();
            if (ids.Count != modules.Count || modules.Any(m => Studio.ModulePolicy.Parents(m.Id).Any(id => !ids.Contains(id))))
                throw new InvalidOperationException("Duplicate or orphan component");
            int count = Cards.Children.Count;
            if (count != modules.Select(m => m.Category).Distinct().Count())
                throw new InvalidOperationException("Hidden component group");
            var first = (Expander)Cards.Children[0];
            first.IsExpanded = true;
            await Task.Delay(250);
            if (((StackPanel)first.Content).Children.Count == 0) throw new InvalidOperationException("Missing switches");
            Find.Text = "混音器";
            await Task.Delay(100);
            if (Cards.Children.Count != 1 || Cards.Children[0] is not Expander { IsExpanded: true })
                throw new InvalidOperationException("Component search failed");
            ResetFilters_Click(this, new RoutedEventArgs());
            await Task.Delay(100);
            if (Cards.Children.Count != count || Cards.Children[0] is not Expander { IsExpanded: true })
                throw new InvalidOperationException("Previous component group not restored");
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class StylePage
    {
        internal async Task ProbeThemeTrial()
        {
            if (MotionFx.HighContrast) return;
            FindOption.Text = "深色";
            if (ThemeChoices.Visibility != Visibility.Visible || SettingsHelp.Visibility == Visibility.Visible)
                throw new InvalidOperationException("Theme lookup did not expose the chooser");
            FindOption.Text = "";
            var saved = App.Core.GetTheme();
            var pending = saved == "dark" ? "light" : "dark";
            var choice = _themes.Single(x => (string)x.Button.Tag == pending);
            PreviewTheme_Click(choice.Button, new RoutedEventArgs());
            await Task.Delay(320);
            if (App.Core.GetTheme() != saved || _trial.Pending != pending ||
                (pending == "dark") != (ActualTheme == ElementTheme.Dark) ||
                ThemeActions.Visibility != Visibility.Visible || !KeepTheme.IsEnabled)
                throw new InvalidOperationException("Theme trial was not temporary");
            CancelThemePreview();
            await Task.Delay(210);
            if (_trial.Active || _trialTimer?.IsEnabled == true || App.Core.GetTheme() != saved ||
                ThemeActions.Visibility == Visibility.Visible)
                throw new InvalidOperationException("Theme preview remained active");
        }

        internal async Task ProbeStyle()
        {
            Presets.IsExpanded = true;
            TransferArea.IsExpanded = true;
            IncludeName.IsChecked = true;
            LoadProfiles();
            if (IncludeName.IsChecked == true) throw new InvalidOperationException("Layout export consent persisted");
            OnlyMotion_Click(this, new RoutedEventArgs());
            var candidate = AppearanceProfile.Capture("sample", App.Options with
            {
                Material = 3, NoDelay = !App.Options.NoDelay
            });
            if (Scoped(candidate).Material != App.Options.Material || Scoped(candidate).NoDelay == App.Options.NoDelay)
                throw new InvalidOperationException("Appearance scope ignored");
            AllScope_Click(this, new RoutedEventArgs());
            TransferArea.IsExpanded = false;
            Presets.IsExpanded = false;
            int groups = Sections.Children.Count;
            FindOption.Text = "窗口 云母";
            await Task.Delay(150);
            if (Sections.Children.Count != 1 || Sections.Children[0] is not Expander { IsExpanded: true } ||
                !MatchCount.Text.StartsWith("1 ")) throw new InvalidOperationException("Material lookup failed");
            FindOption.Text = "位移幅度";
            await Task.Delay(180);
            if (!MotionDemo.IsExpanded || MotionControls.Children.Count != 1)
                throw new InvalidOperationException("Motion settings were not filtered");
            DemoCharge_Click(this, new RoutedEventArgs());
            if (DemoLevel.Value != 100) throw new InvalidOperationException("Motion preview not updated");
            DemoPair_Click(this, new RoutedEventArgs());
            await Task.Delay(250);
            await MotionFx.ProbeComposition(RightDemo);
            DemoBack_Click(this, new RoutedEventArgs());
            FindOption.Text = "nonexistent";
            await Task.Delay(150);
            if (SettingsHelp.Visibility != Visibility.Visible) throw new InvalidOperationException("No guidance");
            ResetSearch_Click(this, new RoutedEventArgs());
            await Task.Delay(200);
            if (Sections.Children.Count != groups || MotionDemo.IsExpanded)
                throw new InvalidOperationException("Filtered state was not cleared");
        }

        internal async Task ProbeRecovery()
        {
            Recovery.IsExpanded = true;
            await Task.Delay(200);
            if (!SaveRestore.IsEnabled || RepairSettings.Visibility == Visibility.Visible ||
                SettingsStatus.Text.Length == 0 || UseRestore.IsEnabled != App.Preferences.RecoveryDate.HasValue)
                throw new InvalidOperationException("Recovery state inconsistent with configuration");
            Recovery.IsExpanded = false;
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class BatteryPage
    {
        internal async Task ProbeAlerts()
        {
            OpenDeviceFile();
            await Task.Delay(240);
            if (!DeviceSettings.IsExpanded || _selected != 3 || !CheckDeviceFile.IsEnabled)
                throw new InvalidOperationException("Recovery shortcut did not reveal review action");
            var current = App.Core.GetSettings();
            var preview = Native.PreviewSettings();
            CoreSettings.Check(Native.apd_decide_settings(preview.Token, 0));
            if (current != App.Core.GetSettings()) throw new InvalidOperationException("Cancelled device review applied");
            DeviceSettings.IsExpanded = false;
            ShowDeviceFile(App.Core.SettingsIssue);
            SelectArea(1);
            foreach (var index in new[] { 1, 3, 2, 0 })
            {
                AreaTabs.SelectedItem = AreaTabs.Items[index];
                await Task.Delay(110);
                if (_selected != index || SmallTabs.SelectedIndex != index ||
                    _sections.Count(s => s.Visibility == Visibility.Visible) != 1 || _sections[index].ActualHeight <= 0)
                    throw new InvalidOperationException("Preference section selection failed");
            }
            SelectArea(1);
            CellOptions.IsExpanded = true;
            await Task.Delay(150);
            var before = App.Options;
            SelectArea(2);
            if (CustomDays.Children.Count != 7 || QuietStart.Time.TotalMinutes != before.QuietFrom ||
                QuietEnd.Time.TotalMinutes != before.QuietUntil || QuietState.Text.Length == 0)
                throw new InvalidOperationException("Invalid quiet hours UI");
            if (App.MainWindow is not MainWindow window) throw new InvalidOperationException("Window not ready");
            window.MuteFor(15);
            if (StopMute.Visibility != Visibility.Visible || !QuietState.Text.Contains("临时"))
                throw new InvalidOperationException("Temporary mute did not reach preference screen");
            StopMute_Click(this, new RoutedEventArgs());
            if (StopMute.Visibility != Visibility.Collapsed) throw new InvalidOperationException("Mute not cancelled");
            if (Lines[LeftLine.SelectedIndex] != before.LeftThreshold ||
                Lines[BoxLine.SelectedIndex] != before.BoxThreshold ||
                ChargeTarget.SelectedIndex * 10 + 50 != before.ChargeGoal)
                throw new InvalidOperationException("Alert editor disagrees with preferences");
            TryAlert_Click(this, new RoutedEventArgs());
            if (!AlertSample.Text.Contains("左耳") || App.Options != before)
                throw new InvalidOperationException("Unexpected alert preview");
            CellOptions.IsExpanded = false;
            SelectArea(0);
            Render(new(9, "AirPods", new(30, false, true), new(-1, false, false), new(70, true, false, true), -56));
            if (RightMeter.Visibility != Visibility.Collapsed || LeftMeter.Value != 30)
                throw new InvalidOperationException("Missing preference battery rendered as zero");
            await Task.Delay(240);
        }
    }
}

namespace AirPodsDesktop.Services
{
    internal static partial class MotionFx
    {
        // Test the actual WinUI compositor independent of the runner's desktop animation
        // policy. The target lives solely in the page probe, not in a shipping package.
        internal static async Task ProbeComposition(FrameworkElement sample)
        {
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(sample);
            var compositor = visual.Compositor;
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var batch = compositor.CreateScopedBatch(Microsoft.UI.Composition.CompositionBatchTypes.Animation);
            batch.Completed += (_, _) => completion.TrySetResult();
            StartEntry(sample, 15, 10, 8, .2f);
            StartPulse(sample, 1.04f, 0, false);
            batch.End();
            await completion.Task.WaitAsync(TimeSpan.FromSeconds(4));
            if (Math.Abs(visual.Opacity - sample.Opacity) > .001 ||
                System.Numerics.Vector3.Distance(visual.Scale, System.Numerics.Vector3.One) > .001f)
                throw new InvalidOperationException("Animation did not finish at the XAML values");
            StartPulse(sample, .94f, 0, true);
            StartEntry(sample, 65, -8, 0, .3f);
            await Task.Delay(65);
            Finish();
            if (Active.Count != 0 || Math.Abs(visual.Opacity - sample.Opacity) > .001 ||
                System.Numerics.Vector3.Distance(visual.Scale, System.Numerics.Vector3.One) > .001f)
                throw new InvalidOperationException("Interrupted animation left a stale visual");
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class BatteryCell
    {
        internal void CheckCompactGeometry()
        {
            if (!_compact || Gauge.ActualWidth < 41 || Surface.ActualWidth < Gauge.ActualWidth ||
                Surface.ActualHeight + 2 < Gauge.ActualHeight + Label.ActualHeight ||
                Caption.ActualWidth < 10) throw new InvalidOperationException("Compact battery ring clipped");
        }

        internal void CheckLargeGauge()
        {
            if (Meter.Visibility == Visibility.Visible || NativeGauge.Visibility != Visibility.Visible ||
                Caption.FontSize < 25 || NativeGauge.Value != 80) throw new InvalidOperationException("Meter did not refresh");
        }

        internal void CheckColor(Windows.UI.Color expected)
        {
            if (Meter.Stroke is not Microsoft.UI.Xaml.Media.SolidColorBrush brush || brush.Color != expected ||
                NativeGauge.Foreground is not Microsoft.UI.Xaml.Media.SolidColorBrush system || system.Color != expected)
                throw new InvalidOperationException($"Battery ring does not match {ActualTheme} theme");
        }

        internal async Task ProbeDetails()
        {
            Open_Click(this, new RoutedEventArgs());
            await Task.Delay(250);
            if (_details == null || _readout?.Text.Contains("80%") != true)
                throw new InvalidOperationException("Missing battery details");
            _details.Hide();
        }

        internal void CheckReading(string level, bool charge)
        {
            if (Caption.Text != level || (Bolt.Visibility == Visibility.Visible) != charge)
                throw new InvalidOperationException("Unexpected cell value");
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class PlayerPage
    {
        internal async Task ProbeNotes()
        {
            Markers.IsExpanded = true;
            await Task.Delay(220);
            Note.Text = "重复";
            AddMark(TimeSpan.FromSeconds(30));
            var first = _marks[0];
            Note.Text = "重复";
            AddMark(TimeSpan.FromSeconds(30));
            var second = _marks[1];
            if (MarkList.SelectedItem is not Mark selected || second.Id != selected.Id || !SaveNote.IsEnabled)
                throw new InvalidOperationException("Duplicate selection lost");
            await Task.Delay(200);
            if (TrackTicks.Children.Count != 1 || TrackTicks.Children[0] is not Button tick ||
                tick.Tag is not ChapterGroup { Items.Count: 2 }) throw new InvalidOperationException("Dense group overlap");
            Tick_Click(tick, new RoutedEventArgs());
            await Task.Delay(280);
            if (_chapterMenu?.Content is not ListView { Items.Count: 2 })
                throw new InvalidOperationException("Chapter chooser did not open");
            CloseChapterMenu();
            await Task.Delay(220);
            if (_chapterMenu != null || MarkList.SelectedItem is not Mark stillSelected || second.Id != stillSelected.Id)
                throw new InvalidOperationException("Picker changed selection without consent");
            Note.Text = "新备注";
            RenameMark_Click(this, new RoutedEventArgs());
            FilterMarks.Text = "重复";
            await Task.Delay(130);
            if (MarkList.Items.Count != 1 || _marks[0] != first || _marks[1].Note != "新备注")
                throw new InvalidOperationException("Wrong duplicate edited");
            FilterMarks.Text = "";
            Combine_Click(this, new RoutedEventArgs());
            if (_marks.Count != 1) throw new InvalidOperationException("Merge did not occur");
            UndoEdit_Click(this, new RoutedEventArgs());
            if (_marks.Count != 2 || !RedoEdit.IsEnabled) throw new InvalidOperationException("Undo not available");
            RedoEdit_Click(this, new RoutedEventArgs());
            if (_marks.Count != 1 || _marks[0].Note != "重复 / 新备注") throw new InvalidOperationException("Redo failed");
            if (_chapter?.Note != "重复 / 新备注" || ChapterButton.Visibility != Visibility.Visible ||
                !BackMark.IsEnabled || NextMark.IsEnabled)
                throw new InvalidOperationException("Chapter identity or navigation is stale");
            Markers.IsExpanded = false;
        }

        internal async Task ProbeArt()
        {
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            var bytes = new byte[480 * 640 * 4];
            for (int i = 0; i < bytes.Length; i += 4)
            {
                bytes[i] = 180;
                bytes[i + 1] = 112;
                bytes[i + 2] = 24;
                bytes[i + 3] = 255;
            }
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, 480, 640, 96, 96, bytes);
            await encoder.FlushAsync();
            stream.Seek(0);
            var art = await MediaArt.ReadAsync(stream, 240, false, CancellationToken.None);
            if (art == null || art.Tint.Blue < 150 || art.Tint.Red > 55 || art.Image.DecodePixelWidth != 240 ||
                art.Image.DecodePixelHeight != 320)
                throw new InvalidOperationException("Media art sampled or scaled incorrectly");
            await DisplayArtAsync(art, CancellationToken.None);
            if (LastCover.Source != null || Cover.Source == null || SleeveArt.Visibility != Visibility.Collapsed ||
                TintColor.Color.B < 150) throw new InvalidOperationException("Cover was not applied");
            try
            {
                await MediaArt.ReadAsync(stream, 225, false, new CancellationToken(true));
                throw new InvalidOperationException("Cancelled media decode continued");
            }
            catch (OperationCanceledException) { }
            SetPlayerVisible(false);
            if (_clock.IsEnabled) throw new InvalidOperationException("Hidden playback still polling");
            SetPlayerVisible(true);
        }

        internal void CheckPlayerPrivacy()
        {
            if (!_private || TrackName.Text != "曲目信息已隐藏" || Artist.Text.Length != 0 ||
                Chapter.Text.Length != 0 || Cover.Source != null || LastCover.Source != null ||
                CopyTrack.IsEnabled || _metadataText.Length != 0 || Markers.Visibility == Visibility.Visible ||
                TintColor.Color.B != SleeveTint.Sunset.Blue ||
                QuickMark.Visibility == Visibility.Visible || Privacy.IsEnabled)
                throw new InvalidOperationException("Player exposed private metadata");
        }

        internal void CheckNoSource()
        {
            if (ActiveSource.Visibility != Visibility.Collapsed || NoSource.Visibility != Visibility.Visible ||
                Sources.IsEnabled || SourceTools.Visibility != Visibility.Collapsed || _clock.IsEnabled)
                throw new InvalidOperationException("Empty player has active controls");
        }

        internal async Task CheckStage()
        {
            // Only static sample text. No live media provider, metadata, audio or OS commands.
            FollowSystem.IsChecked = true;
            ShowScope(null);
            if (SourceScope.Visibility != Visibility.Visible || !SourceScope.Text.Contains("跟随"))
                throw new InvalidOperationException("No feedback on follow mode");
            FollowSystem.IsChecked = false;
            ShowScope(null);
            if (SourceScope.Visibility != Visibility.Collapsed) throw new InvalidOperationException("Stale source hint");
            PresentSource(true);
            _clock.Stop();
            Sources.PlaceholderText = "本地音乐";
            Artist.Text = "示例艺人  ·  暮色";
            PlaybackState.Text = "正在播放";
            PlayerBody.Width = 310;
            TrackName.Text = new string('字', 74);
            await Task.Delay(300);
            if (Grid.GetRow(TrackPanel) != 1 || Grid.GetRow(SourceBar) != 1 ||
                Jacket.ActualWidth > Stage.ActualWidth || TransportRow.ActualWidth > Stage.ActualWidth + 1)
                throw new InvalidOperationException("Compact player overflows");
            double collapsed = TrackName.ActualHeight;
            Details_Click(this, new RoutedEventArgs());
            await Task.Delay(240);
            if (TrackName.ActualHeight <= collapsed) throw new InvalidOperationException("Title did not expand");
            Details_Click(this, new RoutedEventArgs());
            PlayerBody.Width = double.NaN;
            TrackName.Text = "日落之后";
            SetCopyable(TrackName.Text, "示例艺人");
            PlayGlyph.Glyph = "\uE769";
            Position.IsEnabled = PlayButton.IsEnabled = true;
            _length = TimeSpan.FromMinutes(4);
            _moment = TimeSpan.FromSeconds(96);
            _timeline = new(default, _length, _moment, default, _length, 1);
            _autoPosition = true;
            Position.Value = 40;
            _autoPosition = false;
            Clock.Text = Stamp(_moment);
            DrawDuration(_moment);
            await Task.Delay(420);
            if (Grid.GetRow(TrackPanel) != 0 || Grid.GetColumn(TrackPanel) != 1 ||
                Grid.GetRow(SourceBar) != 0 || TrackPanel.ActualWidth < 260)
                throw new InvalidOperationException("Wide player did not recover");
            TimeMode_Click(this, new RoutedEventArgs());
            if (DurationText.Text != "−2:24") throw new InvalidOperationException("Time mode did not switch");
            Position.Value = 75;
            if (!_seeking || !Clock.Text.Contains("3:00") || DurationText.Text != "−1:00" || _moment.TotalSeconds != 96)
                throw new InvalidOperationException("A preview changed actual playback");
            _timeline = _timeline with { Maximum = TimeSpan.FromMinutes(2) };
            PreviewClock();
            if (!Clock.Text.Contains("可跳到") || !Clock.Text.Contains("2:00") || DurationText.Text != "−2:00")
                throw new InvalidOperationException("Seek limits not visible");
            _timeline = _timeline with { Maximum = _length };
            _seeking = false;
            _autoPosition = true;
            Position.Value = 40;
            _autoPosition = false;
            Clock.Text = Stamp(_moment);
            TimeMode_Click(this, new RoutedEventArgs());
            await Task.Delay(340);
        }
    }
}

namespace AirPodsDesktop.Services
{
    internal sealed partial class PlaybackService
    {
        public MediaFrame? PreviewFixture { get; set; }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class SleepEditor
    {
        internal void ProbeDuration()
        {
            if (Minutes.Value != 12 || Follow.IsChecked != true || Clear.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Sleep plan was not loaded");
            Minutes.Value = 12.5;
            if (Schedule.IsEnabled) throw new InvalidOperationException("Accepted a fractional minute");
            Minutes.Value = 120;
            if (!Schedule.IsEnabled || !Until.Text.Contains("预计"))
                throw new InvalidOperationException("Valid timer rejected");
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class FocusPage
    {
        internal void ProbeReview()
        {
            var t = App.Timer;
            var original = (t.Subject, t.Quiet, t.PauseMedia, t.WearOnly, t.Journal);
            try
            {
                t.Record(true);
                t.Quiet = true;
                t.PauseMedia = t.WearOnly = false;
                for (int i = 0; i < 3; i++)
                {
                    t.Subject = i == 0 ? "复习" : "阅读";
                    t.Start(1, 0);
                    t.Adjust(-5);
                    t.Tick(1000, true);
                }
                Query.Text = "阅读";
                RenderJournal(true);
                if (_filtered.Length != 2 || !CopyReview.IsEnabled || !Summary.Text.Contains("2 秒"))
                    throw new InvalidOperationException("Incorrect filtered totals");
                RoundList.SelectedItem = _filtered[0];
                RemoveRound_Click(this, new RoutedEventArgs());
                if (!t.CanUndoRemove || _filtered.Length != 1) throw new InvalidOperationException("Review deletion failed");
                UndoRemove_Click(this, new RoutedEventArgs());
                if (t.CanUndoRemove || _filtered.Length != 2 || RoundList.SelectedItem == null)
                    throw new InvalidOperationException("Review was not restored");
                t.Record(false);
                if (GoalName.Text != "" || _filtered.Length != 0 || Query.Text != "" || t.Subject != "")
                    throw new InvalidOperationException("Review retained after opt-out");
            }
            finally
            {
                t.Stop();
                t.ResetTotals();
                t.Record(original.Journal);
                (t.Subject, t.Quiet, t.PauseMedia, t.WearOnly) = (original.Subject, original.Quiet, original.PauseMedia, original.WearOnly);
            }
        }

        internal void ProbePresets()
        {
            ApplyPlan(new(37, 3, 7));
            Presets.SelectedIndex = 1;
            if (Minutes.Value != 25 || RoundsTrack.Children.Count != 4 || UndoPreset.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Focus preset failed to update the dial");
            UndoPreset_Click(this, new RoutedEventArgs());
            if (!ReadPlan(out var plan) || plan != new FocusPlan(37, 3, 7))
                throw new InvalidOperationException("Lost custom focus plan");
            ApplyPlan(new(25, 4, 5));
            if (Grid.GetColumn(Session) != 1 || Dial.ActualHeight < 120 || !Launch.IsEnabled)
                throw new InvalidOperationException("Focus stage is clipped");
        }

        internal async Task ProbeRunningFocus(Func<Task> render)
        {
            var t = App.Timer;
            var old = (t.Subject, t.Quiet, t.PauseMedia, t.WearOnly);
            try
            {
                t.Subject = "阅读与笔记";
                t.Quiet = true;
                t.PauseMedia = t.WearOnly = false;
                long now = Environment.TickCount64;
                t.Start(25, now - 480000, 4, 5);
                for (int i = 47; i >= 0; i--) t.Tick(now - 10000 * i, true);
                Hold.Focus(FocusState.Keyboard);
                Scroller.ChangeView(null, 0, null, true);
                await Task.Delay(540);
                if (Hold.Visibility != Visibility.Visible || !Hold.IsEnabled || !Phase.Text.Contains("专注") ||
                    Launch.Visibility == Visibility.Visible || Ring.Value < 31 || !Shorten.IsEnabled)
                    throw new InvalidOperationException("Focus stage failed to enter its running state");
                if (Math.Abs(RoundsTrack.ActualWidth - Session.ActualWidth) > 2)
                    throw new InvalidOperationException("Rounds track does not align with timer content");
                await render();
                Hold_Click(this, new RoutedEventArgs());
                FillSchedule();
                if (!t.Paused || !Schedule.Text.Contains("恢复")) throw new InvalidOperationException("Paused ETA retained");
            }
            finally
            {
                (t.Subject, t.Quiet, t.PauseMedia, t.WearOnly) = old;
                t.Stop();
            }
        }

        internal void ProbeFocusTiming()
        {
            var t = App.Timer;
            var original = (t.WearOnly, t.Quiet, t.PauseMedia);
            try
            {
                t.WearOnly = t.Quiet = true;
                t.PauseMedia = false;
                long now = Environment.TickCount64;
                t.Start(5, now, 2, 1);
                if (IgnoreWear.Visibility != Visibility.Visible || !t.Waiting || Shorten.IsEnabled)
                    throw new InvalidOperationException("Wear gate or shortening rules unavailable");
                IgnoreWear_Click(this, new RoutedEventArgs());
                if (t.Waiting || !Due.Text.Contains("计划至"))
                    throw new InvalidOperationException("Could not resume without Bluetooth");
                Extend_Click(this, new RoutedEventArgs());
                if (!Shorten.IsEnabled || t.WorkLeft != 15 * 60_000)
                    throw new InvalidOperationException("Extension affected subsequent rounds");
                t.Tick(now + 20_000, true);
                if (!t.Paused || !Phase.Text.Contains("系统中断"))
                    throw new InvalidOperationException("Suspension is not explained");
            }
            finally
            {
                (t.WearOnly, t.Quiet, t.PauseMedia) = original;
                t.Stop();
            }
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class ControlPage
    {
        internal async Task ProbeControl(Func<string, Task> capture)
        {
            for (int i = 0; (_busy || _polling) && i < 80; i++) await Task.Delay(50);
            if (_busy || _polling) throw new InvalidOperationException("Control page did not settle");
            _pollTimer.Stop();
            var a = new ControlEndpoint("a", "AirPods Pro 2 · 控制设备 1", null);
            var b = new ControlEndpoint("b", "AirPods Pro 2 · 控制设备 2", null);
            var disconnected = new ControlSnapshot("disconnected", null, null, null, null, null,
                false, false, null, "请选择已配对的耳机并连接控制通道");
            PresentDevices(new([], null), null);
            Render(disconnected);
            await Task.Delay(400);
            if (!DriverPanel.IsExpanded || ListeningCard.Visibility != Visibility.Collapsed ||
                ConnectionText.Visibility != Visibility.Collapsed ||
                ConnectButton.Visibility != Visibility.Collapsed || RefreshButton.IsEnabled == false)
                throw new InvalidOperationException("Control setup empty state");
            await capture("control-setup");
            PresentDevices(new([a, b], null), null);
            if (ConnectButton.IsEnabled || DeviceSelector.SelectedItem != null)
                throw new InvalidOperationException("Ambiguous control device");
            var active = disconnected with { Phase = "connected", Device = a, ListeningMode = 2,
                ConnectionId = 1, Revision = 20, ConversationAwareness = false, OneEarAnc = true,
                Message = "控制通道已连接" };
            Render(active);
            await Task.Delay(540);
            if (ConnectButton.IsEnabled || DeviceSelector.SelectedIndex != 0 || FocusScene.IsEnabled ||
                !TalkScene.IsEnabled || AncOption.IsChecked != true || AdaptiveOption.IsEnabled ||
                ListeningCard.Visibility != Visibility.Visible || ConnectionCard.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Control page active state");
            ShowConnection(true);
            DeviceSelector.SelectedIndex = 1;
            if (!ConnectButton.IsEnabled || !TargetHint.Text.Contains(a.Name) || !TargetHint.Text.Contains(b.Name))
                throw new InvalidOperationException("Missing switch context");
            ShowConnection(false);
            ControlScroll.ChangeView(null, 0, null, true);
            await Task.Delay(400);
            if (!FocusLabel.Text.Contains("使用中") || !FocusLabel.Text.Contains('✓'))
                throw new InvalidOperationException("Active scene marker is missing");
            await capture("control");
            if (!MoveModeFocus(AncOption, Windows.System.VirtualKey.End) || AncOption.IsChecked != true ||
                AwareOption.FocusState == FocusState.Unfocused)
                throw new InvalidOperationException("Mode navigation changed selection");
            Render(active with { ListeningMode = 3, ConversationAwareness = true, AdaptiveSupported = true,
                DuckEnabled = true, Speaking = true, Revision = 22 });
            await Task.Delay(580);
            if (!RestoreMode.IsEnabled || !AdaptiveOption.IsEnabled || TalkScene.IsEnabled ||
                !StopDuck.IsEnabled || DuckStatus.Visibility != Visibility.Visible ||
                !DuckMessage.Text.Contains("正在对话") || _modeEvents.Count != 2)
                throw new InvalidOperationException("Conversation state or mode history");
            await capture("control-talk");
            Render(active with { ConnectionId = 2, Revision = 24 });
            if (_modeEvents.Count != 1 || RestoreMode.IsEnabled || DuckStatus.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Reconnected device reused stale controls");
            Render(disconnected);
            PresentDevices(new([b], null), "a");
            if (Reconnect.IsEnabled || ConnectButton.IsEnabled || _modeEvents.Count != 0)
                throw new InvalidOperationException("Removed endpoint stayed actionable");
        }
    }
}

namespace AirPodsDesktop.Views
{
    public sealed partial class LogsPage
    {
        internal async Task ProbeLogs(Func<Task> capture)
        {
            var ignoredVersion = _refreshVersion;
            PauseForDetails();
            _source = "apd-20261021.log";
            _readError = null;
            _entries = LogExplorer.Parse("2026-10-21 08:31:05 [INF] Scanner started\n" +
                "2026-10-21 08:31:15 [WRN] Low battery\nDeviceName=Example\n" +
                "2026-10-21 08:36:02 [ERR] Media unavailable\nC:\\Users\\Example\\path");
            _previous = _entries[..2];
            Render();
            if (LogText.Text.Contains("Example") || !Compare.IsEnabled || !CopyMasked.IsEnabled)
                throw new InvalidOperationException("Default privacy settings");
            Compare_Click(this, new RoutedEventArgs());
            if (LogText.Text.Contains("Example") || !LogText.Text.Contains("Media") || LogText.Text.Contains("Scanner"))
                throw new InvalidOperationException("Comparison leaked the previous window");
            Mask.IsChecked = false;
            Render();
            if (!LogText.Text.Contains("Example") || Protect.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Log masking toggle");
            CopyMasked_Click(this, new RoutedEventArgs());
            Publish(new("test", ["late"], null), ignoredVersion);
            await Task.Delay(120);
            if (LogText.Text.Contains("Example") || !LogText.Text.Contains("Scanner") || Follow.IsChecked ||
                ConfirmCopy.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Copy preview was unsafe or overwritten");
            Protect_Click(this, new RoutedEventArgs());
            Report_Click(this, new RoutedEventArgs());
            if (LogText.Text.Contains("Example") || LogText.Text.Contains("Scanner") || !LogText.Text.Contains("共 3 条"))
                throw new InvalidOperationException("Aggregate report included free text");
            Back_Click(this, new RoutedEventArgs());
            await Task.Delay(320);
            await capture();
            Query.Text = "unavailable";
            Render();
            if (LogText.Text.Contains("Scanner") || !LogText.Text.Contains("Media")) throw new InvalidOperationException("Log query");
            Exclude.Text = "Media";
            Render();
            if (CopyMasked.IsEnabled) throw new InvalidOperationException("Empty log result is copyable");
            Reset_Click(this, new RoutedEventArgs());
            if (!CopyMasked.IsEnabled || !LogText.Text.Contains("Scanner")) throw new InvalidOperationException("Reset filters");
            Follow.IsChecked = true;
            Follow_Click(this, new RoutedEventArgs());
            Environment_Click(this, new RoutedEventArgs());
            await Task.Delay(180);
            if (_follow.IsEnabled || !LogText.Text.Contains(".NET") || DetailsBar.Visibility != Visibility.Visible)
                throw new InvalidOperationException($"Follow overwrote environment: timer={_follow.IsEnabled}, details={DetailsBar.Visibility}, version={_refreshVersion}");
            Query.Text = "scanner";
            await Task.Delay(200);
            if (DetailsBar.Visibility != Visibility.Collapsed || !LogText.Text.Contains("Scanner"))
                throw new InvalidOperationException("New filters did not return from details");
        }
    }
}
