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
    }
}

public class ReportsAccessRights
{
    public bool View { get; set; }
    public bool Export { get; set; }
}
