using TaskManagementApi.Enums;

namespace TaskManagementApi.DTOs.Tasks;

public sealed record UpdateTaskRequest(
    string Title,
    string? Description,
    TaskItemStatus Status,
    DateTime? DueDateUtc);
