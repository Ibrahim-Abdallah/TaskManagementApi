using Microsoft.EntityFrameworkCore;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Tasks;
using TaskManagementApi.Entities;
using TaskManagementApi.Enums;
using TaskManagementApi.Interfaces;
using TaskManagementApi.Services;

namespace TaskManagementApi.Tests;

public sealed class TaskServiceTests
{
    private static readonly DateTime FixedUtc = new(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Create_AssignsCurrentUserPendingStatusAndTimestamps()
    {
        var userId = Guid.NewGuid();
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext, userId);

        var response = await service.CreateAsync(new CreateTaskRequest("Write tests", "Phase 4", null));
        var persisted = await dbContext.TaskItems.SingleAsync();

        Assert.Equal(userId, persisted.UserId);
        Assert.Equal(TaskItemStatus.Pending, response.Status);
        Assert.Equal(FixedUtc, response.CreatedAtUtc);
        Assert.Null(response.UpdatedAtUtc);
        Assert.Equal(persisted.Id, response.Id);
    }

    [Fact]
    public async Task GetAll_ReturnsOnlyCurrentUsersTasksInDeterministicOrder()
    {
        var userId = Guid.NewGuid();
        await using var dbContext = CreateDbContext();
        var older = Task(userId, "Older", FixedUtc.AddHours(-1));
        var newer = Task(userId, "Newer", FixedUtc);
        dbContext.TaskItems.AddRange(older, newer, Task(Guid.NewGuid(), "Other", FixedUtc.AddHours(1)));
        await dbContext.SaveChangesAsync();

        var response = await CreateService(dbContext, userId).GetAllAsync(new TaskQueryParameters());

        Assert.Equal(new[] { newer.Id, older.Id }, response.Items.Select(task => task.Id));
    }

    [Fact]
    public async Task GetAll_WhenUserHasNoTasksReturnsEmptyList()
    {
        await using var dbContext = CreateDbContext();
        dbContext.TaskItems.Add(Task(Guid.NewGuid(), "Other"));
        await dbContext.SaveChangesAsync();

        var response = await CreateService(dbContext, Guid.NewGuid()).GetAllAsync(new TaskQueryParameters());

        Assert.Empty(response.Items);
        Assert.Equal(0, response.TotalCount);
        Assert.Equal(0, response.TotalPages);
    }

    [Fact]
    public async Task GetById_ReturnsOwnTaskButNotAnotherUsersTask()
    {
        var userId = Guid.NewGuid();
        await using var dbContext = CreateDbContext();
        var own = Task(userId, "Own");
        var other = Task(Guid.NewGuid(), "Other");
        dbContext.TaskItems.AddRange(own, other);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext, userId);

        Assert.Equal(own.Id, (await service.GetByIdAsync(own.Id))?.Id);
        Assert.Null(await service.GetByIdAsync(other.Id));
    }

    [Fact]
    public async Task Update_OwnTaskChangesAllowedFieldsAndPreservesOwnershipAndCreation()
    {
        var userId = Guid.NewGuid();
        var createdAt = FixedUtc.AddDays(-1);
        await using var dbContext = CreateDbContext();
        var existing = Task(userId, "Before", createdAt);
        dbContext.TaskItems.Add(existing);
        await dbContext.SaveChangesAsync();
        var dueDate = FixedUtc.AddDays(2);

        var response = await CreateService(dbContext, userId).UpdateAsync(
            existing.Id,
            new UpdateTaskRequest("After", "Updated", TaskItemStatus.Completed, dueDate));

        Assert.NotNull(response);
        Assert.Equal("After", response.Title);
        Assert.Equal("Updated", response.Description);
        Assert.Equal(TaskItemStatus.Completed, response.Status);
        Assert.Equal(dueDate, response.DueDateUtc);
        Assert.Equal(FixedUtc, response.UpdatedAtUtc);
        Assert.Equal(createdAt, existing.CreatedAtUtc);
        Assert.Equal(userId, existing.UserId);
    }

    [Fact]
    public async Task Update_AnotherUsersTaskReturnsNullAndLeavesItUnchanged()
    {
        var ownerId = Guid.NewGuid();
        await using var dbContext = CreateDbContext();
        var existing = Task(ownerId, "Original");
        dbContext.TaskItems.Add(existing);
        await dbContext.SaveChangesAsync();

        var response = await CreateService(dbContext, Guid.NewGuid()).UpdateAsync(
            existing.Id,
            new UpdateTaskRequest("Changed", null, TaskItemStatus.Cancelled, null));

        Assert.Null(response);
        Assert.Equal("Original", existing.Title);
        Assert.Equal(ownerId, existing.UserId);
        Assert.Null(existing.UpdatedAtUtc);
    }

    [Fact]
    public async Task Delete_OwnTaskRemovesIt()
    {
        var userId = Guid.NewGuid();
        await using var dbContext = CreateDbContext();
        var existing = Task(userId, "Delete");
        dbContext.TaskItems.Add(existing);
        await dbContext.SaveChangesAsync();

        Assert.True(await CreateService(dbContext, userId).DeleteAsync(existing.Id));
        Assert.Empty(await dbContext.TaskItems.ToListAsync());
    }

    [Fact]
    public async Task Delete_AnotherUsersTaskReturnsFalseAndPreservesIt()
    {
        await using var dbContext = CreateDbContext();
        var existing = Task(Guid.NewGuid(), "Keep");
        dbContext.TaskItems.Add(existing);
        await dbContext.SaveChangesAsync();

        Assert.False(await CreateService(dbContext, Guid.NewGuid()).DeleteAsync(existing.Id));
        Assert.True(await dbContext.TaskItems.AnyAsync(task => task.Id == existing.Id));
    }

    private static AppDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static TaskService CreateService(AppDbContext dbContext, Guid userId) =>
        new(dbContext, new StubCurrentUserService(userId), new FixedTimeProvider(FixedUtc));

    private static TaskItem Task(Guid userId, string title, DateTime? createdAt = null) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        Title = title,
        Status = TaskItemStatus.Pending,
        CreatedAtUtc = createdAt ?? FixedUtc.AddDays(-1)
    };

    private sealed class StubCurrentUserService(Guid userId) : ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => null;
        public string? Role => null;
        public bool IsAuthenticated => true;
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow);
    }
}
