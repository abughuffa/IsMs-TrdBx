namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.SendAndPersist;

public class SendAndPersistSmsCommandValidator : AbstractValidator<SendAndPersistSmsCommand>
{
    public SendAndPersistSmsCommandValidator()
    {
        RuleFor(x => x.To)
            .NotEmpty()
            .Must(OutboundSmsSender.IsValidNumber)
            .WithMessage(_ => AppText.Get("Enter a phone number: digits with an optional leading +."));
        RuleFor(x => x.Body).NotEmpty().MaximumLength(OutboundSmsSender.MaxBodyLength);
        RuleFor(x => x.SimSlot).InclusiveBetween(0, OutboundSmsSender.MaxSimSlot);
        RuleFor(x => x.Reference).MaximumLength(512);
    }
}
