using Microsoft.EntityFrameworkCore;
using WinGate.Web.Data;
using WinGate.Web.DTOs;

namespace WinGate.Web.Services;

public class UserService
{
    private readonly AppDbContext _db;

    public UserService(AppDbContext db) => _db = db;

    public async Task<List<UserResponse>> GetAllAsync()
    {
        return await _db.Users
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new UserResponse(
                u.Id, u.Username, u.Email, u.Role, u.IsActive,
                u.CreatedAt, u.LastLoginAt, u.MaxSessions))
            .ToListAsync();
    }

    public async Task<UserResponse?> GetByIdAsync(Guid id)
    {
        return await _db.Users
            .Where(u => u.Id == id)
            .Select(u => new UserResponse(
                u.Id, u.Username, u.Email, u.Role, u.IsActive,
                u.CreatedAt, u.LastLoginAt, u.MaxSessions))
            .FirstOrDefaultAsync();
    }

    public async Task<bool> SetRoleAsync(Guid id, string role)
    {
        var user = await _db.Users.FindAsync(id);
        if (user is null || role is not ("User" or "Admin")) return false;
        user.Role = role;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetActiveAsync(Guid id, bool isActive)
    {
        var user = await _db.Users.FindAsync(id);
        if (user is null) return false;
        user.IsActive = isActive;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetMaxSessionsAsync(Guid id, int maxSessions)
    {
        var user = await _db.Users.FindAsync(id);
        if (user is null) return false;
        user.MaxSessions = Math.Max(1, maxSessions);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var user = await _db.Users
            .Include(u => u.Sessions)
            .FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return false;
        if (user.Sessions.Any(s => s.State == "Active")) return false;
        _db.Users.Remove(user);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> ResetPasswordAsync(Guid id, string newPassword)
    {
        var user = await _db.Users.FindAsync(id);
        if (user is null) return false;
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        await _db.SaveChangesAsync();
        return true;
    }
}
