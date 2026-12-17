namespace WinGate.Shared.Models;

public class PublishedApp
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string? CommandLine { get; set; }
    public string? IconPath { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? ServerId { get; set; }
    public string RemoteAppProgram { get; set; } = string.Empty;
    public string? WorkingDirectory { get; set; }
    public RdsServer? Server { get; set; }

    public ICollection<RdsSession> Sessions { get; set; } = new List<RdsSession>();
}
