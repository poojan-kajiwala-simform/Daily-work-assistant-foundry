using FluentValidation;

namespace PersonalWorkAssistant.Application.Tasks;

public class SaveTaskRequestValidator : AbstractValidator<SaveTaskRequest>
{
    public SaveTaskRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(4000);
        RuleFor(x => x.BlockerDescription).MaximumLength(2000);
        RuleFor(x => x.Comments).MaximumLength(4000);
        RuleFor(x => x.CategoryName).MaximumLength(80);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Priority).IsInEnum();
        RuleFor(x => x.DueDate).GreaterThanOrEqualTo(x => x.StartDate!.Value)
            .When(x => x.StartDate.HasValue && x.DueDate.HasValue)
            .WithMessage("Due date cannot be before the start date.");
        RuleFor(x => x.Tags).Must(t => t is null || t.Count <= 10).WithMessage("At most 10 tags.");
        RuleForEach(x => x.Tags).MaximumLength(40);
    }
}

public class SetStatusRequestValidator : AbstractValidator<SetStatusRequest>
{
    public SetStatusRequestValidator() => RuleFor(x => x.Status).IsInEnum();
}

public class SetPriorityRequestValidator : AbstractValidator<SetPriorityRequest>
{
    public SetPriorityRequestValidator() => RuleFor(x => x.Priority).IsInEnum();
}
