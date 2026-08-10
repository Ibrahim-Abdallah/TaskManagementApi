using System.Net;
using System.Net.Http.Headers;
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
using TaskManagementApi.Enums;
using TaskManagementApi.Services;

namespace TaskManagementApi.Tests;

public sealed class AdminApiTests
{
    [Fact]
    public async Task AnonymousCaller_ReturnsUnauthorized()
    {
        await using var factory = new AdminApiFactory("Development", seedEnabled: true);
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/users")).StatusCode);
    }

    [Fact]
    public async Task NormalRegisteredUser_ReturnsForbidden()
    {
        await using var factory = new AdminApiFactory("Development", seedEnabled: true);
        using var client = factory.CreateHttpsClient();
        await RegisterAndAuthenticateAsync(client, $"user-{Guid.NewGuid():N}@example.com");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
    }

    [Fact]
    public async Task SeededAdmin_ReturnsPagedSafeUsersAndSupportsValidationAndPagination()
    {
        await using var factory = new AdminApiFactory("Development", seedEnabled: true);
        using var client = factory.CreateHttpsClient();
        await AuthenticateAsync(client, AdminApiFactory.SeedEmail, AdminApiFactory.SeedPassword);
        await RegisterAsync(client, "member-one@example.com");
        await RegisterAsync(client, "member-two@example.com");

        var firstResponse = await client.GetAsync("/api/admin/users?pageNumber=1&pageSize=2");
        var secondResponse = await client.GetAsync("/api/admin/users?pageNumber=2&pageSize=2");
        var beyondResponse = await client.GetAsync("/api/admin/users?pageNumber=99&pageSize=2");

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, beyondResponse.StatusCode);
        var first = await firstResponse.Content.ReadFromJsonAsync<JsonElement>();
        var second = await secondResponse.Content.ReadFromJsonAsync<JsonElement>();
        var beyond = await beyondResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, first.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, first.GetProperty("totalPages").GetInt32());
        Assert.Equal(2, first.GetProperty("items").GetArrayLength());
        Assert.Equal(1, second.GetProperty("items").GetArrayLength());
        Assert.Empty(beyond.GetProperty("items").EnumerateArray());
        Assert.Equal(99, beyond.GetProperty("pageNumber").GetInt32());

        var item = first.GetProperty("items")[0];
        Assert.Equal(
            new[] { "id", "firstName", "lastName", "email", "role", "createdAtUtc" }.Order(),
            item.EnumerateObject().Select(property => property.Name).Order());
        foreach (var forbidden in new[] { "passwordHash", "password", "refreshTokens", "refreshToken", "tokenHash", "tasks" })
            Assert.False(item.TryGetProperty(forbidden, out _));

        foreach (var query in new[] { "pageNumber=0", "pageSize=0", "pageSize=101" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/admin/users?{query}")).StatusCode);
    }

    [Fact]
    public async Task DevelopmentDisabled_DoesNotSeedOrBreakStartup()
    {
        await using var factory = new AdminApiFactory(
            "Development",
            seedEnabled: false,
            includeSeedCredentials: false);
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/auth/login", new { Email = AdminApiFactory.SeedEmail, Password = AdminApiFactory.SeedPassword })).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Empty(await db.Users.Where(user => user.Role == UserRole.Admin).ToListAsync());
    }

    [Fact]
    public async Task ProductionEnabled_DoesNotSeed()
    {
        await using var factory = new AdminApiFactory("Production", seedEnabled: true);
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/auth/login", new { Email = AdminApiFactory.SeedEmail, Password = AdminApiFactory.SeedPassword })).StatusCode);
    }

    [Fact]
    public async Task Seeder_IsIdempotent()
    {
        await using var factory = new AdminApiFactory("Development", seedEnabled: true);
        using var client = factory.CreateHttpsClient();
        _ = await client.GetAsync("/api/admin/users");
        await using var scope = factory.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<AdminSeeder>().SeedAsync();
        await scope.ServiceProvider.GetRequiredService<AdminSeeder>().SeedAsync();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Users.CountAsync(user => user.Email == AdminApiFactory.SeedEmail.ToUpperInvariant()));
        Assert.Equal(UserRole.Admin, (await db.Users.SingleAsync()).Role);
    }

    [Fact]
    public async Task OpenApi_AdminUsersRequiresBearerSecurity()
    {
        await using var factory = new AdminApiFactory("Development", seedEnabled: true);
        using var client = factory.CreateHttpsClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var operation = document.GetProperty("paths").GetProperty("/api/admin/users").GetProperty("get");

        Assert.Contains(operation.GetProperty("security").EnumerateArray(), item => item.TryGetProperty("Bearer", out _));
    }

    private static async Task RegisterAndAuthenticateAsync(HttpClient client, string email)
    {
        await RegisterAsync(client, email);
        await AuthenticateAsync(client, email, AdminApiFactory.SeedPassword);
    }

    private static async Task RegisterAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            FirstName = "Normal", LastName = "User", Email = email,
            Password = AdminApiFactory.SeedPassword, ConfirmPassword = AdminApiFactory.SeedPassword
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task AuthenticateAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
    }
}

public sealed class AdminApiFactory(
    string environment,
    bool seedEnabled,
    bool includeSeedCredentials = true) : WebApplicationFactory<Program>
{
    public const string SeedEmail = "phase6-admin@example.com";
    public const string SeedPassword = "TestPassword123!";
    private const string SigningKey = "admin-integration-test-signing-key-at-least-32-bytes";
    private readonly string _databaseName = $"AdminApiTests-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("Jwt:Issuer", "TaskManagementApi.AdminTests");
        builder.UseSetting("Jwt:Audience", "TaskManagementApi.AdminTests.Client");
        builder.UseSetting("Jwt:Key", SigningKey);
        builder.UseSetting("Jwt:AccessTokenExpirationMinutes", "15");
        builder.UseSetting("Jwt:RefreshTokenExpirationDays", "7");
        builder.UseSetting("AdminSeed:Enabled", seedEnabled.ToString());
        if (includeSeedCredentials)
        {
            builder.UseSetting("AdminSeed:FirstName", "Seeded");
            builder.UseSetting("AdminSeed:LastName", "Administrator");
            builder.UseSetting("AdminSeed:Email", SeedEmail);
            builder.UseSetting("AdminSeed:Password", SeedPassword);
        }
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureServices(services =>
        {
            var provider = new ServiceCollection().AddEntityFrameworkInMemoryDatabase().BuildServiceProvider();
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<IDatabaseProvider>();
            services.AddDbContext<AppDbContext>(options => options
                .UseInMemoryDatabase(_databaseName)
                .UseInternalServiceProvider(provider));
        });
    }

    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost")
    });
}
