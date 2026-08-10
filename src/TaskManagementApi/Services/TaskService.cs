using Microsoft.EntityFrameworkCore;
using TaskManagementApi.Common.Pagination;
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
    public async Task<PagedResponse<TaskResponse>> GetAllAsync(
        TaskQueryParameters query,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = GetCurrentUserId();
        var tasks = dbContext.TaskItems
            .AsNoTracking()
            .Where(task => task.UserId == currentUserId);

        if (query.Status.HasValue)
            tasks = tasks.Where(task => task.Status == query.Status.Value);
        if (query.DueAfter.HasValue)
            tasks = tasks.Where(task => task.DueDateUtc >= query.DueAfter.Value);
        if (query.DueBefore.HasValue)
            tasks = tasks.Where(task => task.DueDateUtc <= query.DueBefore.Value);

        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
            tasks = tasks.Where(task => task.Title.Contains(search) ||
                (task.Description != null && task.Description.Contains(search)));

        var totalCount = await tasks.CountAsync(cancellationToken);
        var offset = ((long)query.PageNumber - 1) * query.PageSize;
        IReadOnlyList<TaskResponse> items;
        if (offset >= totalCount)
        {
            items = [];
        }
        else
        {
            var ascending = query.SortDirection.Equals("asc", StringComparison.OrdinalIgnoreCase);
            var orderedTasks = query.SortBy.ToLowerInvariant() switch
            {
                "createdat" => ascending
                    ? tasks.OrderBy(task => task.CreatedAtUtc).ThenBy(task => task.Id)
                    : tasks.OrderByDescending(task => task.CreatedAtUtc).ThenBy(task => task.Id),
                "duedate" => ascending
                    ? tasks.OrderBy(task => task.DueDateUtc).ThenBy(task => task.Id)
                    : tasks.OrderByDescending(task => task.DueDateUtc).ThenBy(task => task.Id),
                "title" => ascending
                    ? tasks.OrderBy(task => task.Title).ThenBy(task => task.Id)
                    : tasks.OrderByDescending(task => task.Title).ThenBy(task => task.Id),
                "status" => ascending
                    ? tasks.OrderBy(task => task.Status).ThenBy(task => task.Id)
                    : tasks.OrderByDescending(task => task.Status).ThenBy(task => task.Id),
                _ => throw new ArgumentException("Unsupported sort field.", nameof(query))
            };

            items = await orderedTasks
                .Skip((int)offset)
                .Take(query.PageSize)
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

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)query.PageSize);
        return new PagedResponse<TaskResponse>(items, query.PageNumber, query.PageSize, totalCount, totalPages);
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
