#!/usr/bin/env bash
# Полная проверка решения. Логи и результаты тестов складываются в docs/test-results/.
# Нужны .NET SDK 10 и запущенный PostgreSQL (WAREHOUSE_TEST_CONNECTION, по умолчанию 127.0.0.1:5432, postgres/warehouse).
set -uo pipefail
cd "$(dirname "$0")/.."
out=docs/test-results
mkdir -p "$out"
status=0
run() { echo "== $*" | tee -a "$out/summary.log"; "$@" > "$out/$1-$2.log" 2>&1; rc=$?; echo "   exit $rc" | tee -a "$out/summary.log"; [ $rc -ne 0 ] && status=1; }
: > "$out/summary.log"
{ echo "Дата: $(date -Is)"; echo "Коммит: $(git rev-parse HEAD 2>/dev/null || echo нет)"; dotnet --version; } >> "$out/summary.log"
run dotnet restore WarehouseInventory.slnx
run dotnet build WarehouseInventory.slnx --no-restore -warnaserror
run dotnet test WarehouseInventory.slnx --no-build --logger "trx;LogFileName=results.trx" --results-directory "$out"
run dotnet format WarehouseInventory.slnx --verify-no-changes
grep -E "Passed!|Failed!|Пройден|Не пройден" "$out/dotnet-test.log" | tee -a "$out/summary.log"
exit $status
