using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;

namespace WinGate.Web.Services;

public class SessionService
{
    private readonly AppDbContext _db;

    public SessionService(AppDbContext db) => _db = db;

    public async Task<List<RdsSession>> GetUserSessionsAsync(Guid userId)
    {
        return await _db.Sessions
            .Include(s => s.Server)
            .Include(s => s.PublishedApp)
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.ConnectedAt)
            .ToListAsync();
    }

    public async Task<List<RdsSession>> GetAllActiveSessionsAsync()
    {
        return await _db.Sessions
            .Include(s => s.User)
            .Include(s => s.Server)
            .Where(s => s.State == "Active" || s.State == "Disconnected")
            .OrderByDescending(s => s.ConnectedAt)
            .ToListAsync();
    }

    public async Task<RdsSession?> CreateSessionAsync(Guid userId, int rdsSessionId, string clientIp)
    {
        var session = new RdsSession
        {
            UserId = userId,
            RdsSessionId = rdsSessionId,
            ClientIp = clientIp,
            State = "Active"
        };

        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();
        return session;
    }

    public async Task<bool> EndSessionAsync(Guid sessionId)
    {
        var session = await _db.Sessions.FindAsync(sessionId);
        if (session == null) return false;

        session.State = "LoggedOff";
        session.DisconnectedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }
}
