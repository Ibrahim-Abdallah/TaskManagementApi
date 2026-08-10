using Microsoft.EntityFrameworkCore;
using TaskManagementApi.Common.Pagination;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Admin;
using TaskManagementApi.Interfaces;

namespace TaskManagementApi.Services;

public sealed class AdminService(AppDbContext dbContext) : IAdminService
{
    public async Task<PagedResponse<UserResponse>> GetUsersAsync(
        AdminUsersQueryParameters query,
        CancellationToken cancellationToken = default)
    {
        var users = dbContext.Users.AsNoTracking();
        var totalCount = await users.CountAsync(cancellationToken);
        var offset = ((long)query.PageNumber - 1) * query.PageSize;

        IReadOnlyList<UserResponse> items = offset >= totalCount
            ? []
            : await users
                .OrderByDescending(user => user.CreatedAtUtc)
                .ThenBy(user => user.Id)
                .Skip((int)offset)
                .Take(query.PageSize)
                .Select(user => new UserResponse(
                    user.Id,
                    user.FirstName,
                    user.LastName,
                    user.Email,
                    user.Role,
                    user.CreatedAtUtc))
                .ToListAsync(cancellationToken);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)query.PageSize);
        return new PagedResponse<UserResponse>(items, query.PageNumber, query.PageSize, totalCount, totalPages);
    }
}
