using System.Management;
using Microsoft.Extensions.Logging;

namespace WinGate.Server;

// WMI（System.Management）仅 Windows 可用。
// 不标注类级 [SupportedOSPlatform]，否则 DI 注册与所有调用点都会继承 CA1416；
// 改为在每个含 WMI 调用的方法内用 OperatingSystem.IsWindows() 守卫——
// analyzer 识别该 guard，既消除警告，又让非 Windows 环境安全降级。
public class RdsManager
{
    private readonly ILogger<RdsManager> _logger;
    private const string WmiNamespace = @"\\localhost\root\CIMV2\TerminalServices";

    public RdsManager(ILogger<RdsManager> logger) => _logger = logger;

    public List<RdsSessionInfo> GetSessions()
    {
        var sessions = new List<RdsSessionInfo>();
        if (!OperatingSystem.IsWindows()) return sessions;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                WmiNamespace,
                "SELECT * FROM Win32_Session");

            foreach (ManagementObject session in searcher.Get())
            {
                sessions.Add(new RdsSessionInfo
                {
                    SessionId = Convert.ToInt32(session["SessionId"]),
                    Username = session["UserName"]?.ToString() ?? "(system)",
                    State = session["ConnectionState"]?.ToString() ?? "Unknown",
                    ClientName = session["ClientName"]?.ToString() ?? "",
                    ConnectTime = ParseWmiDate(session["ConnectTime"]),
                    IdleTime = ParseWmiTimeSpan(session["IdleTime"])
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to query RDS sessions via WMI");
        }

        return sessions;
    }

    public bool DisconnectSession(int sessionId)
    {
        if (!OperatingSystem.IsWindows()) return false;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                WmiNamespace,
                $"SELECT * FROM Win32_Session WHERE SessionId = {sessionId}");

            foreach (ManagementObject session in searcher.Get())
            {
                session.InvokeMethod("Disconnect", null);
                _logger.LogInformation("Session {SessionId} disconnected", sessionId);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to disconnect session {SessionId}", sessionId);
        }
        return false;
    }

    public bool LogoffSession(int sessionId)
    {
        if (!OperatingSystem.IsWindows()) return false;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                WmiNamespace,
                $"SELECT * FROM Win32_Session WHERE SessionId = {sessionId}");

            foreach (ManagementObject session in searcher.Get())
            {
                session.InvokeMethod("Logoff", null);
                _logger.LogInformation("Session {SessionId} logged off", sessionId);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to logoff session {SessionId}", sessionId);
        }
        return false;
    }

    public ServerMetrics GetServerMetrics()
    {
        var sessions = GetSessions();
        var activeSessions = sessions.Count(s =>
            s.State == "Active" || s.State == "Connected");

        return new ServerMetrics
        {
            TotalSessions = sessions.Count,
            ActiveSessions = activeSessions,
            DisconnectedSessions = sessions.Count(s => s.State == "Disconnected"),
            Timestamp = DateTime.UtcNow
        };
    }

    /// <summary>探测本机是否具备多用户并发 RDP 会话能力（Windows Server/RDS 或 RDP Wrapper）。</summary>
    public HostMultiSessionInfo GetHostMultiSessionInfo() => HostCapabilityProbe.Probe();

    private static DateTime? ParseWmiDate(object? value)
    {
        if (!OperatingSystem.IsWindows()) return null;
        if (value is not string str || string.IsNullOrEmpty(str)) return null;
        return ManagementDateTimeConverter.ToDateTime(str);
    }

    private static TimeSpan ParseWmiTimeSpan(object? value)
    {
        if (!OperatingSystem.IsWindows()) return TimeSpan.Zero;
        if (value is not string str || string.IsNullOrEmpty(str)) return TimeSpan.Zero;
        try { return ManagementDateTimeConverter.ToTimeSpan(str); }
        catch { return TimeSpan.Zero; }
    }
}
