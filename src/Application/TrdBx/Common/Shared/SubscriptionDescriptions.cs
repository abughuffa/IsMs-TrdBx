using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Shared;

/// <summary>
/// The Arabic description templates of the subscription lines written by SubscriptionServices and the renewal commands.
/// A subscription stores the key in <c>DescriptionKey</c> and the filled-in text in <c>Description</c>.
/// In every template {0} is the subscription's SsDate and {1} its SeDate.
/// </summary>
/// <remarks>
/// Keys are stored in the database: do not rename one without a migration. F1 = Gprs, F2 = Hosting, F3 = Active.
/// </remarks>
public static class SubscriptionDescriptions
{
    private const string Dates = "بدءًا بـ ({0}) وانتهاءً بـ ({1}).";

    private static readonly Dictionary<string, string> Templates = BuildTemplates();

    /// <summary>First year of a new unit.</summary>
    public static string FirstYear(SubPackage p) => $"FirstYear.{Code(p)}";
    /// <summary>From the task date to the last day of the year.</summary>
    public static string ToYearEnd(SubPackage p) => $"ToYearEnd.{Code(p)}";
    /// <summary>The unit's own unused value converted into days of the new package.</summary>
    public static string Settlement(SubPackage p) => $"Settlement.{Code(p)}";
    /// <summary>Days owed between the end of the last period and the task date.</summary>
    public static string Accrued(SubPackage p) => $"Accrued.{Code(p)}";
    /// <summary>A period ended on the task date.</summary>
    public static string Ended(SubPackage p, bool billed) => $"{(billed ? "Ended" : "EndedUnpaid")}.{Code(p)}";
    /// <summary>A replaced unit's paid period, ended because its remainder moved to the replacement unit.</summary>
    public static string RemainderMoved(SubPackage p) => $"RemainderMoved.{Code(p)}";
    /// <summary>The replacement unit's period, bought with the replaced unit's remainder.</summary>
    public static string Transferred(SubPackage from, SubPackage to) => $"Transferred.{Code(from)}.{Code(to)}";
    /// <summary>The replacement unit's period, bought with the remainders of both units.</summary>
    public static string Merged(SubPackage to) => $"Merged.{Code(to)}";

    /// <summary>A renewal that follows the unit's last period.</summary>
    public static string Renewal(SubPackage p) => $"Renewal.{Code(p)}";

    public static IReadOnlyCollection<string> Keys => Templates.Keys;

    public static string Template(string key) => Templates.TryGetValue(key, out var template)
        ? template
        : throw new ArgumentException($"Unknown subscription description key '{key}'.", nameof(key));

    public static string Render(string key, DateOnly ssDate, DateOnly seDate) =>
        string.Format(CultureInfo.InvariantCulture, Template(key), Format(ssDate), Format(seDate));

    private static string Format(DateOnly d) => DateFormats.InText(d.ToString(DateFormats.Date, CultureInfo.InvariantCulture));

    private static string Code(SubPackage p) => p switch
    {
        SubPackage.ActiveGprs    => "F1",
        SubPackage.ActiveHosting => "F2",
        SubPackage.Active        => "F3",
        _ => throw new ArgumentOutOfRangeException(nameof(p))
    };

    private static Dictionary<string, string> BuildTemplates()
    {
        var templates = new Dictionary<string, string>();
        SubPackage[] packages = [SubPackage.ActiveGprs, SubPackage.ActiveHosting, SubPackage.Active];

        foreach (var p in packages)
        {
            var label = Packages.Label(p);
            templates[FirstYear(p)]            = $"دورة أول اشتراك {label} لسنة واحدة من تاريخ التركيب {Dates}";
            templates[ToYearEnd(p)]            = $"دورة اشتراك {label} حتى أخر يوم بالسنة الحالية {Dates}";
            templates[Settlement(p)]           = $"دورة اشتراك {label} حتى تاريخ معالجة القيمة {Dates}";
            templates[Accrued(p)]              = $"قيمة اشتراك {label} مستحق {Dates}";
            templates[Ended(p, billed: true)]  = $"إنهاء اشتراك {label} بتاريخ التنفيذ لتصبح {Dates}";
            templates[Ended(p, billed: false)] = $"إنهاء اشتراك {label} غير مسدد بتاريخ التنفيذ لتصبح {Dates}";
            templates[RemainderMoved(p)]       = $"نقل بقية اشتراك {label} السابق إلى الوحدة البديلة لتنتهي الدورة لتصبح {Dates}";
            templates[Renewal(p)]              = $"تجديد اشتراك {label} {Dates}";
            templates[Merged(p)]               = $"نقل ومعالجة ودمج اشتراكات كاشتراك {label} {Dates}";

            foreach (var to in packages)
                templates[Transferred(p, to)]  = $"نقل ومعالجة اشتراك {label} كاشتراك {Packages.Label(to)} {Dates}";
        }

        return templates;
    }
}
