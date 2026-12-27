using System.Globalization;
using System.Resources;
using Microsoft.Extensions.Localization;

namespace CleanArchitecture.Blazor.Server.UI.Services;

/// <summary>
/// Translates MudBlazor's built-in texts (grid menus, filters, pagers, pickers). Translations live in
/// Resources/Components/MudBlazorText.{culture}.resx; a key without one keeps MudBlazor's own English text.
/// </summary>
public sealed class AppMudLocalizer : MudLocalizer
{
    private static readonly ResourceManager Resources =
        new("CleanArchitecture.Blazor.Server.UI.Resources.Components.MudBlazorText", typeof(AppMudLocalizer).Assembly);

    public override LocalizedString this[string key]
    {
        get
        {
            var text = Resources.GetString(key, CultureInfo.CurrentUICulture);
            return new LocalizedString(key, text ?? key, resourceNotFound: text is null);
        }
    }

    public override LocalizedString this[string key, params object[] arguments]
    {
        get
        {
            var text = this[key];
            return text.ResourceNotFound
                ? text
                : new LocalizedString(key, string.Format(CultureInfo.CurrentCulture, text.Value, arguments));
        }
    }
}
