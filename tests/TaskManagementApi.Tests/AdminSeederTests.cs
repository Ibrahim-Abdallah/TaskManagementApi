using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TaskManagementApi.Configuration;
using TaskManagementApi.Data;
using TaskManagementApi.Entities;
using TaskManagementApi.Enums;
using TaskManagementApi.Services;
using TaskManagementApi.Validation.Auth;

namespace TaskManagementApi.Tests;

public sealed class AdminSeederTests
{
    private const string SeedEmail = "seed-admin@example.com";
    private const string ValidPassword = "TestPassword123!";

    [Fact]
    public async Task ExistingAdmin_IsNotOverwritten()
    {
        await using var db = CreateDbContext();
        var existingId = Guid.Parse("00000000-0000-0000-0000-000000000101");
        const string existingPasswordHash = "existing-admin-password-hash";
        db.Users.Add(new User
        {
            Id = existingId,
            FirstName = "Existing",
            LastName = "Administrator",
            Email = SeedEmail.ToUpperInvariant(),
            PasswordHash = existingPasswordHash,
            Role = UserRole.Admin,
            CreatedAtUtc = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)
        });
        await db.SaveChangesAsync();

        await CreateSeeder(db, ValidOptions()).SeedAsync();

        var user = Assert.Single(await db.Users.ToListAsync());
        Assert.Equal(UserRole.Admin, user.Role);
        Assert.Equal(existingId, user.Id);
        Assert.Equal(existingPasswordHash, user.PasswordHash);
        Assert.Equal("Existing", user.FirstName);
        Assert.Equal("Administrator", user.LastName);
    }

    [Fact]
    public async Task ExistingUser_IsPromotedWithoutChangingIdentityOrPassword()
    {
        await using var db = CreateDbContext();
        var existingId = Guid.Parse("00000000-0000-0000-0000-000000000102");
        const string existingPasswordHash = "existing-user-password-hash";
        db.Users.Add(new User
        {
            Id = existingId,
            FirstName = "Existing",
            LastName = "User",
            Email = SeedEmail.ToUpperInvariant(),
            PasswordHash = existingPasswordHash,
            Role = UserRole.User,
            CreatedAtUtc = new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc)
        });
        await db.SaveChangesAsync();

        await CreateSeeder(db, ValidOptions()).SeedAsync();

        var matchingUsers = await db.Users
            .Where(user => user.Email == SeedEmail.ToUpperInvariant())
            .ToListAsync();
        var user = Assert.Single(matchingUsers);
        Assert.Equal(UserRole.Admin, user.Role);
        Assert.Equal(existingId, user.Id);
        Assert.Equal(existingPasswordHash, user.PasswordHash);
        Assert.Equal("Existing", user.FirstName);
        Assert.Equal("User", user.LastName);
    }

    [Fact]
    public async Task InvalidEnabledConfiguration_ThrowsClearErrorWithoutRawPassword()
    {
        await using var db = CreateDbContext();
        const string rawPassword = "DISTINCTIVE-RAW-SEED-SECRET";
        var options = new AdminSeedOptions
        {
            Enabled = true,
            FirstName = string.Empty,
            LastName = string.Empty,
            Email = "not-an-email",
            Password = rawPassword
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateSeeder(db, options).SeedAsync());

        Assert.Contains("Admin seed configuration is invalid", exception.Message);
        Assert.Contains("FirstName", exception.Message);
        Assert.Contains("Email", exception.Message);
        Assert.DoesNotContain(rawPassword, exception.ToString());
        Assert.Empty(await db.Users.ToListAsync());
    }

    private static AppDbContext CreateDbContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private static AdminSeeder CreateSeeder(AppDbContext db, AdminSeedOptions options) => new(
        db,
        new PasswordHasher<User>(),
        TimeProvider.System,
        new RegisterRequestValidator(),
        Options.Create(options),
        new TestHostEnvironment());

    private static AdminSeedOptions ValidOptions() => new()
    {
        Enabled = true,
        FirstName = "Configured",
        LastName = "Administrator",
        Email = $"  {SeedEmail.ToUpperInvariant()}  ",
        Password = ValidPassword
    };

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = nameof(AdminSeederTests);
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
