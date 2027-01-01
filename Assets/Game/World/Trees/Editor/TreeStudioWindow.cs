using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace KAVS.World.Trees.Editor
{
    /// <summary>
    /// The single editor surface for designing, cataloguing, selecting, baking and inspecting runtime trees.
    /// </summary>
    public class TreeStudioWindow : EditorWindow
    {
        private enum View { Lod0, Lod1, Lod2, Impostor }
        private enum Compare { Single, FourSeeds, AllSpecies, AllLods }
        private enum Workspace { Preview, Library, ActiveSet, Runtime }

        [Serializable]
        private sealed class LibraryEntry
        {
            public string id;
            public TreeSettings settings;
            public string title;
            public string description;
            public string category;
            public List<string> tags = new List<string>();
            public List<string> collectionIds = new List<string>();
            public bool favorite;
            public string modelAssetPath;
            public string modelAssetGuid;
            public long createdUtcTicks;
            public long updatedUtcTicks;
        }

        [Serializable]
        private sealed class LibraryCollection
        {
            public string id;
            public string name;
        }

        [Serializable]
        private sealed class LibraryFile
        {
            public int version = 5;
            public List<LibraryEntry> entries = new List<LibraryEntry>();
            public List<LibraryCollection> collections = new List<LibraryCollection>();
            public List<string> activeIds = new List<string>();
            public int activeSpeciesMask = TreeKit.FullSpeciesMask;
        }

        [SerializeField] private TreeKit stagedKit;

        private sealed class PreviewItem
        {
            public Mesh mesh;
            public Material material;
            public string label;
            public float height, width;
        }


        private const float LibraryInspectorWidth = 340f;
        private const string LanguagePreferenceKey = "KAVS.TreeStudio.Language";
        private enum UiLanguage { Russian = 0, English = 1 }
        private static UiLanguage CurrentLanguage =>
            (UiLanguage)Mathf.Clamp(EditorPrefs.GetInt(LanguagePreferenceKey, (int)UiLanguage.Russian), 0, 1);
        private static bool IsRussian => CurrentLanguage == UiLanguage.Russian;

        private static readonly Dictionary<string, string> RussianTranslations =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "Tree Studio", "Студия деревьев" },
                { "KAVS  /  TREE STUDIO", "KAVS  /  СТУДИЯ ДЕРЕВЬЕВ" },
                { "Preview", "Просмотр" },
                { "Library", "Библиотека" },
                { "Active Set", "Активный набор" },
                { "Runtime & Cleanup", "Состояние и очистка" },
                { "PLAY MODE · LIVE RUNTIME", "РЕЖИМ ИГРЫ · ЗАГРУЖЕННЫЙ НАБОР" },
                { "EDIT MODE · NEXT PLAY MODE", "РЕЖИМ РЕДАКТОРА · СЛЕДУЮЩИЙ ЗАПУСК" },
                { "One pipeline for tree variants, the active world set, baking, runtime verification and safe cleanup.", "Единый процесс: варианты деревьев, активный набор мира, сборка, проверка загруженных данных и безопасная очистка." },
                { "INTEGRATION GUIDE", "РУКОВОДСТВО ПО НАСТРОЙКЕ" },
                { "Build", "Сборка" },
                { "Runtime", "В игре" },
                { "Cleanup", "Очистка" },
                { "Collect tree variants in one project library. Saving a variant creates both a reusable preset and a standalone prefab; Bake creates the runtime kit.", "Собирайте варианты в общей библиотеке. Сохранение создаёт и пресет, и отдельный prefab; Bake формирует игровой набор." },
                { "Choose one canonical variant per regular species and two Palm variants; enable or exclude complete species from world placement.", "Назначьте по одному основному варианту обычным породам и два варианта пальмы; ненужные породы можно отключить в генерации мира." },
                { "Bake the selected set into an isolated generation. The world import remains unchanged until the separate import action.", "Соберите выбранный набор отдельно. Игровой импорт не изменится до отдельной команды импорта." },
                { "In Play Mode, inspect the exact TreeKit captured by each InfiniteTerrain during Setup. Edit Mode only shows the next run.", "В режиме игры отображается именно тот TreeKit, который каждый InfiniteTerrain получил при Setup. В редакторе показан набор для следующего запуска." },
                { "Audit old generated tree assets. Only files with no external asset dependencies can be deleted.", "Проверьте старые сгенерированные ассеты деревьев. Удалять можно только файлы, на которые нет внешних ссылок." },
                { "Open library", "Открыть библиотеку" },
                { "Configure Active Set", "Настроить активный набор" },
                { "Build Active Set", "Собрать активный набор" },
                { "Inspect live runtime", "Проверить загруженный набор" },
                { "Open runtime monitor", "Открыть монитор игры" },
                { "Analyze old assets", "Проверить старые ассеты" },
                { "Next step  →", "Следующий шаг  →" },
                { "Tree designer", "Конструктор деревьев" },
                { "Changes here are non-destructive preview settings. Save a design to the Library before assigning it to the runtime Active Set.", "Изменения здесь влияют только на предпросмотр. Сначала сохраните вариант в библиотеку, затем назначьте его активному игровому набору." },
                { "Species", "Вид дерева" },
                { "Oak", "Дуб" },
                { "Birch", "Берёза" },
                { "Pine", "Сосна" },
                { "Spruce", "Ель" },
                { "Acacia", "Акация" },
                { "Sakura", "Сакура" },
                { "Palm", "Пальма" },
                { "All species", "Все виды" },
                { "Seed", "Сид" },
                { "Seed ", "Сид " },
                { "seed", "сид" },
                { "Random seed", "Случайный сид" },
                { "Height", "Высота" },
                { "Crown width", "Ширина кроны" },
                { "Trunk", "Ствол" },
                { "Density", "Плотность листвы" },
                { "Leaf size", "Размер листьев" },
                { "Asymmetry", "Асимметрия" },
                { "Gnarliness", "Извилистость ствола" },
                { "Colour variation", "Вариативность окраски" },
                { "Colorway", "Цветовая схема" },
                { "Leaf tint", "Оттенок листвы" },
                { "Bark tint", "Оттенок коры" },
                { "Compare", "Сравнение" },
                { "Representation", "Представление" },
                { "Lod0", "LOD 0" },
                { "Lod1", "LOD 1" },
                { "Lod2", "LOD 2" },
                { "Impostor", "Импостор" },
                { "Single", "Один вариант" },
                { "FourSeeds", "Четыре сида" },
                { "AllSpecies", "Все виды" },
                { "AllLods", "Все уровни LOD" },

                { "Autumn", "Осенняя" },
                { "Red", "Красная" },
                { "White", "Белая" },
                { "Lilac", "Сиреневая" },
                { "Teal", "Бирюзовая" },
                { "ACTIVE", "АКТИВЕН" },
                { "Save design as new Library variant", "Сохранить дизайн как новый вариант библиотеки" },
                { "Update selected Library variant", "Обновить выбранный вариант библиотеки" },
                { "The preview species differs from the selected entry. Save it as a new variant or select a Library entry of the same species to update.", "Вид дерева в предпросмотре отличается от выбранной записи. Сохраните его как новый вариант или выберите запись того же вида для обновления." },
                { "Under canopy", "Под кроной" },
                { "Reset view", "Сбросить вид" },
                { "Camera elevation", "Угол камеры" },
                { "Variant Library", "Библиотека вариантов" },
                { "Search", "Поиск" },
                { "Assignment", "Назначение" },
                { "All variants", "Все варианты" },
                { "In Active Set", "В активном наборе" },
                { "Library only", "Только в библиотеке" },
                { "＋  Save current preview design to Library", "＋  Сохранить текущий дизайн в библиотеку" },
                { "No variants match this search. Change the filter or save the current preview design.", "По этому запросу вариантов нет. Измените фильтр или сохраните текущий дизайн." },
                { "Selected variant", "Выбранный вариант" },
                { "Library ID", "ID записи" },
                { "Remove from Library", "Удалить из библиотеки" },
                { "Saved model", "Сохранённая модель" },
                { "This Library entry is a procedural preset. Build a standalone prefab to save its model and LOD assets in the project.", "Эта запись библиотеки является процедурным пресетом. Создайте отдельный prefab, чтобы сохранить модель и LOD-ассеты в проекте." },
                { "Create model from preset", "Создать модель из пресета" },
                { "Rebuild model", "Пересобрать модель" },
                { "Delete model asset", "Удалить модель" },
                { "Delete saved model?", "Удалить сохранённую модель?" },
                { "Delete the standalone prefab and all generated LOD/material assets for this variant? External references are checked first.", "Удалить отдельный prefab и все созданные для него LOD/материалы? Перед удалением будут проверены внешние ссылки." },
                { "Delete model", "Удалить модель" },
                { "Library save failed. The model asset was not deleted.", "Не удалось сохранить библиотеку. Модель не удалена." },
                { "Library save failed. The preset and its model reference were restored.", "Не удалось сохранить библиотеку. Пресет и ссылка на модель восстановлены." },
                { "Preset removed from Library.", "Пресет удалён из библиотеки." },
                { "Preset removed from Library. The model was kept because it is referenced by another asset.", "Пресет удалён. Модель сохранена, поскольку на неё ссылается другой ассет." },
                { "Saved prefab", "Сохранённый prefab" },
                { "No model asset has been generated for this variant yet.", "Для этого варианта ещё не создан модельный ассет." },
                { "Model asset saved.", "Модельный ассет сохранён." },
                { "Model asset deleted.", "Модельный ассет удалён." },
                { "Model asset could not be saved: ", "Не удалось сохранить модельный ассет: " },
                { "The preset was removed, but its model is still referenced and was kept: ", "Пресет удалён, но модель используется внешними ассетами и сохранена: " },
                { "Build selection", "Состав сборки" },
                { "Build input is the same eight-slot selection as Active Set. Choose each source variant here or in Active Set; both views stay synchronized.", "Сборка использует те же восемь слотов, что и Active Set. Выбирайте исходные варианты здесь или в Active Set — оба раздела синхронизированы." },
                { "Build slot ", "Слот сборки " },
                { "Build selection saved.", "Состав сборки сохранён." },
                { "Build will bake these eight selected source variants.", "Сборка создаст модели из этих восьми выбранных исходных вариантов." },
                { "Preset and standalone model saved.", "Пресет и отдельная модель сохранены." },
                { "Preset saved; model generation failed: ", "Пресет сохранён; генерация модели завершилась ошибкой: " },
                { "Library could not be saved. No model asset was generated.", "Не удалось сохранить библиотеку. Модельный ассет не создавался." },
                { "Remove this preset and its generated model? Referenced model assets will be preserved.", "Удалить этот пресет и его модель? Модели, используемые другими ассетами, будут сохранены." },
                { "Remove preset", "Удалить пресет" },
                { "Cleanup also checks obsolete standalone Library models. Current Library models and externally referenced assets are protected.", "Очистка также проверяет старые отдельные модели библиотеки. Текущие модели и ассеты с внешними ссылками защищены." },
                { "This variant is assigned to an Active Set slot. Replace that slot before removing it from the Library.", "Этот вариант назначен в активном наборе. Сначала замените его в слоте, затем удаляйте из библиотеки." },
                { "Runtime Active Set", "Активный игровой набор" },
                { "The world generator uses eight stable slots: one for each regular species and two for Palm. Change the selected source variant without duplicating ordinary species.", "Генератор мира использует восемь фиксированных слотов: по одному для обычных пород и два для пальмы. Обычные породы не дублируются." },
                { "Enabled in world", "Появляется в мире" },
                { "This species has no library entries.", "Для этого вида пока нет вариантов в библиотеке." },
                { "Create default variant", "Создать стандартные варианты" },
                { "Slot ", "Слот " },
                { "PREVIEW", "ПРЕДПРОСМОТР" },
                { "Using ", "Используется: " },
                { "Excluded from world placement", "Исключён из генерации мира" },
                { "Build validation", "Проверка перед сборкой" },
                { "BAKE TO ISOLATED GENERATION", "СОБРАТЬ В ИЗОЛИРОВАННУЮ ПАПКУ" },
                { "IMPORT GENERATED KIT INTO WORLD", "ИМПОРТИРОВАТЬ НАБОР В ИГРОВОЙ МИР" },
                { "World import path remains unchanged until explicit import.", "Игровой импорт не меняется до отдельной команды импорта." },
                { "Runtime Tree Kit", "Игровой набор деревьев" },
                { "NEXT PLAY MODE · stable Resources reference", "СЛЕДУЮЩИЙ ЗАПУСК · стабильная ссылка Resources" },
                { "No active Kit.asset exists yet. Configure the Active Set and bake it from Tree Studio.", "Активный Kit.asset ещё не создан. Настройте активный набор и соберите его в Студии деревьев." },
                { "The current Library / Active Set differs from this Kit. Build Active Set before relying on it in the next Play Mode.", "Текущая библиотека или активный набор отличаются от этого Kit. Перед следующим запуском пересоберите активный набор." },
                { "This Kit matches the current Active Set and is the version that the next InfiniteTerrain.Setup() will load.", "Этот Kit соответствует текущему активному набору и будет загружен при следующем InfiniteTerrain.Setup()." },
                { "ACTUALLY LOADED BY INFINITETERRAIN", "ФАКТИЧЕСКИ ЗАГРУЖЕНО INFINITETERRAIN" },
                { "Trees enabled", "Деревья включены" },
                { "Yes", "Да" },
                { "No", "Нет" },
                { "This world has not captured a TreeKit yet, or the runtime resource is missing.", "Этот мир ещё не получил TreeKit либо игровой ресурс отсутствует." },
                { "Active tree chunks", "Активных чанков с деревьями" },
                { "Spawned / batched trees", "Создано / объединено деревьев" },
                { "Pending tree spawns", "Ожидает появления деревьев" },
                { "The running world and/or next-run Kit is behind the current Active Set. Build the Active Set, then stop and start Play Mode to load it.", "Запущенный мир или Kit для следующего запуска отстаёт от активного набора. Пересоберите набор, затем перезапустите Play Mode." },
                { "Live runtime and next Play Mode point to the same build generation.", "Текущая игровая сессия и следующий запуск используют одну сборку." },
                { "Play Mode is active, but no loaded InfiniteTerrain component was found. Runtime load cannot be confirmed yet.", "Play Mode активен, но загруженный компонент InfiniteTerrain не найден. Подтвердить загрузку набора пока нельзя." },
                { "Edit Mode shows what the next Play Mode will load. The live runtime section becomes authoritative only after InfiniteTerrain.Setup() has run in Play Mode.", "Режим редактора показывает, что загрузится при следующем запуске. Фактически загруженный набор подтверждается только после выполнения InfiniteTerrain.Setup() в Play Mode." },
                { "Legacy asset cleanup", "Очистка старых ассетов" },
                { "The audit is restricted to the old KAVS ForestKit folder and obsolete versioned KAVS Tree Kit builds. Other project folders and external reference packages are not scanned for deletion.", "Проверка ограничена старой папкой KAVS ForestKit и устаревшими версиями сборок KAVS Tree Kit. Остальные папки проекта и внешние пакеты не рассматриваются для удаления." },
                { "Analyze obsolete generated assets", "Проверить устаревшие сгенерированные ассеты" },
                { "Obsolete generations", "Устаревшие сборки" },
                { "Safe generations", "Безопасные сборки" },
                { "Protected generations", "Защищённые сборки" },
                { "Select all safe", "Выбрать все безопасные" },
                { "Clear selection", "Снять выделение" },
                { "Review exact files to delete · ", "Проверить список файлов для удаления · " },
                { "assets", "ассетов" },
                { "Delete selected generations (", "Удалить выбранные сборки (" },
                { "Remove obsolete KAVS tree generations?", "Удалить устаревшие сборки деревьев KAVS?" },
                { "The selected generations will be audited again immediately before deletion. A generation is preserved in full if any of its assets has an external reference. The active Kit and protected generations are not deleted.", "Перед удалением выбранные сборки будут проверены повторно. Если хотя бы на один ассет сборки есть внешняя ссылка, вся сборка будет сохранена. Активный Kit и защищённые сборки не удаляются." },
                { "Delete selected", "Удалить выбранное" },
                { "Cancel", "Отмена" },
                { "Removed ", "Удалено " },
                { "assets from selected obsolete generations.", "ассетов из выбранных устаревших сборок." },
                { "Finish and keep remaining generations", "Завершить проверку и сохранить остальные сборки" },
                { "Cleanup review completed. Unselected safe generations were intentionally kept.", "Проверка очистки завершена. Невыбранные безопасные сборки оставлены без изменений." },
                { "Protected generations · kept intact", "Защищённые сборки · сохранены целиком" },
                { "external references", "внешние ссылки" },
                { "Kit asset", "Ассет набора" },
                { "Build ID", "ID сборки" },
                { "Legacy / not yet versioned", "Старый формат / версия не назначена" },
                { "Generated from", "Папка генерации" },
                { "Legacy folder", "Старая папка" },
                { "Source fingerprint", "Отпечаток исходных данных" },
                { "Not recorded", "Не записан" },
                { "Built UTC", "Время сборки (UTC)" },
                { "Unknown", "Неизвестно" },
                { "Variants", "Варианты" },
                { "Missing", "Отсутствует" },
                { "Enabled species", "Включённых видов" },
                { "This Kit uses the legacy 14-entry layout. Build Active Set to create the current 8-entry runtime Kit.", "Этот Kit использует старую схему из 14 записей. Соберите Active Set, чтобы создать актуальный игровой Kit из 8 записей." },
                { "Loaded entries · prefab / LOD / mesh / material references", "Загруженные записи · ссылки на префабы / LOD / меши / материалы" },
                { "Unknown species", "Неизвестный вид" },
                { "ENABLED", "ВКЛЮЧЁН" },
                { "EXCLUDED", "ИСКЛЮЧЁН" },
                { "Prefab reference is missing.", "Ссылка на префаб отсутствует." },
                { "Prefab", "Префаб" },
                { "Asset path", "Путь к ассету" },
                { "LODGroup", "Группа LOD" },
                { "levels", "уровней" },
                { "vertices", "вершин" },
                { "MISSING MESH", "МЕШ НЕ НАЙДЕН" },
                { "no shader", "шейдер отсутствует" },
                { "MISSING MATERIAL", "МАТЕРИАЛ НЕ НАЙДЕН" },
                { "No obsolete generated assets were found in the managed KAVS locations.", "В управляемых папках KAVS устаревшие сгенерированные ассеты не найдены." },
                { "Dependency audit complete. Referenced assets are protected.", "Проверка зависимостей завершена. Ассеты с внешними ссылками защищены." },
                { "Stop Play Mode before baking or changing the active runtime Kit.", "Перед сборкой или изменением активного игрового Kit остановите Play Mode." },
                { "Build failed. The previous active runtime Kit was preserved; inspect the Unity Console.", "Сборка не удалась. Предыдущий активный игровой Kit сохранён; подробности — в Unity Console." },
                { "Active Set built and validated. It will be loaded by the next InfiniteTerrain.Setup().", "Активный набор собран и проверен. Он будет загружен при следующем InfiniteTerrain.Setup()." },
                { "Library data is not loaded.", "Данные библиотеки не загружены." },
                { "No tree species are enabled. Enable at least one species before building the runtime set.", "Не включён ни один вид деревьев. Перед сборкой игрового набора включите хотя бы один вид." },
                { " must reference a Library variant of ", " должен ссылаться на вариант вида " },
                { "Valid: 8 ordered variants, one per regular species and two for Palm. Disabled species remain in the Kit layout but are skipped by both near and far runtime render paths.", "Проверка пройдена: 8 упорядоченных вариантов — по одному для обычных пород и два для пальмы. Отключённые виды пропускаются при ближней и дальней отрисовке." },
                { "Update ", "Обновить " },
                { "This variant is assigned to the Active Set. The saved design changes immediately in the Library, but the game will continue using the baked Kit until you build again.", "Этот вариант назначен в активном наборе. В библиотеке дизайн изменится сразу, но игра продолжит использовать собранный Kit, пока вы не выполните новую сборку." },
                { "This updates the saved Library variant in place. Existing baked runtime assets are unchanged until you build the Active Set.", "Сохранённый вариант библиотеки будет обновлён на месте. Уже собранные игровые ассеты не изменятся, пока вы не пересоберёте активный набор." },
                { "Update Library variant", "Обновить вариант библиотеки" },
                { "A Library entry can only be updated with a preview of the same species.", "Запись библиотеки можно обновить только предпросмотром того же вида дерева." },
                { "Library variant updated. Rebuild the Active Set to publish this change to the next Play Mode.", "Вариант библиотеки обновлён. Пересоберите активный набор, чтобы применить изменение при следующем запуске." },
                { "Library variant updated in place.", "Вариант библиотеки обновлён на месте." },
                { "This exact design already exists in the Library.", "Такой дизайн уже есть в библиотеке." },
                { "Saved ", "Сохранено: " },
                { " to the project Library.", " — в библиотеку проекта." },
                { "Could not add the preview design to the Library.", "Не удалось добавить дизайн предпросмотра в библиотеку." },
                { "Library save failed. Check file permissions and the Unity Console.", "Не удалось сохранить библиотеку. Проверьте права доступа к файлу и Unity Console." },
                { "Could not read the variant library. Rebuilding defaults.", "Не удалось прочитать библиотеку вариантов. Создаются стандартные записи." },
                { "Cleanup is locked until Tree Studio has successfully baked and activated a versioned Active Set.", "Очистка заблокирована, пока Студия деревьев не собрала и не активировала версионированный набор." },
                { "Workshop Library", "Мастерская деревьев" },
                { "Search title, tags, purpose, species, seed or ID", "Поиск по названию, тегам, назначению, породе, сиду или ID" },
                { "Favourites only", "Только избранное" },
                { "Recently added", "Сначала новые" },
                { "Recently updated", "Сначала изменённые" },
                { "Title A–Z", "По названию А–Я" },
                { "All collections", "Все коллекции" },
                { "Open Library Folder", "Открыть папку библиотеки" },
                { "Local user data", "Локальные данные пользователя" },
                { "Title", "Название" },
                { "Category / purpose", "Категория / назначение" },
                { "Description", "Описание" },
                { "Tags (comma-separated)", "Теги (через запятую)" },
                { "Favourite", "В избранное" },
                { "Collections", "Коллекции" },
                { "New collection", "Новая коллекция" },
                { "Create collection", "Создать коллекцию" },
                { "Rename collection", "Переименовать коллекцию" },
                { "Rename selected collection", "Переименовать выбранную коллекцию" },
                { "Variant details", "Сведения о варианте" },
                { " to the external Workshop Library.", " — во внешнюю библиотеку мастерской." },
                { "A collection with this name already exists.", "Коллекция с таким названием уже существует." },
                { "The variant is assigned to an Active Set slot. Replace that slot before removing it from the Library.", "Вариант назначен в слот активного набора. Перед удалением замените его в Active Set." },
            };

        private static string Tr(string value)
        {
            if (!IsRussian || string.IsNullOrEmpty(value)) return value;
            if (RussianTranslations.TryGetValue(value, out string translated)) return translated;
            if (value.StartsWith("Slot ", StringComparison.Ordinal)) return "Слот " + value.Substring(5);
            if (value.StartsWith("Seed ", StringComparison.Ordinal)) return "Сид " + value.Substring(5);
            if (value.StartsWith("Using ", StringComparison.Ordinal)) return "Используется: " + value.Substring(6);
            if (value.StartsWith("Active Set must contain exactly ", StringComparison.Ordinal))
                return "В активном наборе должно быть ровно " + value.Substring(32).Replace(" ordered species slots.", " упорядоченных слотов видов.");
            if (value.StartsWith("Update ", StringComparison.Ordinal)) return "Обновить " + value.Substring(7);
            if (value.EndsWith(" assets (external references)", StringComparison.Ordinal))
                return value.Substring(0, value.Length - 29) + " ассетов (внешние ссылки)";
            if (value.EndsWith(" assets", StringComparison.Ordinal))
                return value.Substring(0, value.Length - 7) + " ассетов";
            if (value.EndsWith(" vertices", StringComparison.Ordinal))
                return value.Substring(0, value.Length - 9) + " вершин";
            if (value.Contains("no shader")) return value.Replace("no shader", "шейдер отсутствует");
            if (value.EndsWith("  ·  ACTIVE", StringComparison.Ordinal))
                return value.Substring(0, value.Length - 11) + "  ·  АКТИВЕН";
            const string reviewPrefix = "Review exact files to delete · ";
            if (value.StartsWith(reviewPrefix, StringComparison.Ordinal))
                return "Проверить список файлов для удаления · " + value.Substring(reviewPrefix.Length);
            const string deletePrefix = "Delete selected generations (";
            if (value.StartsWith(deletePrefix, StringComparison.Ordinal))
                return "Удалить выбранные сборки (" + value.Substring(deletePrefix.Length);
            if (value.StartsWith("Removed ", StringComparison.Ordinal)) return "Удалено " + value.Substring(8);
            if (value.StartsWith("Saved ", StringComparison.Ordinal) && value.EndsWith(" to the external Workshop Library.", StringComparison.Ordinal))
                return "Сохранено: " + value.Substring(6, value.Length - 6 - " to the external Workshop Library.".Length) + " — во внешнюю библиотеку мастерской.";
            if (value.StartsWith("Saved ", StringComparison.Ordinal) && value.EndsWith(" to the project Library.", StringComparison.Ordinal))
                return "Сохранено: " + value.Substring(6, value.Length - 6 - 24) + " — в библиотеку проекта.";
            if (value.EndsWith(" levels", StringComparison.Ordinal))
                return value.Substring(0, value.Length - 7) + " уровней";
            return value;
        }

        private static string[] TrAll(params string[] values)
        {
            var result = new string[values.Length];
            for (int i = 0; i < values.Length; i++) result[i] = Tr(values[i]);
            return result;
        }

        private static string SpeciesLabel(TreeSpecies species) => Tr(species.ToString());

        private static T EnumPopup<T>(string label, T selected) where T : struct
        {
            if (!typeof(T).IsEnum) return selected;
            Array values = Enum.GetValues(typeof(T));
            string[] rawNames = Enum.GetNames(typeof(T));
            string[] names = TrAll(rawNames);
            if (typeof(T) == typeof(TreeColorway))
                for (int i = 0; i < rawNames.Length; i++)
                    if (rawNames[i] == "Species") names[i] = "Видовая";
            int current = Array.IndexOf(values, selected);
            int next = EditorGUILayout.Popup(Tr(label), Mathf.Max(0, current), names);
            return (T)values.GetValue(Mathf.Clamp(next, 0, values.Length - 1));
        }

        private static void LabelField(string value) => EditorGUILayout.LabelField(Tr(value));
        private static void LabelField(string value, GUIStyle style, params GUILayoutOption[] options) =>
            EditorGUILayout.LabelField(Tr(value), style, options);
        private static void LabelField(string label, string value, GUIStyle style = null, params GUILayoutOption[] options)
        {
            if (style == null) EditorGUILayout.LabelField(Tr(label), Tr(value), options);
            else EditorGUILayout.LabelField(Tr(label), Tr(value), style, options);
        }
        private static void HelpBox(string message, MessageType type) => EditorGUILayout.HelpBox(Tr(message), type);
        private static bool Button(string text, params GUILayoutOption[] options) => GUILayout.Button(Tr(text), options);
        private static bool Button(string text, GUIStyle style, params GUILayoutOption[] options) =>
            GUILayout.Button(Tr(text), style, options);
        private static string TextField(string label, string value) => EditorGUILayout.TextField(Tr(label), value);
        private static int Popup(string label, int selected, string[] options) =>
            EditorGUILayout.Popup(Tr(label), selected, TrAll(options));
        private static bool ToggleLeft(string label, bool value, params GUILayoutOption[] options) =>
            EditorGUILayout.ToggleLeft(Tr(label), value, options);
        private static float Slider(string label, float value, float min, float max) =>
            EditorGUILayout.Slider(Tr(label), value, min, max);
        private static int IntField(string label, int value) => EditorGUILayout.IntField(Tr(label), value);
        private static Color ColorField(string label, Color value) => EditorGUILayout.ColorField(Tr(label), value);
        private static UnityEngine.Object ObjectField(string label, UnityEngine.Object value, Type objectType, bool allowSceneObjects) =>
            EditorGUILayout.ObjectField(Tr(label), value, objectType, allowSceneObjects);
        private static bool Foldout(bool value, string label, bool toggleOnLabelClick) =>
            EditorGUILayout.Foldout(value, Tr(label), toggleOnLabelClick);
        private static bool DisplayDialog(string title, string message, string ok, string cancel) =>
            EditorUtility.DisplayDialog(Tr(title), Tr(message), Tr(ok), Tr(cancel));

        private void ShowLanguageMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Русский"), IsRussian, () => SetLanguage(UiLanguage.Russian));
            menu.AddItem(new GUIContent("English"), !IsRussian, () => SetLanguage(UiLanguage.English));
            menu.ShowAsContext();
        }

        private void SetLanguage(UiLanguage language)
        {
            EditorPrefs.SetInt(LanguagePreferenceKey, (int)language);
            titleContent = new GUIContent(Tr("Tree Studio"));
            Repaint();
        }

        private const string LibraryPath = "TreeStudio/Library.json";
        private static string LibraryFullPath =>
            Path.Combine(Application.persistentDataPath, "TreeStudio", "Library.json");

        private static string LegacyLibraryFullPath
        {
            get
            {
                DirectoryInfo projectRoot = Directory.GetParent(Application.dataPath);
                string root = projectRoot != null ? projectRoot.FullName : Environment.CurrentDirectory;
                return Path.Combine(root, "ProjectSettings", "KAVSTreeStudioLibrary.json");
            }
        }

        private static readonly string[] SpeciesFilterNames =
        {
            "All species", "Oak", "Birch", "Pine", "Spruce", "Acacia", "Sakura", "Palm"
        };
        private static readonly string[] AssignmentFilterNames =
        {
            "All variants", "In Active Set", "Library only"
        };

        [SerializeField] private TreeSettings settings = TreeSettings.Default(TreeSpecies.Oak, 3);
        [SerializeField] private View view = View.Lod0;
        [SerializeField] private Compare compare = Compare.Single;
        [SerializeField] private Workspace workspace = Workspace.Preview;
        [SerializeField] private int workflowStep;
        [SerializeField] private string selectedLibraryId;
        [SerializeField] private string librarySearch = string.Empty;
        [SerializeField] private int librarySpeciesFilter;
        [SerializeField] private int libraryStateFilter;
        [SerializeField] private bool libraryFavoritesOnly;
        [SerializeField] private int libraryCollectionFilter;
        [SerializeField] private int librarySortMode;
        [SerializeField] private string newCollectionName = string.Empty;
        [SerializeField] private string newTagName = string.Empty;
        [SerializeField] private bool showCreateCollection;
        [SerializeField] private int selectedActiveSlot = -1;
        [SerializeField] private Vector2 panelScroll;
        [SerializeField] private Vector2 libraryScroll;
        [SerializeField] private Vector2 libraryInspectorScroll;
        private readonly Dictionary<string, Texture2D> libraryThumbnailTextures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> libraryThumbnailSignatures = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> libraryThumbnailTriangleCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> libraryThumbnailLastUse = new Dictionary<string, double>(StringComparer.Ordinal);

        private PreviewRenderUtility preview;
        private PreviewRenderUtility libraryPreview;
        private readonly List<PreviewItem> items = new List<PreviewItem>();
        private readonly List<UnityEngine.Object> temporary = new List<UnityEngine.Object>();
        private Material cards;
        private BarkTextureData barkTextureData;
        private Vector2 orbit = new Vector2(25f, 10f);
        private float zoom = 1f;
        private bool dirty = true;
        private bool showKitEntries = true;
        private LibraryFile library;
        private TreeKitBuilder.CleanupReport cleanupReport;
        private bool libraryLoadBlocked;
        private string libraryLoadError = string.Empty;
        private readonly HashSet<string> cleanupSelection = new HashSet<string>(StringComparer.Ordinal);
        private Vector2 cleanupScroll;
        private Vector2 cleanupPathScroll;
        private bool showCleanupContents;
        private bool cleanupCompleted;
        private bool currentRuntimeKitMatches;
        private double nextRuntimeRefresh;
        private double nextRuntimeStatusRefresh;
        private string statusMessage = string.Empty;

        [MenuItem("Tools/KAVS/Trees/Tree Studio")]
        private static void Open()
        {
            TreeStudioWindow window = GetWindow<TreeStudioWindow>(Tr("Tree Studio"));
            window.titleContent = new GUIContent(Tr("Tree Studio"));
            window.minSize = new Vector2(1280f, 680f);
        }

        private void OnEnable()
        {
            titleContent = new GUIContent(Tr("Tree Studio"));
            preview = new PreviewRenderUtility();
            libraryPreview = new PreviewRenderUtility();
            libraryPreview.camera.fieldOfView = 27f;
            preview.camera.fieldOfView = 25f;
            preview.camera.nearClipPlane = 0.3f;
            preview.camera.farClipPlane = 500f;
            LoadLibrary();
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.update += OnEditorUpdate;
            dirty = true;
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.update -= OnEditorUpdate;
            Release();
            if (cards != null)
            {
                Texture baseMap = cards.GetTexture("_BaseMap");
                Texture barkAlbedo = cards.GetTexture("_BarkAlbedo");
                Texture barkSurface = cards.GetTexture("_BarkSurface");
                if (baseMap != null) DestroyImmediate(baseMap);
                if (barkAlbedo != null) DestroyImmediate(barkAlbedo);
                if (barkSurface != null) DestroyImmediate(barkSurface);
                DestroyImmediate(cards);
            }
            ClearLibraryThumbnailCache();
            libraryPreview?.Cleanup();
            libraryPreview = null;
            preview?.Cleanup();
            preview = null;
            barkTextureData = null;
        }

        private void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            currentRuntimeKitMatches = false;
            nextRuntimeStatusRefresh = 0d;
            Repaint();
        }

        private void OnEditorUpdate()
        {
            if (!EditorApplication.isPlaying)
                return;

            double now = EditorApplication.timeSinceStartup;
            if (now >= nextRuntimeStatusRefresh)
            {
                nextRuntimeStatusRefresh = now + 0.5d;
                currentRuntimeKitMatches = HasCurrentRuntimeKit();
                if (workflowStep == 3)
                    Repaint();
            }

            if (workspace != Workspace.Runtime || now < nextRuntimeRefresh)
                return;

            nextRuntimeRefresh = now + 0.25d;
            Repaint();
        }

        private void Release()
        {
            foreach (UnityEngine.Object asset in temporary)
                if (asset != null) DestroyImmediate(asset);
            temporary.Clear();
            items.Clear();
        }

        private void OnGUI()
        {
            if (library == null && !libraryLoadBlocked)
                LoadLibrary();

            DrawHeader();
            if (libraryLoadBlocked)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    HelpBox(libraryLoadError, MessageType.Error);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (Button(IsRussian ? "Показать папку библиотеки" : "Reveal library folder"))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(LibraryFullPath));
                            EditorUtility.RevealInFinder(Path.GetDirectoryName(LibraryFullPath));
                        }
                        if (Button(IsRussian ? "Повторить чтение" : "Retry loading"))
                        {
                            library = null;
                            libraryLoadBlocked = false;
                            libraryLoadError = string.Empty;
                            LoadLibrary();
                        }
                    }
                }
                return;
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int nextWorkspace = GUILayout.Toolbar((int)workspace,
                    TrAll("Preview", "Library", "Active Set", "Build"),
                    EditorStyles.toolbarButton, GUILayout.Height(28f));
                if (nextWorkspace != (int)workspace)
                {
                    workspace = (Workspace)nextWorkspace;
                    GUI.FocusControl(null);
                    Repaint();
                }
                GUILayout.FlexibleSpace();
                LabelField(IsRussian ? "Вариантов: " + library.entries.Count : "Variants: " + library.entries.Count,
                    EditorStyles.miniLabel);
            }

            EditorGUILayout.Space(4f);
            switch (workspace)
            {
                case Workspace.Library:
                    DrawLibraryPanel();
                    break;
                case Workspace.ActiveSet:
                    DrawActiveSetPanel();
                    break;
                case Workspace.Runtime:
                    DrawRuntimePanel();
                    break;
                default:
                    DrawPreviewWorkspace();
                    break;
            }
        }

        private void DrawPreviewWorkspace()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(330f)))
                {
                    panelScroll = EditorGUILayout.BeginScrollView(panelScroll);
                    DrawPreviewControls();
                    EditorGUILayout.EndScrollView();
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
                {
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                    {
                        LabelField(IsRussian ? "3D предпросмотр" : "3D Preview", EditorStyles.boldLabel);
                        GUILayout.FlexibleSpace();
                        LabelField(view.ToString().ToUpperInvariant(), EditorStyles.miniBoldLabel);
                    }

                    Rect rect = GUILayoutUtility.GetRect(100f, 10000f, 240f, 10000f,
                        GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                    if (dirty && Event.current.type == EventType.Layout)
                        Regenerate();
                    DrawPreview(rect);
                }
            }
        }

        private void DrawHeader()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                LabelField("KAVS  /  TREE STUDIO", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                LabelField(Application.isPlaying
                    ? "PLAY MODE · LIVE RUNTIME"
                    : "EDIT MODE · NEXT PLAY MODE", EditorStyles.miniBoldLabel);
                if (Button(IsRussian ? "Язык: Русский ▾" : "Language: English ▾",
                        EditorStyles.toolbarDropDown, GUILayout.Width(132f)))
                    ShowLanguageMenu();
            }
        }

        private void DrawWorkflowGuide()
        {
            string[] names = { "Library", "Active Set", "Build", "Runtime", "Cleanup" };
            string[] descriptions =
            {
                "Collect tree variants in one project library. Saving a variant creates both a reusable preset and a standalone prefab; Bake creates the runtime kit.",
                "Choose one canonical variant per regular species and two Palm variants; enable or exclude complete species from world placement.",
                "Bake the selected set into an isolated generation. The world import remains unchanged until the separate import action.",
                "In Play Mode, inspect the exact TreeKit captured by each InfiniteTerrain during Setup. Edit Mode only shows the next run.",
                "Audit old generated tree assets. Only files with no external asset dependencies can be deleted."
            };

            workflowStep = Mathf.Clamp(workflowStep, 0, names.Length - 1);
            bool complete = IsWorkflowStepComplete(workflowStep);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    LabelField("INTEGRATION GUIDE", EditorStyles.boldLabel, GUILayout.Width(130f));
                    for (int i = 0; i < names.Length; i++)
                    {
                        string marker = IsWorkflowStepComplete(i) ? "✓ " : (i + 1) + " ";
                        using (new EditorGUI.DisabledScope(false))
                        {
                            if (Button(marker + names[i],
                                    i == workflowStep ? EditorStyles.toolbarButton : EditorStyles.miniButton))
                                workflowStep = i;
                        }
                    }
                }

                Rect progress = GUILayoutUtility.GetRect(1f, 5f, GUILayout.ExpandWidth(true));
                EditorGUI.ProgressBar(progress, (workflowStep + (complete ? 1f : 0f)) / names.Length, string.Empty);
                LabelField((workflowStep + 1) + " / " + names.Length + " · " + names[workflowStep],
                    EditorStyles.boldLabel);
                LabelField(descriptions[workflowStep], EditorStyles.wordWrappedLabel);

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (Button(GetWorkflowActionLabel(workflowStep), GUILayout.Width(190f)))
                        RunWorkflowAction(workflowStep);
                    using (new EditorGUI.DisabledScope(!complete || workflowStep >= names.Length - 1))
                    {
                        if (Button("Next step  →", GUILayout.Width(110f)))
                            workflowStep++;
                    }
                }
            }
        }

        private bool IsWorkflowStepComplete(int step)
        {
            switch (step)
            {
                case 0: return library != null && library.entries != null && library.entries.Count > 0;
                case 1: return TryGetActiveVariants(out _, out _);
                case 2:
                    TreeKit next = LoadNextRunKit();
                    return next != null && !string.IsNullOrEmpty(next.SourceFingerprint) &&
                           next.SourceFingerprint == CalculateActiveFingerprint();
                case 3: return Application.isPlaying && currentRuntimeKitMatches;
                case 4: return cleanupCompleted;
                default: return false;
            }
        }

        private string GetWorkflowActionLabel(int step)
        {
            switch (step)
            {
                case 0: return "Open library";
                case 1: return "Configure Active Set";
                case 2: return "Build Active Set";
                case 3: return Application.isPlaying ? "Inspect live runtime" : "Open runtime monitor";
                default: return "Analyze old assets";
            }
        }

        private void RunWorkflowAction(int step)
        {
            switch (step)
            {
                case 0: workspace = Workspace.Library; break;
                case 1: workspace = Workspace.ActiveSet; break;
                case 2: BakeActiveSet(); workspace = Workspace.Runtime; break;
                case 3: workspace = Workspace.Runtime; break;
                case 4:
                    workspace = Workspace.Runtime;
                    AnalyzeCleanup();
                    break;
            }
            Repaint();
        }

        private void DrawPreviewControls()
        {
            LabelField("Tree designer", EditorStyles.boldLabel);
            HelpBox(
                "Changes here are non-destructive preview settings. Save a design to the Library before assigning it to the runtime Active Set.",
                MessageType.Info);

            EditorGUI.BeginChangeCheck();
            TreeSpecies species = (TreeSpecies)EnumPopup("Species", settings.species);
            if (species != settings.species)
                settings = TreeSettings.Default(species, settings.seed);

            settings.seed = IntField("Seed", settings.seed);
            if (Button("Random seed"))
            {
                settings.seed = UnityEngine.Random.Range(1, 100000);
                GUI.changed = true;
            }

            settings.height = Slider("Height", settings.height, 0.5f, 1.6f);
            settings.crownWidth = Slider("Crown width", settings.crownWidth, 0.6f, 1.5f);
            settings.trunkThickness = Slider("Trunk", settings.trunkThickness, 0.6f, 1.6f);
            settings.foliageDensity = Slider("Density", settings.foliageDensity, 0.6f, 1.25f);
            settings.leafSize = Slider("Leaf size", settings.leafSize, 0.6f, 1.5f);
            settings.asymmetry = Slider("Asymmetry", settings.asymmetry, 0f, 1f);
            settings.gnarliness = Slider("Gnarliness", settings.gnarliness, 0f, 1f);
            settings.colorVariation = Slider("Colour variation", settings.colorVariation, 0f, 1f);
            settings.colorway = (TreeColorway)EnumPopup("Colorway", settings.colorway);
            settings.leafTint = ColorField("Leaf tint", settings.leafTint);
            settings.barkTint = ColorField("Bark tint", settings.barkTint);
            EditorGUILayout.Space(5f);
            compare = (Compare)EnumPopup("Compare", compare);
            using (new EditorGUI.DisabledScope(compare == Compare.AllLods))
                view = (View)EnumPopup("Representation", view);
            if (EditorGUI.EndChangeCheck())
            {
                dirty = true;
                selectedActiveSlot = -1;
            }

            foreach (PreviewItem item in items)
                LabelField(item.label, item.mesh.triangles.Length / 3 + " tris");

            EditorGUILayout.Space(5f);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (Button("Save design as new Library variant", GUILayout.Height(28f)))
                    AddCurrentDesignToLibrary();

                LibraryEntry selectedForUpdate = FindLibraryEntry(selectedLibraryId);
                bool canUpdate = selectedForUpdate != null &&
                                 selectedForUpdate.settings != null &&
                                 selectedForUpdate.settings.species == settings.species;
                using (new EditorGUI.DisabledScope(!canUpdate))
                {
                    if (Button("Update selected Library variant", GUILayout.Height(26f)))
                        UpdateSelectedLibraryVariant();
                }

                if (selectedForUpdate != null && selectedForUpdate.settings != null &&
                    selectedForUpdate.settings.species != settings.species)
                    HelpBox("The preview species differs from the selected entry. Save it as a new variant or select a Library entry of the same species to update.", MessageType.Info);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (Button("Under canopy"))
                {
                    orbit.y = -72f;
                    Repaint();
                }
                if (Button("Reset view"))
                {
                    orbit = new Vector2(25f, 10f);
                    zoom = 1f;
                    Repaint();
                }
            }

            EditorGUI.BeginChangeCheck();
            float elevation = Slider("Camera elevation", orbit.y, -85f, 60f);
            if (EditorGUI.EndChangeCheck())
            {
                orbit.y = elevation;
                Repaint();
            }

            if (!string.IsNullOrEmpty(statusMessage))
                HelpBox(statusMessage, MessageType.None);
        }

        private void DrawLibraryPanel()
        {
            if (library == null) return;

            using (new EditorGUILayout.VerticalScope())
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    LabelField(IsRussian ? "Библиотека деревьев" : "Tree Variant Library",
                        EditorStyles.largeLabel);
                    GUILayout.FlexibleSpace();
                    LabelField(IsRussian ? library.entries.Count + " вариантов" : library.entries.Count + " variants",
                        EditorStyles.miniBoldLabel);
                    if (Button(IsRussian ? "Открыть папку" : "Open folder", EditorStyles.toolbarButton))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(LibraryFullPath));
                        EditorUtility.RevealInFinder(Path.GetDirectoryName(LibraryFullPath));
                    }
                    using (new EditorGUI.DisabledScope(Application.isPlaying))
                        if (Button(IsRussian ? "＋ Сохранить текущий" : "＋ Save current",
                                EditorStyles.toolbarButton))
                            AddCurrentDesignToLibrary();
                }

                EditorGUILayout.Space(5f);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        librarySearch = EditorGUILayout.TextField(
                            new GUIContent(IsRussian ? "Поиск" : "Search"),
                            librarySearch, EditorStyles.toolbarSearchField,
                            GUILayout.MinWidth(190f), GUILayout.ExpandWidth(true),
                            GUILayout.Height(24f));

                        librarySpeciesFilter = Mathf.Clamp(
                            EditorGUILayout.Popup(
                                IsRussian ? "Порода" : "Species",
                                librarySpeciesFilter,
                                TrAll(SpeciesFilterNames),
                                GUILayout.Width(132f)),
                            0, SpeciesFilterNames.Length - 1);

                        libraryFavoritesOnly = GUILayout.Toggle(
                            libraryFavoritesOnly,
                            IsRussian ? "★ Избранное" : "★ Favourites",
                            EditorStyles.toolbarButton,
                            GUILayout.Width(104f), GUILayout.Height(24f));

                        string[] assignmentOptions = IsRussian
                            ? new[] { "Все варианты", "В Active Set", "Только библиотека" }
                            : AssignmentFilterNames;
                        libraryStateFilter = Mathf.Clamp(
                            EditorGUILayout.Popup(
                                IsRussian ? "Назначение" : "Assignment",
                                libraryStateFilter,
                                assignmentOptions,
                                GUILayout.Width(148f)),
                            0, assignmentOptions.Length - 1);

                        int collectionCount = library.collections != null ? library.collections.Count : 0;
                        string[] collectionOptions = new string[collectionCount + 1];
                        collectionOptions[0] = IsRussian ? "Все коллекции" : "All collections";
                        for (int i = 0; i < collectionCount; i++)
                        {
                            LibraryCollection collection = library.collections[i];
                            collectionOptions[i + 1] = collection != null &&
                                !string.IsNullOrWhiteSpace(collection.name)
                                ? collection.name
                                : (IsRussian ? "Без названия" : "Unnamed collection");
                        }

                        libraryCollectionFilter = Mathf.Clamp(libraryCollectionFilter, 0, collectionCount);
                        libraryCollectionFilter = EditorGUILayout.Popup(
                            IsRussian ? "Коллекция" : "Collection",
                            libraryCollectionFilter,
                            collectionOptions,
                            GUILayout.Width(174f));

                        if (Button(IsRussian ? "+ Коллекция" : "+ Collection",
                                EditorStyles.toolbarButton, GUILayout.Width(104f), GUILayout.Height(24f)))
                        {
                            showCreateCollection = !showCreateCollection;
                            GUI.FocusControl(null);
                        }

                        string[] sortOptions = IsRussian
                            ? new[] { "Сначала новые", "Недавно изменённые", "Название A–Z" }
                            : new[] { "Recently added", "Recently updated", "Title A–Z" };
                        librarySortMode = Mathf.Clamp(
                            EditorGUILayout.Popup(
                                IsRussian ? "Сортировка" : "Sort",
                                librarySortMode,
                                sortOptions,
                                GUILayout.Width(164f)),
                            0, sortOptions.Length - 1);

                        if (Button(IsRussian ? "Сбросить" : "Reset",
                                EditorStyles.miniButton, GUILayout.Width(76f), GUILayout.Height(24f)))
                        {
                            librarySearch = string.Empty;
                            librarySpeciesFilter = 0;
                            libraryFavoritesOnly = false;
                            libraryStateFilter = 0;
                            libraryCollectionFilter = 0;
                            librarySortMode = 0;
                            showCreateCollection = false;
                            newCollectionName = string.Empty;
                            GUI.FocusControl(null);
                        }
                    }

                    if (showCreateCollection)
                    {
                        EditorGUILayout.Space(5f);
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            LabelField(IsRussian ? "Новая коллекция" : "New collection",
                                EditorStyles.miniBoldLabel, GUILayout.Width(112f));
                            newCollectionName = EditorGUILayout.TextField(
                                newCollectionName, GUILayout.MinWidth(180f), GUILayout.ExpandWidth(true));
                            using (new EditorGUI.DisabledScope(
                                       Application.isPlaying || string.IsNullOrWhiteSpace(newCollectionName)))
                            {
                                if (Button(IsRussian ? "Создать" : "Create",
                                        EditorStyles.miniButton, GUILayout.Width(76f)))
                                    CreateLibraryCollection();
                            }
                            if (Button(IsRussian ? "Отмена" : "Cancel",
                                    EditorStyles.miniButton, GUILayout.Width(76f)))
                            {
                                showCreateCollection = false;
                                newCollectionName = string.Empty;
                                GUI.FocusControl(null);
                            }
                        }
                    }
                }

                var visibleEntries = new List<LibraryEntry>();
                foreach (LibraryEntry entry in library.entries)
                    if (entry != null && entry.settings != null && MatchesLibraryFilter(entry))
                        visibleEntries.Add(entry);

                visibleEntries.Sort((left, right) =>
                {
                    if (librarySortMode == 0) return right.createdUtcTicks.CompareTo(left.createdUtcTicks);
                    if (librarySortMode == 1) return right.updatedUtcTicks.CompareTo(left.updatedUtcTicks);
                    return string.Compare(left.title, right.title, StringComparison.OrdinalIgnoreCase);
                });

                using (new EditorGUILayout.HorizontalScope(GUILayout.ExpandHeight(true)))
                {
                    using (new EditorGUILayout.VerticalScope(
                               EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            LabelField(IsRussian ? "Каталог" : "Catalog", EditorStyles.boldLabel);
                            GUILayout.FlexibleSpace();
                            LabelField(visibleEntries.Count + " / " + library.entries.Count,
                                EditorStyles.miniBoldLabel);
                        }

                        libraryScroll = EditorGUILayout.BeginScrollView(
                            libraryScroll, GUILayout.ExpandHeight(true));
                        if (visibleEntries.Count == 0)
                        {
                            HelpBox(IsRussian
                                ? "Подходящих вариантов нет. Измените фильтры или сохраните текущий дизайн."
                                : "No variants match these filters. Change the filters or save the current design.",
                                MessageType.Info);
                        }
                        else
                        {
                            const int columns = 4;
                            const float cardGap = 10f;
                            float catalogWidth = Mathf.Max(
                                columns * 140f + cardGap * (columns - 1),
                                position.width - LibraryInspectorWidth - 56f);
                            float cardWidth = (catalogWidth - cardGap * (columns - 1)) / columns;

                            for (int i = 0; i < visibleEntries.Count; i += columns)
                            {
                                using (new EditorGUILayout.HorizontalScope())
                                {
                                    int rowEnd = Mathf.Min(i + columns, visibleEntries.Count);
                                    for (int j = i; j < rowEnd; j++)
                                    {
                                        if (j > i) GUILayout.Space(cardGap);
                                        DrawLibraryCard(visibleEntries[j], cardWidth);
                                    }
                                    if (rowEnd - i < columns)
                                        GUILayout.Space((columns - (rowEnd - i)) * (cardWidth + cardGap));
                                }
                                EditorGUILayout.Space(6f);
                            }
                        }

                        EditorGUILayout.SelectableLabel(LibraryFullPath, EditorStyles.miniLabel,
                            GUILayout.Height(18f));
                        EditorGUILayout.EndScrollView();
                    }

                    GUILayout.Space(10f);
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox,
                               GUILayout.Width(LibraryInspectorWidth), GUILayout.ExpandHeight(true)))
                    {
                        libraryInspectorScroll = EditorGUILayout.BeginScrollView(
                            libraryInspectorScroll, GUILayout.ExpandHeight(true));
                        DrawLibraryInspector();
                        EditorGUILayout.EndScrollView();
                    }
                }

                if (!string.IsNullOrEmpty(statusMessage))
                    HelpBox(statusMessage, MessageType.None);
            }
        }

        private void CreateLibraryCollection()
        {
            if (Application.isPlaying || library == null ||
                string.IsNullOrWhiteSpace(newCollectionName))
                return;

            string name = newCollectionName.Trim();
            if (library.collections == null)
                library.collections = new List<LibraryCollection>();

            bool exists = library.collections.Exists(collection => collection != null &&
                string.Equals(collection.name, name, StringComparison.OrdinalIgnoreCase));
            if (exists)
            {
                statusMessage = IsRussian
                    ? "Коллекция с таким названием уже существует."
                    : "A collection with this name already exists.";
                return;
            }

            string id = "collection_" + Guid.NewGuid().ToString("N");
            library.collections.Add(new LibraryCollection { id = id, name = name });
            newCollectionName = string.Empty;
            showCreateCollection = false;
            libraryCollectionFilter = 0;
            SaveLibrary();
            statusMessage = IsRussian
                ? "Коллекция создана. Назначьте её нужным деревьям в инспекторе."
                : "Collection created. Assign it to trees in their inspector.";
            GUI.FocusControl(null);
            Repaint();
        }

        private void DrawLibraryInspector()
        {
            LibraryEntry selectedEntry = FindLibraryEntry(selectedLibraryId);
            LabelField(IsRussian ? "ВЫБРАННОЕ ДЕРЕВО" : "SELECTED TREE",
                EditorStyles.boldLabel);
            EditorGUILayout.Space(5f);

            if (selectedEntry == null || selectedEntry.settings == null)
            {
                HelpBox(IsRussian
                    ? "Выберите дерево в каталоге."
                    : "Select a tree in the catalog.",
                    MessageType.Info);
                return;
            }

            const float previewAspect = 260f / 140f;
            float previewWidth = LibraryInspectorWidth - 36f;
            float previewHeight = previewWidth / previewAspect;
            Rect previewRect = GUILayoutUtility.GetRect(
                previewWidth, previewHeight,
                GUILayout.Width(previewWidth), GUILayout.Height(previewHeight));
            DrawLibraryThumbnail(previewRect, selectedEntry);

            string title = string.IsNullOrWhiteSpace(selectedEntry.title)
                ? SpeciesLabel(selectedEntry.settings.species) + " " + selectedEntry.settings.seed
                : selectedEntry.title;
            LabelField(title, EditorStyles.boldLabel);

            string metadata = SpeciesLabel(selectedEntry.settings.species) + "  ·  " +
                (IsRussian ? "Сид " : "Seed ") + selectedEntry.settings.seed;
            if (libraryThumbnailTriangleCounts.TryGetValue(selectedEntry.id, out int triangles))
                metadata += "  ·  LOD0 " + FormatTreeTriangleCount(triangles);
            LabelField(metadata, EditorStyles.miniLabel);

            var assignedSlots = new List<string>();
            if (library.activeIds != null)
            {
                for (int i = 0; i < library.activeIds.Count; i++)
                    if (string.Equals(library.activeIds[i], selectedEntry.id, StringComparison.Ordinal))
                        assignedSlots.Add("#" + (i + 1));
            }
            if (assignedSlots.Count > 0)
                LabelField((IsRussian ? "Слоты Active Set: " : "Active Set slots: ") +
                    string.Join(", ", assignedSlots.ToArray()), EditorStyles.miniLabel);

            EditorGUILayout.Space(9f);
            DrawSelectedLibraryDetails(selectedEntry);
        }

        private static string FormatTreeTriangleCount(int triangles)
        {
            return triangles >= 1000
                ? (triangles / 1000f).ToString("0.0") + "k tris"
                : triangles.ToString("N0") + " tris";
        }

        private void DrawLibraryCard(LibraryEntry entry, float cardWidth)
        {
            if (entry == null || entry.settings == null) return;

            const float cardPadding = 7f;
            const float thumbnailAspect = 260f / 140f;
            float thumbnailWidth = Mathf.Max(120f, cardWidth - cardPadding * 2f);
            float thumbnailHeight = thumbnailWidth / thumbnailAspect;

            var chips = new List<string>();
            var seenChips = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (entry.tags != null)
                foreach (string tag in entry.tags)
                    if (!string.IsNullOrWhiteSpace(tag) && seenChips.Add(tag.Trim()))
                        chips.Add(tag.Trim());
            if (entry.collectionIds != null && library != null && library.collections != null)
            {
                foreach (string collectionId in entry.collectionIds)
                {
                    LibraryCollection collection = library.collections.Find(item =>
                        item != null && string.Equals(item.id, collectionId, StringComparison.Ordinal));
                    if (collection != null && !string.IsNullOrWhiteSpace(collection.name) &&
                        seenChips.Add(collection.name.Trim()))
                        chips.Add(collection.name.Trim());
                }
            }

            float chipRowHeight = chips.Count > 0 ? 19f : 0f;
            float cardHeight = thumbnailHeight + 55f + chipRowHeight;
            Rect cardRect = GUILayoutUtility.GetRect(cardWidth, cardHeight,
                GUILayout.Width(cardWidth), GUILayout.Height(cardHeight));

            bool selected = string.Equals(selectedLibraryId, entry.id, StringComparison.Ordinal);
            bool active = IsActiveLibraryEntry(entry.id);

            Event currentEvent = Event.current;
            if (currentEvent.type == EventType.MouseDown &&
                currentEvent.button == 0 && cardRect.Contains(currentEvent.mousePosition))
            {
                bool wasSelected = selected;
                selectedLibraryId = entry.id;
                if (!wasSelected) newTagName = string.Empty;
                libraryInspectorScroll = Vector2.zero;
                if (wasSelected && currentEvent.clickCount >= 2)
                    OpenLibraryEntryInPreview(entry);
                currentEvent.Use();
                Repaint();
            }
            EditorGUIUtility.AddCursorRect(cardRect, MouseCursor.Link);

            GUI.Box(cardRect, GUIContent.none, EditorStyles.helpBox);
            Rect previewRect = new Rect(
                cardRect.x + cardPadding,
                cardRect.y + cardPadding,
                thumbnailWidth,
                thumbnailHeight);

            if (selected && Event.current.type == EventType.Repaint)
            {
                Rect metadataBackground = new Rect(
                    cardRect.x + 2f,
                    previewRect.yMax + 1f,
                    cardRect.width - 4f,
                    cardRect.yMax - previewRect.yMax - 3f);
                EditorGUI.DrawRect(metadataBackground, new Color(0.10f, 0.48f, 0.24f, 0.13f));
            }

            DrawLibraryThumbnail(previewRect, entry);

            float textX = cardRect.x + cardPadding;
            float textWidth = cardRect.width - cardPadding * 2f;
            float firstLineY = previewRect.yMax + 3f;

            string title = string.IsNullOrWhiteSpace(entry.title)
                ? SpeciesLabel(entry.settings.species) + " " + entry.settings.seed
                : entry.title;
            float badgeWidth = active ? 66f : 0f;
            Rect titleRect = new Rect(textX, firstLineY, textWidth - badgeWidth - 5f, 20f);
            GUI.Label(titleRect, title, EditorStyles.boldLabel);

            if (active)
            {
                Rect badgeRect = new Rect(
                    cardRect.xMax - cardPadding - badgeWidth,
                    firstLineY + 1f,
                    badgeWidth,
                    17f);
                Color previousBackground = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.22f, 0.48f, 0.31f, 1f);
                GUI.Box(badgeRect, IsRussian ? "В наборе" : "In set", EditorStyles.miniButton);
                GUI.backgroundColor = previousBackground;
            }

            int triangleCount = libraryThumbnailTriangleCounts.TryGetValue(entry.id, out int count)
                ? count : 0;
            string metadata = SpeciesLabel(entry.settings.species) + "  ·  " +
                entry.settings.seed + "  ·  LOD0 " + FormatTreeTriangleCount(triangleCount);
            Rect metadataRect = new Rect(textX, firstLineY + 20f, textWidth, 16f);
            GUI.Label(metadataRect, metadata, EditorStyles.miniLabel);

            if (chips.Count > 0)
            {
                float chipX = textX;
                float chipY = metadataRect.yMax + 1f;
                int visibleChipCount = Mathf.Min(chips.Count, 2);
                for (int i = 0; i < visibleChipCount; i++)
                {
                    string label = chips[i].Length > 18 ? chips[i].Substring(0, 17) + "…" : chips[i];
                    float chipWidth = Mathf.Min(
                        textWidth - (chipX - textX),
                        GUI.skin.button.CalcSize(new GUIContent(label)).x + 12f);
                    if (chipWidth < 34f) break;

                    Rect chipRect = new Rect(chipX, chipY, chipWidth, 16f);
                    Color previousBackground = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.28f, 0.42f, 0.55f, 1f);
                    GUI.Box(chipRect, label, EditorStyles.miniButton);
                    GUI.backgroundColor = previousBackground;
                    chipX += chipWidth + 4f;
                }

                if (chips.Count > visibleChipCount && chipX < textX + textWidth - 26f)
                {
                    Rect moreRect = new Rect(chipX, chipY, 26f, 16f);
                    GUI.Box(moreRect, "+" + (chips.Count - visibleChipCount), EditorStyles.miniButton);
                }
            }

            if (selected && Event.current.type == EventType.Repaint)
            {
                const float border = 2f;
                Color highlight = new Color(0.28f, 0.88f, 0.48f, 1f);
                EditorGUI.DrawRect(new Rect(cardRect.x, cardRect.y, cardRect.width, border), highlight);
                EditorGUI.DrawRect(new Rect(cardRect.x, cardRect.yMax - border, cardRect.width, border), highlight);
                EditorGUI.DrawRect(new Rect(cardRect.x, cardRect.y, border, cardRect.height), highlight);
                EditorGUI.DrawRect(new Rect(cardRect.xMax - border, cardRect.y, border, cardRect.height), highlight);
            }
        }

        private void OpenLibraryEntryInPreview(LibraryEntry entry)
        {
            if (entry == null || entry.settings == null || Application.isPlaying) return;

            selectedLibraryId = entry.id;
            selectedActiveSlot = -1;
            settings = entry.settings.Clone();
            compare = Compare.Single;
            view = View.Lod0;
            dirty = true;
            workspace = Workspace.Preview;
            GUI.FocusControl(null);
            Repaint();
        }

        private void DrawLibraryThumbnail(Rect rect, LibraryEntry entry)
        {
            if (Event.current.type != EventType.Repaint || entry == null || entry.settings == null ||
                rect.width < 10f || rect.height < 10f || rect.yMax < 0f || rect.yMin > position.height)
                return;

            string id = entry.id ?? string.Empty;
            string signature = JsonUtility.ToJson(entry.settings);
            if (libraryThumbnailTextures.TryGetValue(id, out Texture2D cached) && cached != null &&
                libraryThumbnailSignatures.TryGetValue(id, out string oldSignature) &&
                string.Equals(signature, oldSignature, StringComparison.Ordinal))
            {
                libraryThumbnailLastUse[id] = EditorApplication.timeSinceStartup;
                GUI.DrawTexture(rect, cached, ScaleMode.StretchToFill, false);
                return;
            }

            ReleaseLibraryThumbnail(id);
            if (libraryPreview == null)
            {
                EditorGUI.DrawRect(rect, new Color(0.16f, 0.20f, 0.25f, 1f));
                return;
            }

            // Render at 2x reference resolution, then display at the card's fixed 260:140 ratio.
            const int thumbnailWidth = 520;
            const int thumbnailHeight = 280;
            Mesh mesh = null;
            bool staticPreviewBegun = false;
            try
            {
                TreeShape shape = ShapeBuilder.Build(entry.settings);
                mesh = TreeMeshUtility.ToMesh(
                    GameTreeGenerator.Build(shape, TreeDetail.Lod0), "LibraryPreview");
                Bounds bounds = mesh.bounds;

                libraryPreview.BeginStaticPreview(
                    new Rect(0f, 0f, thumbnailWidth, thumbnailHeight));
                staticPreviewBegun = true;

                Camera camera = libraryPreview.camera;
                camera.orthographic = true;
                camera.aspect = thumbnailWidth / (float)thumbnailHeight;
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 500f;

                Quaternion rotation = Quaternion.Euler(0f, 32f, 0f);
                Quaternion inverseRotation = Quaternion.Inverse(rotation);
                Vector3 extents = bounds.extents;
                float projectedHalfWidth = 0f;
                float projectedMinY = float.MaxValue;
                float projectedMaxY = float.MinValue;

                // Fit the rotated bounds, not a guessed perspective distance.
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 localCorner = new Vector3(
                        (corner & 1) == 0 ? -extents.x : extents.x,
                        (corner & 2) == 0 ? -extents.y : extents.y,
                        (corner & 4) == 0 ? -extents.z : extents.z);
                    Vector3 projected = inverseRotation * localCorner;
                    projectedHalfWidth = Mathf.Max(projectedHalfWidth, Mathf.Abs(projected.x));
                    projectedMinY = Mathf.Min(projectedMinY, projected.y);
                    projectedMaxY = Mathf.Max(projectedMaxY, projected.y);
                }

                float projectedHalfHeight = Mathf.Max(
                    Mathf.Abs(projectedMinY), Mathf.Abs(projectedMaxY));
                const float frameFill = 0.92f;
                float halfHeight = Mathf.Max(
                    projectedHalfHeight,
                    projectedHalfWidth / camera.aspect) / frameFill;
                camera.orthographicSize = Mathf.Max(0.01f, halfHeight);

                // Keep every tree's projected base on the same lower frame line.
                Vector3 target = bounds.center +
                    rotation * new Vector3(0f, projectedMinY + halfHeight * frameFill, 0f);
                float cameraDistance = Mathf.Max(10f, bounds.extents.magnitude * 3f);
                camera.transform.position = target -
                    rotation * Vector3.forward * cameraDistance;
                camera.transform.rotation = rotation;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.28f, 0.37f, 0.46f, 1f);

                libraryPreview.lights[0].intensity = 1.5f;
                libraryPreview.lights[0].color = new Color(1f, 0.94f, 0.82f);
                libraryPreview.lights[0].transform.rotation = Quaternion.Euler(45f, 40f, 0f);
                libraryPreview.lights[1].intensity = 0.15f;
                libraryPreview.DrawMesh(mesh, Matrix4x4.identity, CardMaterial(), 0);
                libraryPreview.Render(true);

                Texture2D thumbnail = libraryPreview.EndStaticPreview();
                staticPreviewBegun = false;
                if (thumbnail == null)
                    throw new InvalidOperationException("PreviewRenderUtility returned no static texture.");

                thumbnail.name = "TreeStudio_LibraryPreview_" + id;
                thumbnail.hideFlags = HideFlags.HideAndDontSave;
                libraryThumbnailTextures[id] = thumbnail;
                libraryThumbnailSignatures[id] = signature;
                libraryThumbnailTriangleCounts[id] = mesh.triangles.Length / 3;
                libraryThumbnailLastUse[id] = EditorApplication.timeSinceStartup;
                TrimLibraryThumbnailCache();
                GUI.DrawTexture(rect, thumbnail, ScaleMode.StretchToFill, false);
            }
            catch (Exception exception)
            {
                if (staticPreviewBegun)
                {
                    Texture2D discarded = libraryPreview.EndStaticPreview();
                    if (discarded != null) DestroyImmediate(discarded);
                }
                EditorGUI.DrawRect(rect, new Color(0.16f, 0.20f, 0.25f, 1f));
                Debug.LogWarning("Tree Studio could not render Library preview for '" +
                    id + "': " + exception.Message);
            }
            finally
            {
                if (mesh != null) DestroyImmediate(mesh);
            }
        }

        private void TrimLibraryThumbnailCache()
        {
            const int maximumCachedThumbnails = 48;
            while (libraryThumbnailTextures.Count > maximumCachedThumbnails)
            {
                string oldestId = null;
                double oldestTime = double.MaxValue;
                foreach (KeyValuePair<string, double> item in libraryThumbnailLastUse)
                    if (item.Value < oldestTime)
                    {
                        oldestTime = item.Value;
                        oldestId = item.Key;
                    }
                if (oldestId == null) break;
                ReleaseLibraryThumbnail(oldestId);
            }
        }

        private void ReleaseLibraryThumbnail(string id)
        {
            if (libraryThumbnailTextures.TryGetValue(id, out Texture2D texture))
            {
                if (texture != null) DestroyImmediate(texture);
                libraryThumbnailTextures.Remove(id);
            }
            libraryThumbnailSignatures.Remove(id);
            libraryThumbnailTriangleCounts.Remove(id);
            libraryThumbnailLastUse.Remove(id);
        }

        private void ClearLibraryThumbnailCache()
        {
            var ids = new List<string>(libraryThumbnailTextures.Keys);
            foreach (string id in ids) ReleaseLibraryThumbnail(id);
        }

        private void DrawLibraryModelAssetControls(LibraryEntry entry)
        {
            LabelField("Saved model", EditorStyles.boldLabel);
            string modelPath = ResolveLibraryModelAssetPath(entry);
            GameObject prefab = string.IsNullOrEmpty(modelPath)
                ? null
                : AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);

            if (prefab == null)
            {
                HelpBox("This Library entry is a procedural preset. Build a standalone prefab to save its model and LOD assets in the project.",
                    MessageType.Info);
                HelpBox("No model asset has been generated for this variant yet.", MessageType.Warning);
            }
            else
            {
                ObjectField("Saved prefab", prefab, typeof(GameObject), false);
                LabelField("Asset path", modelPath, EditorStyles.miniLabel);
                if (Button(IsRussian ? "Выбрать prefab в Project" : "Ping prefab"))
                {
                    EditorGUIUtility.PingObject(prefab);
                    Selection.activeObject = prefab;
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (Button(prefab == null ? "Create model from preset" : "Rebuild model",
                        GUILayout.Height(24f)))
                {
                    if (RebuildLibraryModelAsset(entry, entry.settings, out string error))
                        statusMessage = "Model asset saved.";
                    else
                        statusMessage = "Model asset could not be saved: " + error;
                }

                using (new EditorGUI.DisabledScope(prefab == null))
                {
                    if (Button("Delete model asset", GUILayout.Height(24f)))
                    {
                        if (DisplayDialog("Delete saved model?",
                                "Delete the standalone prefab and all generated LOD/material assets for this variant? External references are checked first.",
                                "Delete model", "Cancel"))
                        {
                            string previousPath = entry.modelAssetPath;
                            string previousGuid = entry.modelAssetGuid;
                            entry.modelAssetPath = string.Empty;
                            entry.modelAssetGuid = string.Empty;
                            if (!SaveLibrary())
                            {
                                entry.modelAssetPath = previousPath;
                                entry.modelAssetGuid = previousGuid;
                                statusMessage = "Library save failed. The model asset was not deleted.";
                            }
                            else if (!TreeKitBuilder.DeleteLibraryModelAsset(modelPath, out string deleteMessage))
                            {
                                entry.modelAssetPath = previousPath;
                                entry.modelAssetGuid = previousGuid;
                                SaveLibrary();
                                statusMessage = deleteMessage;
                            }
                            else
                            {
                                statusMessage = "Model asset deleted.";
                            }
                        }
                    }
                }
            }
        }

        private static string ResolveLibraryModelAssetPath(LibraryEntry entry)
        {
            if (entry == null)
                return string.Empty;

            if (!string.IsNullOrEmpty(entry.modelAssetGuid))
            {
                string guidPath = AssetDatabase.GUIDToAssetPath(entry.modelAssetGuid);
                if (!string.IsNullOrEmpty(guidPath))
                    return guidPath.Replace('\\', '/');
            }

            return string.IsNullOrEmpty(entry.modelAssetPath)
                ? string.Empty
                : entry.modelAssetPath.Replace('\\', '/');
        }

        private List<string> GetLibraryModelPaths()
        {
            var paths = new List<string>();
            if (library == null || library.entries == null)
                return paths;

            foreach (LibraryEntry entry in library.entries)
            {
                string path = ResolveLibraryModelAssetPath(entry);
                if (!string.IsNullOrEmpty(path) &&
                    AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
                    paths.Add(path);
            }
            return paths;
        }

        private static bool TryBuildLibraryModelAsset(
            TreeSettings sourceSettings, string entryId,
            out string prefabPath, out string prefabGuid, out string error)
        {
            prefabPath = string.Empty;
            prefabGuid = string.Empty;
            GameObject prefab = TreeKitBuilder.BuildLibraryVariant(
                sourceSettings, entryId, out prefabPath, out error);
            if (prefab == null)
                return false;

            prefabPath = AssetDatabase.GetAssetPath(prefab);
            prefabGuid = AssetDatabase.AssetPathToGUID(prefabPath);
            if (string.IsNullOrEmpty(prefabPath) || string.IsNullOrEmpty(prefabGuid))
            {
                error = "Unity did not return a stable asset path and GUID for the generated prefab.";
                if (!string.IsNullOrEmpty(prefabPath))
                    TreeKitBuilder.DeleteLibraryModelAsset(prefabPath, out _);
                prefabPath = string.Empty;
                prefabGuid = string.Empty;
                return false;
            }
            return true;
        }

        private bool RebuildLibraryModelAsset(
            LibraryEntry entry, TreeSettings sourceSettings, out string error)
        {
            error = string.Empty;
            if (entry == null || entry.settings == null || sourceSettings == null)
            {
                error = "The Library entry or its settings are missing.";
                return false;
            }

            if (!TryBuildLibraryModelAsset(sourceSettings, entry.id,
                    out string nextPath, out string nextGuid, out error))
                return false;

            TreeSettings previousSettings = entry.settings.Clone();
            string previousPath = entry.modelAssetPath;
            string previousGuid = entry.modelAssetGuid;
            long previousUpdated = entry.updatedUtcTicks;

            entry.settings = sourceSettings.Clone();
            entry.modelAssetPath = nextPath;
            entry.modelAssetGuid = nextGuid;
            entry.updatedUtcTicks = DateTime.UtcNow.Ticks;
            if (!SaveLibrary())
            {
                entry.settings = previousSettings;
                entry.modelAssetPath = previousPath;
                entry.modelAssetGuid = previousGuid;
                entry.updatedUtcTicks = previousUpdated;
                TreeKitBuilder.DeleteLibraryModelAsset(nextPath, out _);
                error = "The Library file could not be updated; the previous preset and model reference were restored.";
                return false;
            }

            return true;
        }

        private void DrawSelectedLibraryDetails(LibraryEntry selectedEntry)
        {
            LabelField(IsRussian ? "СВОЙСТВА ВАРИАНТА" : "VARIANT PROPERTIES",
                EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                EditorGUI.BeginChangeCheck();
                selectedEntry.title = TextField(IsRussian ? "Название" : "Title",
                    selectedEntry.title ?? string.Empty);
                selectedEntry.category = TextField(IsRussian ? "Назначение" : "Purpose",
                    selectedEntry.category ?? string.Empty);
                LabelField(IsRussian ? "Заметки" : "Notes", EditorStyles.miniLabel);
                selectedEntry.description = EditorGUILayout.TextArea(
                    selectedEntry.description ?? string.Empty, GUILayout.MinHeight(48f));
                if (EditorGUI.EndChangeCheck())
                {
                    selectedEntry.updatedUtcTicks = DateTime.UtcNow.Ticks;
                    SaveLibrary();
                }

                EditorGUILayout.Space(8f);
                LabelField(IsRussian ? "ОРГАНИЗАЦИЯ" : "ORGANIZATION",
                    EditorStyles.boldLabel);
                bool favorite = ToggleLeft(
                    IsRussian ? "★ Избранное" : "★ Favourite", selectedEntry.favorite);
                if (favorite != selectedEntry.favorite)
                {
                    selectedEntry.favorite = favorite;
                    selectedEntry.updatedUtcTicks = DateTime.UtcNow.Ticks;
                    SaveLibrary();
                }

                DrawSelectedEntryTagAssignments(selectedEntry);
                DrawSelectedEntryCollectionAssignments(selectedEntry);

                EditorGUILayout.Space(10f);
                DrawLibraryModelAssetControls(selectedEntry);

                EditorGUILayout.Space(14f);
                EditorGUILayout.LabelField(GUIContent.none, GUI.skin.horizontalSlider,
                    GUILayout.Height(1f));
                LabelField(IsRussian ? "ОПАСНАЯ ЗОНА" : "DANGER ZONE",
                    EditorStyles.boldLabel);

                bool inActiveSet = IsActiveLibraryEntry(selectedEntry.id);
                if (inActiveSet)
                {
                    HelpBox(IsRussian
                        ? "Сначала замените этот вариант во всех слотах Active Set."
                        : "Replace this variant in every Active Set slot before deleting it.",
                        MessageType.Warning);
                }

                using (new EditorGUI.DisabledScope(inActiveSet))
                {
                    Color previousBackground = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.62f, 0.27f, 0.27f, 1f);
                    if (Button(IsRussian ? "Удалить из библиотеки" : "Remove from Library",
                            EditorStyles.miniButton, GUILayout.Height(26f)))
                    {
                        bool confirmed = EditorUtility.DisplayDialog(
                            IsRussian ? "Удалить вариант?" : "Delete library variant?",
                            IsRussian
                                ? "Пресет будет удалён из библиотеки. Отдельная модель удалится только если проверка подтвердит отсутствие внешних ссылок."
                                : "Remove the preset? Its generated model is deleted only when the dependency audit confirms that no external assets reference it.",
                            IsRussian ? "Удалить" : "Delete",
                            IsRussian ? "Отмена" : "Cancel");
                        if (confirmed)
                        {
                            int entryIndex = library.entries.IndexOf(selectedEntry);
                            string modelPath = ResolveLibraryModelAssetPath(selectedEntry);
                            ReleaseLibraryThumbnail(selectedEntry.id);
                            library.entries.RemoveAt(entryIndex);
                            selectedLibraryId = null;
                            if (!SaveLibrary())
                            {
                                library.entries.Insert(entryIndex, selectedEntry);
                                selectedLibraryId = selectedEntry.id;
                                statusMessage = "Library save failed. The preset and its model reference were restored.";
                            }
                            else if (!string.IsNullOrEmpty(modelPath) &&
                                     !TreeKitBuilder.DeleteLibraryModelAsset(modelPath, out string deleteMessage))
                            {
                                statusMessage = "The preset was removed, but its model is still referenced and was kept: " + deleteMessage;
                            }
                            else
                            {
                                statusMessage = "Preset removed from Library.";
                            }
                        }
                    }
                    GUI.backgroundColor = previousBackground;
                }
            }
        }

        private void DrawSelectedEntryTagAssignments(LibraryEntry selectedEntry)
        {
            LabelField(IsRussian ? "Теги" : "Tags", EditorStyles.boldLabel);
            var knownTags = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LibraryEntry entry in library.entries)
            {
                if (entry == null || entry.tags == null) continue;
                foreach (string tag in entry.tags)
                    if (!string.IsNullOrWhiteSpace(tag))
                        knownTags.Add(tag.Trim());
            }

            if (knownTags.Count == 0)
                LabelField(IsRussian ? "Пока нет общих тегов." : "No shared tags yet.",
                    EditorStyles.miniLabel);

            foreach (string tag in knownTags)
            {
                bool contains = selectedEntry.tags != null &&
                    selectedEntry.tags.Exists(value =>
                        string.Equals(value, tag, StringComparison.OrdinalIgnoreCase));
                bool next = EditorGUILayout.ToggleLeft(tag, contains);
                if (next == contains) continue;

                if (selectedEntry.tags == null)
                    selectedEntry.tags = new List<string>();
                if (next) selectedEntry.tags.Add(tag);
                else selectedEntry.tags.RemoveAll(value =>
                    string.Equals(value, tag, StringComparison.OrdinalIgnoreCase));
                selectedEntry.updatedUtcTicks = DateTime.UtcNow.Ticks;
                SaveLibrary();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                newTagName = EditorGUILayout.TextField(
                    newTagName, GUILayout.MinWidth(110f), GUILayout.ExpandWidth(true));
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(newTagName)))
                {
                    if (Button(IsRussian ? "+ Тег" : "+ Tag",
                            EditorStyles.miniButton, GUILayout.Width(68f)))
                    {
                        string tag = newTagName.Trim();
                        bool exists = selectedEntry.tags != null && selectedEntry.tags.Exists(value =>
                            string.Equals(value, tag, StringComparison.OrdinalIgnoreCase));
                        if (!exists)
                        {
                            if (selectedEntry.tags == null)
                                selectedEntry.tags = new List<string>();
                            selectedEntry.tags.Add(tag);
                            selectedEntry.updatedUtcTicks = DateTime.UtcNow.Ticks;
                            SaveLibrary();
                        }
                        newTagName = string.Empty;
                        GUI.FocusControl(null);
                    }
                }
            }
        }

        private void DrawSelectedEntryCollectionAssignments(LibraryEntry selectedEntry)
        {
            EditorGUILayout.Space(6f);
            LabelField(IsRussian ? "Коллекции" : "Collections", EditorStyles.boldLabel);
            if (library.collections == null || library.collections.Count == 0)
            {
                LabelField(IsRussian
                    ? "Создайте коллекцию рядом с фильтром сверху."
                    : "Create a collection beside the filter above.",
                    EditorStyles.miniLabel);
                return;
            }

            foreach (LibraryCollection collection in library.collections)
            {
                if (collection == null || string.IsNullOrWhiteSpace(collection.id)) continue;
                bool contains = selectedEntry.collectionIds != null &&
                    selectedEntry.collectionIds.Contains(collection.id);
                bool next = EditorGUILayout.ToggleLeft(
                    string.IsNullOrWhiteSpace(collection.name) ? collection.id : collection.name,
                    contains);
                if (next == contains) continue;

                if (selectedEntry.collectionIds == null)
                    selectedEntry.collectionIds = new List<string>();
                if (next && !selectedEntry.collectionIds.Contains(collection.id))
                    selectedEntry.collectionIds.Add(collection.id);
                else if (!next)
                    selectedEntry.collectionIds.Remove(collection.id);
                selectedEntry.updatedUtcTicks = DateTime.UtcNow.Ticks;
                SaveLibrary();
            }
        }

        private static List<string> ParseTags(string value)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(value))
                return result;

            string[] parts = value.Split(',');
            foreach (string part in parts)
            {
                string tag = part.Trim();
                if (tag.Length == 0) continue;
                bool duplicate = result.Exists(existing =>
                    string.Equals(existing, tag, StringComparison.OrdinalIgnoreCase));
                if (!duplicate) result.Add(tag);
            }
            return result;
        }

        private bool MatchesLibraryFilter(LibraryEntry entry)
        {
            if (librarySpeciesFilter > 0 && (int)entry.settings.species != librarySpeciesFilter - 1)
                return false;

            bool active = IsActiveLibraryEntry(entry.id);
            if (libraryStateFilter == 1 && !active)
                return false;
            if (libraryStateFilter == 2 && active)
                return false;
            if (libraryFavoritesOnly && !entry.favorite)
                return false;
            if (libraryCollectionFilter > 0)
            {
                if (library.collections == null || libraryCollectionFilter > library.collections.Count ||
                    entry.collectionIds == null ||
                    !entry.collectionIds.Contains(library.collections[libraryCollectionFilter - 1].id))
                    return false;
            }

            if (string.IsNullOrWhiteSpace(librarySearch))
                return true;

            string query = librarySearch.Trim();
            if ((entry.title ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (entry.description ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (entry.category ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                entry.settings.species.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                SpeciesLabel(entry.settings.species).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                entry.settings.seed.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (entry.id ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (entry.tags != null)
                foreach (string tag in entry.tags)
                    if ((tag ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
            return false;
        }

        private void DrawActiveSetPanel()
        {
            LabelField("Runtime Active Set", EditorStyles.boldLabel);
            HelpBox(
                "The world generator uses eight stable slots: one for each regular species and two for Palm. Change the selected source variant without duplicating ordinary species.",
                MessageType.Info);

            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                bool changed = false;
                int columns = Mathf.Clamp(Mathf.FloorToInt(position.width / 360f), 1, 3);
                for (int speciesIndex = 0; speciesIndex < TreeSettings.SpeciesCount; speciesIndex++)
                {
                    if (speciesIndex % columns == 0)
                        EditorGUILayout.BeginHorizontal();
                    TreeSpecies species = (TreeSpecies)speciesIndex;
                    List<LibraryEntry> variants = GetLibraryVariants(species);

                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            LabelField(SpeciesLabel(species), EditorStyles.boldLabel);
                            bool enabled = (library.activeSpeciesMask & (1 << speciesIndex)) != 0;
                            bool nextEnabled = ToggleLeft("Enabled in world", enabled, GUILayout.Width(125f));
                            if (nextEnabled != enabled)
                            {
                                if (nextEnabled) library.activeSpeciesMask |= 1 << speciesIndex;
                                else library.activeSpeciesMask &= ~(1 << speciesIndex);
                                changed = true;
                            }
                        }

                        int slotsForSpecies = ForestLayout.VariantCountForSpecies(species);
                        if (variants.Count == 0)
                        {
                            HelpBox("This species has no library entries.", MessageType.Warning);
                            if (Button("Create default variant"))
                            {
                                var addedEntries = new List<LibraryEntry>();
                                List<string> previousActiveIds = new List<string>(library.activeIds);
                                for (int slot = 0; slot < slotsForSpecies; slot++)
                                {
                                    int seed = slot == 0 ? 3 : 11;
                                    LibraryEntry added = AddLibraryEntry(TreeSettings.Default(species, seed));
                                    int activeIndex = ForestLayout.GetVariantIndex(species, slot);
                                    if (added != null && activeIndex >= 0 && activeIndex < library.activeIds.Count)
                                    {
                                        library.activeIds[activeIndex] = added.id;
                                        addedEntries.Add(added);
                                    }
                                }

                                if (!SaveLibrary())
                                {
                                    foreach (LibraryEntry added in addedEntries)
                                        library.entries.Remove(added);
                                    library.activeIds = previousActiveIds;
                                    statusMessage = "Library could not be saved. Default variants were rolled back.";
                                }
                                else
                                {
                                    int failedModels = 0;
                                    foreach (LibraryEntry added in addedEntries)
                                        if (!RebuildLibraryModelAsset(added, added.settings, out _))
                                            failedModels++;
                                    statusMessage = failedModels == 0
                                        ? "Preset and standalone model saved."
                                        : "Default presets were saved, but " + failedModels + " model asset(s) failed to generate.";
                                }

                                variants = GetLibraryVariants(species);
                                changed = true;
                            }
                        }
                        else
                        {
                            for (int slot = 0; slot < slotsForSpecies; slot++)
                            {
                                int activeIndex = ForestLayout.GetVariantIndex(species, slot);
                                string activeId = library.activeIds[activeIndex];
                                int selected = FindVariantIndex(variants, activeId);
                                string[] labels = new string[variants.Count];
                                for (int i = 0; i < variants.Count; i++)
                                    labels[i] = Tr("Seed ") + variants[i].settings.seed + "  ·  " + variants[i].id;

                                using (new EditorGUILayout.HorizontalScope())
                                {
                                    string slotLabel = selectedActiveSlot == activeIndex
                                        ? Tr("Slot ") + (slot + 1) + "  ·  " + Tr("PREVIEW")
                                        : Tr("Slot ") + (slot + 1);
                                    int next = Popup(slotLabel, Mathf.Max(0, selected), labels);
                                    if (next != selected && next >= 0 && next < variants.Count)
                                    {
                                        library.activeIds[activeIndex] = variants[next].id;
                                        selected = next;
                                        selectedLibraryId = variants[next].id;
                                        selectedActiveSlot = activeIndex;
                                        settings = variants[next].settings.Clone();
                                        compare = Compare.Single;
                                        view = View.Lod0;
                                        dirty = true;
                                        changed = true;
                                    }

                                    using (new EditorGUI.DisabledScope(selected < 0 || selected >= variants.Count))
                                    {
                                        if (Button("Preview", GUILayout.Width(68f)))
                                        {
                                            LibraryEntry chosen = variants[selected];
                                            selectedLibraryId = chosen.id;
                                            selectedActiveSlot = activeIndex;
                                            settings = chosen.settings.Clone();
                                            compare = Compare.Single;
                                            view = View.Lod0;
                                            dirty = true;
                                        }
                                    }
                                }

                                if (selected >= 0 && selected < variants.Count)
                                    LabelField(Tr("Using ") + variants[selected].id, EditorStyles.miniLabel);
                            }
                        }
                        if ((library.activeSpeciesMask & (1 << speciesIndex)) == 0)
                            LabelField("Excluded from world placement", EditorStyles.miniLabel);
                    }
                    if (speciesIndex % columns == columns - 1 ||
                        speciesIndex == TreeSettings.SpeciesCount - 1)
                        EditorGUILayout.EndHorizontal();
                }

                if (changed)
                    SaveLibrary();
            }

            if (!string.IsNullOrEmpty(statusMessage))
                HelpBox(statusMessage, MessageType.None);
        }

        private void DrawBuildSelectionPanel()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                LabelField("Build selection", EditorStyles.boldLabel);
                HelpBox("Build input is the same eight-slot selection as Active Set. Choose each source variant here or in Active Set; both views stay synchronized.",
                    MessageType.Info);

                if (library == null || library.activeIds == null ||
                    library.activeIds.Count != ForestLayout.VariantCount)
                {
                    HelpBox("Active Set must contain exactly " + ForestLayout.VariantCount +
                        " ordered slots before Build selection can be edited.", MessageType.Warning);
                    return;
                }

                bool changed = false;
                bool saveFailed = false;
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                {
                    for (int speciesIndex = 0; speciesIndex < TreeSettings.SpeciesCount; speciesIndex++)
                    {
                        TreeSpecies species = (TreeSpecies)speciesIndex;
                        List<LibraryEntry> variants = GetLibraryVariants(species);
                        int slotsForSpecies = ForestLayout.VariantCountForSpecies(species);
                        for (int slot = 0; slot < slotsForSpecies; slot++)
                        {
                            int activeIndex = ForestLayout.GetVariantIndex(species, slot);
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                EditorGUILayout.LabelField(Tr("Build slot ") + (activeIndex + 1) + " · " +
                                    SpeciesLabel(species), EditorStyles.miniBoldLabel, GUILayout.Width(190f));

                                if (variants.Count == 0)
                                {
                                    EditorGUILayout.LabelField(IsRussian ? "Нет вариантов" : "No variants");
                                    continue;
                                }

                                string activeId = library.activeIds[activeIndex];
                                int selected = FindVariantIndex(variants, activeId);
                                var labels = new string[variants.Count];
                                for (int i = 0; i < variants.Count; i++)
                                    labels[i] = FormatEntry(variants[i]);

                                int next = EditorGUILayout.Popup(Mathf.Max(0, selected), labels);
                                if (next != selected && next >= 0 && next < variants.Count)
                                {
                                    string previousId = library.activeIds[activeIndex];
                                    library.activeIds[activeIndex] = variants[next].id;
                                    if (SaveLibrary())
                                    {
                                        selectedLibraryId = variants[next].id;
                                        changed = true;
                                    }
                                    else
                                    {
                                        library.activeIds[activeIndex] = previousId;
                                        saveFailed = true;
                                    }
                                }
                            }
                        }
                    }
                }

                if (saveFailed)
                    HelpBox("Library save failed. The previous Build selection was restored.", MessageType.Error);
                else if (changed)
                    statusMessage = "Build selection saved.";

                HelpBox("Build will bake these eight selected source variants.", MessageType.None);
            }
        }

        private void DrawRuntimePanel()
        {
            LabelField(IsRussian ? "Сборка и проверка" : "Build and verification", EditorStyles.largeLabel);
            DrawBuildSelectionPanel();
            EditorGUILayout.Space(5f);
            bool valid = TryGetActiveVariants(out _, out string validation);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                LabelField(IsRussian ? "Проверка активного набора" : "Active Set validation", EditorStyles.boldLabel);
                HelpBox(validation, valid ? MessageType.Info : MessageType.Error);
                using (new EditorGUI.DisabledScope(!valid || Application.isPlaying))
                {
                    if (Button(IsRussian ? "Собрать изолированное поколение" : "Bake isolated generation",
                            GUILayout.Height(32f)))
                        BakeActiveSet();
                }

                if (stagedKit == null)
                    stagedKit = TreeKitBuilder.FindLatestStagedKit();
                if (stagedKit != null)
                {
                    LabelField("Generated build · " + stagedKit.BuildId, EditorStyles.miniLabel);
                    LabelField("World import path remains unchanged until explicit import.", EditorStyles.miniLabel);
                    using (new EditorGUI.DisabledScope(Application.isPlaying))
                    {
                        if (Button(IsRussian ? "Импортировать набор в игровой мир" : "Import generated Kit into world",
                                GUILayout.Height(30f)))
                            PublishStagedKit();
                    }
                }
            }

            EditorGUILayout.Space(8f);
            LabelField("Runtime Tree Kit", EditorStyles.boldLabel);
            TreeKit nextKit = LoadNextRunKit();
            string currentFingerprint = CalculateActiveFingerprint();
            bool nextKitMatchesActiveSet = nextKit != null &&
                !string.IsNullOrEmpty(currentFingerprint) &&
                string.Equals(nextKit.SourceFingerprint, currentFingerprint, StringComparison.Ordinal);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                LabelField("NEXT PLAY MODE · stable Resources reference", EditorStyles.boldLabel);
                if (nextKit == null)
                {
                    HelpBox("No active Kit.asset exists yet. Configure the Active Set and bake it from Tree Studio.", MessageType.Warning);
                }
                else
                {
                    DrawKitSummary(nextKit);
                    bool pendingChanges = !nextKitMatchesActiveSet;
                    if (pendingChanges)
                        HelpBox("The current Library / Active Set differs from this Kit. Build Active Set before relying on it in the next Play Mode.", MessageType.Warning);
                    else
                        HelpBox("This Kit matches the current Active Set and is the version that the next InfiniteTerrain.Setup() will load.", MessageType.Info);
                }
            }

            EditorGUILayout.Space(5f);
            if (EditorApplication.isPlaying)
            {
                LabelField("ACTUALLY LOADED BY INFINITETERRAIN", EditorStyles.boldLabel);
                MonoBehaviour[] runtimeComponents = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
                int found = 0;
                foreach (MonoBehaviour component in runtimeComponents)
                {
                    ITreeKitRuntimeSource world = component as ITreeKitRuntimeSource;
                    if (world == null || component == null ||
                        !component.gameObject.scene.IsValid() || !component.gameObject.scene.isLoaded)
                        continue;

                    found++;
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        LabelField(component.name, EditorStyles.boldLabel);
                        LabelField("Trees enabled", world.RuntimeTreesEnabled ? "Yes" : "No");
                        TreeKit loadedKit = world.RuntimeTreeKit;
                        if (loadedKit == null)
                        {
                            HelpBox("This world has not captured a TreeKit yet, or the runtime resource is missing.", MessageType.Warning);
                            continue;
                        }

                        LabelField("Active tree chunks", world.RuntimeTreeChunkCount.ToString());
                        LabelField("Spawned / batched trees", world.RuntimeTreeInstanceCount.ToString());
                        LabelField("Pending tree spawns", world.RuntimePendingTreeCount.ToString());
                        DrawKitSummary(loadedKit);
                        bool stale = !nextKitMatchesActiveSet || nextKit == null ||
                                     !string.Equals(loadedKit.BuildId, nextKit.BuildId, StringComparison.Ordinal) ||
                                     !string.Equals(loadedKit.SourceFingerprint, nextKit.SourceFingerprint, StringComparison.Ordinal);
                        if (stale)
                            HelpBox("The running world and/or next-run Kit is behind the current Active Set. Build the Active Set, then stop and start Play Mode to load it.", MessageType.Warning);
                        else
                            HelpBox("Live runtime and next Play Mode point to the same build generation.", MessageType.Info);
                    }
                }

                if (found == 0)
                    HelpBox("Play Mode is active, but no loaded InfiniteTerrain component was found. Runtime load cannot be confirmed yet.", MessageType.Warning);
            }
            else
            {
                HelpBox(
                    "Edit Mode shows what the next Play Mode will load. The live runtime section becomes authoritative only after InfiniteTerrain.Setup() has run in Play Mode.",
                    MessageType.Info);
            }

            EditorGUILayout.Space(7f);
            LabelField("Legacy asset cleanup", EditorStyles.boldLabel);
            HelpBox(
                "The audit scans obsolete versioned runtime builds and standalone Library model generations. Current Library model references and any generation used by an external asset are protected.",
                MessageType.None);

            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (Button("Analyze obsolete generated assets"))
                    AnalyzeCleanup();

                if (cleanupReport != null && !string.IsNullOrEmpty(cleanupReport.blockingMessage))
                {
                    HelpBox(cleanupReport.blockingMessage, MessageType.Warning);
                }
                else if (cleanupReport != null)
                {
                    LabelField("Obsolete generations", cleanupReport.CandidateCount.ToString() + " assets");
                    LabelField("Safe generations", cleanupReport.safeGroups.Count.ToString());
                    LabelField("Protected generations", cleanupReport.protectedGroups.Count.ToString());

                    if (cleanupReport.safeGroups.Count > 0)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            if (Button("Select all safe"))
                                foreach (TreeKitBuilder.CleanupGroup group in cleanupReport.safeGroups)
                                    cleanupSelection.Add(group.root);
                            if (Button("Clear selection"))
                                cleanupSelection.Clear();
                        }

                        cleanupScroll = EditorGUILayout.BeginScrollView(cleanupScroll, GUILayout.MinHeight(130f), GUILayout.MaxHeight(260f));
                        foreach (TreeKitBuilder.CleanupGroup group in cleanupReport.safeGroups)
                        {
                            bool selected = cleanupSelection.Contains(group.root);
                            bool next = ToggleLeft(group.root + "  ·  " + group.assetCount + " assets", selected);
                            if (next) cleanupSelection.Add(group.root);
                            else cleanupSelection.Remove(group.root);
                        }
                        EditorGUILayout.EndScrollView();

                        int selectedCount = 0;
                        int selectedAssetCount = 0;
                        foreach (TreeKitBuilder.CleanupGroup group in cleanupReport.safeGroups)
                        {
                            if (!cleanupSelection.Contains(group.root))
                                continue;
                            selectedCount++;
                            selectedAssetCount += group.assetCount;
                        }

                        showCleanupContents = Foldout(showCleanupContents,
                            "Review exact files to delete · " + selectedAssetCount + " assets", true);
                        if (showCleanupContents && selectedCount > 0)
                        {
                            cleanupPathScroll = EditorGUILayout.BeginScrollView(cleanupPathScroll,
                                GUILayout.MinHeight(100f), GUILayout.MaxHeight(190f));
                            foreach (string assetPath in cleanupReport.safePaths)
                            {
                                foreach (TreeKitBuilder.CleanupGroup group in cleanupReport.safeGroups)
                                {
                                    if (cleanupSelection.Contains(group.root) &&
                                        assetPath.StartsWith(group.root + "/", StringComparison.Ordinal))
                                    {
                                        LabelField(assetPath, EditorStyles.miniLabel);
                                        break;
                                    }
                                }
                            }
                            EditorGUILayout.EndScrollView();
                        }

                        using (new EditorGUI.DisabledScope(selectedCount == 0))
                        {
                            if (Button(Tr("Delete selected generations (") + selectedCount + ")", GUILayout.Height(28f)))
                            {
                                bool confirm = DisplayDialog(
                                    "Remove obsolete KAVS tree generations?",
                                    "The selected generations will be audited again immediately before deletion. A generation is preserved in full if any of its assets has an external reference. The active Kit and protected generations are not deleted.",
                                    "Delete selected", "Cancel");
                                if (confirm)
                                {
                                    int deleted = TreeKitBuilder.DeleteSafeGroups(
                                        cleanupReport, cleanupSelection, GetLibraryModelPaths());
                                    cleanupSelection.Clear();
                                    statusMessage = Tr("Removed ") + deleted + " " + Tr("assets from selected obsolete generations.");
                                    AnalyzeCleanup();
                                }
                            }
                        }

                        if (!cleanupCompleted && Button("Finish and keep remaining generations"))
                        {
                            cleanupCompleted = true;
                            statusMessage = "Cleanup review completed. Unselected safe generations were intentionally kept.";
                        }
                    }

                    if (cleanupReport.protectedGroups.Count > 0)
                    {
                        LabelField("Protected generations · kept intact", EditorStyles.miniBoldLabel);
                        foreach (TreeKitBuilder.CleanupGroup group in cleanupReport.protectedGroups)
                            LabelField(group.root + "  ·  " + group.assetCount + " assets (external references)", EditorStyles.miniLabel);
                    }
                    if (cleanupReport.safeGroups.Count == 0)
                        cleanupCompleted = true;
                }
            }

            if (!string.IsNullOrEmpty(statusMessage))
                HelpBox(statusMessage, MessageType.None);
        }

        private void DrawKitSummary(TreeKit kit)
        {
            ObjectField("Kit asset", kit, typeof(TreeKit), false);
            LabelField("Build ID", string.IsNullOrEmpty(kit.BuildId) ? "Legacy / not yet versioned" : kit.BuildId);
            LabelField("Generated from", string.IsNullOrEmpty(kit.GeneratedRoot) ? "Legacy folder" : kit.GeneratedRoot);
            LabelField("Source fingerprint", string.IsNullOrEmpty(kit.SourceFingerprint) ? "Not recorded" : kit.SourceFingerprint);
            LabelField("Built UTC", string.IsNullOrEmpty(kit.BuiltUtc) ? "Unknown" : kit.BuiltUtc);
            LabelField("Variants", kit.entries != null ? kit.entries.Length.ToString() : "Missing");
            int mask = kit.ActiveSpeciesMask;
            int enabled = 0;
            for (int i = 0; i < TreeSettings.SpeciesCount; i++)
                if ((mask & (1 << i)) != 0) enabled++;
            LabelField("Enabled species", enabled + " / " + TreeSettings.SpeciesCount);
            if (!kit.HasCurrentEntryLayout)
                HelpBox("This Kit uses the legacy 14-entry layout. Build Active Set to create the current 8-entry runtime Kit.", MessageType.Error);

            showKitEntries = Foldout(showKitEntries, "Loaded entries · prefab / LOD / mesh / material references", true);
            if (!showKitEntries || kit.entries == null)
                return;

            for (int i = 0; i < kit.entries.Length; i++)
            {
                TreeKit.Entry entry = kit.entries[i];
                TreeSettings variant = entry.settings;
                string species = variant != null ? SpeciesLabel(variant.species) : Tr("Unknown species");
                string seed = variant != null ? variant.seed.ToString() : "?";
                int speciesIndex = variant != null ? (int)variant.species : -1;
                bool active = speciesIndex >= 0 && speciesIndex < TreeSettings.SpeciesCount &&
                              (mask & (1 << speciesIndex)) != 0;

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    LabelField(Tr("Slot ") + i + "  ·  " + species + "  ·  " + Tr("seed") + " " + seed +
                                               (active ? "  ·  " + Tr("ENABLED") : "  ·  " + Tr("EXCLUDED")), EditorStyles.boldLabel);

                    if (entry.prefab == null)
                    {
                        HelpBox("Prefab reference is missing.", MessageType.Error);
                        continue;
                    }

                    ObjectField("Prefab", entry.prefab, typeof(GameObject), false);
                    LabelField("Asset path", AssetDatabase.GetAssetPath(entry.prefab), EditorStyles.miniLabel);
                    LODGroup group = entry.prefab.GetComponent<LODGroup>();
                    LOD[] lods = group != null ? group.GetLODs() : null;
                    LabelField("LODGroup", lods != null ? lods.Length + " " + Tr("levels") : "Missing");
                    if (lods == null)
                        continue;

                    for (int lodIndex = 0; lodIndex < lods.Length; lodIndex++)
                    {
                        Renderer[] renderers = lods[lodIndex].renderers;
                        Renderer renderer = renderers != null && renderers.Length > 0 ? renderers[0] : null;
                        MeshFilter filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
                        Mesh mesh = filter != null ? filter.sharedMesh : null;
                        Material material = renderer != null ? renderer.sharedMaterial : null;
                        string lodName = lodIndex < TreeKitBuilder.LevelNames.Length
                            ? TreeKitBuilder.LevelNames[lodIndex]
                            : "LOD" + lodIndex;
                        string meshInfo = mesh != null ? mesh.name + " · " + mesh.vertexCount + " " + Tr("vertices") : Tr("MISSING MESH");
                        string materialInfo = material != null
                            ? material.name + " · " + (material.shader != null ? material.shader.name : Tr("no shader"))
                            : Tr("MISSING MATERIAL");
                        LabelField(lodName, meshInfo + "  |  " + materialInfo, EditorStyles.miniLabel);
                    }
                }
            }
        }

        private void AnalyzeCleanup()
        {
            cleanupReport = TreeKitBuilder.AnalyzeCleanup(GetLibraryModelPaths());
            cleanupSelection.Clear();
            cleanupCompleted = string.IsNullOrEmpty(cleanupReport.blockingMessage) &&
                               cleanupReport.safeGroups.Count == 0;
            statusMessage = !string.IsNullOrEmpty(cleanupReport.blockingMessage)
                ? cleanupReport.blockingMessage
                : cleanupReport.CandidateCount == 0
                ? "No obsolete generated assets were found in the managed KAVS locations."
                : "Dependency audit complete. Referenced assets are protected.";
        }

        private void BakeActiveSet()
        {
            if (Application.isPlaying)
            {
                statusMessage = "Stop Play Mode before generating tree assets.";
                return;
            }

            if (!TryGetActiveVariants(out List<TreeSettings> variants, out string validation))
            {
                statusMessage = validation;
                return;
            }

            string fingerprint = CalculateActiveFingerprint();
            stagedKit = TreeKitBuilder.BuildActiveSet(variants, library.activeSpeciesMask, fingerprint);
            if (stagedKit == null)
            {
                statusMessage = "Generation failed. The world import Kit was not touched; inspect the Unity Console.";
                return;
            }

            statusMessage = "Generated and validated in isolation. The world import is unchanged until you explicitly import this build.";
            cleanupReport = null;
            cleanupCompleted = false;
            EditorGUIUtility.PingObject(stagedKit);
            Repaint();
        }

        private void PublishStagedKit()
        {
            if (Application.isPlaying)
            {
                statusMessage = "Stop Play Mode before importing a generated Kit into the world.";
                return;
            }

            if (stagedKit == null)
                stagedKit = TreeKitBuilder.FindLatestStagedKit();

            if (stagedKit == null)
            {
                statusMessage = "No generated Kit is available to import.";
                return;
            }

            string currentFingerprint = CalculateActiveFingerprint();
            if (string.IsNullOrEmpty(currentFingerprint) ||
                !string.Equals(stagedKit.SourceFingerprint, currentFingerprint, StringComparison.Ordinal))
            {
                statusMessage = "The generated Kit does not match the current Active Set. Bake a fresh isolated generation before importing.";
                return;
            }

            TreeKit imported = TreeKitBuilder.PublishStagedKit(stagedKit);
            if (imported == null)
            {
                statusMessage = "World import failed. The previous import Kit was preserved; inspect the Unity Console.";
                return;
            }

            statusMessage = "Generated Kit imported to the stable world path. Restart Play Mode to load it.";
            EditorGUIUtility.PingObject(imported);
            Repaint();
        }

        private bool TryGetActiveVariants(out List<TreeSettings> variants, out string message)
        {
            variants = new List<TreeSettings>(ForestLayout.VariantCount);
            if (library == null || library.activeIds == null)
            {
                message = "Library data is not loaded.";
                return false;
            }

            int required = ForestLayout.VariantCount;
            if (library.activeIds.Count != required)
            {
                message = "Active Set must contain exactly " + required + " ordered species slots.";
                return false;
            }
            if ((library.activeSpeciesMask & TreeKit.FullSpeciesMask) == 0)
            {
                message = "No tree species are enabled. Enable at least one species before building the runtime set.";
                return false;
            }

            for (int i = 0; i < required; i++)
            {
                LibraryEntry entry = FindLibraryEntry(library.activeIds[i]);
                int expectedSpeciesIndex = ForestLayout.GetSpeciesIndexForVariant(i);
                TreeSpecies expected = (TreeSpecies)expectedSpeciesIndex;
                if (entry == null || entry.settings == null || expectedSpeciesIndex < 0 ||
                    (int)entry.settings.species != expectedSpeciesIndex)
                {
                    message = Tr("Slot ") + (i + 1) + Tr(" must reference a Library variant of ") + SpeciesLabel(expected) + ".";
                    return false;
                }
                variants.Add(entry.settings.Clone());
            }

            message = "Valid: 8 ordered variants, one per regular species and two for Palm. Disabled species remain in the Kit layout but are skipped by both near and far runtime render paths.";
            return true;
        }

        private string CalculateActiveFingerprint()
        {
            if (!TryGetActiveVariants(out List<TreeSettings> variants, out _))
                return string.Empty;

            var builder = new StringBuilder(2048);
            builder.Append(TreeKitBuilder.BuildRevision).Append('|');
            builder.Append(library.activeSpeciesMask).Append('|');
            foreach (TreeSettings variant in variants)
                builder.Append(JsonUtility.ToJson(variant)).Append('|');
            return Hash128.Compute(builder.ToString()).ToString();
        }

        private bool HasCurrentRuntimeKit()
        {
            TreeKit next = LoadNextRunKit();
            if (next == null ||
                string.IsNullOrEmpty(next.SourceFingerprint) ||
                !string.Equals(next.SourceFingerprint, CalculateActiveFingerprint(), StringComparison.Ordinal))
                return false;

            MonoBehaviour[] runtimeComponents = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
            bool foundWorld = false;
            foreach (MonoBehaviour component in runtimeComponents)
            {
                ITreeKitRuntimeSource world = component as ITreeKitRuntimeSource;
                if (world == null || component == null ||
                    !component.gameObject.scene.IsValid() || !component.gameObject.scene.isLoaded)
                    continue;

                foundWorld = true;
                TreeKit loaded = world.RuntimeTreeKit;
                if (loaded == null ||
                    !string.Equals(loaded.BuildId, next.BuildId, StringComparison.Ordinal) ||
                    !string.Equals(loaded.SourceFingerprint, next.SourceFingerprint, StringComparison.Ordinal))
                    return false;
            }
            return foundWorld;
        }

        private TreeKit LoadNextRunKit()
        {
            return AssetDatabase.LoadAssetAtPath<TreeKit>(TreeKitBuilder.ActiveKitPath);
        }

        private void DrawPreview(Rect rect)
        {
            Event e = Event.current;
            if (rect.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseDrag)
                {
                    orbit.x += e.delta.x * 0.5f;
                    orbit.y = Mathf.Clamp(orbit.y + e.delta.y * 0.3f, -85f, 60f);
                    e.Use();
                    Repaint();
                }
                else if (e.type == EventType.ScrollWheel)
                {
                    zoom = Mathf.Clamp(zoom * (1f + e.delta.y * 0.03f), 0.3f, 3f);
                    e.Use();
                    Repaint();
                }
            }

            if (e.type != EventType.Repaint || preview == null || items.Count == 0 || rect.width < 10f)
                return;

            float total = 0f, tallest = 0f;
            foreach (PreviewItem item in items)
            {
                total += item.width + 1f;
                tallest = Mathf.Max(tallest, item.height);
            }

            preview.BeginPreview(rect, GUIStyle.none);
            Camera camera = preview.camera;
            float tan = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float distance = Mathf.Max(tallest * 0.6f / tan, total * 0.55f / (tan * rect.width / rect.height)) * zoom;
            Quaternion rotation = Quaternion.Euler(orbit.y, 0f, 0f);
            Vector3 target = new Vector3(0f, tallest * 0.5f, 0f);
            camera.transform.position = target - rotation * Vector3.forward * distance;
            camera.transform.rotation = rotation;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.6f, 0.74f, 0.82f);
            preview.lights[0].intensity = 1.5f;
            preview.lights[0].color = new Color(1f, 0.93f, 0.78f);
            preview.lights[0].transform.rotation = Quaternion.Euler(45f, 40f, 0f);
            preview.lights[1].intensity = 0f;

            float x = -total * 0.5f;
            foreach (PreviewItem item in items)
            {
                x += (item.width + 1f) * 0.5f;
                Matrix4x4 matrix = Matrix4x4.TRS(new Vector3(x, 0f, 0f),
                    Quaternion.Euler(0f, orbit.x, 0f), Vector3.one);
                preview.DrawMesh(item.mesh, matrix, item.material, 0);
                x += (item.width + 1f) * 0.5f;
            }
            preview.Render(true);
            GUI.DrawTexture(rect, preview.EndPreview(), ScaleMode.StretchToFill, false);
        }

        private void Regenerate()
        {
            dirty = false;
            Release();
            switch (compare)
            {
                case Compare.Single:
                    AddPreview(settings, view, Tr(view.ToString()));
                    break;
                case Compare.AllLods:
                    AddPreview(settings, View.Lod0, "LOD0 · 5,600 tris");
                    AddPreview(settings, View.Lod1, "LOD1 · 2,500 tris");
                    AddPreview(settings, View.Lod2, "LOD2 · 700 tris");
                    AddPreview(settings, View.Impostor, "LOD4 · Impostor");
                    break;
                case Compare.FourSeeds:
                    for (int i = 0; i < 4; i++)
                    {
                        TreeSettings candidate = settings.Clone();
                        candidate.seed += i;
                        AddPreview(candidate, view, "Seed " + candidate.seed);
                    }
                    break;
                default:
                    for (int i = 0; i < TreeSettings.SpeciesCount; i++)
                        AddPreview(TreeSettings.Default((TreeSpecies)i, settings.seed), view, SpeciesLabel((TreeSpecies)i));
                    break;
            }
            Repaint();
        }

        private T Temp<T>(T asset) where T : UnityEngine.Object
        {
            asset.hideFlags = HideFlags.HideAndDontSave;
            temporary.Add(asset);
            return asset;
        }

        private BarkTextureData BarkData => barkTextureData ?? (barkTextureData = TreeBarkTextureLibrary.Load());

        private Material CardMaterial()
        {
            if (cards != null)
                return cards;

            Texture2D texture = TreeMeshUtility.AtlasTexture();
            texture.hideFlags = HideFlags.HideAndDontSave;
            cards = new Material(Shader.Find("KAVS/World/Trees/Cards")) { hideFlags = HideFlags.HideAndDontSave };
            cards.SetTexture("_BaseMap", texture);
            BarkTextureData bark = BarkData;
            Texture2DArray barkAlbedo = TreeBarkTextureLibrary.BuildAlbedoArray(bark, false, false);
            Texture2DArray barkSurface = TreeBarkTextureLibrary.BuildSurfaceArray(bark, false, false);
            barkAlbedo.hideFlags = HideFlags.HideAndDontSave;
            barkSurface.hideFlags = HideFlags.HideAndDontSave;
            cards.SetTexture("_BarkAlbedo", barkAlbedo);
            cards.SetTexture("_BarkSurface", barkSurface);
            cards.SetFloat("_UseAuthoredBark", 1f);
            cards.SetFloat("_ShadowStrength", 0.72f);
            cards.SetFloat("_Translucency", 0.12f);
            cards.SetFloat("_VolumeShading", 0.98f);
            cards.SetFloat("_WindAmount", 0f);
            return cards;
        }

        private void AddPreview(TreeSettings candidate, View mode, string label)
        {
            TreeShape shape = ShapeBuilder.Build(candidate);
            var item = new PreviewItem { label = label };
            if (mode == View.Impostor)
            {
                BarkTextureData bark = BarkData;
                var image = ImpostorBaker.Bake(
                    GameTreeGenerator.Build(shape, TreeDetail.Lod0), TreeMeshUtility.AtlasMips(),
                    bark.albedo, bark.size);
                Texture2D albedo = Temp(TreeMeshUtility.ToTexture(
                    AlphaMips.Build(image.albedo, image.width, image.height, 8, 1),
                    image.width, image.height, false, "albedo"));
                Texture2D normal = Temp(TreeMeshUtility.ToTexture(
                    AlphaMips.Build(image.normalAo, image.width, image.height, 8, 1, 0),
                    image.width, image.height, true, "normal"));
                Material material = Temp(new Material(Shader.Find("KAVS/World/Trees/Impostor")));
                material.SetTexture("_AlbedoMap", albedo);
                material.SetTexture("_NormalMap", normal);
                material.SetFloat("_WindAmount", 0f);
                item.mesh = Temp(TreeMeshUtility.ImpostorMesh(image.frame, 0, 1, "impostor"));
                item.material = material;
            }
            else
            {
                item.mesh = Temp(TreeMeshUtility.ToMesh(
                    GameTreeGenerator.Build(shape, (TreeDetail)mode), "cards"));
                item.material = CardMaterial();
            }

            Bounds bounds = item.mesh.bounds;
            item.height = bounds.max.y;
            item.width = Mathf.Max(bounds.size.x, bounds.size.z);
            items.Add(item);
        }

        private void LoadLibrary()
        {
            library = null;
            libraryLoadBlocked = false;
            libraryLoadError = string.Empty;

            if (!File.Exists(LibraryFullPath) && File.Exists(LegacyLibraryFullPath))
            {
                string migrationTemp = LibraryFullPath + ".migration.tmp";
                try
                {
                    string legacyJson = File.ReadAllText(LegacyLibraryFullPath);
                    LibraryFile legacyData = string.IsNullOrWhiteSpace(legacyJson)
                        ? null : JsonUtility.FromJson<LibraryFile>(legacyJson);
                    string migrationError = string.Empty;
                    if (legacyData == null || legacyData.version < 1 || legacyData.version > 4 ||
                        !ValidateLibraryPayload(legacyData, out migrationError))
                    {
                        string reason = legacyData == null ? "The file is empty or invalid." :
                            legacyData.version < 1 || legacyData.version > 4
                                ? "The schema version is unsupported."
                                : migrationError;
                        BlockLibraryLoad("The legacy Tree Studio Library could not be safely migrated. " +
                                         reason + " The original ProjectSettings file was left untouched.");
                        return;
                    }

                    string externalDirectory = Path.GetDirectoryName(LibraryFullPath);
                    Directory.CreateDirectory(externalDirectory);
                    if (File.Exists(migrationTemp)) File.Delete(migrationTemp);
                    File.WriteAllText(migrationTemp, legacyJson);
                    File.Move(migrationTemp, LibraryFullPath);
                }
                catch (Exception exception)
                {
                    try
                    {
                        if (File.Exists(migrationTemp))
                            File.Delete(migrationTemp);
                    }
                    catch (Exception cleanupException)
                    {
                        Debug.LogWarning("[KAVS Tree Studio] Could not remove migration temporary file: " +
                                         cleanupException.Message);
                    }

                    BlockLibraryLoad("Could not migrate the legacy Tree Studio Library outside the project. " +
                                     "The original file was left untouched. " + exception.Message);
                    return;
                }
            }

            bool hasExistingFile = File.Exists(LibraryFullPath);
            if (hasExistingFile)
            {
                try
                {
                    string json = File.ReadAllText(LibraryFullPath);
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        BlockLibraryLoad("The Tree Studio Library file is empty. The original file was left untouched.");
                        return;
                    }

                    library = JsonUtility.FromJson<LibraryFile>(json);
                }
                catch (Exception exception)
                {
                    BlockLibraryLoad("Could not read the Tree Studio Library. The original file was left untouched.\n" +
                                     exception.Message);
                    return;
                }

                if (library == null)
                {
                    BlockLibraryLoad("The Tree Studio Library could not be deserialized. The original file was left untouched.");
                    return;
                }

                if (library.version < 1)
                {
                    BlockLibraryLoad("The Tree Studio Library has no supported version marker. The original file was left untouched.");
                    return;
                }

                if (library.version > 5)
                {
                    BlockLibraryLoad("This Tree Studio Library was written by a newer version (v" +
                                     library.version + "). Update KAVS before editing it. The original file was left untouched.");
                    return;
                }

                if (!ValidateLibraryPayload(library, out string payloadError))
                {
                    BlockLibraryLoad(payloadError + " The original file was left untouched.");
                    return;
                }
            }
            else
            {
                library = new LibraryFile();
            }

            if (library.entries == null) library.entries = new List<LibraryEntry>();
            if (library.collections == null) library.collections = new List<LibraryCollection>();
            if (library.activeIds == null) library.activeIds = new List<string>();

            var validCollectionIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = library.collections.Count - 1; i >= 0; i--)
            {
                LibraryCollection collection = library.collections[i];
                if (collection == null || string.IsNullOrWhiteSpace(collection.id) ||
                    string.IsNullOrWhiteSpace(collection.name) || !validCollectionIds.Add(collection.id))
                    library.collections.RemoveAt(i);
            }

            bool legacySlotLayout = library.activeIds.Count == ForestLayout.LegacyVariantCount;
            bool requiresLegacyBackup = library.version < 3 || legacySlotLayout;
            if (hasExistingFile && requiresLegacyBackup)
            {
                // Preserve the exact pre-migration payload before converting legacy Active Set slots.
                string backupPath = LibraryFullPath + ".pre-v3.bak";
                if (!File.Exists(backupPath))
                {
                    try
                    {
                        File.Copy(LibraryFullPath, backupPath, false);
                    }
                    catch (Exception exception)
                    {
                        BlockLibraryLoad("Could not create the pre-migration Library backup. " +
                                         "The original file was left untouched.\n" + exception.Message);
                        return;
                    }
                }
            }

            if (library.activeIds.Count == ForestLayout.LegacyVariantCount)
            {
                // Keep one selected variant for each regular species and both Palm slots.
                List<string> legacyIds = library.activeIds;
                var compactIds = new List<string>(ForestLayout.VariantCount);
                for (int speciesIndex = 0; speciesIndex < TreeSettings.SpeciesCount; speciesIndex++)
                {
                    TreeSpecies species = (TreeSpecies)speciesIndex;
                    int slotCount = ForestLayout.VariantCountForSpecies(species);
                    for (int slot = 0; slot < slotCount; slot++)
                    {
                        int legacyIndex = speciesIndex * ForestLayout.LegacySeedsPerSpecies + slot;
                        compactIds.Add(legacyIndex < legacyIds.Count ? legacyIds[legacyIndex] : string.Empty);
                    }
                }
                library.activeIds = compactIds;
                library.version = 2;
            }

            if (library.entries.Count == 0)
            {
                TreeKit existingKit = TreeKit.LoadDefault();
                if (existingKit != null && existingKit.entries != null)
                {
                    library.activeSpeciesMask = existingKit.ActiveSpeciesMask;
                    foreach (TreeKit.Entry entry in existingKit.entries)
                        if (entry.settings != null)
                            AddLibraryEntry(entry.settings.Clone());
                }
            }

            for (int speciesIndex = 0; speciesIndex < TreeSettings.SpeciesCount; speciesIndex++)
            {
                TreeSpecies species = (TreeSpecies)speciesIndex;
                List<LibraryEntry> variants = GetLibraryVariants(species);
                int slotCount = ForestLayout.VariantCountForSpecies(species);
                while (variants.Count < slotCount)
                {
                    int seed = variants.Count == 0 ? 3 : 11;
                    AddLibraryEntry(TreeSettings.Default(species, seed));
                    variants = GetLibraryVariants(species);
                }

                for (int slot = 0; slot < slotCount; slot++)
                {
                    int index = ForestLayout.GetVariantIndex(species, slot);
                    if (library.activeIds.Count <= index)
                        library.activeIds.Add(variants[slot].id);
                    else
                    {
                        LibraryEntry assigned = FindLibraryEntry(library.activeIds[index]);
                        if (assigned == null || assigned.settings == null || assigned.settings.species != species)
                            library.activeIds[index] = variants[slot].id;
                    }
                }
            }

            if (library.activeIds.Count > ForestLayout.VariantCount)
                library.activeIds.RemoveRange(ForestLayout.VariantCount,
                    library.activeIds.Count - ForestLayout.VariantCount);

            // The Workshop catalogue is intentionally not compacted to runtime slots.
            // Every valid unassigned variant remains available for later use.
            foreach (LibraryEntry entry in library.entries)
            {
                if (entry == null || entry.settings == null) continue;
                if (string.IsNullOrWhiteSpace(entry.title))
                    entry.title = entry.settings.species + " " + entry.settings.seed;
                if (string.IsNullOrWhiteSpace(entry.category))
                    entry.category = "Forest";
                if (entry.tags == null) entry.tags = new List<string>();
                if (entry.collectionIds == null) entry.collectionIds = new List<string>();
                else entry.collectionIds.RemoveAll(id => !validCollectionIds.Contains(id));
                if (entry.createdUtcTicks <= 0) entry.createdUtcTicks = DateTime.UtcNow.Ticks;
                if (entry.updatedUtcTicks <= 0) entry.updatedUtcTicks = entry.createdUtcTicks;
            }

            library.version = 5;
            library.activeSpeciesMask &= TreeKit.FullSpeciesMask;
            SaveLibrary();
            if (FindLibraryEntry(selectedLibraryId) == null && library.entries.Count > 0)
                selectedLibraryId = library.entries[0].id;

            LibraryEntry selected = FindLibraryEntry(selectedLibraryId);
            if (selected != null && selected.settings != null)
                settings = selected.settings.Clone();
        }

        private static bool ValidateLibraryPayload(LibraryFile data, out string error)
        {
            bool legacyLibrary = data.version < 4;
            if (!legacyLibrary && (data.entries == null || data.activeIds == null))
            {
                error = "The version 4 Tree Studio Library is missing its entries or Active Set data.";
                return false;
            }

            int entryCount = data.entries != null ? data.entries.Count : 0;
            int activeCount = data.activeIds != null ? data.activeIds.Count : 0;
            if (entryCount == 0)
            {
                // Older formats intentionally supported importing the existing baked Kit
                // when the editable Library had not yet been populated.
                bool legacyEmptySlotCount = activeCount == ForestLayout.LegacyVariantCount;
                bool currentSlots = activeCount == ForestLayout.VariantCount;
                if (!legacyLibrary || (activeCount != 0 && !legacyEmptySlotCount && !currentSlots))
                {
                    error = "The Tree Studio Library contains no variant entries for its declared format.";
                    return false;
                }

                error = string.Empty;
                return true;
            }

            var activeIds = data.activeIds ?? new List<string>();
            var speciesById = new Dictionary<string, TreeSpecies>(StringComparer.Ordinal);
            foreach (LibraryEntry entry in data.entries)
            {
                if (entry == null || entry.settings == null || string.IsNullOrWhiteSpace(entry.id))
                {
                    error = "The Tree Studio Library contains an entry with a missing ID or settings.";
                    return false;
                }

                if (!Enum.IsDefined(typeof(TreeSpecies), entry.settings.species))
                {
                    error = "The Tree Studio Library contains an entry with an unknown tree species.";
                    return false;
                }

                if (!ValidateLibrarySettings(entry.settings, out string settingsError))
                {
                    error = "Tree variant '" + entry.id + "' has invalid settings: " + settingsError;
                    return false;
                }

                if (speciesById.ContainsKey(entry.id))
                {
                    error = "The Tree Studio Library contains duplicate variant ID '" + entry.id + "'.";
                    return false;
                }

                speciesById.Add(entry.id, entry.settings.species);
            }

            bool legacySlots = activeIds.Count == ForestLayout.LegacyVariantCount;
            if (activeIds.Count == 0 && legacyLibrary)
            {
                error = string.Empty;
                return true;
            }
            if (!legacySlots && activeIds.Count != ForestLayout.VariantCount)
            {
                error = "The Tree Studio Library Active Set must contain either " +
                        ForestLayout.VariantCount + " current slots or " +
                        ForestLayout.LegacyVariantCount + " legacy slots.";
                return false;
            }

            for (int i = 0; i < activeIds.Count; i++)
            {
                string id = activeIds[i];
                if (string.IsNullOrWhiteSpace(id) || !speciesById.TryGetValue(id, out TreeSpecies assignedSpecies))
                {
                    error = "The Tree Studio Library Active Set references a missing variant in slot " + (i + 1) + ".";
                    return false;
                }

                int expectedSpeciesIndex = legacySlots
                    ? i / ForestLayout.LegacySeedsPerSpecies
                    : ForestLayout.GetSpeciesIndexForVariant(i);
                if (expectedSpeciesIndex < 0 || (int)assignedSpecies != expectedSpeciesIndex)
                {
                    error = "The Tree Studio Library Active Set assigns the wrong species to slot " + (i + 1) + ".";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        private static bool ValidateLibrarySettings(TreeSettings settings, out string error)
        {
            if (settings == null ||
                !Enum.IsDefined(typeof(TreeSpecies), settings.species) ||
                !Enum.IsDefined(typeof(TreeColorway), settings.colorway))
            {
                error = "species or colourway enum is out of range";
                return false;
            }

            if (!InLibraryRange(settings.height, 0.5f, 1.6f) ||
                !InLibraryRange(settings.crownWidth, 0.6f, 1.5f) ||
                !InLibraryRange(settings.trunkThickness, 0.6f, 1.6f) ||
                !InLibraryRange(settings.foliageDensity, 0.6f, 1.25f) ||
                !InLibraryRange(settings.leafSize, 0.6f, 1.5f) ||
                !InLibraryRange(settings.asymmetry, 0f, 1f) ||
                !InLibraryRange(settings.gnarliness, 0f, 1f) ||
                !InLibraryRange(settings.colorVariation, 0f, 1f) ||
                !IsFiniteColor(settings.leafTint) ||
                !IsFiniteColor(settings.barkTint))
            {
                error = "one or more dimensions, density or colour values are outside the supported range";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool InLibraryRange(float value, float min, float max) =>
            !float.IsNaN(value) && !float.IsInfinity(value) && value >= min && value <= max;

        private static bool IsFiniteColor(Color color) =>
            !float.IsNaN(color.r) && !float.IsInfinity(color.r) &&
            !float.IsNaN(color.g) && !float.IsInfinity(color.g) &&
            !float.IsNaN(color.b) && !float.IsInfinity(color.b) &&
            !float.IsNaN(color.a) && !float.IsInfinity(color.a);

        private void BlockLibraryLoad(string reason)
        {
            library = null;
            libraryLoadBlocked = true;
            libraryLoadError = IsRussian
                ? "Библиотека деревьев не загружена. Исходный файл не изменён.\n" + reason
                : reason;
            Debug.LogError("[KAVS Tree Studio] " + reason);
        }

        private bool SaveLibrary()
        {
            if (library == null || libraryLoadBlocked || Application.isPlaying)
                return false;

            library.version = 5;
            string temporaryPath = LibraryFullPath + ".tmp";
            try
            {
                string directory = Path.GetDirectoryName(LibraryFullPath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                // Finish the full payload before replacing the live file. The temporary file
                // stays on the same volume so the final replace is atomic on supported filesystems.
                File.WriteAllText(temporaryPath, JsonUtility.ToJson(library, true) + Environment.NewLine);
                if (File.Exists(LibraryFullPath))
                    File.Replace(temporaryPath, LibraryFullPath, null);
                else
                    File.Move(temporaryPath, LibraryFullPath);
                return true;
            }
            catch (Exception exception)
            {
                try
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
                catch (Exception cleanupException)
                {
                    Debug.LogWarning("[KAVS Tree Studio] Could not remove temporary Library file: " + cleanupException.Message);
                }

                Debug.LogError("[KAVS Tree Studio] Failed to save " + LibraryPath + ".\n" + exception);
                statusMessage = "Library save failed. The previous Library file was kept when possible. Check file permissions and the Unity Console.";
                return false;
            }
        }

        private LibraryEntry AddLibraryEntry(TreeSettings candidate)
        {
            if (candidate == null)
                return null;

            string stem = candidate.species.ToString().ToLowerInvariant() + "_" + candidate.seed;
            string id = stem;
            int suffix = 2;
            while (FindLibraryEntry(id) != null)
                id = stem + "_" + suffix++;

            long now = DateTime.UtcNow.Ticks;
            var entry = new LibraryEntry
            {
                id = id,
                settings = candidate.Clone(),
                title = candidate.species + " " + candidate.seed,
                category = "Forest",
                description = string.Empty,
                tags = new List<string>(),
                collectionIds = new List<string>(),
                createdUtcTicks = now,
                updatedUtcTicks = now
            };
            library.entries.Add(entry);
            return entry;
        }

        private void UpdateSelectedLibraryVariant()
        {
            if (Application.isPlaying)
                return;

            LibraryEntry selected = FindLibraryEntry(selectedLibraryId);
            if (selected == null || selected.settings == null)
                return;

            if (selected.settings.species != settings.species)
            {
                statusMessage = "A Library entry can only be updated with a preview of the same species.";
                return;
            }

            bool active = IsActiveLibraryEntry(selected.id);
            string warning = active
                ? "This variant is assigned to the Active Set. Its Library preset and standalone prefab will be updated; the runtime Kit changes only after you bake and import again."
                : "This updates the Library preset and its standalone prefab. Existing runtime generations remain unchanged.";
            if (!DisplayDialog("Update " + FormatEntry(selected) + "?", warning,
                    "Update Library variant", "Cancel"))
                return;

            if (!RebuildLibraryModelAsset(selected, settings.Clone(), out string error))
            {
                statusMessage = "Library variant was not updated: " + error;
                return;
            }

            selectedActiveSlot = -1;
            dirty = true;
            statusMessage = active
                ? "Library preset and model updated. Bake and import the Active Set to publish it to the next Play Mode."
                : "Library preset and standalone model updated.";
        }

        private void AddCurrentDesignToLibrary()
        {
            if (Application.isPlaying || library == null)
                return;

            foreach (LibraryEntry existing in library.entries)
            {
                if (existing == null || existing.settings == null)
                    continue;
                if (JsonUtility.ToJson(existing.settings) == JsonUtility.ToJson(settings))
                {
                    selectedLibraryId = existing.id;
                    string existingPath = ResolveLibraryModelAssetPath(existing);
                    if (string.IsNullOrEmpty(existingPath) ||
                        AssetDatabase.LoadAssetAtPath<GameObject>(existingPath) == null)
                    {
                        if (RebuildLibraryModelAsset(existing, existing.settings, out string rebuildError))
                            statusMessage = "Model asset saved.";
                        else
                            statusMessage = "Model asset could not be saved: " + rebuildError;
                    }
                    else
                    {
                        statusMessage = "This exact preset and its model already exist in the Library.";
                    }
                    return;
                }
            }

            LibraryEntry added = AddLibraryEntry(settings);
            if (added == null)
            {
                statusMessage = "Could not add the preview design to the Library.";
                return;
            }

            selectedLibraryId = added.id;
            selectedActiveSlot = -1;
            if (!SaveLibrary())
            {
                library.entries.Remove(added);
                selectedLibraryId = null;
                statusMessage = "Library could not be saved. No model asset was generated.";
                return;
            }

            if (RebuildLibraryModelAsset(added, added.settings, out string modelError))
                statusMessage = "Preset and standalone model saved.";
            else
                statusMessage = "Preset saved; model generation failed: " + modelError;
        }

        private LibraryEntry FindLibraryEntry(string id)
        {
            if (library == null || string.IsNullOrEmpty(id))
                return null;
            foreach (LibraryEntry entry in library.entries)
                if (entry != null && string.Equals(entry.id, id, StringComparison.Ordinal))
                    return entry;
            return null;
        }

        private List<LibraryEntry> GetLibraryVariants(TreeSpecies species)
        {
            var result = new List<LibraryEntry>();
            if (library == null || library.entries == null)
                return result;
            foreach (LibraryEntry entry in library.entries)
                if (entry != null && entry.settings != null && entry.settings.species == species)
                    result.Add(entry);
            return result;
        }

        private static int FindVariantIndex(List<LibraryEntry> variants, string id)
        {
            for (int i = 0; i < variants.Count; i++)
                if (string.Equals(variants[i].id, id, StringComparison.Ordinal))
                    return i;
            return -1;
        }

        private bool IsActiveLibraryEntry(string id)
        {
            if (library == null || library.activeIds == null)
                return false;
            return library.activeIds.Contains(id);
        }

        private string FormatEntry(LibraryEntry entry)
        {
            string title = string.IsNullOrWhiteSpace(entry.title)
                ? SpeciesLabel(entry.settings.species) + " " + entry.settings.seed
                : entry.title;
            return title + "  ·  " + SpeciesLabel(entry.settings.species) + "  ·  " + Tr("seed") + " " + entry.settings.seed +
                   (IsActiveLibraryEntry(entry.id) ? "  ·  ACTIVE" : string.Empty);
        }
    }
}
