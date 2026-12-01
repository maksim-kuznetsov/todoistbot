# Specification Quality Checklist: Формат списка задач: компактные строки, приоритет-эмодзи, сортировка по новизне и кнопка в строке

**Purpose**: Validate specification completeness and quality before proceeding to planning
**Created**: 2026-12-01
**Feature**: [spec.md](../spec.md)

## Content Quality

- [x] No implementation details (languages, frameworks, APIs)
- [x] Focused on user value and business needs
- [x] Written for non-technical stakeholders
- [x] All mandatory sections completed

## Requirement Completeness

- [x] No [NEEDS CLARIFICATION] markers remain
- [x] Requirements are testable and unambiguous
- [x] Success criteria are measurable
- [x] Success criteria are technology-agnostic (no implementation details)
- [x] All acceptance scenarios are defined
- [x] Edge cases are identified
- [x] Scope is clearly bounded
- [x] Dependencies and assumptions identified

## Feature Readiness

- [x] All functional requirements have clear acceptance criteria
- [x] User scenarios cover primary flows
- [x] Feature meets measurable outcomes defined in Success Criteria
- [x] No implementation details leak into specification

## Notes

- Все пункты проходят. Открытых маркеров `[NEEDS CLARIFICATION]` нет.
- Решение по действию завершения: кликабельный эмодзи (✅) внутри строки задачи, без видимого текста «Выполнить» и без видимого URL; на планировании выбран механизм Telegram Rich Messages (инлайн `<tg-button>`), устранён прежний caveat про deep-link.
- Решение по позиции приоритета: приоритет-эмодзи стоит перед названием (чтобы не было двух эмодзи рядом).
- Решение по порядку (уточнено у пользователя): «Срок ↑, затем новые» — задачи со сроком выше (по возрастанию срока), задачи без срока — по убыванию даты создания; при равенстве — `P1`→`P4`, затем название; задача без `added_at` — в конце группы.
- Планирование: для «самая новая выше» read-model `TodoistTask` дополняется `AddedAt` (Todoist `added_at`); новых таблиц/миграций нет.
