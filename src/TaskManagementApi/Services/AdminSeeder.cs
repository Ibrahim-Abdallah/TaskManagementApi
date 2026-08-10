using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskManagementApi.Configuration;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Auth;
using TaskManagementApi.Entities;
using TaskManagementApi.Enums;

namespace TaskManagementApi.Services;

public sealed class AdminSeeder(
    AppDbContext dbContext,
    IPasswordHasher<User> passwordHasher,
    TimeProvider timeProvider,
    IValidator<RegisterRequest> registerValidator,
    IOptions<AdminSeedOptions> options,
    IHostEnvironment environment)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var seed = options.Value;
        if (!environment.IsDevelopment() || !seed.Enabled)
        {
            return;
        }

        var request = new RegisterRequest(
            seed.FirstName,
            seed.LastName,
            seed.Email,
            seed.Password,
            seed.Password);
        var validation = await registerValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            var messages = string.Join("; ", validation.Errors.Select(error => $"{error.PropertyName}: {error.ErrorMessage}"));
            throw new InvalidOperationException($"Admin seed configuration is invalid. {messages}");
        }

        var normalizedEmail = seed.Email.Trim().ToUpperInvariant();
        var existingUser = await dbContext.Users.SingleOrDefaultAsync(
            user => user.Email == normalizedEmail,
            cancellationToken);
        if (existingUser is not null)
        {
            if (existingUser.Role != UserRole.Admin)
            {
                existingUser.Role = UserRole.Admin;
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            FirstName = seed.FirstName.Trim(),
            LastName = seed.LastName.Trim(),
            Email = normalizedEmail,
            Role = UserRole.Admin,
            CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };
        user.PasswordHash = passwordHasher.HashPassword(user, seed.Password);
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
