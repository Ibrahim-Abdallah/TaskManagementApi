using TaskManagementApi.DTOs.Tasks;
using TaskManagementApi.Common.Pagination;

namespace TaskManagementApi.Interfaces;

public interface ITaskService
{
    Task<PagedResponse<TaskResponse>> GetAllAsync(
        TaskQueryParameters query,
        CancellationToken cancellationToken = default);
    Task<TaskResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<TaskResponse> CreateAsync(CreateTaskRequest request, CancellationToken cancellationToken = default);
    Task<TaskResponse?> UpdateAsync(Guid id, UpdateTaskRequest request, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
