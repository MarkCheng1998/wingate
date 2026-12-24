namespace WinGate.Web.DTOs;

// ── Published Apps ──
public record CreateAppRequest(
    string Name,
    string DisplayName,
    string ExecutablePath,
    string? CommandLine = null,
    string? IconPath = null,
    Guid? ServerId = null,
    string RemoteAppProgram = "",
    string? WorkingDirectory = null
);

public record UpdateAppRequest(
    string? DisplayName = null,
    string? ExecutablePath = null,
    string? CommandLine = null,
    string? IconPath = null,
    bool? IsEnabled = null,
    Guid? ServerId = null,
    string? RemoteAppProgram = null,
    string? WorkingDirectory = null
);

public record AppResponse(
    Guid Id,
    string Name,
    string DisplayName,
    string ExecutablePath,
    string? CommandLine,
    string? IconPath,
    bool IsEnabled,
    DateTime CreatedAt,
    int ActiveSessionCount,
    Guid? ServerId = null,
    string? ServerHostname = null,
    string RemoteAppProgram = "",
    string? WorkingDirectory = null
);

public record RemoteAppLaunchRequest(
    Guid AppId,
    string Username,
    string Password,
    int? Width = 1280,
    int? Height = 720
);

/// <summary>Result of launching a published app. Deliberately contains no credentials.</summary>
/// <param name="LaunchId">Opaque id exchanged for server-side credentials at connect-app.</param>
/// <param name="ConnectionId">Alias of LaunchId kept for backward compatibility.</param>
public record RemoteAppConnectionResponse(
    string LaunchId,
    string ConnectionId,
    string WsUrl,
    string AppName,
    string DisplayName,
    string Hostname,
    int Port,
    // 供前端断开时回写会话状态，避免仪表盘残留 Active
    Guid? SessionId = null
);
