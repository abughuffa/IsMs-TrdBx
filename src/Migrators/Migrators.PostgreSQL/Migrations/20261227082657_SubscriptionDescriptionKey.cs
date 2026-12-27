using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261227082657_SubscriptionDescriptionKey : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DescriptionKey",
            table: "Subscriptions",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        // Existing rows: a fixed description becomes its template key plus the text with the row's own dates.
        // Any other text (renewals, imported rows) is left as it is, with no key.
        var values = string.Join(",\n", Backfill().Select(b => $"('{b.OldText}', '{b.Key}', '{b.Template}')"));
        migrationBuilder.Sql($$"""
            UPDATE "Subscriptions" AS s
            SET "DescriptionKey" = m.key,
                "Description" = replace(replace(m.template,
                    '{0}', to_char(s."SsDate", 'DD-MM-YYYY')),
                    '{1}', to_char(s."SeDate", 'DD-MM-YYYY'))
            FROM (VALUES
            {{values}}
            ) AS m(old_text, key, template)
            WHERE btrim(regexp_replace(s."Description", '\s+', ' ', 'g')) = m.old_text;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The descriptions keep their dates: the previous version shows them as plain text.
        migrationBuilder.DropColumn(
            name: "DescriptionKey",
            table: "Subscriptions");
    }

    // A copy of the templates as they were on this date: a migration must not follow later changes in
    // SubscriptionDescriptions.
    private static IEnumerable<(string OldText, string Key, string Template)> Backfill()
    {
        const string dates = "بدءًا بـ ({0}) وانتهاءً بـ ({1}).";
        (string Code, string Label)[] packages = [("F1", "ف1"), ("F2", "ف2"), ("F3", "ف3")];

        foreach (var (code, p) in packages)
        {
            var firstYear = $"دورة أول اشتراك {p} لسنة واحدة من تاريخ التركيب {dates}";
            yield return ($"دورة أول اشتراك {p} لسنة واحدة من تاريخ التركيب.", $"FirstYear.{code}", firstYear);
            yield return ($"دورة أول اشتراك {p} لمدة سنة من تاريخ التركيب.", $"FirstYear.{code}", firstYear);

            yield return ($"دورة اشتراك {p} جزئية من تاريخ التنفيد حتى اخر يوم بالسنة الحالية.", $"ToYearEnd.{code}",
                $"دورة اشتراك {p} حتى أخر يوم بالسنة الحالية {dates}");

            var settlement = $"دورة اشتراك {p} حتى تاريخ معالجة القيمة {dates}";
            yield return ($"دورة اشتراك {p} من تاريخ التنفيذ حتى تاريخ معالجة القيمة.", $"Settlement.{code}", settlement);
            yield return ($"دورة اشتراك {p} من تاريخ التنفيذ حتى تاريخ معالجة الباقة.", $"Settlement.{code}", settlement);

            yield return ($"قيمة اشتراك {p} مستحق حتى تاريخ التنفيذ.", $"Accrued.{code}",
                $"قيمة اشتراك {p} مستحق {dates}");

            var ended = $"إنهاء اشتراك {p} بتاريخ التنفيذ لتصبح {dates}";
            yield return ($"إنهاء اشتراك {p} بتاريخ التنفيذ.", $"Ended.{code}", ended);
            yield return ($"إنهاء اشتراك {p} السابق بتاريخ التنفيذ.", $"Ended.{code}", ended);

            yield return ($"إنهاء اشتراك {p} غير مسدد بتاريخ التنفيذ.", $"EndedUnpaid.{code}",
                $"إنهاء اشتراك {p} غير مسدد بتاريخ التنفيذ لتصبح {dates}");

            yield return ($"نقل بقية اشتراك {p} السابق إلى الوحدة البديلة.", $"RemainderMoved.{code}",
                $"نقل بقية اشتراك {p} السابق إلى الوحدة البديلة لتنتهي الدورة لتصبح {dates}");

            yield return ($"نقل ومعالجة ودمج اشتراكات كاشتراك {p} للفترات المتبقية من الوحدة المستبدلة و البديلة.", $"Merged.{code}",
                $"نقل ومعالجة ودمج اشتراكات كاشتراك {p} {dates}");

            foreach (var (toCode, to) in packages)
                yield return ($"نقل ومعالجة اشتراك {p} من الوحدة المستبدلة كاشتراك {to} للوحدة البديلة.", $"Transferred.{code}.{toCode}",
                    $"نقل ومعالجة اشتراك {p} كاشتراك {to} {dates}");
        }
    }
}
