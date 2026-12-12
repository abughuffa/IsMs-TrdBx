using System.ComponentModel;
namespace CleanArchitecture.Blazor.Application.Common.Security;
public static partial class Permissions
{
    [DisplayName("Wialon Settings Permissions")]
    [Description("Set permissions for Wialon connection settings and health monitoring.")]
    public static class WialonSettings
    {
        [Description("Allows viewing Wialon connection settings and session health.")]
        public const string View = "Permissions.WialonSettings.View";

        [Description("Allows logging in/out of the Wialon session and changing the API token.")]
        public const string Manage = "Permissions.WialonSettings.Manage";
    }
}

public class WialonSettingsAccessRights
{
    public bool View { get; set; }
    public bool Manage { get; set; }
}
