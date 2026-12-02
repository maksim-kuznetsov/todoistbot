---
description: Запустить open-code-review по текущему изменению и проверить замечания
---

## User Input

```text
$ARGUMENTS
```

Ты **обязан** учесть пользовательский ввод выше, если он не пустой.

## Назначение

Прогнать `ocr review` по реализованному изменению, сохранить отчёт в `reviews/` и проверить каждое замечание по коду. Применять фиксы только если пользователь явно попросил «review and fix».

## Шаги

1. **Определи scope ревью**
   - Прочитай `.specify/feature.json` → `FEATURE_DIR` (например `specs/011-tasks-add-button`).
   - Выполни `git status --short`:
     - есть staged/unstaged/untracked изменения кода → **workspace-режим** (без `--from`);
     - дерево чистое, изменения уже в коммитах → **range-режим** `--from main --to HEAD`;
     - неясно — спроси пользователя, какой таргет ревьюить.
   - Если пользователь передал в `$ARGUMENTS` конкретный ref/commit/PR — используй его.

2. **Собери бизнес-контекст**
   - Прочитай `FEATURE_DIR/spec.md` и `FEATURE_DIR/plan.md`.
   - Сформулируй 1–2 абзаца: что за изменение, зачем, какие границы. Это уйдёт в `--background`.

3. **Прогони ревью** (при больших диффах сначала `ocr review --preview`):
   - workspace:
     ```bash
     ocr review --audience agent -b "<контекст>" --output "reviews/<feature>-ocr-<YYYY-MM-DD>.md"
     ```
   - range (закоммиченная ветка):
     ```bash
     ocr review --audience agent --from main --to HEAD --analysis --format json -b "<контекст>" --output "reviews/<feature>-ocr-<YYYY-MM-DD>.md"
     ```
   - Всегда используй `--audience agent` и `--output` (не пайп в `tail`/`head` — иначе теряются замечания из начала отчёта).

4. **Проверь замечания**
   - Прочитай отчёт из файла целиком.
   - Каждое замечание OCR — это claim. Воспроизведи или опровергни его по коду; при регрессии сравни с базой (`git --no-pager show main:<path>`).
   - Итог раздели на две группы, сохраняя порядок и severity OCR:
     - **Reproduced** — триггер, что проверил, что наблюдал;
     - **Uncertain** — что проверял, почему не разрешилось, какие данные нужны.
   - Покажи охват ревью (`review_status` / `manifest.coverage`), если он есть в отчёте.

5. **Фиксы** — только по явному запросу пользователя («review and fix»). Тогда правь подтверждённые проблемы уровня Critical/High/Medium и не коммить без подтверждения.
