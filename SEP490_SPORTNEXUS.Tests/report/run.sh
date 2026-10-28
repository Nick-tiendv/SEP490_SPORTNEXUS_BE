#!/bin/bash
# Chạy toàn bộ unit test rồi sinh lại file Excel Report 5 (results/Report5_Unit Test.xlsx)
# ./report/run.sh [filter]   (chạy từ thư mục SEP490_SPORTNEXUS.Tests)
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
TESTS="$HERE/.."
OUT="$TESTS/TestResults/report"
B="$TESTS/.."
rm -rf "$OUT"; mkdir -p "$OUT"
export UT_META="$OUT/meta.json"
F=()
[ -n "$1" ] && F=(--filter "$1")
(cd "$TESTS" && dotnet test "${F[@]}" --logger "trx;LogFileName=results.trx" --results-directory "$OUT") | grep -E 'error|Passed!|Failed!|^\s+Failed ' || true
export PYTHONIOENCODING=utf-8
python "$HERE/coverage.py" "$B/SEP490_SPORTNEXUS.Services/IServices" "$B/SEP490_SPORTNEXUS.Services/Implementations" "$OUT/meta.json" "$B/SEP490_SPORTNEXUS_BE/Hubs" | head -1
python "$HERE/build_unit_xls.py" "$HERE/template.xlsx" "$OUT/meta.json" "$OUT/results.trx" "$OUT/Report5_Unit Test.xlsx" "$B/SEP490_SPORTNEXUS.Services" "$HERE/modules.json"
