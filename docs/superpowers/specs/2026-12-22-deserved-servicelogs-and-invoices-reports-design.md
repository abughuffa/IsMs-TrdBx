# Deserved Service Logs and Invoices reports: design

Status: **Approved for implementation.** Decisions confirmed on 2026-12-22 (see Decisions). Builds on the Reports feature (`2026-12-22-reports-feature-design.md`) and reuses its parts.

## Goal

Add two reports next to Last Subscriptions, each with its own page, filters, summary, grid and Excel export:

1. **Deserved Service Logs:** every deserved service log and whether it has been invoiced and paid.
2. **Invoices:** every invoice, its service logs, totals, payment and whether it is overdue.

## What is reused

- Permissions `Reports.View` and `Reports.Export` (no new permissions; Admin only, as today).
- `ReportPeriod` (Today / This week / This month / This year; week Saturday to Friday), `IssueSeverity`, `ReportStatus`.
- `ReportWorkbook` and `IReportExcelService`: each report only builds its own workbook model.
- The page layout of `LastSubscriptionsReport.razor`: header, filter bar, summary cards, issue chips, grid with expandable rows, Export button.

### Period meaning for these two reports

Last Subscriptions looks forward: the period is a renewal window. These two reports look at past work, so the period selects a **date range**:

| Period | Range |
|---|---|
| Today | today |
| This week | Saturday of this week to Friday |
| This month | 1st to last day of this month |
| This year | 1 January to 31 December |

Add `ReportPeriods.StartOf(period, today)` next to the existing `EndOf`. Both pages also offer **All dates** (no period filter), the default, so older work that is still not invoiced or not paid is never hidden.

## Report 1: Deserved Service Logs

Page: `/pages/TrdBx/Reports/DeservedServiceLogs`.

### Scope

Service logs with `IsDeserved = true`, with `SerDate` in the selected range. A service log reaches an invoice through `InvoiceItemGroups.ServiceLogId` (at most one group per log today).

**Invoice state** of a row:

- `Not invoiced`: no invoice item group.
- The invoice status otherwise: Draft, SentToTax, Ready, Billed, Partially paid, Paid, Canceled. A log on a Canceled invoice counts as invoiced.

**Amounts:** an invoice item group's `Amount` is the service charge and equals the service log's `Amount`; its `SubTotal` adds the subscription items of the same service log. The report shows `SubTotal` as Invoiced Amount and notes a row where the group `Amount` differs from the log `Amount`.

### Columns

Parent, Customer, Service No, Service Task, Service Date, Description, Amount, IsBilled, Invoice No, Invoice Date, Invoice Type, Invoice Status, Invoice Customer, Invoiced Amount (group subtotal), Invoice State, Status, Issues, Notes, Recommendation.

### Checks

| Code | Severity | Rule | Recommendation |
|---|---|---|---|
| `NOT-INVOICED` | Fix if `Amount` > 0, Review if 0 | Deserved, but not invoiced (see Invoice state). | Add it to the next invoice, or mark it not deserved. |
| `BILLED-NO-INVOICE` | Fix | `IsBilled = true` but not invoiced. | Invoice it, or clear `IsBilled`. |
| `INVOICED-NOT-BILLED` | Fix | On an invoice, but `IsBilled = false`. | Set `IsBilled`. |

Local DB on 2026-12-22: 410 deserved logs; 3 `NOT-INVOICED` (renewals 202612-…, amount 0, so Review); 0 of the other two.

### Filters and summary

- Filters: period, customer (a parent covers its children), service task, invoice state, status, issue.
- Summary cards: logs, total amount, invoiced amount, paid amount, not invoiced (count and amount), Fix, Review, OK.

### Workbook

`DeservedServiceLogs-<Period>-<yyyy-MM-dd>.xlsx`: Summary (formulas), By Parent (count, amount, not invoiced, paid), Service Logs (table).

## Report 2: Invoices

Page: `/pages/TrdBx/Reports/Invoices`.

### Scope

All invoices with `InvoiceDate` in the selected range, Canceled ones included (they can be hidden with the status filter).

### Columns

Invoice No, Invoice Date, Due Date, Type, Status, Parent, Customer (display name), Service Logs (count), Total, Discount, Tax, Grand Total, Paid Amount, Outstanding (Grand Total − Paid, 0 when Canceled), Payment Date, Days Overdue, Status, Issues, Notes, Recommendation.

### Checks

| Code | Severity | Rule | Recommendation |
|---|---|---|---|
| `OVERDUE` | Fix | Not Paid or Canceled, and `DueDate` < today. | Collect the payment, or bring the draft forward. |
| `TOTAL-MISMATCH` | Fix | `Total` ≠ sum of its item groups' `SubTotal`, or `GrandTotal` ≠ `Total − DiscountAmount + TaxAmount`. | Recalculate the invoice. |
| `PAID-MISMATCH` | Fix | Paid but `PaidAmount` ≠ `GrandTotal` or no `PaymentDate`; or Partially paid with `PaidAmount` = 0 or ≥ `GrandTotal`. | Correct the payment. |
| `NO-LOGS` | Review | The invoice has no item groups. | Add its service logs, or cancel it. |
| `LOG-FLAGS` | Review | One of its service logs is not deserved or has `IsBilled = false`. | Align the service log flags. |

Local DB on 2026-12-22: 98 invoices; 5 `OVERDUE` (drafts 202601-001 to 005 dated 2026-01-24, due 2026-02-23, 20,811.833 in total); 0 of the others.

### Filters and summary

- Filters: period, customer (a parent covers its children), invoice type, invoice status, status, issue.
- Summary cards: invoices, grand total, paid, outstanding, overdue (count and amount), Fix, Review, OK.

### Workbook

`Invoices-<Period>-<yyyy-MM-dd>.xlsx`: Summary (formulas), By Parent (count, grand total, paid, outstanding), Invoices (table).

## Architecture

Same layout as Last Subscriptions, one folder per report:

```
src/Application/TrdBx/Features/Reports/
  Common/ReportPeriod.cs                     + StartOf, and a nullable period meaning "All dates"
  DeservedServiceLogs/
    DTOs/  Analysis/  Queries/  Export/
  Invoices/
    DTOs/  Analysis/  Queries/  Export/
src/Server.UI/Pages/TrdBx/Reports/
  DeservedServiceLogsReport.razor
  InvoicesReport.razor
  Reports.razor                              + two cards
src/Server.UI/TrdBx/Services/Navigation/MenuService.cs   + two entries under Reports
```

- Each report: a pure analyzer (unit-tested without a database), a loader shared by its view and export queries, a workbook builder.
- No caching; `IApplicationDbContextFactory` with `AsNoTracking`.
- Arabic UI text in `ar-LY` resource files, as for Last Subscriptions.

## Testing

- Analyzer tests for every check, including the edge cases: a canceled invoice still counts as invoiced; Partially paid boundaries; amount 0 vs > 0.
- Period range tests for `StartOf`.
- Workbook tests (sheets, headers, formulas evaluate) like `LastSubscriptionsWorkbookTests`.
- The explicit local-database test prints the counts for both reports, to compare with the numbers above.

## Decisions

Decided on 2026-12-22:

1. **Canceled invoices:** a deserved log on a Canceled invoice counts as invoiced (Invoice State `Canceled`), not as `Not invoiced`.
2. **Default period:** both pages open on All dates.
3. **`OVERDUE` severity:** Fix, as proposed (answered "yes").
4. **Invoices report checks:** keep all five.
