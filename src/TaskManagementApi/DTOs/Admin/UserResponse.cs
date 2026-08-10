using TaskManagementApi.Enums;

namespace TaskManagementApi.DTOs.Admin;

public sealed record UserResponse(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    UserRole Role,
    DateTime CreatedAtUtc);
