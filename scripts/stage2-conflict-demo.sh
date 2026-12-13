#!/usr/bin/env bash
# Реальная учебная демонстрация этапа 2: ветка, конфликт, его разрешение и учебный тег.
# Запускать в чистом рабочем дереве на ветке main. Результат — настоящие коммиты для stage_02.md.
set -euo pipefail
cd "$(dirname "$0")/.."
git diff --quiet || { echo "Сначала закоммитьте изменения"; exit 1; }
base=$(git rev-parse --abbrev-ref HEAD)
git checkout -b training/conflict-demo
echo "Учебная строка: версия из ветки training/conflict-demo" > docs/conflict-demo.md
git add docs/conflict-demo.md && git commit -m "docs: учебный конфликт — версия ветки"
git checkout "$base"
echo "Учебная строка: версия из $base" > docs/conflict-demo.md
git add docs/conflict-demo.md && git commit -m "docs: учебный конфликт — версия $base"
set +e; git merge --no-ff training/conflict-demo -m "merge: учебный конфликт"; set -e
echo "--- Конфликт (ожидаемо):"; git diff --name-only --diff-filter=U
printf '# Учебный конфликт\n\nОбе версии объединены вручную:\n- версия из %s\n- версия из training/conflict-demo\n' "$base" > docs/conflict-demo.md
git add docs/conflict-demo.md
git commit -m "merge: разрешение учебного конфликта в docs/conflict-demo.md"
git tag -a v0.2-stage2-training -m "Учебный тег этапа 2"
git log --graph --oneline -n 6
echo "Готово. Отправьте: git push origin $base training/conflict-demo --tags"
