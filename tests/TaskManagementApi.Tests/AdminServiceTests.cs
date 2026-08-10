using Microsoft.EntityFrameworkCore;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Admin;
using TaskManagementApi.Entities;
using TaskManagementApi.Enums;
using TaskManagementApi.Services;

namespace TaskManagementApi.Tests;

public sealed class AdminServiceTests
{
    private static readonly DateTime BaseUtc = new(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task EmptyDatabase_ReturnsDefaultEmptyPageAndMetadata()
    {
        await using var db = CreateDbContext();

        var result = await new AdminService(db).GetUsersAsync(new AdminUsersQueryParameters());

        Assert.Empty(result.Items);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(10, result.PageSize);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(0, result.TotalPages);
    }

    [Fact]
    public async Task Pages_AreStableNonOverlappingAndHaveCorrectMetadata()
    {
        await using var db = CreateDbContext();
        var ids = new[]
        {
            Guid.Parse("00000000-0000-0000-0000-000000000003"),
            Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Guid.Parse("00000000-0000-0000-0000-000000000002")
        };
        db.Users.AddRange(
            NewUser(ids[0], "Old", BaseUtc.AddDays(-1)),
            NewUser(ids[1], "Tie first", BaseUtc),
            NewUser(ids[2], "Tie second", BaseUtc));
        await db.SaveChangesAsync();
        var service = new AdminService(db);

        var first = await service.GetUsersAsync(new AdminUsersQueryParameters { PageNumber = 1, PageSize = 2 });
        var second = await service.GetUsersAsync(new AdminUsersQueryParameters { PageNumber = 2, PageSize = 2 });

        Assert.Equal(new[] { ids[1], ids[2] }, first.Items.Select(user => user.Id));
        Assert.Equal(new[] { ids[0] }, second.Items.Select(user => user.Id));
        Assert.Empty(first.Items.Select(user => user.Id).Intersect(second.Items.Select(user => user.Id)));
        Assert.Equal(3, first.TotalCount);
        Assert.Equal(2, first.TotalPages);
    }

    [Fact]
    public async Task PageBeyondLast_ReturnsEmptyItemsWithRequestedAndTotalMetadata()
    {
        await using var db = CreateDbContext();
        db.Users.AddRange(NewUser(Guid.NewGuid(), "One", BaseUtc), NewUser(Guid.NewGuid(), "Two", BaseUtc));
        await db.SaveChangesAsync();

        var result = await new AdminService(db).GetUsersAsync(
            new AdminUsersQueryParameters { PageNumber = 3, PageSize = 1 });

        Assert.Empty(result.Items);
        Assert.Equal(3, result.PageNumber);
        Assert.Equal(1, result.PageSize);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.TotalPages);
    }

    [Fact]
    public async Task MaximumPageNumber_DoesNotOverflowAndReturnsCorrectMetadata()
    {
        await using var db = CreateDbContext();
        db.Users.Add(NewUser(Guid.NewGuid(), "One", BaseUtc));
        await db.SaveChangesAsync();

        var result = await new AdminService(db).GetUsersAsync(
            new AdminUsersQueryParameters { PageNumber = int.MaxValue, PageSize = 100 });

        Assert.Empty(result.Items);
        Assert.Equal(int.MaxValue, result.PageNumber);
        Assert.Equal(100, result.PageSize);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(1, result.TotalPages);
    }

    [Fact]
    public void UserResponse_ContainsOnlyTheApprovedProjectionFields()
    {
        Assert.Equal(
            new[] { "Id", "FirstName", "LastName", "Email", "Role", "CreatedAtUtc" }.Order(),
            typeof(UserResponse).GetProperties().Select(property => property.Name).Order());
    }

    private static AppDbContext CreateDbContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static User NewUser(Guid id, string firstName, DateTime createdAtUtc) => new()
    {
        Id = id,
        FirstName = firstName,
        LastName = "Tester",
        Email = $"{id:N}@example.com".ToUpperInvariant(),
        PasswordHash = "not-returned",
        Role = UserRole.User,
        CreatedAtUtc = createdAtUtc
    };
}
