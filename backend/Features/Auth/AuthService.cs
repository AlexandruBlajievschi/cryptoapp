using System.Security.Claims;
using backend.Features.Auth.Contracts;
using backend.Features.Auth.Entities;
using backend.Features.Auth.Login;
using backend.Features.Auth.Register;
using backend.Features.Watchlists.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace backend.Features.Auth;

public class AuthService
{
    private readonly UserManager<AppUser> _users;
    private readonly SignInManager<AppUser> _signIn;

    public AuthService(UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        _users = users;
        _signIn = signIn;
    }

    public async Task<IdentityResult> RegisterAsync(RegisterRequest request)
    {
        var email = request.Email.Trim();
        var user = new AppUser { Email = email, UserName = email };
        // Identity saves this graph in one EF transaction, including the default list.
        user.Watchlists.Add(Watchlist.CreateDefault(user.Id));

        try
        {
            return await _users.CreateAsync(user, request.Password);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
               { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "EmailIndex" or "UserNameIndex" })
        {
            // Two simultaneous registrations can both pass Identity's initial email check.
            return IdentityResult.Failed(_users.ErrorDescriber.DuplicateEmail(email));
        }
    }

    public async Task<bool> LoginAsync(LoginRequest request)
    {
        var result = await _signIn.PasswordSignInAsync(
            request.Email.Trim(), request.Password, request.RememberMe, lockoutOnFailure: true);

        return result.Succeeded;
    }

    public async Task<CurrentUserDto?> GetCurrentUserAsync(ClaimsPrincipal principal)
    {
        var user = await _users.GetUserAsync(principal);
        if (user is null)
        {
            return null;
        }

        return new CurrentUserDto(user.Id, user.Email);
    }

    public Task LogoutAsync()
    {
        return _signIn.SignOutAsync();
    }
}
