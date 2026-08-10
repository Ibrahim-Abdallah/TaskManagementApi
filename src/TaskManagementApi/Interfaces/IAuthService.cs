using TaskManagementApi.DTOs.Auth;

namespace TaskManagementApi.Interfaces;

public interface IAuthService
{
    Task<RegisterResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<AuthResponse?> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);
    Task LogoutAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);
}

public sealed record RegisterResult(RegisterResponse? User, bool IsDuplicateEmail)
{
    public static RegisterResult Success(RegisterResponse user) => new(user, false);
    public static RegisterResult DuplicateEmail() => new(null, true);
}
