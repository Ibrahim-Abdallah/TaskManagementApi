using Microsoft.EntityFrameworkCore;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Tasks;
using TaskManagementApi.Entities;
using TaskManagementApi.Enums;
using TaskManagementApi.Interfaces;

namespace TaskManagementApi.Services;

public sealed class TaskService(
    AppDbContext dbContext,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider) : ITaskService
{
    public async Task<IReadOnlyList<TaskResponse>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUserId = GetCurrentUserId();
        return await dbContext.TaskItems
            .AsNoTracking()
            .Where(task => task.UserId == currentUserId)
            .OrderByDescending(task => task.CreatedAtUtc)
            .ThenBy(task => task.Id)
            .Select(task => new TaskResponse(
                task.Id,
                task.Title,
                task.Description,
                task.Status,
                task.DueDateUtc,
                task.CreatedAtUtc,
                task.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<TaskResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var currentUserId = GetCurrentUserId();
        return await dbContext.TaskItems
            .AsNoTracking()
            .Where(task => task.Id == id && task.UserId == currentUserId)
            .Select(task => new TaskResponse(
                task.Id,
                task.Title,
                task.Description,
                task.Status,
                task.DueDateUtc,
                task.CreatedAtUtc,
                task.UpdatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<TaskResponse> CreateAsync(
        CreateTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        var task = new TaskItem
        {
            Id = Guid.NewGuid(),
            Title = request.Title,
            Description = request.Description,
            Status = TaskItemStatus.Pending,
            DueDateUtc = request.DueDateUtc,
            CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime,
            UpdatedAtUtc = null,
            UserId = GetCurrentUserId()
        };

        dbContext.TaskItems.Add(task);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToResponse(task);
    }

    public async Task<TaskResponse?> UpdateAsync(
        Guid id,
        UpdateTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = GetCurrentUserId();
        var task = await dbContext.TaskItems.SingleOrDefaultAsync(
            task => task.Id == id && task.UserId == currentUserId,
            cancellationToken);
        if (task is null)
        {
            return null;
        }

        task.Title = request.Title;
        task.Description = request.Description;
        task.Status = request.Status;
        task.DueDateUtc = request.DueDateUtc;
        task.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToResponse(task);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var currentUserId = GetCurrentUserId();
        var task = await dbContext.TaskItems.SingleOrDefaultAsync(
            task => task.Id == id && task.UserId == currentUserId,
            cancellationToken);
        if (task is null)
        {
            return false;
        }

        dbContext.TaskItems.Remove(task);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private Guid GetCurrentUserId() => currentUserService.UserId
        ?? throw new InvalidOperationException("An authenticated user ID is required.");

    private static TaskResponse ToResponse(TaskItem task) => new(
        task.Id,
        task.Title,
        task.Description,
        task.Status,
        task.DueDateUtc,
        task.CreatedAtUtc,
        task.UpdatedAtUtc);
}
