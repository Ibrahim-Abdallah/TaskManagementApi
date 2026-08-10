using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Auth;
using TaskManagementApi.Entities;
using TaskManagementApi.Enums;
using TaskManagementApi.Interfaces;

namespace TaskManagementApi.Services;

public sealed class AuthService(
    AppDbContext dbContext,
    IPasswordHasher<User> passwordHasher,
    ITokenService tokenService,
    TimeProvider timeProvider) : IAuthService
{
    public async Task<RegisterResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        if (await dbContext.Users.AnyAsync(user => user.Email == email, cancellationToken))
        {
            return RegisterResult.DuplicateEmail();
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = email,
            Role = UserRole.User,
            CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        dbContext.Users.Add(user);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(user).State = EntityState.Detached;
            if (await dbContext.Users.AnyAsync(existing => existing.Email == email, cancellationToken))
            {
                return RegisterResult.DuplicateEmail();
            }

            throw;
        }

        return RegisterResult.Success(new RegisterResponse(
            user.Id, user.FirstName, user.LastName, user.Email, user.Role, user.CreatedAtUtc));
    }

    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var user = await dbContext.Users.SingleOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            return null;
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        }

        var response = IssueTokens(user);
        await dbContext.SaveChangesAsync(cancellationToken);
        return response;
    }

    public async Task<AuthResponse?> RefreshTokenAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = tokenService.HashRefreshToken(request.RefreshToken);
        var storedToken = await dbContext.RefreshTokens
            .Include(token => token.User)
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (storedToken is null || storedToken.RevokedAtUtc is not null || storedToken.ExpiresAtUtc <= now)
        {
            return null;
        }

        var accessToken = tokenService.CreateAccessToken(storedToken.User);
        var generatedRefreshToken = tokenService.CreateRefreshToken();
        var replacement = CreateRefreshTokenEntity(storedToken.UserId, generatedRefreshToken, now);

        storedToken.RevokedAtUtc = now;
        storedToken.ReplacedByTokenId = replacement.Id;
        dbContext.RefreshTokens.Add(replacement);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new AuthResponse(accessToken.AccessToken, generatedRefreshToken.Token, accessToken.ExpiresAtUtc);
    }

    public async Task LogoutAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        var tokenHash = tokenService.HashRefreshToken(request.RefreshToken);
        var storedToken = await dbContext.RefreshTokens
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (storedToken is null || storedToken.RevokedAtUtc is not null || storedToken.ExpiresAtUtc <= now)
        {
            return;
        }

        storedToken.RevokedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private AuthResponse IssueTokens(User user)
    {
        var accessToken = tokenService.CreateAccessToken(user);
        var generatedRefreshToken = tokenService.CreateRefreshToken();
        dbContext.RefreshTokens.Add(CreateRefreshTokenEntity(
            user.Id,
            generatedRefreshToken,
            timeProvider.GetUtcNow().UtcDateTime));
        return new AuthResponse(accessToken.AccessToken, generatedRefreshToken.Token, accessToken.ExpiresAtUtc);
    }

    private static RefreshToken CreateRefreshTokenEntity(
        Guid userId,
        GeneratedRefreshToken token,
        DateTime createdAtUtc) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        TokenHash = token.TokenHash,
        CreatedAtUtc = createdAtUtc,
        ExpiresAtUtc = token.ExpiresAtUtc
    };

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();
}
