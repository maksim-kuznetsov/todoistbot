# Specification Quality Checklist: Строка задачи — чекбокс вместо эмодзи, приоритет жирным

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
- Решение по приоритету (уточнено у пользователя): убрать эмодзи, `P1`/`P2` — жирным, `P3`/`P4` — обычным текстом.
- Решение по действию (уточнено у пользователя): чекбокс `⬜` вместо эмодзи `✅`; завершённая задача остаётся в списке как `☑️` и возвращается нажатием (`reopen`).
- Решение по нумерации (уточнено у пользователя): номер строки не выводится.
- Планирование: жирный вводится нейтральным инлайном `TelegramRichBold` (HTML `<b>` в Bot-слое); возврат — `POST /api/v1/tasks/{id}/reopen`; новых таблиц/миграций/команд нет.
