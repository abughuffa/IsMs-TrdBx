# Customers vs Wialon report: design

Status: **Implemented** on 2026-12-30. Same structure as the Units vs Wialon report (`2026-12-23-units-vs-wialon-report-design.md`).

## Goal

Compare local customers with their live Wialon user, account and unit group. Page: `/pages/TrdBx/Reports/CustomersVsWialon`, with filters, summary, grid, Excel export and "Update from Wialon".

## Data and rows

- **Wialon:** read live, read-only, with three bulk calls (users, resources, unit groups) through `IWialonService.ListItemsAsync`.
- **Rows:** available customers, customers that are not available but still have a Wialon user, and Wialon users with no local customer. The last are placed under the parent customer whose account they are in, and include staff logins.

## Matching

- A user is found by the stored id (`Customer.WUserId`), else by user name.
- A unit group is found by the stored id (`Customer.WUnitGroupId`), else by its expected name within the parent customer's account.
- An item whose id is stored on one customer is never matched by name to another.
- Names are compared without outer spaces and letter case, as `WialonCustomerProvisioner` does.

## Checks

| Code | Severity | Rule |
|---|---|---|
| `NOT-ON-WIALON` | Fix | Available customer with no user on Wialon. |
| `NOT-LOCAL` | Review | Wialon user with no local customer. |
| `LOCAL-UNAVAILABLE` | Review | Not available locally, but the user still exists. No other check runs on the row. |
| `USER-NAME` | Review | Wialon user name ≠ local user name. |
| `OWNER-ACCOUNT` | Fix | The user has no account, or a child's user is not in its parent's account, or that account is unknown. |
| `ACCOUNT-NAME` | Review | Wialon account name ≠ local account. Checked on the parent only. |
| `NO-GROUP` | Fix | Child customer or Advanced parent without a unit group. A Basic parent needs none. |
| `GROUP-ACCOUNT` | Fix | The unit group is not in the parent customer's account. |
| `GROUP-NAME` | Review | The unit group is not named account + `Gr` (parent) or user name + `Gr` (child). The older convention without the `Co`/`Ac` ending (`AramexCo` → `AramexGr`) is accepted. |
| `WIALON-ID` | Review | User or unit group matched by name; the stored id is empty or not found. |

The workbook counts issues by searching for the code, so no code may contain another one.

## Update from Wialon

Rows with `USER-NAME` or `WIALON-ID` can be updated one by one or all in the current filter. `UpdateCustomersFromWialonCommand` sets `UserName`, `WUserId` and `WUnitGroupId` from Wialon. Nothing is written to Wialon, a stored id is never cleared, and the account name is not copied. Permission: `Permissions.Reports.SyncCustomers`, granted to Admin by the development seed.

## Clear Wialon ids

"Local only" rows that still store a Wialon id can have them cleared one by one or all in the current filter. `ClearCustomerWialonIdsCommand` sets `WUserId` and `WUnitGroupId` to null, after which "Sync to Wialon" accepts the customer again. It reads Wialon again first: a customer whose user is found keeps its ids, and nothing is cleared when Wialon returns far fewer users than there are local customers. Same permission: `Permissions.Reports.SyncCustomers`.

## First live run (2026-12-30)

178 Wialon users read, 200 rows: 116 on both, 22 local only, 62 Wialon only. Fix 28, Review 65, OK 107: `NOT-ON-WIALON` 22, `NOT-LOCAL` 62, `NO-GROUP` 6, `WIALON-ID` 3.

20 of the 22 customers not on Wialon still store an old user id. "Sync to Wialon" refuses a customer with a stored id, so clear their ids first (above).

Not checked: the billing plan of the Wialon account, and access rights (see the Wialon Access Rights page).

The explicit test `CustomersVsWialonLiveComparison` runs the report against the local database and live Wialon.
