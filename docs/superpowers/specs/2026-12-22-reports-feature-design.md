# Reports Feature Design

## Status

Approved for implementation. All decisions are confirmed (see Decisions).

## Summary

Add a **Reports** feature that builds reports across several tables from the application database, shows them in the UI, and exports them to Excel. The first report is **Last Subscriptions**: one row per active tracking unit with its latest subscription, a status (Fix / Review / OK), and the issues found with a recommendation for each.

This report has been produced by hand from `BLogic/LastSubscriptionReport/` (`export.sql` + `build_report.py`). The feature moves that logic into the solution, so anyone with permission can run it from the app against live data.

## Goals

- Run the Last Subscriptions report from the UI, filter it, and download it as a formatted Excel workbook.
- Keep the data checks in plain C#, separate from data access, so they can be unit-tested.
- Set up a structure (folders, permissions, Excel writer, page layout) that later reports can reuse.
- Follow existing project patterns: Mediator queries, `IApplicationDbContextFactory`, permission classes, `BlazorDownloadFileService`.

## Non-Goals

- No report designer or user-defined reports.
- No changes to data from the report. Fixes stay in the existing edit pages; the report only links to them.
- No scheduled or emailed reports in the first version (see Later Phases).
- No PDF output in the first version.
- No change to the existing per-entity `Export` queries.

## Current Repository Context

- Per-entity exports (for example `Features/Subscriptions/Queries/Export/ExportSubscriptionsQuery.cs`) write one flat sheet through `IExcelService.ExportAsync`. That service has no multi-sheet support, styling or summary rows.
- Dashboard counts come from `Features/MyData/Local/Summaries/*/Queries/GetSummary`.
- `IPDFService` (QuestPDF) is used only for invoices.
- ClosedXML 0.105 and QuestPDF are already referenced by `Infrastructure`.
- Hangfire is configured in `Server.UI/DependencyInjection.cs` but has no recurring jobs.
- Pages download files with `BlazorDownloadFileService.DownloadFileAsync`.
- Permissions are declared per feature, for example `Features/Subscriptions/Security/Subscriptions.cs`.
- `Customer.ParentId` gives a two-level customer hierarchy (parent group and child customer).

## Report 1: Last Subscriptions

### Scope and definitions

- **Units:** `TrackingUnits` with an active installed status: `InstalledActiveGprs (2)`, `InstalledActiveHosting (3)` or `InstalledActive (4)`, all customers. The UI can filter by status; the default is all three.
- **Parent / Child:** child = the unit's customer; parent = `Customer.ParentId`, or the customer itself when it has no parent.
- **Last subscription:** the unit's subscription with the latest `SeDate`, then latest `SsDate`, then highest `Id`.
- **IsBilled:** the `IsBilled` flag of the subscription's service log.
- **Invoiced:** the subscription is referenced by at least one `InvoiceItem`.

### Period

The user picks a period: **Today**, **This week**, **This month** or **This year** (default **This month**). The period starts today and ends on the period end date:

| Period | Period end |
|---|---|
| Today | today |
| This week | the last day of the current week (week runs Saturday to Friday) |
| This month | the last day of the current month |
| This year | 31 December of the current year |

All checks are evaluated as of **today**. The period only decides which subscriptions count as due for renewal.

### Columns

Parent, Child, SNo, UnitName, Unit Status, ServiceLog Id, ServiceLog Description, Sub Id, Subscription Description, Sub SsDate, Sub SeDate, IsBilled, Service No, Service Task, Daily Fees, Invoiced, Sub State, Status, Issues, Notes, Recommendation.

**Sub State** is one of:

- `Expired`: `SeDate` < today.
- `Due <period>`, for example `Due this month`: today ≤ `SeDate` ≤ period end.
- `Active beyond <period>`: `SeDate` > period end.

### Checks

Each check yields an issue code, a severity and a recommendation. A row's **Status** is the highest severity among its issues: Fix > Review > OK (notes only).

| Code | Severity | Rule |
|---|---|---|
| `EXPIRED` | Fix | `SeDate` < today. |
| `OVERLAP` | Fix | The last subscription overlaps another subscription of the same unit by at least one full day. |
| `DESC-DATE` | Fix | A start or end date written in the description, as `(dd-mm-yyyy)` or `m/d/yyyy`, differs from `SsDate` / `SeDate`. |
| `CUST-OTHER` | Fix | The service log's customer is in a different parent group from the unit's customer. |
| `NOT-BILLED` | Review | `DailyFees` > 0, the service log is not billed, and the subscription is not invoiced. |
| `SAME-DAY` | Note | Starts on the day the previous period ends. Older data starts on the next day. |
| `CUST-UNAVAIL` | Note | The unit's customer has `IsAvailable = false`. |
| `NO-NAME` | Note | `UnitName` is empty. |

Not checked (removed on 2026-12-22, see Decisions 8):

- Gaps between the previous subscription's end and the last start (`GAP`): units can stay inactive for a while and be activated later.
- A data-upload subscription on a service log whose task is not `TrdbxDataUpload` (`TASK-LINK`), and later service logs of the unit without a subscription (`LATER-LOGS`): some service logs are created without a subscription.
- A service log under another child of the same group (`CUST-GROUP`): service logs are created under the current customer, and the unit may later move to another customer.

