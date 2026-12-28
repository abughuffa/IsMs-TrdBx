namespace CleanArchitecture.Blazor.Application.Features.Customers.Commands.Create;

public class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerCommandValidator()
    {
        RuleFor(v => v.Name).MaximumLength(50).NotEmpty();
        // A child customer takes its account from the parent.
        RuleFor(v => v.Account).MaximumLength(50).NotEmpty().When(v => v.ParentId is null);
        RuleFor(v => v.UserName).MaximumLength(50);
        // The database column lengths.
        RuleFor(v => v.Mobile1).MaximumLength(50);
        RuleFor(v => v.Mobile2).MaximumLength(50);
        RuleFor(v => v.Email).MaximumLength(100);

    }

}

