using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

[Serializable]
public class WorldSettings
{
    public string name = "Driftwood Cove";
    public int seed;
    public bool hasSpawnPoint;
    public float spawnX, spawnY, spawnZ, spawnYaw;
    public int size = 1;      // 0 Small, 1 Medium, 2 Infinite
    public int terrain = 1;   // 0 Flat, 1 Hilly, 2 Mountains
    public int water = 45, trees = 65, resources = 50;
}

[RequireComponent(typeof(UIDocument))]
public class KavsMenu : MonoBehaviour
{
    [SerializeField] StyleSheet style;

    // Подключи сюда генератор мира. bool = true для новой игры.
    public static event Action<WorldSettings, bool> StartWorld;

    public const string SaveKey = "kavs.world";
    PanelSettings runtimePanelSettings;
    VisualElement root, fade, current;
    readonly Dictionary<VisualElement, VisualElement> first = new();
    bool busy;

    void OnEnable()
    {
        busy = false;
        first.Clear();
        var document = GetComponent<UIDocument>();
        if (document.panelSettings == null)
        {
            runtimePanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            runtimePanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            runtimePanelSettings.referenceResolution = new Vector2Int(1920, 1080);
            runtimePanelSettings.sortingOrder = 800f;
            document.panelSettings = runtimePanelSettings;
        }

        root = document.rootVisualElement;
        root.Clear();
        if (style == null) style = Resources.Load<StyleSheet>("KavsMenu");
        if (style != null) root.styleSheets.Add(style);
        root.AddToClassList("root");

        var main = Page();
        var world = Page();
        var settings = Page();
        var credits = Page();

        Text(main, "KAVS", "title");
        if (PlayerPrefs.HasKey(SaveKey))
            Btn(main, "Continue", () => Load(JsonUtility.FromJson<WorldSettings>(PlayerPrefs.GetString(SaveKey)), false));
        Btn(main, "New Game", () => Show(world));
        Btn(main, "Settings", () => Show(settings));
        Btn(main, "Credits", () => Show(credits));

        BuildWorld(world, main);
        BuildSettings(settings, main);

        Text(credits, "Credits", "head");
        Text(credits, "KAVS", "label");
        Btn(credits, "Back", () => Show(main));

        foreach (var page in new[] { main, world, settings, credits })
            first[page] = page.Q<Button>();

        fade = new VisualElement();
        fade.AddToClassList("fade");
        fade.style.visibility = Visibility.Hidden;
        Text(fade, "Generating world...", "label");
        root.Add(fade);

        root.RegisterCallback<NavigationCancelEvent>(_ => { if (!busy) Show(main); }, TrickleDown.TrickleDown);
        Show(main);
    }

    void BuildWorld(VisualElement page, VisualElement main)
    {
        var w = new WorldSettings();
        Text(page, "New World", "head");
        var title = Field(page, new TextField("World name") { value = w.name });
        var seed = Field(page, new TextField("Seed (empty = preview world)"));
        Btn(page, "Random seed", () => seed.value = UnityEngine.Random.Range(1, int.MaxValue).ToString());
        Choice(page, "World size", new[] { "Small", "Medium", "Infinite" }, w.size, i => w.size = i);
        Choice(page, "Terrain", new[] { "Flat", "Hilly", "Mountains" }, w.terrain, i => w.terrain = i);
        var water = Field(page, new SliderInt("Water level", 0, 100) { value = w.water, showInputField = true });
        var trees = Field(page, new SliderInt("Trees", 0, 100) { value = w.trees, showInputField = true });
        var res = Field(page, new SliderInt("Resources", 0, 100) { value = w.resources, showInputField = true });
        Btn(page, "Create World", () =>
        {
            w.name = title.value;
            w.seed = string.IsNullOrWhiteSpace(seed.value) ? 0 : ParseSeed(seed.value);
            w.water = water.value;
            w.trees = trees.value;
            w.resources = res.value;
            Load(w, true);
        });
        Btn(page, "Back", () => Show(main));
    }

