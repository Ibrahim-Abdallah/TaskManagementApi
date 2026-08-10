namespace TaskManagementApi.DTOs.Auth;

public sealed record AuthResponse(string AccessToken, DateTime ExpiresAtUtc);
