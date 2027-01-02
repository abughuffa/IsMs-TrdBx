// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT licen

namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.RenewSubscription;

public class RenewSubscriptionCommandValidator : AbstractValidator<RenewSubscriptionCommand>
{
    public RenewSubscriptionCommandValidator()
    {
        RuleFor(v => v.Ids).NotEmpty();
        // The task date decides the year a renewal runs to, so a date in an earlier year would create an expired one.
        RuleFor(v => v.TsDate).NotNull().GreaterThanOrEqualTo(_ => new DateOnly(DateTime.Now.Year, 1, 1));

    }

}

