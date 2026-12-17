namespace WinGate.Shared.Models;

public class RdsServer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Hostname { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public int Port { get; set; } = 3389;
    public int MaxSessions { get; set; } = 50;
    public int CurrentSessions { get; set; }
    public string Status { get; set; } = "Online";
    public DateTime? LastHeartbeat { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? FarmId { get; set; }
    public int Weight { get; set; } = 1;
    public ServerFarm? Farm { get; set; }
    public ICollection<PublishedApp> PublishedApps { get; set; } = new List<PublishedApp>();
}
