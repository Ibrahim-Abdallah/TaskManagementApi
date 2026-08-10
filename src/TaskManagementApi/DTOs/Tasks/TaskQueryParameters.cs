using TaskManagementApi.Enums;

namespace TaskManagementApi.DTOs.Tasks;

public sealed class TaskQueryParameters
{
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public TaskItemStatus? Status { get; init; }
    public DateTime? DueAfter { get; init; }
    public DateTime? DueBefore { get; init; }
    public string? Search { get; init; }
    public string SortBy { get; init; } = "createdAt";
    public string SortDirection { get; init; } = "desc";
}
