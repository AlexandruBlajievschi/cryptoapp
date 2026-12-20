using backend.Features.Watchlists.Entities;
using Microsoft.AspNetCore.Identity;

namespace backend.Features.Auth.Entities;

public class AppUser : IdentityUser
{
    public List<Watchlist> Watchlists { get; set; } = [];
}
