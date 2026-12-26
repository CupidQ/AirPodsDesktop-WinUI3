using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using WinRT.Interop;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{
    private static void AttachPicker(object picker) =>
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow!));

    private async void ExportLayout_Click(object sender, RoutedEventArgs args)
    {
        if (SelectedProfile is not { } selected) { TransferStatus.Text = "请先选择要导出的布局。"; return; }
        bool named = IncludeName.IsChecked == true;
        IncludeName.IsChecked = false;
        ExportLayout.IsEnabled = false;
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = "AirPods-layout" };
            AttachPicker(picker);
            picker.FileTypeChoices.Add("AirPods Desktop 布局", new List<string> { ".json" });
            var file = await picker.PickSaveFileAsync();
            if (file == null) { TransferStatus.Text = "已取消导出。"; return; }
            var data = LayoutTransfer.Export(selected, named);
            using var transaction = await file.OpenTransactedWriteAsync();
            transaction.Stream.Size = 0;
            using var writer = new DataWriter(transaction.Stream);
            writer.WriteBytes(data);
            await writer.StoreAsync();
            writer.DetachStream();
            await transaction.CommitAsync();
            TransferStatus.Text = named ? "布局已导出，含方案名称。" : "布局已导出，未包含方案名称。";
        }
        catch (Exception) { TransferStatus.Text = "导出失败，请检查文件夹权限与可用空间。"; }
        finally { ExportLayout.IsEnabled = true; }
    }

    private async void ImportLayout_Click(object sender, RoutedEventArgs args)
    {
        if (App.Options.Profiles.Length >= 24) { TransferStatus.Text = "最多保留 24 套方案，请先移除一套。"; return; }
        ImportLayout.IsEnabled = false;
        try
        {
            var picker = new FileOpenPicker();
            AttachPicker(picker);
            picker.FileTypeFilter.Add(".json");
            var file = await picker.PickSingleFileAsync();
            if (file == null || !IsLoaded) { TransferStatus.Text = "已取消导入。"; return; }
            AppearanceProfile layout;
            using (var input = await file.OpenStreamForReadAsync())
                layout = await LayoutTransfer.ReadAsync(input);
            if (!IsLoaded) return;
            string name = LayoutTransfer.AvailableName(layout.Name, App.Options.Profiles);
            var next = layout.Apply(App.Options);
            string delta = string.Join("\n", DescribeChanges(next));
            string preview = delta.Length == 0 ? "与当前外观一致。" : "若完整应用将更改下列选项。\n" + delta;
            if (!await ConfirmSettings($"加入布局“{name}”？", "加入后可手动应用，当前外观不变。\n" + preview)
                || !IsLoaded) return;
            var copy = layout with { Name = name };
            TransferStatus.Text = Store([.. App.Options.Profiles, copy], name, "已导入") ?
                $"已加入“{name}”，当前外观未更改。" : "无法保存布局，请检查设置。";
        }
        catch (InvalidDataException ex) { TransferStatus.Text = ex.Message; }
        catch (Exception) { TransferStatus.Text = "导入失败，请检查文件类型与读取权限。"; }
        finally { ImportLayout.IsEnabled = true; }
    }
}
