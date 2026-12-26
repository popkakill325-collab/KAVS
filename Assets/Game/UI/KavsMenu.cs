using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Unity.Scripting.LifecycleManagement;

[Serializable]
public class WorldSettings
{
    public string name = "Затерянная бухта";
    public int seed;
    public bool hasSpawnPoint;
    public float spawnX, spawnY, spawnZ, spawnYaw;
    public int trees = 65, resources = 50; // Legacy save field; currently drives rock density.
}

[RequireComponent(typeof(UIDocument))]
[AutoStaticsCleanup]
public partial class KavsMenu : MonoBehaviour
{
    [SerializeField] StyleSheet style;

    // Подключи сюда генератор мира. bool = true для новой игры.
    public static event Action<WorldSettings, bool> StartWorld;

    public const string SaveKey = "kavs.world";
    const string ResolutionWidthKey = "kavs.resolutionWidth";
    const string ResolutionHeightKey = "kavs.resolutionHeight";
    const string ResolutionRefreshNumeratorKey = "kavs.resolutionRefreshNumerator";
    const string ResolutionRefreshDenominatorKey = "kavs.resolutionRefreshDenominator";
    const string FullScreenModeKey = "kavs.fullScreenMode";
    private const string RuntimeThemeResourceName = "KavsRuntimeTheme";

    PanelSettings runtimePanelSettings;
    VisualElement root, fade, current, mainPage;
    readonly Dictionary<VisualElement, VisualElement> first = new();
    bool busy;

    internal static PanelSettings CreateRuntimePanelSettings(float sortingOrder)
    {
        ThemeStyleSheet theme = Resources.Load<ThemeStyleSheet>(RuntimeThemeResourceName);
        if (theme == null)
        {
            Debug.LogError(
                $"[KAVS UI] Missing Resources/{RuntimeThemeResourceName}.tss. " +
                "Runtime UI Toolkit panels require the KAVS default theme.");
        }

        PanelSettings settings = ScriptableObject.CreateInstance<PanelSettings>();
        settings.name = "KAVS Runtime Panel Settings";
        settings.themeStyleSheet = theme;
        settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        settings.referenceResolution = new Vector2Int(1920, 1080);
        settings.sortingOrder = sortingOrder;
        return settings;
    }

    void OnEnable()
    {
        ApplySavedDisplaySettings();
        QualitySettings.vSyncCount = Mathf.Clamp(PlayerPrefs.GetInt("kavs.vsync", 0), 0, 1);
        AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetInt("kavs.master", 8) / 10f);

        busy = false;
        first.Clear();
        var document = GetComponent<UIDocument>();
        if (document.panelSettings == null)
        {
            runtimePanelSettings = CreateRuntimePanelSettings(800f);
            document.panelSettings = runtimePanelSettings;
        }

        root = document.rootVisualElement;
        root.Clear();
        if (style == null) style = Resources.Load<StyleSheet>("KavsMenu");
        if (style != null)
        {
            // UIDocument keeps its root VisualElement when this component is disabled and re-enabled.
            // Replace the stylesheet entry instead of accumulating duplicates across menu reopenings.
            root.styleSheets.Remove(style);
            root.styleSheets.Add(style);
        }
        root.AddToClassList("root");

        var main = Page();
        mainPage = main;
        var world = Page();
        var settings = Page();
        var credits = Page();

        Text(main, "KAVS", "title");
        if (PlayerPrefs.HasKey(SaveKey))
        {
            Button continueButton = null;
            continueButton = Btn(main, "Продолжить", () => ContinueSavedWorld(continueButton));
        }
        Btn(main, "Новая игра", () => Show(world));
        Btn(main, "Настройки", () => Show(settings));
        Btn(main, "Авторы", () => Show(credits));

        BuildWorld(world, main);
        BuildSettings(settings, main);

        Text(credits, "Авторы", "head");
        Text(credits, "KAVS", "label");
        Btn(credits, "Назад", () => Show(main));

