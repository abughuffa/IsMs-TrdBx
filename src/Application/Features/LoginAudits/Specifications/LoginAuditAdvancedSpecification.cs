namespace CleanArchitecture.Blazor.Application.Features.LoginAudits.Specifications;

public class LoginAuditAdvancedSpecification : Specification<LoginAudit>
{
    public LoginAuditAdvancedSpecification(LoginAuditAdvancedFilter filter)
    {
        // Midnight of the user's current day, in UTC.
        var today = DateTime.UtcNow.Add(filter.LocalTimeOffset).Date.Subtract(filter.LocalTimeOffset);
        var last30Days = today.AddDays(-30);
        var keyword = filter.Keyword?.Trim().ToLower() ?? string.Empty;

        Query.Where(x => x.Success == filter.Success, filter.Success is not null)
            .Where(x => x.LoginTimeUtc >= today, filter.ListView == LoginAuditListView.TODAY)
            .Where(x => x.LoginTimeUtc >= last30Days, filter.ListView == LoginAuditListView.LAST_30_DAYS)
            .Where(x => (x.UserName != null && x.UserName.ToLower().Contains(keyword))
                        || (x.IpAddress != null && x.IpAddress.Contains(keyword)), keyword.Length > 0);
    }
}
