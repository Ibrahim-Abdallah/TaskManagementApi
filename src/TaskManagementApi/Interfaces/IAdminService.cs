using TaskManagementApi.Common.Pagination;
using TaskManagementApi.DTOs.Admin;

namespace TaskManagementApi.Interfaces;

public interface IAdminService
{
    Task<PagedResponse<UserResponse>> GetUsersAsync(
        AdminUsersQueryParameters query,
        CancellationToken cancellationToken = default);
}
