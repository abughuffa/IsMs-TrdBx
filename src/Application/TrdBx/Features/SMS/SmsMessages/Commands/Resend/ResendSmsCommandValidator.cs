using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.SendAndPersist;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.Resend;

public class ResendSmsCommandValidator : AbstractValidator<ResendSmsCommand>
{
    public ResendSmsCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.OverrideTo)
            .Must(OutboundSmsSender.IsValidNumber)
            .When(x => x.OverrideTo is not null)
            .WithMessage(_ => AppText.Get("Enter a phone number: digits with an optional leading +."));
        RuleFor(x => x.OverrideBody).NotEmpty().MaximumLength(OutboundSmsSender.MaxBodyLength).When(x => x.OverrideBody is not null);
        RuleFor(x => x.OverrideSimSlot).InclusiveBetween(0, OutboundSmsSender.MaxSimSlot).When(x => x.OverrideSimSlot is not null);
    }
}
