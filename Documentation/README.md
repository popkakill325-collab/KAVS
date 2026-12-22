# Документация KAVS

Документы разделены по назначению. Текущая реализация описывается исходным кодом; dated audits сохраняют результаты конкретных исторических проверок и не являются гарантией состояния сегодняшнего HEAD.

## Текущая структура и архитектура

- [Обзор проекта](KAVS_PROJECT_OVERVIEW.md) — игровое направление и снимок подтверждённой реализации.
- [Структура репозитория](PROJECT_STRUCTURE.md) — каталоги, ownership, Unity metadata и правила изменений.
- [Границы ассетов и систем](ASSET_AND_SYSTEM_BOUNDARIES.md) — KAVS runtime, vendor assets, tools и тесты.
- [Единый мир](World/UNIFIED_WORLD.md) — устройство генерации и Terrain.
- [Вода](World/KAVS_WATER.md) — KAVS water integration и ShoreLine.

## Технические спецификации

- [Terrain materials](Terrain/TERRAIN_MATERIALS.md) — утверждённые Albedo, runtime layer order, Unity materials и Material Maker graphs.
- [План оптимизации](Performance/OPTIMIZATION_PLAN.md) — измерения, frame-time budget и технические приоритеты.

## Художественные и игровые референсы

- [Визуальное направление](REFERENCE_VISUAL_STYLE.md) — визуальные наблюдения и возможные способы адаптации.
- [Направления геймплея](REFERENCE_GAMEPLAY_DIRECTION.md) — исследовательские заметки, не утверждённый список задач.
- [Design System](../Design/Stitch/DesignSystem.md) — UI design references.

## Исторические аудиты

- [Baseline audit, 18 Dec 2026](BASELINE_AUDIT_2026-12-18.md).
- [Optimization audit, 20 Dec 2026](OPTIMIZATION_AUDIT_2026-12-20.md).

Исторические аудиты не переписываются задним числом. Перед техническим решением сверяйте выводы с текущими файлами и HEAD.
