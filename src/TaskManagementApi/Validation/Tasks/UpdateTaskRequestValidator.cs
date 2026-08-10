using FluentValidation;
using TaskManagementApi.DTOs.Tasks;

namespace TaskManagementApi.Validation.Tasks;

public sealed class UpdateTaskRequestValidator : AbstractValidator<UpdateTaskRequest>
{
    public UpdateTaskRequestValidator()
    {
        RuleFor(request => request.Title).NotEmpty().MaximumLength(200);
        RuleFor(request => request.Description).MaximumLength(2_000);
        RuleFor(request => request.Status).IsInEnum();
    }
}