Every row also gets a renewal recommendation based on Sub State:

- `Expired`: "Renew the subscription, or deactivate the unit."
- `Due <period>`: "Renew from `<SeDate + 1 day>`."
- `Active beyond <period>`: "Next renewal due `<SeDate>`."

### Excel workbook

Three sheets:

1. **Summary:** scope, the period and its end date, and the generation date; key figures (units, units per unit status, Fix/Review/OK, counts per Sub State, billed, invoiced, zero fees); an issues table (code, meaning, unit count, severity, recommendation); a status legend; known limits of the checks.
2. **By Parent:** one row per parent group with Units, Fix, Review, OK and a count per Sub State, plus a total row.
3. **Last Subscriptions:** the detail rows as an Excel table, with frozen header and first columns, a colour-filled Status cell, wrapped text, `yyyy-MM-dd` dates and SNo stored as text.

Use Arial throughout. Summary and By Parent counts are `COUNTIF`/`COUNTIFS` formulas over the detail sheet, so they stay correct if a user filters or edits rows. The filename is `LastSubscriptions-<period>-<yyyy-MM-dd>.xlsx`, for example `LastSubscriptions-ThisMonth-2026-12-22.xlsx`.

## Architecture

### Application (`src/Application/TrdBx/Features/Reports/`)

```
Reports/
  Security/Reports.cs                       Permissions.Reports.View / Export
  Common/ReportStatus.cs                    Fix / Review / OK
  Common/ReportPeriod.cs                    Today / ThisWeek / ThisMonth / ThisYear, with period end calculation
  LastSubscriptions/
    DTOs/LastSubscriptionSource.cs          raw row loaded from the database
    DTOs/LastSubscriptionRowDto.cs          row plus state, status, issues, notes, recommendation
    DTOs/LastSubscriptionsReportDto.cs      rows plus summary counts
    Analysis/LastSubscriptionIssue.cs       issue codes, severities, recommendations
    Analysis/LastSubscriptionAnalyzer.cs    the checks; pure C#, no database access
    Queries/GetLastSubscriptionsReportQuery.cs     filters → LastSubscriptionsReportDto
    Queries/LastSubscriptionsReportLoader.cs       shared filters and loading for both queries
    Queries/ExportLastSubscriptionsReportQuery.cs  filters → Result<ReportFile> (file name, content type, bytes)
    Export/LastSubscriptionsWorkbook.cs     builds the three-sheet ReportWorkbook model
```

- Filters: period (required, default This month), unit status (default all three active statuses), customer (a parent covers its children), status and issue code (each optional).
- "Today" comes from the existing date-time service, not `DateTime.Now`, so tests can fix the date.
- The query handlers use `IApplicationDbContextFactory` with `AsNoTracking`, like the existing queries.
- **No caching in the queries.** Do not implement `ICacheableRequest` on these queries: they always read live data when they run.
- **Manual generation (changed 2026-12-25).** The report pages no longer run their query when opened. They run it only when the user presses **Generate** (or **Refresh** once a result exists). The result is kept in `ReportResultCache` (Server.UI, in memory, shared by all users), keyed by the report and the parameters applied in the database (the period, and for Last Subscriptions the unit statuses). Opening the page or changing those parameters shows the cached result and its generated time, or a prompt to generate. An entry lasts until it is refreshed, the app restarts, or it goes unused for a day. Recharging SIM cards and updating units from Wialon regenerate their report. Export still runs its own query, so it reflects the database at the time of export.

### Data access

Load in two steps:

1. The main row set in one LINQ query: active units, customer and parent, the last subscription (correlated subquery ordered by `SeDate`, `SsDate`, `Id`), its service log, and an invoiced flag.
2. Supporting data for the loaded units in batched queries: all their subscriptions (for overlap and previous end).

The analyzer then works in memory. About 1,000 units and 20,000 service logs fit comfortably in memory.

Alternative, if this turns out slow: a database view `vw_UnitLastSubscription` mapped as a keyless entity. This needs a migration for each provider (SQL Server, PostgreSQL, SQLite), so it is deferred unless needed.

### Infrastructure

- New `IReportExcelService` (contract in `Application/Common/Interfaces`, implementation in `Infrastructure/Services/ReportExcelService.cs`) using ClosedXML.
- It takes a report-neutral workbook model (sheets, columns with format and width, rows, formula cells, status fills), so later reports reuse it.
- Register it next to `ExcelService` in Infrastructure dependency injection.

### UI (`src/Server.UI/Pages/TrdBx/Reports/`)

