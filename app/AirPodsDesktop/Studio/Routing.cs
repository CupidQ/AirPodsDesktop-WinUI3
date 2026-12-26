using AirPodsDesktop.Services;

using Windows.Devices.Enumeration;
using Windows.Devices.Bluetooth;
using Windows.Media.Devices;

namespace AirPodsDesktop.Studio;

internal static partial class Catalog
{
    private static IEnumerable<Tool> Routing()
    {
        const string group = "音频路由";
        yield return new(group, "当前声音去向", "确认系统默认播放设备，不改变路由", () => Route(true,false));
        yield return new(group, "通话音频对照", "核对通话时输出和输入是否切到其他设备", async () => $"通话扬声器  {await Route(true,true)}\n通话麦克风  {await Route(false,true)}");
        yield return new(group, "输出端点清单", "标出可用输出、系统默认和通话设备", () => AudioList(true));
        yield return new(group, "录音端点清单", "只枚举麦克风名称和角色，不采集音频", () => AudioList(false));
        yield return new(group, "默认角色冲突", "检查媒体和通话的输入输出是否分别指向不同端点", () => Task.FromResult($"输出 {(Endpoint(true,false)==Endpoint(true,true)?"共用":"各自独立")} · 输入 {(Endpoint(false,false)==Endpoint(false,true)?"共用":"各自独立")}"));
        yield return new(group, "耳机播放路径", "按设备名寻找 AirPods 与 Beats 输出并标出当前默认设备", async () => {var list=(await AudioDevices(true)).Where(d=>IsHeadsetName(d.Name)).ToArray();return list.Length==0?"未匹配到名称。改名后的耳机请查看全部输出。":string.Join("\n",list.Select(d=>d.Name+(d.Id==Endpoint(true,false)?"  ·  默认播放":"  ·  非默认")));});
        yield return new(group, "立体声与免提", "按输出名称识别免提或双声道路径，提示音质变化线索", async () => {var current=await Route(true,false);return current+"\n"+(IsHandsFree(current)?"当前名称带有免提特征，使用蓝牙麦克风时音质可能降低。":"未发现明显免提标记，名称不能确认编码。");});
        yield return new(group, "可替代麦克风", "列出非耳机且非免提名称的其他输入选项", async () => {var names=(await AudioDevices(false)).Where(d=>d.IsEnabled&&!IsHeadsetName(d.Name)&&!IsHandsFree(d.Name)).Select(x=>x.Name).ToArray();return names.Length==0?"没有匹配的替代输入":string.Join("\n",names);});
        yield return new(group, "物理设备配对核对", "枚举名称匹配的已配对经典蓝牙设备，不显示地址", async () => {var list=await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true));var names=list.Where(x=>IsHeadsetName(x.Name)).Select(d=>d.Name).ToArray();return names.Length==0?"未找到匹配名称。请检查是否改过设备名或未授权蓝牙访问。":string.Join("\n",names);});
        yield return new(group, "蓝牙无线电状态", "读取系统蓝牙开关，不尝试开启或关闭", async () => {var a=await BluetoothAdapter.GetDefaultAsync();if(a==null)return "未发现蓝牙适配器";var radio=await a.GetRadioAsync();return radio==null?"无法读取无线电状态":$"{radio.Name} · {radio.State}";});
        yield return new(group, "双模能力", "检查适配器是否同时支持 BLE 扫描和经典蓝牙", () => Adapter(a=>$"低功耗蓝牙 {(a.IsLowEnergySupported?"支持":"不支持")}\n经典蓝牙 {(a.IsClassicSupported?"支持":"不支持")}"));
        yield return new(group, "中心角色检查", "区分扫描端与外围端能力，避免把外围支持当成扫描前提", () => Adapter(a=>$"中心角色 {(a.IsCentralRoleSupported?"支持":"未报告")}\n外围角色 {(a.IsPeripheralRoleSupported?"支持":"未报告")}"));
        yield return new(group, "适配器设备检查", "核对当前蓝牙适配器名称与启用状态", async () => {var a=await BluetoothAdapter.GetDefaultAsync();if(a==null)return "没有可用适配器";var d=await DeviceInformation.CreateFromIdAsync(a.DeviceId);return $"{d.Name} · {(d.IsEnabled?"已启用":"已禁用")}";});
        yield return new(group, "声音控制面板", "直达默认输出与音量设置", () => LaunchSettings("sound"), ReadOnly: false);
        yield return new(group, "应用音量路由", "打开 Windows 音量合成器，排查单个应用走错输出", () => LaunchSettings("apps-volume"), ReadOnly: false);
        yield return new(group, "麦克风权限", "打开系统隐私控制，仅由用户决定是否授权", () => LaunchSettings("privacy-microphone"), ReadOnly: false);
        yield return new(group, "设备管理入口", "打开已连接设备设置检查重复配对", () => LaunchSettings("connecteddevices"), ReadOnly: false);
        yield return new(group, "会议前检查", "集中核对通话输入、播放端点与佩戴状态", async () => {var state=App.Core.GetState();return $"输出 {await Route(true,true)}\n输入 {await Route(false,true)}\n"+(state==null?"未收到耳机广播":state.IsAnyInEar?"当前已佩戴":"尚未佩戴");});
        yield return new(group, "媒体静音排查", "比对是否发现耳机、默认播放端点及其启用状态", async () => {var output=(await AudioDevices(true)).FirstOrDefault(d=>d.Id==Endpoint(true,false));return output==null?"没有默认播放端点，请检查连接。":!output.IsEnabled?"默认输出被禁用。":App.Core.GetState()!=null&&!IsHeadsetName(output.Name)?$"收到耳机广播，系统仍默认输出到 {output.Name}。名称匹配仅供参考。":$"输出 {output.Name} 可用，请继续检查播放器音量及单独路由。";});
        yield return new(group, "路由快照对比", "在本次使用中对比系统四种音频路由的变化",
            CompareEndpoints, Manual: true);
    }

    private static async Task<DeviceInformation[]> AudioDevices(bool output) =>
        (await DeviceInformation.FindAllAsync(output ? DeviceClass.AudioRender : DeviceClass.AudioCapture)).ToArray();

    private static string Endpoint(bool output, bool call) => output
        ? MediaDevice.GetDefaultAudioRenderId(call ? AudioDeviceRole.Communications : AudioDeviceRole.Default)
        : MediaDevice.GetDefaultAudioCaptureId(call ? AudioDeviceRole.Communications : AudioDeviceRole.Default);

    private static async Task<string> Route(bool output, bool call)
    {
        string id = Endpoint(output, call);
        return (await AudioDevices(output)).FirstOrDefault(item => item.Id == id)?.Name ?? "未发现默认端点";
    }

    private static async Task<string> AudioList(bool output)
    {
        var devices = await AudioDevices(output);
        return devices.Length == 0 ? "没有可枚举的设备" : string.Join("\n", devices.Select(d =>
            $"{d.Name}  ·  {(d.IsEnabled ? "可用" : "已禁用")}" +
            (Endpoint(output, false) == d.Id ? "  默认" : "") + (Endpoint(output, true) == d.Id ? "  通话" : "")));
    }

    private static async Task<string> Adapter(Func<BluetoothAdapter, string> inspect)
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync();
        return adapter == null ? "未发现蓝牙适配器，或系统未授权访问。" : inspect(adapter);
    }

    private static async Task<string> LaunchSettings(string name) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:" + name))
            ? "已请求打开 Windows 设置。" : "系统无法打开此设置，请从开始菜单进入。";

    public static void ClearSnapshots()
    {
        _routes = null;
        _routeGeneration++;
    }

    private static int _routeGeneration;
    private static string[]? _routes;
    private static bool IsHeadsetName(string name) =>
        name.Contains("AirPods", StringComparison.OrdinalIgnoreCase) || name.Contains("Beats", StringComparison.OrdinalIgnoreCase);
    private static bool IsHandsFree(string name) =>
        name.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase) || name.Contains("免提");

    private static async Task<string> CompareEndpoints()
    {
        int version = _routeGeneration;
        var values = new[]
        {
            await Route(true, false), await Route(true, true),
            await Route(false, false), await Route(false, true)
        };
        if (version != _routeGeneration || !Enabled("routes")) return "快照已清除";
        var last = _routes;
        _routes = values;
        if (last == null) return "已保存第一份快照，再次运行可比较变化。";
        string[] labels = ["媒体输出", "通话输出", "媒体输入", "通话输入"];
        var changed = Enumerable.Range(0, labels.Length).Where(i => values[i] != last[i])
            .Select(i => $"{labels[i]}   {last[i]} → {values[i]}").ToArray();
        return changed.Length == 0 ? "四种音频路由均未变化" : string.Join("\n", changed);
    }
}
