namespace WinGate.Shared.Models;

public class ServerFarm
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string LoadBalancingMode { get; set; } = "LeastSessions";
    public bool IsEnabled { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<RdsServer> Servers { get; set; } = new List<RdsServer>();
}