- `Reports.razor` (`/pages/TrdBx/Reports`, following the existing TrdBx routes): a list of the available reports with a short description of each.
- `LastSubscriptionsReport.razor` (`/pages/TrdBx/Reports/LastSubscriptions`):
  - a filter bar: period (Today / This week / This month / This year), unit status, customer, status, issue. Period and unit status are applied when the report is generated (see Manual generation); customer, status and issue filter the loaded rows (and are passed to the export), so the summary cards follow them
  - summary cards: units, Fix, Review, OK, Expired, Due in period, Active beyond period
  - an impulse chart (`Components/ImpulseTimeline.razor`, as on the SIM Cards Expiry report, added 2026-12-25): one impulse per subscription end date, its height the number of units, red = expired, orange = due in the period, blue = active beyond. It follows the parent, status and issue filters; clicking a date narrows the grid to that date (a chip clears it). The export does not use the selected date.
  - a `MudDataGrid` of rows with a Status chip and the issues
  - **Renew** (added 2026-12-31, shown with `DailyTasks.RenewUnitSubscription`): a button on each renewable row and one for the renewable rows ticked in the grid. Since 2027-01-02 a row is renewable when its subscription ends before the last day of the current year, expired or not. Both open the renew dialog (date, annual or not) and run `RenewSubscriptionCommand` with `ShownSubscriptionIds`, because a cached report can show a unit that was already renewed. A subscription that has not expired yet is always renewed from `SeDate` + 1 day to the last day of the current year; so is an expired one that an annual renewal would leave expired. The annual choice applies only to the other expired ones
  - an **Export Excel** button, shown only with `Reports.Export`
  - row links to the existing tracking unit and service log view pages; an expandable row shows both descriptions, the notes and the recommendation
- Add a "Reports" group to the menu in `TrdBx/Services/Navigation/MenuService.cs`. The menu filters by role only, so the group is visible to Admin; the pages themselves require `Reports.View`.
- Add UI text to the resource files used by other TrdBx pages. Keep the Arabic data text as stored.

### Permissions

`Permissions.Reports.View` (open report pages) and `Permissions.Reports.Export` (download files), with a `ReportsAccessRights` class following `Subscriptions.cs`.

**Only the Admin role** gets these permissions by default. The Basic role does not.

- **New databases:** `ApplicationDbContextInitializer.SeedRolesAsync` already gives Admin every registered permission, so nothing extra is needed.
- **Existing databases:** that seed method exits early when the Admin role already exists, so the new permissions are not added automatically. Add a small idempotent seed step that adds any missing `Permissions.Reports.*` claims to Admin. Implemented as `EnsureAdminHasReportPermissionsAsync`. Note that `SeedAsync` runs only in the Development environment, so on a production database grant the two permissions to Admin once from the role permissions page.

## Testing

- **Unit tests** (`tests/Application.UnitTests/TrdBx/Reports/`): one or more cases per check in `LastSubscriptionAnalyzer`, including boundaries:
  - same-day start versus next-day start
  - a one-day gap is not a gap
  - both description date formats
  - a unit with no previous subscription
  - same group versus different group for customer mismatch
  - status priority when a row has several issues
  - period end dates for Today, This week (including when today is Friday or Saturday), This month and This year, and the Sub State boundaries (`SeDate` = today, `SeDate` = period end)
- **Comparison test:** run the new export against the local database with unit status `InstalledActive` only and period This year. Compare row counts, status counts and issue counts with `BLogic/LastSubscriptionReport/build_report.py` for the same day. They should match before the script is retired. The script still runs the four checks removed in Decisions 8, so compare only the remaining codes.
- **Infrastructure:** a test that `ReportExcelService` writes all three sheets and that formula cells are present.

## Later Phases

1. **More reports on the same structure:** units due for renewal, unbilled service logs per customer (draft invoice view), SIM cards versus units, and stand-alone data checks (gaps, overlaps, customer mismatches).
2. **Scheduling:** a Hangfire recurring job that builds chosen reports and emails them through `IMailService` or stores them for download.
3. **History:** store each run (report, date, user, filters, counts, file) to compare runs over time.
4. **PDF output:** through `IPDFService` / QuestPDF for reports meant for customers.

## Decisions

Decided on 2026-12-22:

1. **Unit statuses:** include `InstalledActiveGprs`, `InstalledActiveHosting` and `InstalledActive`.
2. **Period:** the report offers Today, This week, This month and This year.
3. **Service log to unit matching:** was needed only for `LATER-LOGS`; no longer used since Decisions 8.
4. **Permissions:** only the Admin role gets `Reports.View` and `Reports.Export` by default.
5. **`SAME-DAY`:** stays a note for now.

6. **What the period does:** checks are evaluated as of today, and the period sets the renewal window: subscriptions ending between today and the period end are `Due`.
7. **Week:** Saturday to Friday.
8. **Removed checks:** `TASK-LINK`, `LATER-LOGS`, `GAP` and `CUST-GROUP` are not reported (reasons under Checks).

## Success Criteria

The work is complete when:

- An Admin user can open the Last Subscriptions report, choose a period and filters, and download the workbook. A user without the Reports permissions cannot see the menu entry or open the page.
- The workbook has the three sheets described above, and its counts match the comparison script for the same day for the checks both still run.
- Every check has unit tests, and `dotnet test` passes.
- The feature follows the existing layer boundaries: data access in Application query handlers, ClosedXML only in Infrastructure, UI only in Server.UI.
- Adding a second report needs no changes to the shared Excel writer or the Reports page structure.
