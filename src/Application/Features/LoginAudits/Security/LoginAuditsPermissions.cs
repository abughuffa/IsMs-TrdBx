namespace CleanArchitecture.Blazor.Application.Common.Security;

public static partial class Permissions
{
    [DisplayName("Login History Permissions")]
    [Description("Set permissions for login history")]
    public static class LoginAudits
    {
        [Description("Allows viewing the login history of all users")]
        public const string View = "Permissions.LoginAudits.View";
    }
}
