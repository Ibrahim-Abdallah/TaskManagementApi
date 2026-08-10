using TaskManagementApi.DTOs.Auth;
using TaskManagementApi.Entities;

namespace TaskManagementApi.Interfaces;

public interface ITokenService
{
    TokenResult CreateAccessToken(User user);
    GeneratedRefreshToken CreateRefreshToken();
    string HashRefreshToken(string rawToken);
}
