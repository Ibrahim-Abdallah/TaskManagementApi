using System.ComponentModel.DataAnnotations;

namespace TaskManagementApi.Configuration;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinimumKeyLengthBytes = 32;

    [Required]
    public string Issuer { get; init; } = string.Empty;

    [Required]
    public string Audience { get; init; } = string.Empty;

    public string Key { get; init; } = string.Empty;

    [Range(1, 1_440)]
    public int AccessTokenExpirationMinutes { get; init; } = 15;

    [Range(1, 365)]
    public int RefreshTokenExpirationDays { get; init; } = 7;
}
