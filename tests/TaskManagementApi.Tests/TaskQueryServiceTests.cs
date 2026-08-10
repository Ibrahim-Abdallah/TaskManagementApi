using Microsoft.EntityFrameworkCore;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Tasks;
using TaskManagementApi.Entities;
using TaskManagementApi.Enums;
using TaskManagementApi.Interfaces;
using TaskManagementApi.Services;

namespace TaskManagementApi.Tests;

public sealed class TaskQueryServiceTests
{
    private static readonly DateTime BaseUtc = new(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Pagination_ReturnsMetadataPagesAndEmptyPageBeyondEnd()
    {
        var userId = Guid.NewGuid();
        await using var db = CreateDbContext();
        db.TaskItems.AddRange(Enumerable.Range(1, 5).Select(i => NewTask(userId, $"Task {i}", created: BaseUtc.AddMinutes(i))));
        await db.SaveChangesAsync();
        var service = CreateService(db, userId);

        var first = await service.GetAllAsync(new TaskQueryParameters { PageSize = 2 });
        var second = await service.GetAllAsync(new TaskQueryParameters { PageNumber = 2, PageSize = 2 });
        var beyond = await service.GetAllAsync(new TaskQueryParameters { PageNumber = 4, PageSize = 2 });

        Assert.Equal((1, 2, 5, 3), (first.PageNumber, first.PageSize, first.TotalCount, first.TotalPages));
        Assert.Equal(new[] { "Task 5", "Task 4" }, first.Items.Select(x => x.Title));
        Assert.Equal(new[] { "Task 3", "Task 2" }, second.Items.Select(x => x.Title));
        Assert.Empty(beyond.Items);
        Assert.Equal(5, beyond.TotalCount);
    }

    [Fact]
    public async Task Pagination_IntMaxPageReturnsEmptyItemsAndPreservesCorrectMetadata()
    {
        var userId = Guid.NewGuid();
        await using var db = CreateDbContext();
        db.TaskItems.AddRange(
            NewTask(userId, "First"),
            NewTask(userId, "Second"),
            NewTask(userId, "Third"));
        await db.SaveChangesAsync();

        var result = await CreateService(db, userId).GetAllAsync(new TaskQueryParameters
        {
            PageNumber = int.MaxValue,
            PageSize = 100
        });

        Assert.Empty(result.Items);
        Assert.Equal(int.MaxValue, result.PageNumber);
        Assert.Equal(100, result.PageSize);
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(1, result.TotalPages);
    }

    [Fact]
    public async Task DueAfter_IsInclusiveAndExcludesNullDueDate()
    {
        var userId = Guid.NewGuid();
        await using var db = CreateDbContext();
        db.TaskItems.AddRange(
            NewTask(userId, "Before", due: BaseUtc.AddTicks(-1)),
            NewTask(userId, "Boundary", due: BaseUtc),
            NewTask(userId, "After", due: BaseUtc.AddTicks(1)),
            NewTask(userId, "No due date", due: null));
        await db.SaveChangesAsync();

        var result = await CreateService(db, userId).GetAllAsync(new TaskQueryParameters { DueAfter = BaseUtc });

        Assert.Equal(2, result.TotalCount);
        Assert.Equal(new[] { "After", "Boundary" }, result.Items.Select(task => task.Title).Order());
        Assert.DoesNotContain(result.Items, task => task.Title == "No due date");
    }

    [Fact]
    public async Task DueBefore_IsInclusiveAndExcludesNullDueDate()
    {
        var userId = Guid.NewGuid();
        await using var db = CreateDbContext();
        db.TaskItems.AddRange(
            NewTask(userId, "Before", due: BaseUtc.AddTicks(-1)),
            NewTask(userId, "Boundary", due: BaseUtc),
            NewTask(userId, "After", due: BaseUtc.AddTicks(1)),
            NewTask(userId, "No due date", due: null));
        await db.SaveChangesAsync();

        var result = await CreateService(db, userId).GetAllAsync(new TaskQueryParameters { DueBefore = BaseUtc });

        Assert.Equal(2, result.TotalCount);
        Assert.Equal(new[] { "Before", "Boundary" }, result.Items.Select(task => task.Title).Order());
        Assert.DoesNotContain(result.Items, task => task.Title == "No due date");
    }

    [Fact]
    public async Task FiltersSearchAndCount_StayInsideOwnershipScope()
    {
        var userId = Guid.NewGuid();
        await using var db = CreateDbContext();
        db.TaskItems.AddRange(
            NewTask(userId, "JWT title", "needle", TaskItemStatus.Completed, BaseUtc),
            NewTask(userId, "Wrong status", "needle", TaskItemStatus.Pending, BaseUtc),
            NewTask(userId, "No due date", "needle", TaskItemStatus.Completed, null),
            NewTask(Guid.NewGuid(), "JWT other owner", "needle", TaskItemStatus.Completed, BaseUtc));
        await db.SaveChangesAsync();

        var result = await CreateService(db, userId).GetAllAsync(new TaskQueryParameters
        {
            Status = TaskItemStatus.Completed,
            DueAfter = BaseUtc,
            DueBefore = BaseUtc,
            Search = "  needle  "
        });

        var item = Assert.Single(result.Items);
        Assert.Equal("JWT title", item.Title);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task Search_MatchesTitleAndDescriptionAndWhitespaceMeansNoFilter()
    {
        var userId = Guid.NewGuid();
        await using var db = CreateDbContext();
        db.TaskItems.AddRange(
            NewTask(userId, "JWT guide"),
            NewTask(userId, "Other", "JWT details"),
            NewTask(userId, "Third"));
        await db.SaveChangesAsync();
        var service = CreateService(db, userId);

        Assert.Equal(2, (await service.GetAllAsync(new TaskQueryParameters { Search = "JWT" })).TotalCount);
        Assert.Equal(3, (await service.GetAllAsync(new TaskQueryParameters { Search = "   " })).TotalCount);
    }

    [Theory]
    [InlineData("createdAt", "asc", "A,B,C")]
    [InlineData("createdAt", "desc", "C,B,A")]
    [InlineData("dueDate", "asc", "A,B,C")]
    [InlineData("dueDate", "desc", "C,B,A")]
    [InlineData("title", "asc", "A,B,C")]
    [InlineData("title", "desc", "C,B,A")]
    [InlineData("status", "asc", "A,B,C")]
    [InlineData("status", "desc", "C,B,A")]
    public async Task Sorting_UsesExplicitFields(string sortBy, string direction, string expected)
    {
        var userId = Guid.NewGuid();
        await using var db = CreateDbContext();
        db.TaskItems.AddRange(
            NewTask(userId, "A", status: TaskItemStatus.Pending, due: BaseUtc, created: BaseUtc),
            NewTask(userId, "B", status: TaskItemStatus.InProgress, due: BaseUtc.AddDays(1), created: BaseUtc.AddDays(1)),
            NewTask(userId, "C", status: TaskItemStatus.Completed, due: BaseUtc.AddDays(2), created: BaseUtc.AddDays(2)));
        await db.SaveChangesAsync();

        var result = await CreateService(db, userId).GetAllAsync(new TaskQueryParameters { SortBy = sortBy, SortDirection = direction });

        Assert.Equal(expected.Split(','), result.Items.Select(x => x.Title));
    }

    private static AppDbContext CreateDbContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static TaskService CreateService(AppDbContext db, Guid userId) =>
        new(db, new CurrentUser(userId), TimeProvider.System);

    private static TaskItem NewTask(Guid userId, string title, string? description = null,
        TaskItemStatus status = TaskItemStatus.Pending, DateTime? due = null, DateTime? created = null) => new()
    {
        Id = Guid.NewGuid(), UserId = userId, Title = title, Description = description,
        Status = status, DueDateUtc = due, CreatedAtUtc = created ?? BaseUtc
    };

    private sealed class CurrentUser(Guid id) : ICurrentUserService
    {
        public Guid? UserId => id;
        public string? Email => null;
        public string? Role => null;
        public bool IsAuthenticated => true;
    }
}
