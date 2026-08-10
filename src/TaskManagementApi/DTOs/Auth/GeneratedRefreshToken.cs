namespace TaskManagementApi.DTOs.Auth;

public sealed record GeneratedRefreshToken(string Token, string TokenHash, DateTime ExpiresAtUtc);
