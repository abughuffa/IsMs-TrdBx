"""Build the 'Installed & Active units: last subscription' Excel report.

Usage: python build_report.py last_subscriptions.csv output.xlsx YYYY-MM-DD
The CSV comes from export.sql (see run.sh). Needs openpyxl.
"""
import csv, re, sys
from collections import Counter
from datetime import date
from openpyxl import Workbook
from openpyxl.styles import Font, PatternFill, Alignment, Border, Side
from openpyxl.utils import get_column_letter
from openpyxl.worksheet.table import Table, TableStyleInfo

SRC, OUT = sys.argv[1], sys.argv[2]
TODAY = date.fromisoformat(sys.argv[3])
YEAR_END = date(TODAY.year, 12, 31)
D = lambda s: date.fromisoformat(s) if s else None

TASKS = {1: "Check", 2: "Install New unit", 3: "ReInstall Used unit", 4: "Recover Installed unit",
         5: "Transfer Installed unit", 6: "Replace Installed unit", 7: "Install SimCard", 8: "Recover SimCard",
         9: "Replace SimCard", 10: "Activate Subscription", 11: "Activate for GPRS", 12: "Activate for Hosting",
         13: "Deactivate Subscription", 14: "Renew Subscription", 15: "UploadedData from TrdBx",
         16: "Status Update", 17: "Sync unit with Wialon", 18: "Reassign unit owner"}

# code: (severity 0 note / 1 review / 2 fix, meaning, recommendation)
ISSUES = {
    "EXPIRED":      (2, "Subscription expired before the report date while the unit is Installed & Active", "Renew the subscription, or deactivate the unit."),
    "OVERLAP":      (2, "Last subscription overlaps another subscription of the same unit", "Move the start date to the end of the previous period."),
    "DESC-DATE":    (2, "Dates in the subscription description differ from SsDate/SeDate", "Rewrite the description with the real start and end dates."),
    "TASK-LINK":    (2, "Data-upload subscription linked to a non-upload service log", "Relink to a data-upload (task 15) log, or restore the original subscription."),
    "CUST-OTHER":   (2, "Service log belongs to a customer of another group", "Move the service log to the unit's customer."),
    "LATER-LOGS":   (1, "Later service logs for this unit have no subscription", "Check whether those events should split or close the period."),
    "GAP":          (1, "Gap without subscription before the last period", "Confirm the gap is intended, or upload/bill the missing period."),
    "NOT-BILLED":   (1, "Fee-bearing subscription not billed and not invoiced", "Include it in the next invoice."),
    "CUST-GROUP":   (1, "Service log under another customer of the same group", "Align it if child customers are invoiced separately."),
    "SAME-DAY":     (0, "Starts on the day the previous period ends (older uploads start the next day)", "Agree one start-date convention."),
    "CUST-UNAVAIL": (0, "Customer is marked not available", "Confirm the unit should stay active under this customer."),
    "NO-NAME":      (0, "Unit name is empty", "Fill in the unit name."),
}

def desc_dates(text):
    s = e = None
    m = re.search(r"من \((\d{2})-(\d{2})-(\d{4})\)", text)
    if m: s = date(int(m[3]), int(m[2]), int(m[1]))
    else:
        m = re.search(r"من (?:التاريخ )?(\d{1,2})/(\d{1,2})/(\d{4})", text)
        if m: s = date(int(m[3]), int(m[1]), int(m[2]))
    m = re.search(r"حتى \((\d{2})-(\d{2})-(\d{4})\)", text)
    if m: e = date(int(m[3]), int(m[2]), int(m[1]))
    else:
        m = re.search(r"حتى (?:التاريخ )?(\d{1,2})/(\d{1,2})/(\d{4})", text)
        if m: e = date(int(m[3]), int(m[1]), int(m[2]))
    return s, e

