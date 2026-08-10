namespace TaskManagementApi.DTOs.Admin;

public sealed class AdminUsersQueryParameters
{
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 10;
}
