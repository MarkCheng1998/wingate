using System.Runtime.Versioning;
using Microsoft.Win32;

namespace WinGate.Server;

/// <summary>
/// 主机多会话能力探测结果。
/// Windows 客户端系统默认只允许一个远程交互会话；RDP Wrapper 通过加载层解除该限制；
/// Windows Server 则依赖 Remote Desktop Services 角色与授权。
/// </summary>
public class HostMultiSessionInfo
{
    public bool IsWindows { get; set; }
    public string OsCaption { get; set; } = string.Empty;
    public string OsVersion { get; set; } = string.Empty;
    public string OsBuild { get; set; } = string.Empty;
    public bool IsWindowsServer { get; set; }
    public bool RdpWrapDllPresent { get; set; }
    public bool RdpWrapIniPresent { get; set; }
    public bool RdpWrapServicePresent { get; set; }
    public bool RdpWrapInstalled { get; set; }
    public bool? SingleSessionPerUser { get; set; }
    public bool MultiSessionReady { get; set; }
    public string Recommendation { get; set; } = string.Empty;
}

public static class HostCapabilityProbe
{
    public static HostMultiSessionInfo Probe()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new HostMultiSessionInfo
            {
                IsWindows = false,
                Recommendation = "非 Windows 主机，无法检测本机 Windows RDP 多会话能力。"
            };
        }

        try
        {
            return ProbeWindows();
        }
        catch (Exception ex)
        {
            return new HostMultiSessionInfo
            {
                IsWindows = true,
                Recommendation = $"检测主机多会话能力失败：{ex.Message}"
            };
        }
    }

    [SupportedOSPlatform("windows")]
    private static HostMultiSessionInfo ProbeWindows()
    {
        var info = new HostMultiSessionInfo { IsWindows = true };

        using (var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
        {
            info.OsCaption = cv?.GetValue("ProductName")?.ToString()
                ?? System.Runtime.InteropServices.RuntimeInformation.OSDescription;
            info.OsBuild = cv?.GetValue("CurrentBuildNumber")?.ToString()
                ?? Environment.OSVersion.Version.Build.ToString();
            info.OsVersion = cv?.GetValue("DisplayVersion")?.ToString()
                ?? cv?.GetValue("ReleaseId")?.ToString()
                ?? info.OsBuild;
        }

        using (var po = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\ProductOptions"))
        {
            var productType = po?.GetValue("ProductType")?.ToString() ?? string.Empty;
            info.IsWindowsServer = productType is "ServerNT" or "LanmanNT";
        }

        using (var ts = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server"))
        {
            var single = ts?.GetValue("fSingleSessionPerUser");
            info.SingleSessionPerUser = single is int i ? i != 0 : null;
        }

        var rdpWrapDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "RDP Wrapper");
        info.RdpWrapDllPresent = File.Exists(Path.Combine(rdpWrapDir, "rdpwrap.dll"));
        info.RdpWrapIniPresent = File.Exists(Path.Combine(rdpWrapDir, "rdpwrap.ini"));

        using (var svc = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\RDPWrapper"))
        {
            info.RdpWrapServicePresent = svc != null;
        }

        info.RdpWrapInstalled =
            info.RdpWrapDllPresent && info.RdpWrapIniPresent && info.RdpWrapServicePresent;
        info.MultiSessionReady = info.IsWindowsServer || info.RdpWrapInstalled;

        info.Recommendation = info.IsWindowsServer
            ? "Windows Server：请确认已安装 Remote Desktop Services 角色并具备 RDS 授权；同一 Windows 账号多会话需将 fSingleSessionPerUser 设为 0。"
            : info.MultiSessionReady
                ? "Windows 客户端已检测到 RDP Wrapper，可支持多用户并发 RDP 会话；系统更新 termsrv.dll 后需同步更新 rdpwrap.ini。"
                : "当前为 Windows 客户端单会话模式。多用户并发登录需安装 RDP Wrapper（运行 deploy/enable-multisession.ps1），或改用 Windows Server + RDS 角色。";

        return info;
    }
}
