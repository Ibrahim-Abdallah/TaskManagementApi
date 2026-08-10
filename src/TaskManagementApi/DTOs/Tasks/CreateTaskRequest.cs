namespace TaskManagementApi.DTOs.Tasks;

public sealed record CreateTaskRequest(string Title, string? Description, DateTime? DueDateUtc);
