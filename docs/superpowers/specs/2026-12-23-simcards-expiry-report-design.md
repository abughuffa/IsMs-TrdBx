# SIM Cards Expiry report: design

Status: **Implemented** on 2026-12-23. Builds on the Reports feature (`2026-12-22-reports-feature-design.md`).

## Goal

Show the SIM card expiry dates (`SimCards.ExDate`) of installed tracking units on an impulse chart, like the Impulse Charts page, and recharge expired SIM cards with `RechargeSimCardCommand`. Page: `/pages/TrdBx/Reports/SimCardsExpiry`.

## Decisions (2026-12-23)

1. **Units:** Installed & Active only (Gprs, Hosting, Active), as in the other reports.
2. **Recharge:** a button on each expired SIM card, and "Recharge selected expired" for the rows ticked in the grid (since 2026-12-31; before, all expired rows in view); both confirm first. The SIM cards are recharged together with the existing `RechargeSimCardCommand` (expiry = today + 360 days; refused for SIM cards not owned by the company).
3. **Permission:** new `Permissions.Reports.RechargeSimCards`, granted to Admin by the development seed; the buttons are hidden without it.
4. **Chart:** a new component `Pages/TrdBx/Reports/Components/ImpulseTimeline.razor`, drawn after the Impulse Charts page chart; `ImpulseCharts.razor` is unchanged.

## Checks

| Code | Severity | Rule |
|---|---|---|
| `EXPIRED` | Fix | `ExDate` before today. |
| `EXPIRING` | Review | `ExDate` within the next 30 days. |
| `NO-EXPIRY` | Review | The SIM card has no `ExDate`. |
| `NO-SIM` | Review | The unit has no SIM card. |
| `NOT-OWNED` | Note | `IsOwned = false`: cannot be recharged here. |

## Chart

One impulse per expiry date, height = number of SIM cards on a logarithmic scale; red = expired, orange = expiring soon, blue = valid; a Today marker; zoom; click or navigate to select a date, which narrows the grid and the "Recharge all" button to that date. The component loads its own JavaScript module (`wwwroot/js/impulseTimeline.js`) to scroll the selected impulse into view.

Note: `wwwroot/js/impulseChartInterop.js`, used by the Impulse Charts page, is not referenced by any page, so that page's scroll and hover calls fail silently.

## First run (2026-12-23, local database)

992 units: 3 expired (2 rechargeable; one SIM card not owned), 143 expiring within 30 days, 844 valid, 2 without a SIM card; 59 expiry dates.
