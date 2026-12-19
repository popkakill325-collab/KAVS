using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace HardArtcore.ShoreLine.Editor
{
    /// <summary>
    /// Material inspector for HardArtcore/ShoreLine: a dashboard with a banner, setup check, Quality Tier, feature
    /// switches and four tabs (Look, Waves, Foam, Effects). Drawing never writes to the material; only edits do.
    /// </summary>
    public class ShoreLineShaderGUI : ShaderGUI
    {
        /// <summary>The feature switches, in display order: label, shader keyword, Toggle property.</summary>
        internal static readonly (string label, string keyword, string toggle)[] Chips =
        {
            ("Waves", "_HAW_WAVES", "_WavesEnabled"),
            ("Surface Foam", "_HAW_SURFACE_FOAM", "_SurfaceFoamEnabled"),
            ("Edge Foam", "_HAW_INTERSECTION_FOAM", "_IntersectionFoamEnabled"),
            ("Shore Waves", "_HAW_SHORE_WAVES", "_ShoreWavesEnabled"),
            ("Refraction", "_HAW_REFRACTION", "_RefractionEnabled"),
            ("Caustics", "_HAW_CAUSTICS", "_CausticsEnabled"),
            ("Reflections", "_HAW_REFLECTIONS", "_ReflectionsEnabled"),
            ("Shadows", "_HAW_RECEIVE_SHADOWS", "_ReceiveShadowsEnabled"),
            ("Shallow Calm", "_HAW_WAVE_DAMPING", "_WaveDampingEnabled"),
        };

        static readonly string[] TabNames = { "Look", "Waves", "Foam", "Effects" };
        const string TabKey = "HAW.ShoreLine.Inspector.Tab";

        /// <summary>The selected tab (0 Look, 1 Waves, 2 Foam, 3 Effects), remembered per user for all water materials.</summary>
        internal static int Tab
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(TabKey, 0), 0, TabNames.Length - 1);
            set => EditorPrefs.SetInt(TabKey, Mathf.Clamp(value, 0, TabNames.Length - 1));
        }

        static readonly Dictionary<string, string> Tooltips = new Dictionary<string, string>
        {
            ["_ShallowColor"] = "Color (and opacity in A) where the water is shallow.",
            ["_DeepColor"] = "Color (and opacity in A) where the water is deep.",
            ["_HorizonColor"] = "Color seen at grazing angles. A = how strongly it is mixed in.",
            ["_DepthDistance"] = "Water depth in meters at which the Deep Color is fully reached.",
            ["_HorizonPower"] = "Higher = horizon color only very close to the horizon.",
            ["_EdgeFade"] = "Fades the water out where it meets objects, over this many meters of depth. 0 = off.",
            ["_WavesEnabled"] = "Gerstner waves that move the mesh. Needs a subdivided mesh (Tools > HardArtcore > ShoreLine > Create Water Mesh).",
            ["_WaveCount"] = "How many of the waves A-D are used. Fewer waves are cheaper.",
            ["_WaveA"] = "X, Y = direction on the XZ plane. Z = steepness 0-1. W = wavelength in meters.",
            ["_WaveB"] = "X, Y = direction on the XZ plane. Z = steepness 0-1. W = wavelength in meters.",
            ["_WaveC"] = "X, Y = direction on the XZ plane. Z = steepness 0-1. W = wavelength in meters.",
            ["_WaveD"] = "X, Y = direction on the XZ plane. Z = steepness 0-1. W = wavelength in meters.",
            ["_WaveSpeed"] = "Multiplier on the natural wave speed.",
            ["_WaveFadeStart"] = "Distance from the camera (m) where waves start flattening out.",
            ["_WaveFadeEnd"] = "Distance from the camera (m) where waves are completely flat. In Ocean Mode keep it inside the inner grid.",
            ["_WaveDampingEnabled"] = "Calms the waves in shallow water, using the camera depth texture, so shorelines on flat ground stay smooth instead of following the wave crests. Visual only: for buoyancy pass the water depth to WaterSurface.SampleHeight.",
            ["_WaveDampingDepth"] = "Water depth (m) at which waves reach their full height. Shallower water gets smaller waves, down to none at the shoreline.",
            ["_NormalMap"] = "Small ripples. Two scrolling copies are blended.",
            ["_NormalStrength"] = "Strength of the small ripples.",
            ["_NormalTiling"] = "Repeats per meter.",
            ["_NormalSpeed"] = "Scroll speed of the ripples.",
            ["_SpecularColor"] = "Color of the sun glint. Black = no glint.",
            ["_Smoothness"] = "Higher = smaller, sharper sun glint.",
            ["_FoamTexture"] = "Noise that breaks up all foam.",
            ["_FoamColor"] = "Foam color. A = foam strength.",
            ["_FoamTiling"] = "Foam noise repeats per meter.",
            ["_FoamSpeed"] = "Foam noise scroll speed.",
            ["_IntersectionFoamEnabled"] = "Foam line where objects and the shore touch the water.",
            ["_IntersectionFoamWidth"] = "Water depth (m) over which the foam line fades out.",
            ["_IntersectionFoamSoftness"] = "Softness of the foam edges.",
            ["_SurfaceFoamEnabled"] = "Foam patches on the open water, more on wave crests.",
            ["_SurfaceFoamAmount"] = "Foam coverage everywhere.",
            ["_SurfaceFoamCrest"] = "Extra foam on wave crests.",
            ["_ShoreWavesEnabled"] = "Foam bands rolling toward the shore. Uses water depth, so avoid on flat shallow floors (pools).",
            ["_ShoreWaveCount"] = "Number of bands.",
            ["_ShoreWaveSpeed"] = "How fast bands roll toward the shore.",
            ["_ShoreWaveWidth"] = "Band thickness.",
            ["_ShoreWaveRange"] = "Water depth (m) where the bands start.",
            ["_RefractionEnabled"] = "Distorts what is seen through the water. Needs the camera opaque texture, which the ShoreLine Feature requests for you. Off on Low tier.",
            ["_RefractionStrength"] = "Distortion amount.",
            ["_CausticsEnabled"] = "Animated light patterns on the ground under the water.",
            ["_CausticsTexture"] = "Caustics pattern.",
            ["_CausticsStrength"] = "Brightness of the caustics.",
            ["_CausticsTiling"] = "Repeats per meter.",
            ["_CausticsSpeed"] = "Animation speed.",
            ["_CausticsDepth"] = "Caustics fade out at this water depth (m).",
            ["_ReflectionsEnabled"] = "Reflects the sky / reflection probes at grazing angles. Off = horizon color only (cheaper).",
            ["_ReflectionStrength"] = "Reflection of the sky / reflection probes at grazing angles.",
            ["_ReceiveShadowsEnabled"] = "Shadows from objects fall onto the water surface.",
            ["_AliveEnabled"] = "1 = on. Lively KAVS shading: swell-tinted color, crest glow, sun glitter, wind-driven ripples, steepness foam. 0 leaves the water as it was.",
            ["_KavsWind"] = "X, Z = wind direction on the XZ plane (the KAVS world sets it per seed). Used by wave drift and ripple drift; also read by the CPU wave query.",
            ["_KavsDrift"] = "KAVS noise ocean only. Waves travel downwind at this share of their deep-water speed (bigger swells faster). 0 = waves only evolve in place. Changes the surface, so buoyancy follows it.",
            ["_KavsGust"] = "KAVS noise ocean only. Slow patches where the wave height swells and calms, 0 = even sea. Changes the surface, so buoyancy follows it.",
            ["_KavsChop"] = "KAVS noise ocean only. Moves the surface sideways along the wave slope so crests pinch and troughs widen; foam forms where it bunches up. 1 = moderate, 3 = folds over. Changes the surface, so buoyancy follows it.",
            ["_KavsNormalBoost"] = "Shading only: exaggerates wave slopes so light sees them. The real waves are only about 2 degrees steep. 0 = off.",
            ["_KavsFoamTone"] = "Softens foam: 0 = stock bright white (1.6x), 1 = near-white without overexposure, a little water showing through, flatter lighting. Needs Alive Shading on.",
            ["_RippleDrift"] = "Speed (m/s) at which the small ripples travel downwind. 0 = they only scroll with the Normal Speed.",
            ["_SubsurfaceColor"] = "Light shining through wave crests, strongest looking toward the sun. A = strength.",
            ["_GlitterStrength"] = "Twinkling sun sparkles on the glint path. 0 = off (cheapest).",
            ["_GlitterScale"] = "Glitter facets per meter.",
        };

        // On-screen names where the shader's display name doesn't fit the tab's sub-heading.
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
        {
            ["_ShallowColor"] = "Shallow",
            ["_DeepColor"] = "Deep",
            ["_DepthDistance"] = "Depth for Deep (m)",
            ["_HorizonColor"] = "Horizon (A = strength)",
            ["_NormalStrength"] = "Strength",
            ["_NormalTiling"] = "Tiling (per m)",
            ["_NormalSpeed"] = "Speed",
            ["_SpecularColor"] = "Specular",
            ["_FoamColor"] = "Color (A = strength)",
            ["_FoamTexture"] = "Noise",
            ["_FoamTiling"] = "Tiling (per m)",
            ["_FoamSpeed"] = "Speed",
            ["_SurfaceFoamAmount"] = "Amount",
            ["_SurfaceFoamCrest"] = "On Crests",
            ["_IntersectionFoamWidth"] = "Width (m)",
            ["_IntersectionFoamSoftness"] = "Softness",
            ["_ShoreWaveCount"] = "Bands",
            ["_ShoreWaveSpeed"] = "Speed",
            ["_ShoreWaveWidth"] = "Width",
            ["_ShoreWaveRange"] = "Range (m of depth)",
            ["_RefractionStrength"] = "Strength",
            ["_CausticsTexture"] = "Texture",
            ["_CausticsStrength"] = "Strength",
            ["_CausticsTiling"] = "Tiling (per m)",
            ["_CausticsSpeed"] = "Speed",
            ["_CausticsDepth"] = "Max Depth (m)",
            ["_ReflectionStrength"] = "Strength",
            ["_WaveDampingDepth"] = "Shallow Calm Depth (m)",
        };

        List<UnityEngine.Rendering.Universal.UniversalRendererData> missingRenderers;
        double nextSetupCheck;
        bool noUniversalRenderer, compatibilityMode;

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            var targets = materialEditor.targets.OfType<Material>().ToArray();

            switch (WaterInspectorStyles.BannerBar("ShoreLine", ShoreLineInfo.CoreVersion.ToString(3),
                        "Docs", ShoreLineInfo.DocsUrl, "Website", ShoreLineInfo.WebsiteUrl))
            {
                case 1: Application.OpenURL(ShoreLineInfo.DocsUrl); break;
                case 2: Application.OpenURL(ShoreLineInfo.WebsiteUrl); break;
            }
            DrawSetupCheck();
            DrawQualityTier(properties, targets);
            DrawChips(properties, targets);

            Tab = WaterInspectorStyles.Tabs(Tab, TabNames);
            DrawTab(materialEditor, properties, Tab);
        }

        void DrawSetupCheck()
        {
            if (!(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset))
            {
                WaterInspectorStyles.Message("ShoreLine needs the Universal Render Pipeline (URP) with a Universal Renderer. " +
                                             "Assign a URP asset in Project Settings > Graphics.", true);
                return;
            }

            // Re-check at most once a second; the inspector repaints often.
            if (missingRenderers == null || EditorApplication.timeSinceStartup > nextSetupCheck)
            {
                var renderers = ShoreLineSetup.ActiveRenderers().ToList();
                noUniversalRenderer = renderers.Count == 0;
                compatibilityMode = ShoreLineSetup.CompatibilityModeOn;
                missingRenderers = ShoreLineSetup.MissingFeature(renderers).ToList();
                nextSetupCheck = EditorApplication.timeSinceStartup + 1.0;
            }
            if (compatibilityMode)
            {
                WaterInspectorStyles.Message("ShoreLine needs Render Graph. Turn off Compatibility Mode (Render Graph Disabled) " +
                                             "in Project Settings > Graphics > URP.", true);
                return;
            }
            if (noUniversalRenderer)
            {
                WaterInspectorStyles.Message("No Universal Renderer found in your URP assets. ShoreLine needs a Universal Renderer; " +
                                             "the 2D Renderer isn't supported.", true);
                return;
            }
            if (missingRenderers.Count == 0) return;

            WaterInspectorStyles.Message(
                $"ShoreLine Feature is missing or switched off on {string.Join(", ", missingRenderers.Select(r => r ? r.name : "(deleted)"))}. " +
                "Without it the water may get no depth texture (wrong colors, no foam) and add-on effects won't render.", false);
            if (GUILayout.Button("Fix: add ShoreLine Feature"))
            {
                foreach (var r in missingRenderers) ShoreLineSetup.Install(r);
                missingRenderers = null;
            }
        }

        static void DrawQualityTier(MaterialProperty[] properties, Material[] targets)
        {
            var tierProp = FindProperty("_QualityTier", properties, false);
            if (tierProp == null) return;
            int current = tierProp.hasMixedValue ? -1 : Mathf.RoundToInt(tierProp.floatValue);
            int picked = WaterInspectorStyles.Segmented(
                new GUIContent("Quality Tier", "Switches the costly features: Low = no refraction, caustics, surface foam or shadows, max 2 waves " +
                                               "(a lowered wave count stays lowered when you switch back up). " +
                                               "Your own on/off choices for waves, edge foam and shore waves are kept."),
                current, new[] { "Low", "Medium", "High" });
            if (picked == current) return;

            Undo.RecordObjects(targets, "Change Water Quality Tier");
            foreach (var m in targets)
            {
                WaterQuality.Apply(m, (QualityTier)picked);
                EditorUtility.SetDirty(m);
            }
        }

        static void DrawChips(MaterialProperty[] properties, Material[] targets)
        {
            var tierProp = FindProperty("_QualityTier", properties, false);
            var tier = tierProp == null || tierProp.hasMixedValue ? QualityTier.High : (QualityTier)Mathf.RoundToInt(tierProp.floatValue);
            int columns = EditorGUIUtility.currentViewWidth < 330f ? 2 : 3;
            const float gap = 5f, height = 24f;

            GUILayout.Space(4f);
            for (int i = 0; i < Chips.Length; i += columns)
            {
                var row = GUILayoutUtility.GetRect(0f, height, GUILayout.ExpandWidth(true));
                float w = (row.width - gap * (columns - 1)) / columns;
                for (int c = 0; c < columns && i + c < Chips.Length; c++)
                {
                    var (label, keyword, toggle) = Chips[i + c];
                    var prop = FindProperty(toggle, properties, false);
                    if (prop == null) continue;
                    bool? on = prop.hasMixedValue ? (bool?)null : prop.floatValue > 0.5f;
                    var hint = on == true ? null : WaterInspectorMath.TierHint(keyword, tier);
                    var rect = new Rect(row.x + c * (w + gap), row.y, w, row.height);
                    MaterialEditor.BeginProperty(rect, prop);
                    if (WaterInspectorStyles.Chip(rect, label, on, hint?.ToString(), Tooltip(toggle)))
                        SetFeature(targets, label, keyword, on != true);
                    MaterialEditor.EndProperty();
                }
                GUILayout.Space(gap);
            }
        }

        static void SetFeature(Material[] targets, string label, string keyword, bool on)
        {
            Undo.RecordObjects(targets, (on ? "Turn On " : "Turn Off ") + label);
            foreach (var m in targets)
            {
                WaterQuality.SetFeature(m, keyword, on);
                EditorUtility.SetDirty(m);
            }
        }

        /// <summary>Draws one tab's settings.</summary>
        internal void DrawTab(MaterialEditor materialEditor, MaterialProperty[] properties, int tab)
        {
            switch (tab)
            {
                case 0: DrawLook(materialEditor, properties); break;
                case 1: DrawWaves(materialEditor, properties); break;
                case 2: DrawFoam(materialEditor, properties); break;
                default: DrawEffects(materialEditor, properties); break;
            }
        }

        static void DrawLook(MaterialEditor me, MaterialProperty[] p)
        {
            WaterInspectorStyles.SubHeading("Color");
            Props(me, p, "_ShallowColor", "_DeepColor", "_DepthDistance", "_HorizonColor", "_HorizonPower", "_EdgeFade");
            WaterInspectorStyles.SubHeading("Surface detail");
            Props(me, p, "_NormalMap", "_NormalStrength", "_NormalTiling", "_NormalSpeed");
            WaterInspectorStyles.SubHeading("Sun glint");
            Props(me, p, "_SpecularColor", "_Smoothness");
            if (FindProperty("_AliveEnabled", p, false) != null)
            {
                WaterInspectorStyles.SubHeading("Alive (KAVS)");
                Props(me, p, "_AliveEnabled");
                if (IsOn(p, "_AliveEnabled"))
                    Props(me, p, "_KavsNormalBoost", "_KavsFoamTone", "_RippleDrift", "_SubsurfaceColor", "_GlitterStrength", "_GlitterScale");
            }
        }

        void DrawWaves(MaterialEditor me, MaterialProperty[] p)
        {
            if (!IsOn(p, "_WavesEnabled"))
            {
                WaterInspectorStyles.Note("Waves are off · turn them on above.");
                return;
            }
            var targets = me.targets.OfType<Material>().ToArray();

            var countProp = FindProperty("_WaveCount", p, false);
            int count = 4;
            if (countProp != null)
            {
                count = Mathf.Clamp(Mathf.RoundToInt(countProp.floatValue), 1, 4);
                int current = countProp.hasMixedValue ? -1 : count - 1;
                MaterialEditor.BeginProperty(countProp);
                int picked = WaterInspectorStyles.Segmented(Content(countProp), current, new[] { "1", "2", "3", "4" });
                if (picked != current) countProp.floatValue = picked + 1;
                MaterialEditor.EndProperty();
            }
            for (int i = 0; i < 4; i++) WaveCardDrawer.Draw(targets, FindProperty("_Wave" + "ABCD"[i], p, false), i, i < count);

            Props(me, p, "_WaveSpeed");
            if (FindProperty("_KavsNoiseWaves", p, false) != null && IsOn(p, "_KavsNoiseWaves"))
                Props(me, p, "_KavsWind", "_KavsDrift", "_KavsGust", "_KavsChop");
            DrawVisibleTo(p, targets);
            if (IsOn(p, "_WaveDampingEnabled")) Props(me, p, "_WaveDampingDepth");
        }

        const float VisibleToSliderMax = 500f;
        float? fadeLimit, reachBeyond;
        double nextFadeCheck;

        void DrawVisibleTo(MaterialProperty[] p, Material[] targets)
        {
            var start = FindProperty("_WaveFadeStart", p, false);
            var end = FindProperty("_WaveFadeEnd", p, false);
            if (start == null || end == null) return;

            var row = EditorGUILayout.GetControlRect();
            var field = EditorGUI.PrefixLabel(row, new GUIContent("Visible To (m)",
                "Distance from the camera where waves start flattening, and where they are flat."));
            const float numberWidth = 48f, gap = 4f;
            var slider = new Rect(field.x, field.y, field.width - 2f * (numberWidth + gap), field.height);
            var startRect = new Rect(slider.xMax + gap, field.y, numberWidth, field.height);
            var endRect = new Rect(startRect.xMax + gap, field.y, numberWidth, field.height);

            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            MaterialEditor.BeginProperty(row, start);
            MaterialEditor.BeginProperty(row, end);
            float s = start.floatValue, e = end.floatValue;

            // Values past the slider's range show clamped. Only the bound the user moves is written, on each
            // selected material, so the other bound and other materials' values stay as authored.
            float shownStart = Mathf.Min(s, VisibleToSliderMax), shownEnd = Mathf.Min(e, VisibleToSliderMax);
            float ds = shownStart, de = shownEnd;
            EditorGUI.showMixedValue = start.hasMixedValue || end.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            EditorGUI.MinMaxSlider(slider, ref ds, ref de, 0f, VisibleToSliderMax);
            if (EditorGUI.EndChangeCheck())
            {
                if (!Mathf.Approximately(ds, shownStart)) WaterInspectorMath.ApplyFadeStart(targets, ds);
                if (!Mathf.Approximately(de, shownEnd)) WaterInspectorMath.ApplyFadeEnd(targets, de);
            }

            EditorGUI.showMixedValue = start.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            float typedStart = EditorGUI.FloatField(startRect, s);
            if (EditorGUI.EndChangeCheck()) WaterInspectorMath.ApplyFadeStart(targets, typedStart);

            EditorGUI.showMixedValue = end.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            float typedEnd = EditorGUI.FloatField(endRect, e);
            if (EditorGUI.EndChangeCheck()) WaterInspectorMath.ApplyFadeEnd(targets, typedEnd);
            EditorGUI.showMixedValue = false;
            MaterialEditor.EndProperty();
            MaterialEditor.EndProperty();
            EditorGUI.indentLevel = indent;

            // Ocean meshes this material is drawn on (checked once a second): warn when the waves reach past their fine grid,
            // and note when Visible To ends them before a generated ocean's Wave Distance could carry them.
            if (EditorApplication.timeSinceStartup > nextFadeCheck)
            {
                fadeLimit = WaterInspectorMath.FadeLimit(targets, WaterSurface.Active);
                reachBeyond = WaterInspectorMath.ReachBeyondVisibleTo(targets, WaterSurface.Active);
                nextFadeCheck = EditorApplication.timeSinceStartup + 1.0;
            }
            if (reachBeyond.HasValue)
                WaterInspectorStyles.Note($"This ocean's Wave Distance could show waves to {reachBeyond.Value:0} m; Visible To ends them at {e:0} m.");
            if (!fadeLimit.HasValue) return;
            WaterInspectorStyles.Message($"Past this ocean mesh's fine grid ({fadeLimit.Value:0.#} m), waves smear.", false);
            if (GUILayout.Button($"Use {fadeLimit.Value:0.#} m"))
            {
                ApplyFadeFix(targets, WaterSurface.Active);
                nextFadeCheck = 0;
            }
        }

        /// <summary>
        /// For each material that an Ocean Mode surface draws past its fine grid, pulls Wave Fade End in to that
        /// material's own smallest limit, keeping the ramp's proportion. Materials without the problem are untouched.
        /// </summary>
        internal static void ApplyFadeFix(IReadOnlyList<Material> targets, IEnumerable<WaterSurface> surfaces)
        {
            var list = surfaces.ToList();
            Undo.RecordObjects(targets.Cast<Object>().ToArray(), "Fit Wave Fade to Ocean Grid");
            foreach (var m in targets)
            {
                var limit = WaterInspectorMath.FadeLimit(new[] { m }, list);
                if (!limit.HasValue) continue;
                var (s, e) = WaterInspectorMath.FitFade(m.GetFloat("_WaveFadeStart"), m.GetFloat("_WaveFadeEnd"), limit.Value);
                m.SetFloat("_WaveFadeStart", s);
                m.SetFloat("_WaveFadeEnd", e);
                EditorUtility.SetDirty(m);
            }
        }

        static void DrawFoam(MaterialEditor me, MaterialProperty[] p)
        {
            WaterInspectorStyles.SubHeading("Shared look");
            Props(me, p, "_FoamColor", "_FoamTexture", "_FoamTiling", "_FoamSpeed");
            if (Group(p, "Surface foam", "_SurfaceFoamEnabled", "_HAW_SURFACE_FOAM")) Props(me, p, "_SurfaceFoamAmount", "_SurfaceFoamCrest");
            if (Group(p, "Edge foam", "_IntersectionFoamEnabled", "_HAW_INTERSECTION_FOAM")) Props(me, p, "_IntersectionFoamWidth", "_IntersectionFoamSoftness");
            if (Group(p, "Shore waves", "_ShoreWavesEnabled", "_HAW_SHORE_WAVES")) Props(me, p, "_ShoreWaveCount", "_ShoreWaveSpeed", "_ShoreWaveWidth", "_ShoreWaveRange");
        }

        static void DrawEffects(MaterialEditor me, MaterialProperty[] p)
        {
            if (Group(p, "Refraction", "_RefractionEnabled", "_HAW_REFRACTION")) Props(me, p, "_RefractionStrength");
            if (Group(p, "Caustics", "_CausticsEnabled", "_HAW_CAUSTICS")) Props(me, p, "_CausticsTexture", "_CausticsStrength", "_CausticsTiling", "_CausticsSpeed", "_CausticsDepth");
            if (Group(p, "Reflections", "_ReflectionsEnabled", "_HAW_REFLECTIONS")) Props(me, p, "_ReflectionStrength");
            if (Group(p, "Shadows", "_ReceiveShadowsEnabled", "_HAW_RECEIVE_SHADOWS")) WaterInspectorStyles.Note("Objects' shadows fall on the water.");

            EditorGUILayout.Space();
            me.RenderQueueField();
            me.EnableInstancingField();
        }

        // A feature's sub-heading; when it's off, a note in place of its settings. Returns true when it's on (or mixed).
        static bool Group(MaterialProperty[] p, string heading, string toggle, string keyword)
        {
            WaterInspectorStyles.SubHeading(heading);
            if (IsOn(p, toggle)) return true;
            var tierProp = FindProperty("_QualityTier", p, false);
            var tier = tierProp == null || tierProp.hasMixedValue ? QualityTier.High : (QualityTier)Mathf.RoundToInt(tierProp.floatValue);
            var hint = WaterInspectorMath.TierHint(keyword, tier);
            WaterInspectorStyles.Note(hint.HasValue
                ? $"Off · turn it on above (part of the {hint.Value} tier)."
                : "Off · turn it on above.");
            return false;
        }

        static bool IsOn(MaterialProperty[] p, string toggle)
        {
            var prop = FindProperty(toggle, p, false);
            return prop == null || prop.hasMixedValue || prop.floatValue > 0.5f;
        }

        static void Props(MaterialEditor me, MaterialProperty[] p, params string[] names)
        {
            foreach (var name in names)
            {
                var prop = FindProperty(name, p, false);
                if (prop != null) Field(me, prop, Content(prop));
            }
        }

        // One property's field. Drawn here rather than with ShaderProperty, which would repeat the shader's [Header]
        // decorators under the tabs' own sub-headings. MaterialProperty setters keep undo and multi-editing.
        static void Field(MaterialEditor me, MaterialProperty prop, GUIContent label)
        {
            if (prop.propertyType == UnityEngine.Rendering.ShaderPropertyType.Texture)
            {
                me.TexturePropertySingleLine(label, prop);
                return;
            }
            MaterialEditor.BeginProperty(prop);
            EditorGUI.showMixedValue = prop.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            switch (prop.propertyType)
            {
                case UnityEngine.Rendering.ShaderPropertyType.Color:
                {
                    var c = EditorGUILayout.ColorField(label, prop.colorValue, true, true, false);
                    if (EditorGUI.EndChangeCheck()) prop.colorValue = c;
                    break;
                }
                case UnityEngine.Rendering.ShaderPropertyType.Range:
                {
                    float v = EditorGUILayout.Slider(label, prop.floatValue, prop.rangeLimits.x, prop.rangeLimits.y);
                    if (EditorGUI.EndChangeCheck()) prop.floatValue = v;
                    break;
                }
                case UnityEngine.Rendering.ShaderPropertyType.Vector:
                {
                    var v = EditorGUILayout.Vector4Field(label, prop.vectorValue);
                    if (EditorGUI.EndChangeCheck()) prop.vectorValue = v;
                    break;
                }
                default:
                {
                    float v = EditorGUILayout.FloatField(label, prop.floatValue);
                    if (EditorGUI.EndChangeCheck()) prop.floatValue = v;
                    break;
                }
            }
            EditorGUI.showMixedValue = false;
            MaterialEditor.EndProperty();
        }

        static string Tooltip(string property) => Tooltips.TryGetValue(property, out var tip) ? tip : null;

        static GUIContent Content(MaterialProperty p) =>
            new GUIContent(Labels.TryGetValue(p.name, out var label) ? label : p.displayName, Tooltip(p.name));
    }
}


