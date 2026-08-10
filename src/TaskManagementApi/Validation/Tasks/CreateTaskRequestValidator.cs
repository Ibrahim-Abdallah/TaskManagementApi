using FluentValidation;
using TaskManagementApi.DTOs.Tasks;

namespace TaskManagementApi.Validation.Tasks;

public sealed class CreateTaskRequestValidator : AbstractValidator<CreateTaskRequest>
{
    public CreateTaskRequestValidator()
    {
        RuleFor(request => request.Title).NotEmpty().MaximumLength(200);
        RuleFor(request => request.Description).MaximumLength(2_000);
    }
}
