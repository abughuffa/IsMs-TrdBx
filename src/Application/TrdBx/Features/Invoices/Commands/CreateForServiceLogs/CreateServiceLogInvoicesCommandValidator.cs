namespace CleanArchitecture.Blazor.Application.Features.Invoices.Commands.CreateForServiceLogs;

/// <summary>The earliest allowed invoice date depends on the service logs, so the handler checks it.</summary>
public class CreateServiceLogInvoicesCommandValidator : AbstractValidator<CreateServiceLogInvoicesCommand>
{
    public CreateServiceLogInvoicesCommandValidator()
    {
        RuleFor(v => v.Ids).NotEmpty();
        RuleFor(v => v.CustomerId).GreaterThan(0);
        RuleFor(v => v.InvoiceDate).LessThanOrEqualTo(_ => DateOnly.FromDateTime(DateTime.Now));
        RuleFor(v => v.DiscountRate).InclusiveBetween(0.0m, 100.0m);
        RuleFor(v => v.TaxRate).InclusiveBetween(0.0m, 100.0m);
    }
}
