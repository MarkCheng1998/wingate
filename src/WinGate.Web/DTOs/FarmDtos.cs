namespace WinGate.Web.DTOs;

public record CreateFarmRequest(string Name, string Description = "", string LoadBalancingMode = "LeastSessions");

public record UpdateFarmRequest(string? Name = null, string? Description = null, string? LoadBalancingMode = null, bool? IsEnabled = null);

public record FarmResponse(Guid Id, string Name, string Description, string LoadBalancingMode, bool IsEnabled, int ServerCount, int TotalSessions, DateTime CreatedAt);

public record AssignServerToFarmRequest(Guid FarmId);
