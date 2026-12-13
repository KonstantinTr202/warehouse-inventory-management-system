#!/usr/bin/env bash
# Собирает реальные доказательства по Git для этапов 2–5 в docs/git-evidence.md.
# Запускать в клоне репозитория после пуша исправлений.
set -euo pipefail
cd "$(dirname "$0")/.."
out=docs/git-evidence.md
{
  echo "# Доказательства по Git (сгенерировано $(date -Is))"
  echo
  echo "## Текущий коммит"; echo '```'; git log -1 --format='%H %an %ad %s'; echo '```'
  echo "## Ветки"; echo '```'; git branch -a; echo '```'
  echo "## Теги"; echo '```'; git tag -n; echo '```'
  echo "## Граф истории (последние 60 коммитов)"; echo '```'; git log --graph --oneline --decorate --all -n 60; echo '```'
  echo "## Слияния"; echo '```'; git log --merges --oneline -n 30; echo '```'
  echo "## Коммиты по issues #12–#21"; echo '```'; git log --oneline --grep='#1[2-9]\|#2[01]' || true; echo '```'
  echo "## git status"; echo '```'; git status --short --branch; echo '```'
} > "$out"
echo "Записано в $out"
