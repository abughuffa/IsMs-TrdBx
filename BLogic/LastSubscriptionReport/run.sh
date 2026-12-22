#!/usr/bin/env bash
# Regenerate BLogic/AllCustomers-ActiveUnits-LastSubscription.xlsx from the local TrdBxDbase.
# Usage: ./run.sh [report-date YYYY-MM-DD]   (default: today). Needs psql and Python with openpyxl
# (set PYTHON to override the interpreter).
set -euo pipefail
cd "$(dirname "$0")"
PGPASSWORD="${PGPASSWORD:-root}" psql -v ON_ERROR_STOP=1 -h localhost -U postgres -d TrdBxDbase -f export.sql
"${PYTHON:-python3}" build_report.py last_subscriptions.csv ../AllCustomers-ActiveUnits-LastSubscription.xlsx "${1:-$(date +%F)}"
