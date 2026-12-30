# Tickets report: design

Status: **Implemented** on 2026-12-30. Same structure as the Invoices report (`2026-12-22-deserved-servicelogs-and-invoices-reports-design.md`).

## Goal

Show every ticket with its progress, unit, customer and service log, and flag the ones that need action. Page: `/pages/TrdBx/Reports/Tickets`, with a period on the creation date, filters, summary, grid and Excel export. Permissions: `Permissions.Reports.View` and `Permissions.Reports.Export`.

## Data

- **Dates:** `MarkAsExecutedTicketCommand` fills `TeDate` since 2026-12-30. Before that it wrote the closing date over `TcDate` and left `TeDate` empty; those tickets were not changed. For a closed ticket without `TeDate`, the closing date is therefore `TcDate`, and the creation date is the earlier of `TcDate` and the record's own date (`CreatedAt`). When `TeDate` is filled, it is the closing date and `TcDate` the creation date.
- **Service log:** a ticket has no link to one. For a closed ticket, the report takes the closest log of the same task for the same unit, from 7 days before the ticket was created to 60 days after it was closed. The unit is found through the log's Wialon tasks and subscriptions, or by its serial number in brackets in the log's description (checks, transfers and SIM card logs have no other link).
- **Customer:** the service log's customer, else the unit's current customer. The unit may have moved since.

## Checks

| Code | Severity | Rule |
|---|---|---|
| `LATE` | Fix | Opened or accepted, and created more than 7 days ago (`TicketAnalyzer.LateAfterDays`; confirmed by the user). |
| `REJECTED` | Review | Rejected. `CreateTicketCommand` refuses a new ticket for the unit until this one is reopened and closed, or deleted. |
| `NO-SERVICE-LOG` | Review | Closed without a matching service log. The note names the closest log outside the dates, if any. |

## First run on local data (2026-12-30)

127 tickets: 125 closed, 2 opened. Fix 2 (`LATE`), Review 1 (`NO-SERVICE-LOG`), OK 124.

The explicit test `Tickets_AllDates_PrintsCounts` in `DeservedServiceLogsAndInvoicesLocalDatabaseComparison` repeats this run.
