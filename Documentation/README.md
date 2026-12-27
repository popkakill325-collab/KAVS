# Документация KAVS

Документы описывают фактическое состояние активной ветки и отдельно сохраняют исторические решения. Перед изменением системы сверяйте документ с кодом и текущим commit SHA.

## Текущая архитектура

- [Обзор проекта](KAVS_PROJECT_OVERVIEW.md) — подтверждённая реализация и намеренно отсутствующие игровые системы.
- [Структура репозитория](PROJECT_STRUCTURE.md) — каталоги, ownership, Unity metadata и правила изменений.
- [Границы ассетов и систем](ASSET_AND_SYSTEM_BOUNDARIES.md) — проектный код, vendor assets, инструменты и тесты.
- [KCC: архитектура и интеграция](Character/KCC_ARCHITECTURE.md) — оставленное ядро Kinematic Character Controller и требования к будущей интеграции.
- [Единый мир](World/UNIFIED_WORLD.md) — Terrain backend, чанки и материалы.
- [Вода](World/KAVS_WATER.md) — KAVS water integration и ShoreLine.

## Технические спецификации

- [Terrain materials](Terrain/TERRAIN_MATERIALS.md) — Albedo, runtime layer order, Unity materials и Material Maker graphs.
- [План оптимизации](Performance/OPTIMIZATION_PLAN.md) — frame-time budget, измерения и технические приоритеты.

## Аудиты и контрольные точки

- [Аудит очистки персонажа и KCC baseline, 27 Dec 2026](AUDIT_PLAYER_REMOVAL_KCC_2026-12-27.md) — текущая контрольная точка, изменения, найденные остатки и следующие шаги.
- Контрольная ветка: `checkpoint/kcc-work-clean-2026-12-27`, commit `05c92c1aaa459322f9eb3041fb70272129ababb6`.
- Рабочая ветка аудита: `active/KCC-WORK`.

Исторические аудиты не являются гарантией состояния текущей ветки:
- [Baseline audit, 18 Dec 2026](BASELINE_AUDIT_2026-12-18.md).
- [Optimization audit, 20 Dec 2026](OPTIMIZATION_AUDIT_2026-12-20.md).
- [Исторический аудит player-physics, 26 Dec 2026](AUDIT_LOG_CURRENT_2026-12-26.md) — относится к другой ветке и не описывает нынешний characterless baseline.

## Художественные и игровые референсы

- [Визуальное направление](REFERENCE_VISUAL_STYLE.md) — наблюдения и возможные способы адаптации.
- [Направления геймплея](REFERENCE_GAMEPLAY_DIRECTION.md) — исследовательские заметки, не утверждённый список задач.
- [Design System](../Design/Stitch/DesignSystem.md) — UI design references.
