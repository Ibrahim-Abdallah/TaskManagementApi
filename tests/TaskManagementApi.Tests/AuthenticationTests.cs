using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TaskManagementApi.Configuration;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Auth;
using TaskManagementApi.Entities;
using TaskManagementApi.Enums;
using TaskManagementApi.Interfaces;
using TaskManagementApi.Services;

namespace TaskManagementApi.Tests;

public sealed class AuthenticationTests
{
    private const string SigningKey = "phase-two-test-signing-key-at-least-32-bytes-long";

    [Fact]
    public async Task Register_PersistsNormalizedUserWithHashedPasswordAndDefaultRole()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateAuthService(dbContext);
        var request = RegisterRequest(" Ibrahim ", " Developer ", " Ibrahim@Example.com ");

        var result = await service.RegisterAsync(request);
        var persisted = await dbContext.Users.SingleAsync();

        Assert.False(result.IsDuplicateEmail);
        Assert.NotNull(result.User);
        Assert.Equal("IBRAHIM@EXAMPLE.COM", persisted.Email);
        Assert.Equal(UserRole.User, persisted.Role);
        Assert.NotEqual(request.Password, persisted.PasswordHash);
        Assert.DoesNotContain(request.Password, persisted.PasswordHash, StringComparison.Ordinal);
        Assert.Equal(PasswordVerificationResult.Success,
            new PasswordHasher<User>().VerifyHashedPassword(persisted, persisted.PasswordHash, request.Password));
        Assert.Equal(persisted.Email, result.User.Email);
    }

    [Fact]
    public async Task Register_RejectsDuplicateEmailAfterNormalization()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateAuthService(dbContext);
        await service.RegisterAsync(RegisterRequest("One", "User", "user@example.com"));

        var duplicate = await service.RegisterAsync(RegisterRequest("Other", "User", " USER@example.com "));

        Assert.True(duplicate.IsDuplicateEmail);
        Assert.Null(duplicate.User);
        Assert.Equal(1, await dbContext.Users.CountAsync());
    }

    [Fact]
    public async Task Login_WithValidCredentialsReturnsJwtAndExpiry()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateAuthService(dbContext);
        await service.RegisterAsync(RegisterRequest("Valid", "User", "valid@example.com"));

        var response = await service.LoginAsync(new LoginRequest(" VALID@example.com ", "StrongPassword123!"));

        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(response.RefreshToken));
        Assert.True(response.ExpiresAtUtc > DateTime.UtcNow);
        var persisted = await dbContext.RefreshTokens.SingleAsync();
        var tokenService = CreateTokenService();
        Assert.NotEqual(response.RefreshToken, persisted.TokenHash);
        Assert.Equal(tokenService.HashRefreshToken(response.RefreshToken), persisted.TokenHash);
        Assert.InRange(persisted.ExpiresAtUtc, DateTime.UtcNow.AddDays(7).AddMinutes(-1), DateTime.UtcNow.AddDays(7).AddMinutes(1));
    }

    [Fact]
    public async Task Login_InvalidPasswordAndUnknownEmailHaveSameFailureResult()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateAuthService(dbContext);
        await service.RegisterAsync(RegisterRequest("Known", "User", "known@example.com"));

        var invalidPassword = await service.LoginAsync(new LoginRequest("known@example.com", "WrongPassword123!"));
        var unknownEmail = await service.LoginAsync(new LoginRequest("unknown@example.com", "WrongPassword123!"));

        Assert.Null(invalidPassword);
        Assert.Null(unknownEmail);
    }

    [Fact]
    public void Token_ContainsExpectedClaimsAndValidatesConfiguredSecurityProperties()
    {
        var user = CreateUser();
        var options = CreateJwtOptions();
        var result = new TokenService(Options.Create(options), TimeProvider.System).CreateAccessToken(user);
        var handler = new JwtSecurityTokenHandler();
        var token = handler.ReadJwtToken(result.AccessToken);

        Assert.Contains(token.Claims, claim => claim.Type == JwtRegisteredClaimNames.Sub && claim.Value == user.Id.ToString());
        Assert.Contains(token.Claims, claim => claim.Type == JwtRegisteredClaimNames.Email && claim.Value == user.Email);
        Assert.Contains(token.Claims, claim => claim.Type == ClaimTypes.Role && claim.Value == UserRole.User.ToString());
        Assert.Contains(token.Claims, claim => claim.Type == JwtRegisteredClaimNames.Jti && !string.IsNullOrWhiteSpace(claim.Value));

        var principal = handler.ValidateToken(result.AccessToken, ValidationParameters(options), out var validatedToken);
        Assert.NotNull(principal);
        Assert.Equal(SecurityAlgorithms.HmacSha256,
            Assert.IsType<JwtSecurityToken>(validatedToken).Header.Alg);
    }

    [Fact]
    public void Token_DoesNotValidateWithDifferentSigningKey()
    {
        var options = CreateJwtOptions();
        var result = new TokenService(Options.Create(options), TimeProvider.System).CreateAccessToken(CreateUser());
        var invalidOptions = CreateJwtOptions("different-test-signing-key-at-least-32-bytes-long");

        Assert.ThrowsAny<SecurityTokenException>(() =>
            new JwtSecurityTokenHandler().ValidateToken(result.AccessToken, ValidationParameters(invalidOptions), out _));
    }

    [Fact]
    public void RefreshToken_GenerationIsRandomHighEntropyAndHashingIsDeterministic()
    {
        var service = CreateTokenService();
        var first = service.CreateRefreshToken();
        var second = service.CreateRefreshToken();

        Assert.NotEqual(first.Token, second.Token);
        Assert.True(first.Token.Length >= 80);
        Assert.Equal(service.HashRefreshToken(first.Token), service.HashRefreshToken(first.Token));
        Assert.Equal(first.TokenHash, service.HashRefreshToken(first.Token));
        Assert.NotEqual(first.Token, first.TokenHash);
    }

    [Fact]
    public async Task Refresh_ReplacementTokenCanRotateAgainAndEarlierTokensRemainRevoked()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateAuthService(dbContext);
        await service.RegisterAsync(RegisterRequest("Rotate", "User", "rotate@example.com"));
        var login = await service.LoginAsync(new LoginRequest("rotate@example.com", "StrongPassword123!"));
        var tokenService = CreateTokenService();
        var tokenAHash = tokenService.HashRefreshToken(login!.RefreshToken);

        var firstRefresh = await service.RefreshTokenAsync(new RefreshTokenRequest(login.RefreshToken));
        Assert.NotNull(firstRefresh);
        var tokenBHash = tokenService.HashRefreshToken(firstRefresh.RefreshToken);

        var secondRefresh = await service.RefreshTokenAsync(new RefreshTokenRequest(firstRefresh.RefreshToken));

        Assert.NotNull(secondRefresh);
        Assert.False(string.IsNullOrWhiteSpace(secondRefresh.AccessToken));
        Assert.NotEqual(firstRefresh.RefreshToken, secondRefresh.RefreshToken);
        var tokenCHash = tokenService.HashRefreshToken(secondRefresh.RefreshToken);
        var tokenA = await dbContext.RefreshTokens.SingleAsync(token => token.TokenHash == tokenAHash);
        var tokenB = await dbContext.RefreshTokens.SingleAsync(token => token.TokenHash == tokenBHash);
        var tokenC = await dbContext.RefreshTokens.SingleAsync(token => token.TokenHash == tokenCHash);
        Assert.NotNull(tokenA.RevokedAtUtc);
        Assert.Equal(tokenB.Id, tokenA.ReplacedByTokenId);
        Assert.NotNull(tokenB.RevokedAtUtc);
        Assert.Equal(tokenC.Id, tokenB.ReplacedByTokenId);
        Assert.Null(tokenC.RevokedAtUtc);
        Assert.Null(await service.RefreshTokenAsync(new RefreshTokenRequest(login.RefreshToken)));
    }

    [Fact]
    public async Task Refresh_RejectsExpiredRevokedAndUnknownTokens()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateAuthService(dbContext);
        await service.RegisterAsync(RegisterRequest("Inactive", "User", "inactive@example.com"));
        var user = await dbContext.Users.SingleAsync();
        var tokenService = CreateTokenService();
        var expiredRaw = "expired-refresh-token";
        var revokedRaw = "revoked-refresh-token";
        dbContext.RefreshTokens.AddRange(
            StoredToken(user.Id, tokenService.HashRefreshToken(expiredRaw), DateTime.UtcNow.AddDays(-1)),
            StoredToken(user.Id, tokenService.HashRefreshToken(revokedRaw), DateTime.UtcNow.AddDays(1), DateTime.UtcNow));
        await dbContext.SaveChangesAsync();

        Assert.Null(await service.RefreshTokenAsync(new RefreshTokenRequest(expiredRaw)));
        Assert.Null(await service.RefreshTokenAsync(new RefreshTokenRequest(revokedRaw)));
        Assert.Null(await service.RefreshTokenAsync(new RefreshTokenRequest("unknown-refresh-token")));
    }

    [Fact]
    public async Task Logout_RevokesActiveTokenAndIsIdempotent()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateAuthService(dbContext);
        await service.RegisterAsync(RegisterRequest("Logout", "User", "logout@example.com"));
        var login = await service.LoginAsync(new LoginRequest("logout@example.com", "StrongPassword123!"));
        var request = new RefreshTokenRequest(login!.RefreshToken);

        await service.LogoutAsync(request);
        await service.LogoutAsync(request);
        await service.LogoutAsync(new RefreshTokenRequest("unknown-refresh-token"));

        Assert.NotNull((await dbContext.RefreshTokens.SingleAsync()).RevokedAtUtc);
        Assert.Null(await service.RefreshTokenAsync(request));
    }

    [Fact]
    public void CurrentUser_ResolvesAuthenticatedClaims()
    {
        var user = CreateUser();
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role.ToString())
        }, "Test");
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        var currentUser = new CurrentUserService(accessor);

        Assert.True(currentUser.IsAuthenticated);
        Assert.Equal(user.Id, currentUser.UserId);
        Assert.Equal(user.Email, currentUser.Email);
        Assert.Equal(UserRole.User.ToString(), currentUser.Role);
    }

    [Fact]
    public void CurrentUser_HandlesUnauthenticatedContextSafely()
    {
        var currentUser = new CurrentUserService(new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

        Assert.False(currentUser.IsAuthenticated);
        Assert.Null(currentUser.UserId);
        Assert.Null(currentUser.Email);
        Assert.Null(currentUser.Role);
    }

    private static AppDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static AuthService CreateAuthService(AppDbContext dbContext) => new(
        dbContext,
        new PasswordHasher<User>(),
        new TokenService(Options.Create(CreateJwtOptions()), TimeProvider.System),
        TimeProvider.System);

    private static TokenService CreateTokenService() =>
        new(Options.Create(CreateJwtOptions()), TimeProvider.System);

    private static RefreshToken StoredToken(Guid userId, string hash, DateTime expiresAtUtc, DateTime? revokedAtUtc = null) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        TokenHash = hash,
        CreatedAtUtc = DateTime.UtcNow.AddDays(-2),
        ExpiresAtUtc = expiresAtUtc,
        RevokedAtUtc = revokedAtUtc
    };

    private static RegisterRequest RegisterRequest(string firstName, string lastName, string email) =>
        new(firstName, lastName, email, "StrongPassword123!", "StrongPassword123!");

    private static User CreateUser() => new()
    {
        Id = Guid.NewGuid(),
        FirstName = "JWT",
        LastName = "User",
        Email = "JWT@EXAMPLE.COM",
        Role = UserRole.User,
        CreatedAtUtc = DateTime.UtcNow
    };

    private static JwtOptions CreateJwtOptions(string key = SigningKey) => new()
    {
        Issuer = "TaskManagementApi.Tests",
        Audience = "TaskManagementApi.Tests.Client",
        Key = key,
        AccessTokenExpirationMinutes = 15,
        RefreshTokenExpirationDays = 7
    };

    private static TokenValidationParameters ValidationParameters(JwtOptions options) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = options.Issuer,
        ValidateAudience = true,
        ValidAudience = options.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero,
        RoleClaimType = ClaimTypes.Role,
        NameClaimType = ClaimTypes.NameIdentifier
    };
}