        foreach (var page in new[] { main, world, settings, credits })
            first[page] = page.Q<Button>();

        fade = new VisualElement();
        fade.AddToClassList("fade");
        fade.style.visibility = Visibility.Hidden;
        Text(fade, "Создание мира...", "label");
        root.Add(fade);

        root.UnregisterCallback<NavigationCancelEvent>(HandleNavigationCancel, TrickleDown.TrickleDown);
        root.RegisterCallback<NavigationCancelEvent>(HandleNavigationCancel, TrickleDown.TrickleDown);
        Show(main);
    }

    void ApplySavedDisplaySettings()
    {
        FullScreenMode[] modes =
        {
            FullScreenMode.FullScreenWindow,
            FullScreenMode.Windowed,
            FullScreenMode.ExclusiveFullScreen
        };
        int modeIndex = Mathf.Clamp(
            PlayerPrefs.GetInt(FullScreenModeKey,
                Screen.fullScreenMode == FullScreenMode.Windowed ? 1 :
                Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen ? 2 : 0),
            0, modes.Length - 1);
        FullScreenMode mode = modes[modeIndex];

        if (!PlayerPrefs.HasKey(ResolutionWidthKey) || !PlayerPrefs.HasKey(ResolutionHeightKey))
        {
            if (PlayerPrefs.HasKey(FullScreenModeKey))
                Screen.SetResolution(Screen.width, Screen.height, mode);
            return;
        }

        int width = PlayerPrefs.GetInt(ResolutionWidthKey, Screen.width);
        int height = PlayerPrefs.GetInt(ResolutionHeightKey, Screen.height);
        int numerator = PlayerPrefs.GetInt(ResolutionRefreshNumeratorKey, 0);
        int denominator = PlayerPrefs.GetInt(ResolutionRefreshDenominatorKey, 0);
        Resolution[] resolutions = Screen.resolutions;
        Resolution? selected = null;

        // Prefer the exact saved refresh rate. If the monitor no longer exposes it,
        // retain the saved resolution and choose its highest available refresh rate.
        foreach (Resolution resolution in resolutions)
        {
            if (resolution.width != width || resolution.height != height) continue;
            if (numerator > 0 && denominator > 0 &&
                resolution.refreshRateRatio.numerator == (uint)numerator &&
                resolution.refreshRateRatio.denominator == (uint)denominator)
            {
                selected = resolution;
                break;
            }

            if (selected == null || resolution.refreshRateRatio.value > selected.Value.refreshRateRatio.value)
                selected = resolution;
        }

        if (selected.HasValue)
        {
            Resolution resolution = selected.Value;
            Screen.SetResolution(resolution.width, resolution.height, mode, resolution.refreshRateRatio);
        }
        else if (PlayerPrefs.HasKey(FullScreenModeKey))
        {
            Screen.SetResolution(Screen.width, Screen.height, mode);
        }
    }

    void HandleNavigationCancel(NavigationCancelEvent evt)
    {
        if (!busy && mainPage != null)
            Show(mainPage);
    }

    void BuildWorld(VisualElement page, VisualElement main)
    {
        var w = new WorldSettings();
        Text(page, "Новый мир", "head");
        var title = Field(page, new TextField("Название мира") { value = w.name });
        var seed = Field(page, new TextField("Сид (пусто — сид предпросмотра)"));
        Btn(page, "Случайный сид", () => seed.value = UnityEngine.Random.Range(1, int.MaxValue).ToString());
        var trees = Field(page, new SliderInt("Густота деревьев", 0, 100) { value = w.trees, showInputField = true });
        var res = Field(page, new SliderInt("Камни", 0, 100) { value = w.resources, showInputField = true });
        Btn(page, "Создать мир", () =>
        {
            w.name = title.value;
            w.seed = string.IsNullOrWhiteSpace(seed.value) ? 0 : ParseSeed(seed.value);
            w.trees = trees.value;
            w.resources = res.value;
            Load(w, true);
        });
        Btn(page, "Назад", () => Show(main));
    }

    void BuildSettings(VisualElement page, VisualElement main)
    {
        Text(page, "Настройки", "head");
        var bar = Box(page, "bar");
        var graphics = Box(page, null);
        var audio = Box(page, null);
        var controls = Box(page, null);
        var tabs = new[] { graphics, audio, controls };
        void Open(VisualElement tab)
        {
            foreach (var t in tabs) t.style.display = t == tab ? DisplayStyle.Flex : DisplayStyle.None;
        }
        Btn(bar, "Графика", () => Open(graphics));
        Btn(bar, "Звук", () => Open(audio));
        Btn(bar, "Управление", () => Open(controls));
        Open(graphics);

        var displayModes = Screen.resolutions
            .Where(r => r.width > 0 && r.height > 0 &&
                        r.refreshRateRatio.numerator > 0 && r.refreshRateRatio.denominator > 0)
            .OrderBy(r => r.width)
            .ThenBy(r => r.height)
            .ThenByDescending(r => r.refreshRateRatio.value)
            .ToList();
        if (displayModes.Count == 0) displayModes.Add(Screen.currentResolution);

        RefreshRate currentRefreshRate = Screen.currentResolution.refreshRateRatio;
        int savedWidth = PlayerPrefs.GetInt(ResolutionWidthKey, Screen.width);
        int savedHeight = PlayerPrefs.GetInt(ResolutionHeightKey, Screen.height);
        int savedRefreshNumerator = PlayerPrefs.GetInt(
            ResolutionRefreshNumeratorKey, (int)currentRefreshRate.numerator);
        int savedRefreshDenominator = PlayerPrefs.GetInt(
            ResolutionRefreshDenominatorKey, (int)currentRefreshRate.denominator);

        int now = displayModes.FindIndex(r =>
            r.width == savedWidth && r.height == savedHeight &&
            r.refreshRateRatio.numerator == (uint)Mathf.Max(0, savedRefreshNumerator) &&
            r.refreshRateRatio.denominator == (uint)Mathf.Max(0, savedRefreshDenominator));
        // Preserve resolutions saved by older builds that did not persist refresh rate.
        if (now < 0)
            now = displayModes.FindIndex(r => r.width == savedWidth && r.height == savedHeight);
        if (now < 0)
            now = displayModes.FindIndex(r =>
                r.width == Screen.width && r.height == Screen.height &&
                r.refreshRateRatio.numerator == currentRefreshRate.numerator &&
                r.refreshRateRatio.denominator == currentRefreshRate.denominator);
        if (now < 0)
            now = Mathf.Max(0, displayModes.FindIndex(r => r.width == Screen.width && r.height == Screen.height));

        int selectedDisplayModeIndex = now;
        Choice(graphics, "Разрешение", displayModes
                .Select(r => $"{r.width} × {r.height} @ {Mathf.RoundToInt((float)r.refreshRateRatio.value)} Гц")
                .ToArray(), now,
            i =>
            {
                selectedDisplayModeIndex = i;
                Resolution mode = displayModes[i];
                PlayerPrefs.SetInt(ResolutionWidthKey, mode.width);
                PlayerPrefs.SetInt(ResolutionHeightKey, mode.height);
                PlayerPrefs.SetInt(ResolutionRefreshNumeratorKey, (int)mode.refreshRateRatio.numerator);
                PlayerPrefs.SetInt(ResolutionRefreshDenominatorKey, (int)mode.refreshRateRatio.denominator);
                Screen.SetResolution(mode.width, mode.height, Screen.fullScreenMode, mode.refreshRateRatio);
            });

        var modes = new[]
        {
            FullScreenMode.FullScreenWindow,
            FullScreenMode.Windowed,
            FullScreenMode.ExclusiveFullScreen
        };
        int currentMode = Screen.fullScreenMode == FullScreenMode.Windowed
            ? 1
            : Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen ? 2 : 0;
        Saved(graphics, "Режим окна", FullScreenModeKey,
            new[] { "Без рамки", "В окне", "Полный экран" }, currentMode,
            i =>
            {
                Resolution mode = displayModes[Mathf.Clamp(selectedDisplayModeIndex, 0, displayModes.Count - 1)];
                Screen.SetResolution(mode.width, mode.height, modes[i], mode.refreshRateRatio);
            });

        Saved(graphics, "Пресет графики", KavsGraphicsSettings.PresetKey,
            new[] { "Низкая", "Средняя", "Высокая", "Ультра" },
            KavsGraphicsSettings.DefaultPreset, KavsGraphicsSettings.Apply);
        Text(graphics,
            "Низкая — масштаб 75%, дальность теней 60 м, 2 каскада, карта теней 1024, облегчённая вода.\n" +
            "Средняя — масштаб 88%, дальность теней 90 м, 2 каскада, карта теней 1024, средняя вода.\n" +
            "Высокая — масштаб 100%, дальность теней 120 м, 4 каскада, карта теней 2048, исходная вода.\n" +
            "Ультра — масштаб 110%, дальность теней 150 м, 4 каскада, карта теней 4096, исходная вода.",
            "hint");

        Saved(graphics, "Дальность прорисовки", "kavs.viewDistance",
            new[] { "128 м", "256 м", "384 м", "512 м", "640 м" }, 1, _ => { });
        Saved(graphics, "Детализация рельефа", "kavs.terrainDetail",
            new[] { "Низкая", "Средняя", "Высокая", "Ультра" }, 2, _ => { });
        Saved(graphics, "Вертикальная синхронизация", "kavs.vsync", new[] { "Выкл.", "Вкл." }, 0, i => QualitySettings.vSyncCount = i);

        // 11 значений: от 0 до 100% с шагом 10%; индекс 8 сохраняет прежние 80%.
        var percent = Enumerable.Range(0, 11).Select(i => $"{i * 10}%").ToArray();
        Saved(audio, "Общая громкость", "kavs.master", percent, 8, i => AudioListener.volume = i / 10f);

        var sens = new[] { "0.4", "0.8", "1.2", "1.6", "2.0" };
        Saved(controls, "Чувствительность камеры", "kavs.sens", sens, 2, _ => { });
        Saved(controls, "Инверсия по вертикали", "kavs.invertY", new[] { "Выкл.", "Вкл." }, 0, _ => { });
        Saved(controls, "Режим бега", "kavs.sprint", new[] { "Удерживать", "Переключение" }, 0, _ => { });

        Btn(page, "Назад", () => { PlayerPrefs.Save(); Show(main); });
    }

    void Saved(VisualElement parent, string label, string key, string[] options, int fallback, Action<int> apply)
    {
        int index = Mathf.Clamp(PlayerPrefs.GetInt(key, fallback), 0, options.Length - 1);
        apply(index);
        Choice(parent, label, options, index, i => { PlayerPrefs.SetInt(key, i); apply(i); });
    }

    void Choice(VisualElement parent, string label, string[] options, int index, Action<int> changed)
    {
        var row = Box(parent, "row");
        Text(row, label, "label");
        var bar = Box(row, "bar");
        Label value = null;
        void Step(int d)
        {
            index = (index + d + options.Length) % options.Length;
            value.text = options[index];
            changed(index);
        }
        Btn(bar, "<", () => Step(-1));
        value = Text(bar, options[index], "value");
        Btn(bar, ">", () => Step(1));
    }

    void Show(VisualElement page)
    {
        current = page;
        foreach (var p in first.Keys) p.EnableInClassList("on", p == page);
        root.schedule.Execute(() => { if (!busy && current == page) first[page]?.Focus(); }).ExecuteLater(50);
    }

    void ContinueSavedWorld(Button sourceButton)
    {
        WorldSettings saved = null;
        try
        {
            string json = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(json))
                saved = JsonUtility.FromJson<WorldSettings>(json);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[KAVS Menu] Сохранение мира не удалось прочитать: " + exception.Message);
        }

        if (saved == null)
        {
            Debug.LogError("[KAVS Menu] Сохранение повреждено. Создай новый мир или восстанови файл сохранения.");
            if (sourceButton != null)
            {
                sourceButton.text = "Сохранение повреждено";
                sourceButton.SetEnabled(false);
            }
            return;
        }

        Load(saved, false);
    }

    static void NormalizeWorldSettings(WorldSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.name))
            settings.name = "Затерянная бухта";
        else
            settings.name = settings.name.Trim();

        settings.trees = Mathf.Clamp(settings.trees, 0, 100);
        settings.resources = Mathf.Clamp(settings.resources, 0, 100);

        bool validSpawn = !float.IsNaN(settings.spawnX) && !float.IsInfinity(settings.spawnX) &&
                          !float.IsNaN(settings.spawnY) && !float.IsInfinity(settings.spawnY) &&
                          !float.IsNaN(settings.spawnZ) && !float.IsInfinity(settings.spawnZ) &&
                          !float.IsNaN(settings.spawnYaw) && !float.IsInfinity(settings.spawnYaw);
        if (!validSpawn)
        {
            settings.hasSpawnPoint = false;
            settings.spawnX = 0f;
            settings.spawnY = 0f;
            settings.spawnZ = 0f;
            settings.spawnYaw = 0f;
        }
    }

    void Load(WorldSettings w, bool isNew)
    {
        if (busy) return;
        if (w == null)
        {
            Debug.LogError("[KAVS Menu] Нельзя запустить мир: настройки сохранения пусты.");
            return;
        }

        NormalizeWorldSettings(w);
        busy = true;
        (root.focusController.focusedElement as VisualElement)?.Blur();
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(w));
        PlayerPrefs.Save();
        fade.style.visibility = Visibility.Visible;
        fade.AddToClassList("on");
        root.schedule.Execute(() =>
        {
            try
            {
                StartWorld?.Invoke(w, isNew);
            }
            catch (Exception exception)
            {
                // A failed scene/bootstrap callback must not strand the menu behind
                // its loading overlay or leave the settings UI permanently busy.
                Debug.LogException(exception, this);
                busy = false;
                fade.style.visibility = Visibility.Hidden;
                fade.RemoveFromClassList("on");
                return;
            }

            gameObject.SetActive(false);
        }).ExecuteLater(800);
    }

    static int ParseSeed(string text)
    {
        if (int.TryParse(text, out int number)) return number == 0 ? 1 : number;
        unchecked
        {
            int hash = (int)2166136261;
            foreach (char c in text) hash = (hash ^ c) * 16777619;
            return hash == 0 ? 1 : hash;
        }
    }

    void OnDestroy()
    {
        if (runtimePanelSettings != null) Destroy(runtimePanelSettings);
    }

    VisualElement Page()
    {
        var page = Box(root, "screen");
        first[page] = null;
        return page;
    }

    static VisualElement Box(VisualElement parent, string cls)
    {
        var e = new VisualElement();
        if (cls != null) e.AddToClassList(cls);
        parent.Add(e);
        return e;
    }

    static Label Text(VisualElement parent, string text, string cls)
    {
        var l = new Label(text);
        l.AddToClassList(cls);
        parent.Add(l);
        return l;
    }

    static T Field<T>(VisualElement parent, T field) where T : VisualElement
    {
        field.AddToClassList("field");
        parent.Add(field);
        return field;
    }

    static Button Btn(VisualElement parent, string text, Action click)
    {
        var b = new Button(click) { text = text };
        b.AddToClassList("item");
        b.RegisterCallback<PointerEnterEvent>(_ => b.Focus());
        parent.Add(b);
        return b;
    }
}
