# Units vs Wialon report: design

Status: **Implemented** on 2026-12-23. Builds on the Reports feature (`2026-12-22-reports-feature-design.md`).

## Goal

Compare local tracking units with live Wialon units and flag mismatches in unit name, serial number, phone and owner customer. Page: `/pages/TrdBx/Reports/UnitsVsWialon`, next to the other reports, with filters, summary, grid and Excel export.

## Decisions (2026-12-23)

1. **Wialon data:** read live, read-only, on every load (the `WialonUnits` snapshot table is not used). Three bulk calls: all units, every user's account, every unit group's members (`IWialonService.ListUnitsAsync`, `ListUserAccountsAsync`, `ListUnitGroupMembersAsync`).
2. **Rows:** active local units (Installed & Active Gprs/Hosting/Active), local units that are not active but active on Wialon, and Wialon units with no local unit.
3. **Owner:** billing account and unit groups, following `WialonTaskExecutor` (SyncAccountAsync, SyncGroupsAsync).

## Matching

A local unit matches the Wialon unit with its stored id (`TrackingUnit.WUnitId`), else the Wialon unit whose unique id equals its serial number (`WIALON-ID` is then flagged).

## Checks

| Code | Severity | Rule |
|---|---|---|
| `NOT-ON-WIALON` | Fix | Active local unit not found on Wialon. |
| `NOT-LOCAL` | Review | Wialon unit with no local unit. |
| `WIALON-INACTIVE` | Fix | Active locally, deactivated on Wialon. |
| `LOCAL-INACTIVE` | Review | Not active locally, active on Wialon. |
| `SNO` | Fix | Wialon unique id ≠ local serial number. |
| `NAME` | Review | Wialon name ≠ local name (unit name, else asset code, else asset number, at least 4 characters, as the sync names units). Whitespace differences are ignored. |
| `PHONE` | Fix | Wialon phone ≠ `+218` + the 9-digit local SIM card number (spaces ignored). A Wialon phone with no local SIM card is a mismatch. |
| `OWNER-ACCOUNT` | Fix | Wialon billing account ≠ the account of the parent customer's Wialon user, or that account is unknown. |
| `OWNER-GROUP` | Fix | Not in the parent's main group or the owner's sub group, or in another child's sub group. |
| `WIALON-ID` | Review | Matched by serial number; the stored Wialon id is empty or different. |

## First live run (2026-12-23)

997 Wialon units read; all 992 active local units matched. Fix 8, Review 9, OK 975: NAME 9, PHONE 4, OWNER-ACCOUNT 3 (parent customers without a Wialon user), OWNER-GROUP 1, WIALON-ID 4.

## Notes

- The page warns when Wialon returns far fewer units than there are active local units: the configured token's user may not see all units (the token in `appsettings.json` on 2026-12-23 saw one unit).
- Explicit test `UnitsVsWialonLiveComparison` runs the report against the local database and live Wialon.

## Update from Wialon (added 2026-12-23)

Rows with `NAME` or `WIALON-ID` get an "Update from Wialon" button, and the header an "Update N from Wialon" button for every such row in the current filter; both confirm first and reload the report afterwards.

- They run `UpdateUnitsFromWialonCommand` (`UnitsVsWialon/Commands`), which **pulls** from Wialon: the local `UnitName`, `WUnitId`, `IsOnWialon` and `WStatus` are set from the Wialon unit (found by stored id, else by serial). Nothing is written to Wialon and no service log is created. An empty Wialon name keeps the local name.
- `SyncTrackingUnitCommand` was not used: it goes the other way (writes the local name, phone, device, account and groups to Wialon) and creates a "Sync unit" service log per unit. Decided with the user on 2026-12-23.
- Permission: `Permissions.Reports.SyncTrackingUnits`, granted to Admin by the development seed.
