using System.Security.Claims;
using backend.Features.Watchlists.Entities;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Watchlists;

public class WatchlistService(AppDbContext db)
{
    public async Task<Watchlist?> GetDefaultAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return null;

        return await db.Watchlists.AsNoTracking()
            .Include(list => list.Items.OrderBy(item => item.Id))
            .SingleOrDefaultAsync(list => list.UserId == userId && list.IsDefault, ct);
    }
}