data = []
for r in csv.DictReader(open(SRC, encoding="utf-8")):
    ss, se, prev = D(r["SsDate"]), D(r["SeDate"]), D(r["prev_end"])
    task = int(r["ServiceTask"]); fees = float(r["DailyFees"])
    billed = r["IsBilled"] == "t"; invoiced = r["invoiced"] == "t"
    codes, notes = [], []

    if se < TODAY:
        codes.append("EXPIRED"); notes.append(f"Expired on {se} ({(TODAY - se).days} days ago).")
    ov = int(r["max_overlap"]) if r["max_overlap"] else 0
    if ov > 0:
        codes.append("OVERLAP")
        notes.append(f"Overlaps another subscription by {ov} days" + (f" (previous ends {prev})." if prev and prev > ss else "."))
    elif prev and prev == ss:
        codes.append("SAME-DAY")
    if prev and (ss - prev).days > 1:
        codes.append("GAP"); notes.append(f"No subscription from {prev} to {ss} ({(ss - prev).days - 1} days).")
    ds, de = desc_dates(r["sub_desc"])
    bad = []
    if ds and ds != ss: bad.append(f"start {ds} vs SsDate {ss}")
    if de and de != se: bad.append(f"end {de} vs SeDate {se}")
    if bad:
        codes.append("DESC-DATE"); notes.append("Description " + ", ".join(bad) + ".")
    if r["sub_desc"].startswith("رفع بيانات") and task != 15:
        codes.append("TASK-LINK"); notes.append(f"Linked to a '{TASKS.get(task, task)}' log ({r['ServiceNo']}).")
    if int(r["sl_cust"]) != int(r["child_id"]):
        same = r["sl_group"] and int(r["sl_group"]) == int(r["parent_id"])
        codes.append("CUST-GROUP" if same else "CUST-OTHER")
        notes.append(f"Service log under customer {r['sl_cust']}, unit under {r['child_id']}.")
    if r["later_logs"]:
        items = []
        for it in r["later_logs"].split("; "):
            no, t, d = it.split(" ")
            items.append(f"{no} {TASKS.get(int(t), t)} {d}")
        codes.append("LATER-LOGS"); notes.append("Later logs without subscription: " + "; ".join(items) + ".")
    if fees > 0 and not billed and not invoiced:
        codes.append("NOT-BILLED"); notes.append(f"{fees:.3f}/day, not billed.")
    if int(r["subs_on_log"]) > 1:
        notes.append(f"Service log {r['ServiceNo']} carries {r['subs_on_log']} subscriptions.")
    if r["cust_avail"] != "t": codes.append("CUST-UNAVAIL"); notes.append("Customer not available.")
    if not r["UnitName"].strip(): codes.append("NO-NAME")

    if se < TODAY: state = "Expired"
    elif se <= YEAR_END: state = f"Ends by {YEAR_END}"
    else: state = f"Runs into {YEAR_END.year + 1}+"

    sev = max([ISSUES[c][0] for c in codes], default=0)
    recs = [ISSUES[c][2] for c in codes if ISSUES[c][0] > 0]
    if TODAY <= se <= YEAR_END: recs.append(f"Renew for {YEAR_END.year + 1} from {date(YEAR_END.year + 1, 1, 1)}.")
    elif se > YEAR_END: recs.append(f"Next renewal due {se}.")
    if not notes and fees == 0 and billed:
        notes.append("Data upload with zero fees; nothing to invoice for this period.")

    data.append(dict(parent=r["parent"], child=r["child"], sno=r["SNo"], uname=r["UnitName"].strip(),
        sl_id=int(r["sl_id"]), sl_desc=r["sl_desc"], sub_id=int(r["sub_id"]), sub_desc=r["sub_desc"],
        ss=ss, se=se, billed="Yes" if billed else "No", sno_log=r["ServiceNo"], task=TASKS.get(task, str(task)),
        fees=fees, invoiced="Yes" if invoiced else "No", state=state, status=["OK", "Review", "Fix"][sev],
        issues=", ".join(codes), notes=" ".join(notes), recs=" ".join(dict.fromkeys(recs))))

