using FleetDesk.Api.Data;
using FleetDesk.Api.Domain;

namespace FleetDesk.Api.Services;

public class Audit(FleetDbContext db, TimeProvider clock)
{
    public async Task WriteAsync(string action, int? userId = null, string? detail = null)
    {
        db.AuditLog.Add(new AuditEntry { At = clock.GetUtcNow(), UserId = userId, Action = action, Detail = detail });
        await db.SaveChangesAsync();
    }
}
