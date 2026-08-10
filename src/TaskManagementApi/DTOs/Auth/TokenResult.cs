namespace TaskManagementApi.DTOs.Auth;

public sealed record TokenResult(string AccessToken, DateTime ExpiresAtUtc);
