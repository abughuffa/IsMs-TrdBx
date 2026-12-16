namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Sync;

public class SyncTrackingUnitCommandValidator : AbstractValidator<SyncTrackingUnitCommand>
{
    public SyncTrackingUnitCommandValidator()
    {
        RuleFor(v => v.Id).NotNull();
        RuleFor(v => v.TsDate).NotNull().LessThanOrEqualTo(DateOnly.FromDateTime(DateTime.Now));
    }
}
