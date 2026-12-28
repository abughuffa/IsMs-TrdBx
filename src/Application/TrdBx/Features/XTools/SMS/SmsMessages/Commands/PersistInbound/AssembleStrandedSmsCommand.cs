using CleanArchitecture.Blazor.Application.Features.SmsMessages.Caching;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.PersistSms;

/// <summary>
/// Retries the assembly of a long SMS whose parts are all stored but which was never assembled
/// (for example because its parts arrived further apart than expected). Used by the sweeper.
/// Data is true when the message was assembled now.
/// </summary>
public record AssembleStrandedSmsCommand(string From, int ConcatRef, int TotalParts, long AnchorTs)
    : ICacheInvalidatorRequest<Result<bool>>
{
    public IEnumerable<string>? Tags => SmsMessageCacheKey.Tags;
}

public class AssembleStrandedSmsCommandHandler : IRequestHandler<AssembleStrandedSmsCommand, Result<bool>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISmsGatewaySettingsProvider _settings;
    private readonly IApplicationHubWrapper _hub;
    private readonly ILogger<AssembleStrandedSmsCommandHandler> _log;

    public AssembleStrandedSmsCommandHandler(
        IApplicationDbContextFactory dbContextFactory,
        ISmsGatewaySettingsProvider settings,
        IApplicationHubWrapper hub,
        ILogger<AssembleStrandedSmsCommandHandler> log)
    {
        _dbContextFactory = dbContextFactory;
        _settings = settings;
        _hub = hub;
        _log = log;
    }

    public async ValueTask<Result<bool>> Handle(AssembleStrandedSmsCommand req, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var window = TimeSpan.FromMinutes(Math.Max(1, settings.AssemblyWindowMinutes));

        await using var db = await _dbContextFactory.CreateAsync(ct);
        var assembled = await InboundSmsAssembler.TryAssembleAsync(
            db, req.From, req.ConcatRef, req.TotalParts, req.AnchorTs, window, _log, ct);

        if (assembled is null)
            return await Result<bool>.SuccessAsync(false);

        try
        {
            await _hub.SmsReceived(new SmsReceivedPayload(assembled.Id));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Broadcast SmsReceived failed for SMS id={Id}", assembled.Id);
        }
        return await Result<bool>.SuccessAsync(true);
    }
}