sev_order = {"Fix": 0, "Review": 1, "OK": 2}
data.sort(key=lambda d: (d["parent"], d["child"], sev_order[d["status"]], d["sno"]))
STATES = ["Expired", f"Ends by {YEAR_END}", f"Runs into {YEAR_END.year + 1}+"]

# ---------- styles ----------
F = "Arial"
hdr_font = Font(name=F, bold=True, color="FFFFFF", size=10); hdr_fill = PatternFill("solid", fgColor="1F4E78")
body = Font(name=F, size=10); bold = Font(name=F, size=10, bold=True); title = Font(name=F, size=14, bold=True)
small = Font(name=F, size=9, italic=True)
thin = Side(style="thin", color="BFBFBF"); box = Border(top=thin, bottom=thin, left=thin, right=thin)
fills = {"Fix": PatternFill("solid", fgColor="F8CBAD"), "Review": PatternFill("solid", fgColor="FFE699"),
         "OK": PatternFill("solid", fgColor="C6EFCE")}
wrap = Alignment(wrap_text=True, vertical="top")

def header(ws, row, labels):
    for j, h in enumerate(labels, 1):
        c = ws.cell(row=row, column=j, value=h); c.font = hdr_font; c.fill = hdr_fill; c.border = box
        c.alignment = Alignment(horizontal="center", vertical="center", wrap_text=True)

wb = Workbook()
sm = wb.active; sm.title = "Summary"
gs = wb.create_sheet("By Parent")
ws = wb.create_sheet("Last Subscriptions")

# ---------- detail sheet ----------
cols = [("parent", "Parent", 26), ("child", "Child", 30), ("sno", "SNo", 18), ("uname", "UnitName", 32),
        ("sl_id", "ServiceLog Id", 10), ("sl_desc", "ServiceLog Description", 44),
        ("sub_id", "Sub Id", 9), ("sub_desc", "Subscription Description", 44),
        ("ss", "Sub SsDate", 12), ("se", "Sub SeDate", 12), ("billed", "IsBilled", 9),
        ("sno_log", "Service No", 12), ("task", "Service Task", 20), ("fees", "Daily Fees", 10),
        ("invoiced", "Invoiced", 9), ("state", "Sub State", 16), ("status", "Status", 9),
        ("issues", "Issues", 22), ("notes", "Notes", 60), ("recs", "Recommendation", 55)]
COL = {k: get_column_letter(i) for i, (k, _, _) in enumerate(cols, 1)}
header(ws, 1, [c[1] for c in cols])
for i, (_, _, w) in enumerate(cols, 1): ws.column_dimensions[get_column_letter(i)].width = w
for r_i, d in enumerate(data, 2):
    for c_i, (k, _, _) in enumerate(cols, 1):
        c = ws.cell(row=r_i, column=c_i, value=d[k]); c.font = body; c.alignment = wrap; c.border = box
        if k in ("ss", "se"): c.number_format = "yyyy-mm-dd"
        elif k == "fees": c.number_format = "0.000"
        elif k == "sno": c.number_format = "@"
    st = ws[f"{COL['status']}{r_i}"]; st.fill = fills[d["status"]]; st.font = bold
last = len(data) + 1
ws.freeze_panes = "E2"
t = Table(displayName="LastSubs", ref=f"A1:{get_column_letter(len(cols))}{last}")
t.tableStyleInfo = TableStyleInfo(name="TableStyleLight1", showRowStripes=False)
ws.add_table(t)

R = "'Last Subscriptions'"
rng = lambda key: f"{R}!${COL[key]}$2:${COL[key]}${last}"

# ---------- by-parent sheet ----------
header(gs, 1, ["Parent", "Units", "Fix", "Review", "OK"] + STATES)
gs.column_dimensions["A"].width = 44
for j in range(2, 9): gs.column_dimensions[get_column_letter(j)].width = 13
parents = sorted({d["parent"] for d in data})
for i, p in enumerate(parents, 2):
    gs.cell(row=i, column=1, value=p)
    gs.cell(row=i, column=2, value=f"=COUNTIF({rng('parent')},$A{i})")
    for j, v in zip((3, 4, 5), ("Fix", "Review", "OK")):
        gs.cell(row=i, column=j, value=f'=COUNTIFS({rng("parent")},$A{i},{rng("status")},"{v}")')
    for j, v in zip((6, 7, 8), STATES):
        gs.cell(row=i, column=j, value=f'=COUNTIFS({rng("parent")},$A{i},{rng("state")},"{v}")')
    for j in range(1, 9): gs.cell(row=i, column=j).font = body
