using TaskManagementApi.Enums;

namespace TaskManagementApi.DTOs.Auth;

public sealed record RegisterResponse(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    UserRole Role,
    DateTime CreatedAtUtc);
