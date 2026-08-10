using FluentValidation;
using TaskManagementApi.DTOs.Admin;

namespace TaskManagementApi.Validation.Admin;

public sealed class AdminUsersQueryParametersValidator : AbstractValidator<AdminUsersQueryParameters>
{
    public AdminUsersQueryParametersValidator()
    {
        RuleFor(query => query.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}
