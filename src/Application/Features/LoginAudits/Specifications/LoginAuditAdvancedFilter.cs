using System.ComponentModel.DataAnnotations;
using AppStrings = CleanArchitecture.Blazor.Application.Resources.Constants.AppStrings;

namespace CleanArchitecture.Blazor.Application.Features.LoginAudits.Specifications;

public enum LoginAuditListView
{
    [Display(Name = "All", ResourceType = typeof(AppStrings))] All,
    [Display(Name = "Created_today", ResourceType = typeof(AppStrings))] TODAY,
    [Display(Name = "Created_in_the_last_30_days", ResourceType = typeof(AppStrings))] LAST_30_DAYS
}

public class LoginAuditAdvancedFilter : PaginationFilter
{
    public LoginAuditListView ListView { get; set; } = LoginAuditListView.All;
    public bool? Success { get; set; }

    /// <summary>"Today" and "last 30 days" are the days of this offset.</summary>
    public TimeSpan LocalTimeOffset { get; set; }
}
