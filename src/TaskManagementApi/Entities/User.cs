using TaskManagementApi.Enums;

namespace TaskManagementApi.Entities;

public sealed class User
{
    public Guid Id { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.User;
    public DateTime CreatedAtUtc { get; set; }

    public ICollection<TaskItem> Tasks { get; set; } = [];
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
}
