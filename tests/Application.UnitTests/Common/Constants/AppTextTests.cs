#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CleanArchitecture.Blazor.Application.Common.Constants;
using CleanArchitecture.Blazor.Application.Common.Extensions;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.Common.Constants;

public class AppTextTests
{
    private static readonly CultureInfo Arabic = CultureInfo.GetCultureInfo("ar-LY");

    [Test, SetUICulture("en-US")]
    public void English_IsTheKeyItself()
    {
        AppText.Get("Unknown error").Should().Be("Unknown error");
        AppText.Get("no such key {0}", 5).Should().Be("no such key 5");
    }

    [Test, SetUICulture("ar-LY")]
    public void Arabic_FillsArgumentsAndTranslatesEnums()
    {
        AppText.Get("Unknown error").Should().Be("خطأ غير معروف");
        AppText.Get("Unit status: {0}", UStatus.Lost).Should().Be("حالة الوحدة: مفقودة");
        AppText.Get("text without a translation").Should().Be("text without a translation");
    }

    [Test]
    public void KeysThatDifferOnlyByCase_AreBothTranslated() =>
        AppText.In("Grand total", Arabic).Should().Be(AppText.In("Grand Total", Arabic)).And.NotBe("Grand total");

    [Test]
    public void LocalizedText_FollowsTheReaderNotTheAuthor()
    {
        var text = new LocalizedText("Due {0}", new LocalizedText("this month"));
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            text.ToString().Should().Be("Due this month");
            CultureInfo.CurrentUICulture = Arabic;
            text.ToString().Should().Be("مستحق هذا الشهر");
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private static IEnumerable<Enum> ShownEnums() =>
        new[] { typeof(UStatus), typeof(SStatus), typeof(IStatus), typeof(TicketStatus), typeof(ServiceTask), typeof(InvoiceType) }
            .SelectMany(t => Enum.GetValues(t).Cast<Enum>());

    [TestCaseSource(nameof(ShownEnums)), SetUICulture("ar-LY")]
    public void EnumsShownToUsers_HaveArabicNames(Enum value) =>
        value.GetLocalizedName().Should().MatchRegex(@"\p{IsArabic}");

    [Test]
    public void WialonRights_HaveArabicNames()
    {
        var names = Enum.GetValues<WialonItemKind>().SelectMany(WialonAccess.SpecialRights).Concat(WialonAccess.StandardRights).Select(r => r.Name);
        names.Where(n => AppText.In(n, Arabic) == n).Should().BeEmpty();
    }
}
