using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.Features.SmsConfigTemplates.Specifications;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Caching;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.SendAndPersist;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Specifications;

namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.SendConfig;

/// <summary>Texts an SMS config template to the SIM card installed in a tracking unit.</summary>
public class SendConfigCommand : ICacheInvalidatorRequest<Result<SendSmsResult>>, IRequirePermission
{
    public string RequiredPermission => Permissions.TrackingUnits.SendConfig;

    public int Id { get; set; }
    public int SmsConfigTemplateId { get; set; }
    [Display(Name = "SimSlot")] public int SimSlot { get; set; } = 0;

    public IEnumerable<string>? Tags => SmsMessageCacheKey.Tags;
}

public class SendConfigCommandValidator : AbstractValidator<SendConfigCommand>
{
    public SendConfigCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.SmsConfigTemplateId).GreaterThan(0).WithMessage(_ => AppText.Get("Select an SMS config template."));
        RuleFor(x => x.SimSlot).InclusiveBetween(0, OutboundSmsSender.MaxSimSlot);
    }
}

public class SendConfigCommandHandler : IRequestHandler<SendConfigCommand, Result<SendSmsResult>>
{
    /// <summary>SIM card numbers are stored without the country code.</summary>
    private const string CountryCode = "+218";
    private const string CountryDigits = "218";
    private const int NationalLength = 9; // 91x xxx xxx without the leading 0

    private readonly ISmsGatewayClient _gateway;
    private readonly IApplicationDbContextFactory _dbFactory;
    private readonly IApplicationHubWrapper _hub;
    private readonly IPermissionService _permissions;
    private readonly ILogger<SendConfigCommandHandler> _log;

    public SendConfigCommandHandler(
        ISmsGatewayClient gateway,
        IApplicationDbContextFactory dbFactory,
        IApplicationHubWrapper hub,
        IPermissionService permissions,
        ILogger<SendConfigCommandHandler> log)
    {
        _gateway = gateway;
        _dbFactory = dbFactory;
        _hub = hub;
        _permissions = permissions;
        _log = log;
    }

    public async ValueTask<Result<SendSmsResult>> Handle(SendConfigCommand request, CancellationToken ct)
    {
        if (!await _permissions.HasPermissionAsync(Permissions.TrackingUnits.SendConfig))
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("You do not have permission to send config SMS."));

        await using var db = await _dbFactory.CreateAsync(ct);

        var unit = await db.TrackingUnits.Include(u => u.SimCard)
            .ApplySpecification(new TrackingUnitByIdSpecification(request.Id))
            .FirstOrDefaultAsync(ct);
        if (unit is null)
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("Tracking unit {0} not found.", request.Id));
        if (unit.SimCard is null || string.IsNullOrWhiteSpace(unit.SimCard.SimCardNo))
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("Install a SIM card in the tracking unit first."));

        var template = await db.SmsConfigTemplates
            .ApplySpecification(new SmsConfigTemplateByIdSpecification(request.SmsConfigTemplateId))
            .FirstOrDefaultAsync(ct);
        if (template is null)
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("SMS config template {0} not found.", request.SmsConfigTemplateId));
        if (template.TrackingUnitModelId != unit.TrackingUnitModelId)
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("That template is for another tracking unit model."));
        if (string.IsNullOrWhiteSpace(template.SmsTemplate))
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("The template '{0}' has no text.", template.Name));

        var to = ToInternational(unit.SimCard.SimCardNo);
        if (to is null)
            return await Result<SendSmsResult>.FailureAsync(
                AppText.Get("The SIM card number '{0}' is not a valid Libyan mobile number.", unit.SimCard.SimCardNo));

        return await OutboundSmsSender.SendAsync(db, _gateway, _hub, _log,
            new OutboundSms(to, template.SmsTemplate, request.SimSlot), ct);
    }

    /// <summary>
    /// The SIM card number in international form (+218 and 9 digits), or null when it is not one.
    /// Accepts the forms SIM numbers are stored in: 0912345678, 912345678, 218912345678,
    /// 00218912345678 and +218912345678, with or without spaces and dashes. Numbers with another
    /// country code (+ or 00 followed by something other than 218) are passed on unchanged.
    /// </summary>
    public static string? ToInternational(string? simCardNo)
    {
        var number = OutboundSmsSender.NormalizeNumber(simCardNo);
        if (number.StartsWith('+'))
            number = number[1..];
        else if (number.StartsWith("00"))
            number = number[2..];
        else
        {
            number = number.TrimStart('0');
            // Stored with the country code but without + or 00.
            if (!(number.Length == CountryDigits.Length + NationalLength && number.StartsWith(CountryDigits)))
                number = CountryDigits + number;
        }

        if (number.StartsWith(CountryDigits))
        {
            var national = number[CountryDigits.Length..].TrimStart('0'); // +2180912... → +218912...
            return national.Length == NationalLength && national.All(char.IsAsciiDigit)
                ? CountryCode + national
                : null;
        }

        var international = "+" + number;
        return OutboundSmsSender.IsValidNumber(international) ? international : null;
    }

}
