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
}
