# KAVS — аудит основной ветки main, 29 Dec 2026

## Итог и baseline

- Repository: `popkakill325-collab/KAVS`.
- Audited branch: `main`.
- HEAD at audit: `b1549a3f20e5c1a850aba4b8a28e83a268434b3f` — commit message `52`.
- Unity version: `6000.7.0f1`; URP direct dependency: `17.7.0`.
- Последняя runtime-интеграция вошла через PR #17, merge commit `3d8a33237d7d506bbb26b4551dc1f77041418949`.
- Scope: Git history, Unity source/config tree, package manifest/lock, scenes and GUIDs, Unity metadata, documentation links/status, workflow/CI evidence and repository governance.

**Результат:** в текущем `main` не обнаружено новых изменений Unity runtime или project configuration после успешной CI-проверки merge commit. Подтверждённые проблемы этой проверки — устаревшие сведения в документации и отсутствие защиты `main` от прямого push. Документационные несоответствия исправлены этим audit commit. Никакие gameplay/runtime изменения не делались.

## 1. Git history и соответствие проверенному коду

Сравнение Git trees между merge commit `3d8a332` и текущим `main` показало:

- `Assets/`, `Packages/`, `ProjectSettings/` и `Harness/` содержат 1,290 tracked blobs на проверяемом срезе.
- По всем этим областям нет ни одного добавленного, удалённого или изменённого blob относительно merge commit.
- Последующие коммиты затрагивали документацию, внешнюю Godot reference-папку `toon-trees-lite-demo-1.0.3/` и удаление корневого файла `SolarpunkTrees_canopy.patch`. Они не изменяли Unity runtime/assets/config/Harness.

Это позволяет применять CI-результат merge commit к текущему Unity source/config состоянию `main`. Это не доказывает корректность непроверенных Play Mode сценариев.

## 2. Unity build и CI

Успешный [GitHub Actions run 52201872887](https://github.com/popkakill325-collab/KAVS/actions/runs/52201872887) на merge commit завершил успешно:

1. Unity 6000.7.0f1 Linux x86_64 Player build.
2. Проверку и подключение Unity Mathematics module к Harness.
3. Core Terrain algorithm Harness.
4. Terrain streaming integration Harness.
5. ShoreLine water-noise Harness.
6. KAVS water-stamp CPU parity Harness.

Workflow действительно завершил каждый из этих этапов со статусом `success`.

**Границы CI:** Harness использует Unity API stubs. Он не подтверждает реальную TerrainData сериализацию/поведение, Editor UI, Play Mode, MonoBehaviour lifecycle, PhysX, реальное Burst execution, URP rendering, GPU work, воду/траву визуально или FPS. Успешный Player build — подтверждение компиляции и сборки на Linux, не полная игровая приёмка.

## 3. Unity project configuration

- `ProjectSettings/ProjectVersion.txt` совпадает с workflow: Unity `6000.7.0f1`.
- URP package в manifest: `17.7.0`.
- Manifest содержит **46 direct dependencies**; lock содержит **58 package entries**. У всех 46 прямых зависимостей manifest version совпадает с lock version; несовпадений нет.
- Build Settings содержат ровно две включённые сцены: `MainMenu.unity` и `GameWorld.unity`.
- GUID обеих сцен совпадают с `.meta`.
- Serialized Input System action asset GUID `052faaac586de48259a63d0c4782560b` совпадает с `.meta` соответствующего `InputSystem_Actions.inputactions`.
- Graphics Settings reference для URP Global Settings совпадает с GUID его `.meta`.

### Asset metadata

В `Assets/` проверено:

- 573 файловых ассета — все имеют парный `.meta`.
- 102 каталога ассетов — все имеют парный folder `.meta`.
- Нет отсутствующих metadata pairs.
- Нет orphan `.meta` файлов.

Корневой каталог `Assets` сам по себе не обязан иметь `Assets.meta`; остальные Unity asset directories проверены.

## 4. Исходники и статическая база

Текущее дерево содержит 88 project-owned C# файлов в `Assets/Game/`, `Assets/Editor/` и `Harness/`; общее число C#/shader/compute/HLSL source files в репозитории — 148.

Предыдущий подробный runtime/source audit `AUDIT_RUNTIME_2026-12-28.md` проверял Terrain streaming/job ownership, Grass buffer lifecycle, KCC/Water/Audio wiring, tree chopping/pooling, metadata и source hygiene. Поскольку Unity source и Harness trees полностью совпадают с проверенным merge commit, его code-level findings не были изменены последующими коммитами.

Оставшиеся вопросы того аудита по-прежнему открыты и не должны считаться закрытыми только из-за успешного CI:
- полный цикл рубки/разделения/создания stump/logs и возврат pooled tree требует Play Mode;
- WaterInteractor buoyancy/drag и shallow-water audio требуют игровой проверки; отдельное swim locomotion/vertical control не реализовано;
- Grass lifecycle/rendering не имеет собственного полного Harness покрытия;
- производительность требует Unity Profiler/Frame Debugger capture на том же seed, preset и camera path.

## 5. Документация: найденный drift

Обнаружены и исправлены в этом audit commit:

1. `Documentation/README.md` и `KAVS_PROJECT_OVERVIEW.md` указывали merge SHA `3d8a332` как текущий HEAD и ссылались на старые имена рабочих/архивной веток. Текущий HEAD на момент аудита — `b1549a3`; старые branch names в этих документах больше не представлены как действующие.
2. `Documentation/Character/KCC_ARCHITECTURE.md` описывал run `52201872887` как выполняющийся. Он завершился успешно; статус исправлен.
3. `Documentation/PROJECT_STRUCTURE.md` утверждал, что Cinemachine остаётся в manifest. `com.unity.cinemachine` был удалён как неиспользуемый в commit `ec97b3d`; документация исправлена.
4. Исторический `AUDIT_RUNTIME_2026-12-28.md` указывает 47 direct packages. Текущий manifest содержит 46 после удаления Cinemachine. Исторический документ сохранён как snapshot; этот audit является актуальным уточнением.
5. Проверены относительные Markdown-ссылки во всех 17 файлах `Documentation/**/*.md`: неразрешённых внутренних ссылок не найдено.

## 6. ShoreLine Editor log

Сообщение:

`[KAVS Water] ShoreLine is installed on 1 active URP renderer(s).`

выводится через `Debug.Log` после успешного поиска активного URP Renderer и установки ShoreLine feature. Это информационное подтверждение установки, не exception и не compilation error. Исправление для этого сообщения не требуется.

## 7. Repository governance

GitHub сообщает, что `main` сейчас не protected (`protected: false`). Required status checks не enforced. Следовательно, прямой push может обновить `main` без обязательного прохождения Unity/Harness validation.

Это не дефект игрового кода, но существенный риск управления репозиторием. Рекомендуется включить branch protection/ruleset и сделать `KAVS Unity and Harness Validation` required check. Настройки защиты в рамках этого аудита не менялись.

## 8. Что этот аудит не утверждает

Не выполнялись Unity Editor GUI, Play Mode, визуальное сравнение материалов/деревьев/воды, PhysX сценарии, реальное Burst/GPU profiling и performance capture. Также не проводился полноценный тест на Windows Editor и целевой пользовательской конфигурации.

Поэтому корректный статус: **Unity Linux Player build + все четыре Harness job прошли на том же Unity source/config tree, который сейчас в main; редакторская и игровая приёмка остаётся отдельным обязательным этапом.**
