# Документация KAVS

Документы описывают фактическое интегрированное состояние проекта и отдельно сохраняют исторические решения. Перед изменением системы сверяйте документ с кодом и текущим commit SHA.

## Текущая архитектура

- [Обзор проекта](KAVS_PROJECT_OVERVIEW.md) — подтверждённая реализация и намеренно отсутствующие игровые системы.
- [Структура репозитория](PROJECT_STRUCTURE.md) — каталоги, ownership, Unity metadata и правила изменений.
- [Границы ассетов и систем](ASSET_AND_SYSTEM_BOUNDARIES.md) — проектный код, vendor assets, инструменты и тесты.
- [KCC: архитектура и интеграция](Character/KCC_ARCHITECTURE.md) — runtime player, движение, вода, input ownership и статус проверок.
- [Единый мир](World/UNIFIED_WORLD.md) — Terrain backend, чанки и материалы.
- [Watercolor Lighting Setup](World/WATERCOLOR_LIGHTING_SETUP.md) — skybox, линейный туман, Directional Light, Bloom/ACES и отдельная задача по теням на деревьях.
- [Вода](World/KAVS_WATER.md) — KAVS water integration и ShoreLine.

- [Point Grass Renderer](ThirdParty/POINT_GRASS_RENDERER.md) — расположение vendor-пакета, структура, ownership и статус проверки Unity 6.
- [Free Interactive Water - URP](ThirdParty/FREE_INTERACTIVE_WATER_URP.md) — отдельное размещение, URP Render Graph requirements и статус проверки.
- [Wind VFX - URP](ThirdParty/WIND_VFX_URP.md) — отдельный Vefects FX-пакет, Demo и SFX; не связан с Free Interactive Water и не заменяет KAVS wind/foliage runtime.

## Технические спецификации

- [Terrain materials](Terrain/TERRAIN_MATERIALS.md) — Albedo, runtime layer order, Unity materials и Material Maker graphs.
- [План оптимизации](Performance/OPTIMIZATION_PLAN.md) — frame-time budget, измерения и технические приоритеты.

## Аудиты и контрольные точки

- [Terrain Generation Pipeline: аудит и мастер-план, 2 Jan 2027](Terrain/TERRAIN_GENERATION_PIPELINE_AUDIT_AND_MASTER_PLAN_2027-01-02.md) — текущий статический аудит жизненного цикла Terrain Jobs, NativeArray, staging queues, ownership, failure paths и план безопасной проверки/рефакторинга.
- [Аудит основной ветки main, 29 Dec 2026](AUDIT_MAIN_2026-12-29.md) — исторический snapshot Git history, CI, Unity project settings, package lock, Unity metadata и документации на SHA, указанный внутри отчёта.
- [Runtime и repository hygiene audit, 28 Dec 2026](AUDIT_RUNTIME_2026-12-28.md) — предыдущий подробный source audit; исторический снимок, не текущий HEAD.
- [Исторический аудит удаления Starter Assets и KCC baseline, 27 Dec 2026](AUDIT_PLAYER_REMOVAL_KCC_2026-12-27.md) — исходная контрольная точка и последующие уточнения.
- Актуальный HEAD основной ветки всегда проверяйте по GitHub ref `main`; SHA, указанные в исторических аудитах, относятся только к снимку на дату соответствующего документа. Старые имена рабочих и архивных веток из исторических аудитов не являются активными указателями.

Исторические аудиты сохраняют состояние на дату создания и не являются гарантией текущего состояния:
- [Baseline audit, 18 Dec 2026](BASELINE_AUDIT_2026-12-18.md).
- [Optimization audit, 20 Dec 2026](OPTIMIZATION_AUDIT_2026-12-20.md).
- [Performance regression review, 26 Dec 2026](PERFORMANCE_REGRESSION_REVIEW_2026-12-26.md) — историческое сравнение ветки аудита; гипотезы требуют актуального Unity Profiler A/B.
- [Исторический аудит player-physics, 26 Dec 2026](AUDIT_LOG_CURRENT_2026-12-26.md) — относится к предыдущей ветке разработки.

## Художественные и игровые референсы

- [Визуальное направление](REFERENCE_VISUAL_STYLE.md) — наблюдения и возможные способы адаптации.
- [Направления геймплея](REFERENCE_GAMEPLAY_DIRECTION.md) — исследовательские заметки, не утверждённый список задач.
- [Design System](../Design/Stitch/DesignSystem.md) — UI design references.
