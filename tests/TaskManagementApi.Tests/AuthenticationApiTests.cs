using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TaskManagementApi.Data;

namespace TaskManagementApi.Tests;

public sealed class AuthenticationApiTests(AuthenticationApiFactory factory)
    : IClassFixture<AuthenticationApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost")
    });

    [Fact]
    public async Task Register_ValidRequestReturnsCreatedWithSafeUserData()
    {
        var response = await RegisterAsync("safe-user@example.com");

        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.NotEqual(Guid.Empty, root.GetProperty("id").GetGuid());
        Assert.Equal("API", root.GetProperty("firstName").GetString());
        Assert.Equal("Tester", root.GetProperty("lastName").GetString());
        Assert.Equal("SAFE-USER@EXAMPLE.COM", root.GetProperty("email").GetString());
        Assert.Equal(0, root.GetProperty("role").GetInt32());
        Assert.True(root.GetProperty("createdAtUtc").GetDateTime() <= DateTime.UtcNow);
        Assert.False(root.TryGetProperty("passwordHash", out _));
        Assert.False(root.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Register_DuplicateNormalizedEmailReturnsConflict()
    {
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("duplicate@example.com")).StatusCode);

        var duplicate = await RegisterAsync(" DUPLICATE@example.com ");

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task Login_ValidCredentialsReturnAccessAndRefreshTokensAndExpiry()
    {
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("login-success@example.com")).StatusCode);

        var response = await LoginAsync(" LOGIN-SUCCESS@example.com ", "StrongPassword123!");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("accessToken").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("refreshToken").GetString()));
        Assert.True(document.RootElement.GetProperty("expiresAtUtc").GetDateTime() > DateTime.UtcNow);
        Assert.False(document.RootElement.TryGetProperty("tokenHash", out _));
    }

    [Fact]
    public async Task Login_InvalidPasswordReturnsUnauthorized()
    {
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("invalid-password@example.com")).StatusCode);

        var response = await LoginAsync("invalid-password@example.com", "WrongPassword123!");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownEmailHasSamePublicFailureAsInvalidPassword()
    {
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("known-public-error@example.com")).StatusCode);
        var invalidPassword = await LoginAsync("known-public-error@example.com", "WrongPassword123!");
        var unknownEmail = await LoginAsync("unknown-public-error@example.com", "WrongPassword123!");

        Assert.Equal(HttpStatusCode.Unauthorized, invalidPassword.StatusCode);
        Assert.Equal(invalidPassword.StatusCode, unknownEmail.StatusCode);
        using var invalidPasswordProblem = JsonDocument.Parse(await invalidPassword.Content.ReadAsStringAsync());
        using var unknownEmailProblem = JsonDocument.Parse(await unknownEmail.Content.ReadAsStringAsync());
        Assert.Equal(
            invalidPasswordProblem.RootElement.GetProperty("title").GetString(),
            unknownEmailProblem.RootElement.GetProperty("title").GetString());
        Assert.Equal(
            invalidPasswordProblem.RootElement.GetProperty("status").GetInt32(),
            unknownEmailProblem.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Refresh_ValidTokenRotatesAndOldTokenCannotBeReused()
    {
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("refresh@example.com")).StatusCode);
        var login = await LoginAsync("refresh@example.com", "StrongPassword123!");
        var oldRefreshToken = await ReadRefreshTokenAsync(login);

        var refreshed = await RefreshAsync(oldRefreshToken);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        using var document = JsonDocument.Parse(await refreshed.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("accessToken").GetString()));
        Assert.NotEqual(oldRefreshToken, document.RootElement.GetProperty("refreshToken").GetString());
        var replay = await RefreshAsync(oldRefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Contains("Invalid refresh token.", await replay.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Logout_RevokesTokenAndSubsequentRefreshIsUnauthorized()
    {
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("logout-api@example.com")).StatusCode);
        var login = await LoginAsync("logout-api@example.com", "StrongPassword123!");
        var refreshToken = await ReadRefreshTokenAsync(login);

        var logout = await _client.PostAsJsonAsync("/api/auth/logout", new { RefreshToken = refreshToken });
        var refresh = await RefreshAsync(refreshToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Logout_UnknownAndAlreadyRevokedTokensReturnNoContent()
    {
        var unknownLogout = await _client.PostAsJsonAsync(
            "/api/auth/logout",
            new { RefreshToken = "unknown-refresh-token" });
        Assert.Equal(HttpStatusCode.NoContent, unknownLogout.StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("logout-idempotent@example.com")).StatusCode);
        var login = await LoginAsync("logout-idempotent@example.com", "StrongPassword123!");
        var refreshToken = await ReadRefreshTokenAsync(login);

        var firstLogout = await _client.PostAsJsonAsync("/api/auth/logout", new { RefreshToken = refreshToken });
        var repeatedLogout = await _client.PostAsJsonAsync("/api/auth/logout", new { RefreshToken = refreshToken });

        Assert.Equal(HttpStatusCode.NoContent, firstLogout.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repeatedLogout.StatusCode);
    }

    [Fact]
    public async Task Refresh_UnknownTokenReturnsGenericUnauthorizedResponse()
    {
        var response = await RefreshAsync("unknown-refresh-token");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Invalid refresh token.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OpenApiDocument_ContainsBearerHttpSecurityScheme()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var bearer = document.RootElement
            .GetProperty("components")
            .GetProperty("securitySchemes")
            .GetProperty("Bearer");
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.Equal("JWT", bearer.GetProperty("bearerFormat").GetString());
        var taskGet = document.RootElement
            .GetProperty("paths")
            .GetProperty("/api/tasks")
            .GetProperty("get");
        Assert.True(taskGet.TryGetProperty("security", out var security));
        Assert.Contains(security.EnumerateArray(), requirement => requirement.TryGetProperty("Bearer", out _));
    }

    private Task<HttpResponseMessage> RegisterAsync(string email) => _client.PostAsJsonAsync("/api/auth/register", new
    {
        FirstName = "API",
        LastName = "Tester",
        Email = email,
        Password = "StrongPassword123!",
        ConfirmPassword = "StrongPassword123!"
    });

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = refreshToken });

    private static async Task<string> ReadRefreshTokenAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("refreshToken").GetString()!;
    }
}

public sealed class AuthenticationApiFactory : WebApplicationFactory<Program>
{
    private const string SigningKey = "integration-test-only-signing-key-at-least-32-bytes";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:Issuer", "TaskManagementApi.IntegrationTests");
        builder.UseSetting("Jwt:Audience", "TaskManagementApi.IntegrationTests.Client");
        builder.UseSetting("Jwt:Key", SigningKey);
        builder.UseSetting("Jwt:AccessTokenExpirationMinutes", "15");
        builder.UseSetting("Jwt:RefreshTokenExpirationDays", "7");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureServices(services =>
        {
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            var databaseName = $"AuthenticationApiTests-{Guid.NewGuid()}";
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<IDatabaseProvider>();
            services.AddDbContext<AppDbContext>(options =>
                options
                    .UseInMemoryDatabase(databaseName)
                    .UseInternalServiceProvider(inMemoryProvider));
        });
    }
}