tot = len(parents) + 2
gs.cell(row=tot, column=1, value="Total").font = bold
for j in range(2, 9):
    L = get_column_letter(j)
    gs.cell(row=tot, column=j, value=f"=SUM({L}2:{L}{tot-1})").font = bold
gs.freeze_panes = "B2"

# ---------- summary ----------
for col, w in zip("ABCDE", (18, 62, 10, 10, 58)): sm.column_dimensions[col].width = w
sm["A1"] = "Installed & Active units: last subscription, all customers"; sm["A1"].font = title
sm["A2"] = f"Scope: every TrackingUnit with UStatus = Installed & Active (4), all customers. Source: local TrdBxDbase, report date {TODAY}."
sm["A3"] = "Last subscription = latest SeDate, then SsDate, then id. IsBilled = service log's IsBilled flag; Invoiced = subscription is on an invoice item."
sm["A2"].font = small; sm["A3"].font = small

row = 5
sm.cell(row=row, column=1, value="Key figures").font = bold
figs = [("Units", f"=COUNTA({rng('sno')})"),
        ("Fix", f'=COUNTIF({rng("status")},"Fix")'), ("Review", f'=COUNTIF({rng("status")},"Review")'),
        ("OK", f'=COUNTIF({rng("status")},"OK")')] + \
       [(s, f'=COUNTIF({rng("state")},"{s}")') for s in STATES] + \
       [("IsBilled = Yes", f'=COUNTIF({rng("billed")},"Yes")'), ("IsBilled = No", f'=COUNTIF({rng("billed")},"No")'),
        ("On an invoice", f'=COUNTIF({rng("invoiced")},"Yes")'), ("Zero daily fees", f'=COUNTIF({rng("fees")},0)')]
for label, f in figs:
    row += 1
    sm.cell(row=row, column=1, value=label).font = body
    sm.cell(row=row, column=3, value=f).font = bold

row += 2
sm.cell(row=row, column=1, value="Issues and recommendations").font = bold
row += 1
header(sm, row, ["Code", "Meaning", "Units", "Severity", "Recommendation"])
for code, (sv, meaning, rec) in ISSUES.items():
    row += 1
    for j, v in enumerate([code, meaning, f'=COUNTIF({rng("issues")},"*{code}*")', ["Note", "Review", "Fix"][sv], rec], 1):
        c = sm.cell(row=row, column=j, value=v); c.font = body; c.alignment = wrap; c.border = box
    if sv: sm.cell(row=row, column=4).fill = fills[["OK", "Review", "Fix"][sv]]

row += 2
sm.cell(row=row, column=1, value="Status legend").font = bold
for st, txt in (("Fix", "Data error or overdue action"), ("Review", "Needs a business decision or check"), ("OK", "No issue found; notes only")):
    row += 1
    c = sm.cell(row=row, column=1, value=st); c.font = bold; c.fill = fills[st]
    sm.cell(row=row, column=2, value=txt).font = body
row += 2
sm.cell(row=row, column=1, value="Limits").font = bold
for txt in ("LATER-LOGS matches service logs whose description contains the unit's SNo in brackets, dated after the last subscription started (tasks 3, 4, 5, 6, 13, 18).",
            "DESC-DATE reads dates written as (dd-mm-yyyy) or m/d/yyyy; other description formats are not checked."):
    row += 1
    sm.cell(row=row, column=1, value=txt).font = small

wb.save(OUT)
print(len(data), Counter(d["status"] for d in data), Counter(d["state"] for d in data))
print(Counter(c for d in data for c in d["issues"].split(", ") if c))
