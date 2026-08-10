using FluentValidation;
using TaskManagementApi.DTOs.Tasks;

namespace TaskManagementApi.Validation.Tasks;

public sealed class TaskQueryParametersValidator : AbstractValidator<TaskQueryParameters>
{
    private static readonly string[] SortFields = ["createdAt", "dueDate", "title", "status"];
    private static readonly string[] SortDirections = ["asc", "desc"];

    public TaskQueryParametersValidator()
    {
        RuleFor(query => query.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
        RuleFor(query => query.Status)
            .Must(status => !status.HasValue || Enum.IsDefined(status.Value))
            .WithMessage("Status must be a defined task status.");
        RuleFor(query => query.Search).MaximumLength(200);
        RuleFor(query => query.SortBy)
            .Must(value => SortFields.Contains(value, StringComparer.OrdinalIgnoreCase))
            .WithMessage("SortBy must be one of: createdAt, dueDate, title, status.");
        RuleFor(query => query.SortDirection)
            .Must(value => SortDirections.Contains(value, StringComparer.OrdinalIgnoreCase))
            .WithMessage("SortDirection must be either asc or desc.");
        RuleFor(query => query)
            .Must(query => !query.DueAfter.HasValue || !query.DueBefore.HasValue || query.DueAfter <= query.DueBefore)
            .WithMessage("DueAfter must be earlier than or equal to DueBefore.")
            .WithName(nameof(TaskQueryParameters.DueAfter));
    }
}
