using System.Runtime.InteropServices;

namespace AirPodsDesktop.Services;

[StructLayout(LayoutKind.Sequential)]
internal struct ScanSample
{
    public uint Elapsed, Other, Outside, Weak, Repeated, Changed;
    public int StrongestWeak, SinceMatch;

    public readonly bool Finished => Elapsed >= 30;
    public readonly ulong Matched => (ulong)Changed + Repeated;
    public readonly string Counts => $"已接收 {Matched} 次   ·   状态刷新 {Changed}   ·   重复 {Repeated}\n" +
        $"信号不足 {Weak}   ·   地址不符 {Outside}   ·   其他 Apple 广播 {Other}";

    public readonly string Summary => Matched > 0
        ? SinceMatch > 5 ? $"曾收到耳机广播，已间隔 {SinceMatch} 秒。请靠近电脑或开合盒盖。"
        : Changed == 0 ? "耳机仍在广播，电量和佩戴等状态保持不变。"
        : "电量广播正常。若没有声音，请检查 Windows 声音输出。"
        : Outside > 0 && Weak == 0 ? "检测到其他地址的耳机广播。若已更换或重新配对，请检查地址锁定。"
        : Weak > 0 ? $"信号未达到门槛，最强为 {StrongestWeak} dBm。请靠近电脑或调整扫描范围。"
        : Other > 0 ? "收到了其他 Apple 广播，尚未识别到耳机。请打开充电盒。"
        : Finished ? "未收到 Apple 广播。请确认蓝牙已开启，并尝试合盖后重新打开。"
        : "请在电脑旁打开充电盒，等待接收电量广播。";
}

public static unsafe partial class Native
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void apd_sample_broadcasts(byte enable);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int apd_get_sample(out ScanSample snapshot);
}