    void BuildSettings(VisualElement page, VisualElement main)
    {
        Text(page, "Settings", "head");
        var bar = Box(page, "bar");
        var graphics = Box(page, null);
        var audio = Box(page, null);
        var controls = Box(page, null);
        var tabs = new[] { graphics, audio, controls };
        void Open(VisualElement tab)
        {
            foreach (var t in tabs) t.style.display = t == tab ? DisplayStyle.Flex : DisplayStyle.None;
        }
        Btn(bar, "Graphics", () => Open(graphics));
        Btn(bar, "Audio", () => Open(audio));
        Btn(bar, "Controls", () => Open(controls));
        Open(graphics);

        var sizes = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Distinct().ToList();
        if (sizes.Count == 0) sizes.Add(new Vector2Int(Screen.width, Screen.height));
        int now = sizes.IndexOf(new Vector2Int(Screen.width, Screen.height));
        Choice(graphics, "Resolution", sizes.Select(s => $"{s.x} × {s.y}").ToArray(), now < 0 ? sizes.Count - 1 : now,
            i => Screen.SetResolution(sizes[i].x, sizes[i].y, Screen.fullScreenMode));

        var modes = new[] { FullScreenMode.FullScreenWindow, FullScreenMode.Windowed };
        Choice(graphics, "Window mode", new[] { "Borderless", "Windowed" }, Screen.fullScreenMode == FullScreenMode.Windowed ? 1 : 0,
            i => Screen.fullScreenMode = modes[i]);

        Saved(graphics, "Quality", "kavs.quality", QualitySettings.names, QualitySettings.GetQualityLevel(), i =>
        {
            QualitySettings.SetQualityLevel(i, true);
            QualitySettings.vSyncCount = PlayerPrefs.GetInt("kavs.vsync", 0);
        });
        Saved(graphics, "VSync", "kavs.vsync", new[] { "Off", "On" }, 0, i => QualitySettings.vSyncCount = i);
        Saved(graphics, "View distance", "kavs.viewDistance", new[]
        {
            "4 chunks (128 m)", "8 chunks (256 m)", "12 chunks (384 m)",
            "16 chunks (512 m)", "24 chunks (768 m)", "32 chunks (1024 m)"
        }, 1, _ => { });
        Saved(graphics, "Terrain detail", "kavs.terrainDetail", new[]
        {
            "Low", "Medium", "High", "Ultra"
        }, 2, _ => { });

        var percent = Enumerable.Range(0, 11).Select(i => $"{i * 10}%").ToArray();
        Saved(audio, "Master volume", "kavs.master", percent, 8, i => AudioListener.volume = i / 10f);
        Saved(audio, "Music", "kavs.music", percent, 7, _ => { });
        Saved(audio, "Ambience", "kavs.ambience", percent, 9, _ => { });

        var sens = new[] { "0.4", "0.8", "1.2", "1.6", "2.0" };
        Saved(controls, "Mouse sensitivity", "kavs.sens", sens, 2, _ => { });
        Saved(controls, "Invert Y", "kavs.invertY", new[] { "Off", "On" }, 0, _ => { });
        Saved(controls, "Sprint mode", "kavs.sprint", new[] { "Hold", "Toggle" }, 0, _ => { });

        Btn(page, "Back", () => { PlayerPrefs.Save(); Show(main); });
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

    void Load(WorldSettings w, bool isNew)
    {
        if (busy) return;
        busy = true;
        (root.focusController.focusedElement as VisualElement)?.Blur();
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(w));
        PlayerPrefs.Save();
        fade.style.visibility = Visibility.Visible;
        fade.AddToClassList("on");
        root.schedule.Execute(() =>
        {
            StartWorld?.Invoke(w, isNew);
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

    static void Btn(VisualElement parent, string text, Action click)
    {
        var b = new Button(click) { text = text };
        b.AddToClassList("item");
        b.RegisterCallback<PointerEnterEvent>(_ => b.Focus());
        parent.Add(b);
    }
}
