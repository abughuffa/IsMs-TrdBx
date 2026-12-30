using System.ComponentModel;

namespace CleanArchitecture.Blazor.Application.Common.Security;

public static partial class Permissions
{
    [DisplayName("Report Permissions")]
    [Description("Set permissions for database reports.")]
    public static class Reports
    {
        [Description("Allows viewing reports.")]
        public const string View = "Permissions.Reports.View";

        [Description("Allows exporting reports to files.")]
        public const string Export = "Permissions.Reports.Export";

        [Description("Allows recharging expired SIM cards from the SIM Cards Expiry report.")]
        public const string RechargeSimCards = "Permissions.Reports.RechargeSimCards";

        [Description("Allows updating tracking units from Wialon in the Units vs Wialon report.")]
        public const string SyncTrackingUnits = "Permissions.Reports.SyncTrackingUnits";

        [Description("Allows updating customers from Wialon in the Customers vs Wialon report.")]
        public const string SyncCustomers = "Permissions.Reports.SyncCustomers";
    }
}

public class ReportsAccessRights
{
    public bool View { get; set; }
    public bool Export { get; set; }
    public bool RechargeSimCards { get; set; }
    public bool SyncTrackingUnits { get; set; }
    public bool SyncCustomers { get; set; }
}
