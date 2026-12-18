using UnityEditor;
using UnityEngine;

namespace HardArtcore.ShoreLine.Editor
{
    /// <summary>
    /// Look of the water inspector: skin-aware colours and the dashboard's drawing pieces (banner, segmented control,
    /// chips, tabs, cards, dial, notes). Fills are drawn with EditorGUI.DrawRect; the only texture is the banner
    /// gradient, built once per skin.
    /// </summary>
    internal static class WaterInspectorStyles
    {
        static bool Pro => EditorGUIUtility.isProSkin;
        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        public static Color SubHeadingColor => Pro ? Hex("#8fb6d6") : Hex("#2f6a99");
        public static Color Gold => Pro ? Hex("#f0c674") : Hex("#8a5f00");
        public static Color Needle => Pro ? Hex("#7fc8ff") : Hex("#1f78c8");
        static Color ChipOff => Pro ? Hex("#2f2f2f") : Hex("#d4d4d4");
        static Color ChipOffBorder => Pro ? Hex("#262626") : Hex("#b4b4b4");
        static Color ChipOffText => Pro ? Hex("#999999") : Hex("#555555");
        static Color ChipOn => Pro ? Hex("#2d4a60") : Hex("#bcd8ee");
        static Color ChipOnBorder => Pro ? Hex("#3d6a8a") : Hex("#6a9cc4");
        static Color ChipOnText => Pro ? Hex("#eaf6ff") : Hex("#10324d");
        static Color SegmentOff => Pro ? Hex("#2f2f2f") : Hex("#d4d4d4");
        static Color SegmentOn => Pro ? Hex("#4b6f91") : Hex("#4b84b8");
        static Color SegmentBorder => Pro ? Hex("#232323") : Hex("#a8a8a8");
        static Color TabOff => Pro ? Hex("#2f2f2f") : Hex("#c8c8c8");
        static Color TabOn => Pro ? Hex("#464646") : Hex("#efefef");
        static Color CardFill => Pro ? Hex("#323232") : Hex("#d9d9d9");
        static Color CardBorder => Pro ? Hex("#2a2a2a") : Hex("#b5b5b5");
        static Color WarnFill => Pro ? Hex("#4a3f22") : Hex("#f3e6bf");
        static Color WarnBar => Pro ? Hex("#f0c674") : Hex("#c9952a");
        static Color ErrorFill => Pro ? Hex("#4f2a2a") : Hex("#f3cfcf");
        static Color ErrorBar => Pro ? Hex("#e06c6c") : Hex("#c0392b");
        static Color BoxText => Pro ? Hex("#ece0c0") : Hex("#3a2e10");

        static Texture2D banner;
        static bool bannerPro;
        static GUIStyle centered, small, subHeading, note, boxText, bannerTitle, bannerVersion, pill;
        static bool stylesPro;

        static void EnsureStyles()
        {
            if (centered != null && stylesPro == Pro) return;
            stylesPro = Pro;
            centered = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            small = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            subHeading = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = SubHeadingColor } };
            note = new GUIStyle(EditorStyles.label) { wordWrap = true, fontStyle = FontStyle.Italic };
            boxText = new GUIStyle(EditorStyles.label) { wordWrap = true, normal = { textColor = BoxText }, fontSize = 11 };
            bannerTitle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15, normal = { textColor = Color.white } };
            bannerVersion = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(1f, 1f, 1f, 0.85f) } };
            pill = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        }

        static Texture2D Banner
        {
            get
            {
                if (banner != null && bannerPro == Pro) return banner;
                if (banner != null) Object.DestroyImmediate(banner);
                bannerPro = Pro;
                banner = new Texture2D(256, 1, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                };
                Color a = Hex("#0b4f7c"), b = Hex("#1e8fb8"), c = Hex("#5fd0d6");
                for (int x = 0; x < 256; x++)
                {
                    float t = x / 255f;
                    banner.SetPixel(x, 0, t < 0.6f ? Color.Lerp(a, b, t / 0.6f) : Color.Lerp(b, c, (t - 0.6f) / 0.4f));
                }
                banner.Apply(false, true);
                return banner;
            }
        }

        static bool Repaint => Event.current.type == EventType.Repaint;

        static void Fill(Rect r, Color fill, Color border)
        {
            if (!Repaint) return;
            EditorGUI.DrawRect(r, border);
            EditorGUI.DrawRect(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), fill);
        }

        static bool Clicked(Rect r, string tooltip) => GUI.Button(r, new GUIContent(string.Empty, tooltip), GUIStyle.none);

        /// <summary>The gradient title bar with the version and two link pills. Returns 1 for the first link, 2 for the second, else 0.</summary>
        public static int BannerBar(string title, string version, string link1, string tip1, string link2, string tip2)
        {
            EnsureStyles();
            var r = GUILayoutUtility.GetRect(0f, 36f, GUILayout.ExpandWidth(true));
            if (Repaint) GUI.DrawTexture(r, Banner, ScaleMode.StretchToFill);
            var titleSize = bannerTitle.CalcSize(new GUIContent(title));
            GUI.Label(new Rect(r.x + 10f, r.y, titleSize.x, r.height), title, bannerTitle);
            GUI.Label(new Rect(r.x + 14f + titleSize.x, r.y + 3f, 60f, r.height), version, bannerVersion);

            int clicked = 0;
            float w2 = pill.CalcSize(new GUIContent(link2)).x + 16f, w1 = pill.CalcSize(new GUIContent(link1)).x + 16f;
            var p2 = new Rect(r.xMax - 8f - w2, r.y + 9f, w2, 18f);
            var p1 = new Rect(p2.x - 6f - w1, p2.y, w1, 18f);
            foreach (var (p, text, tip, id) in new[] { (p1, link1, tip1, 1), (p2, link2, tip2, 2) })
            {
                if (Repaint) EditorGUI.DrawRect(p, new Color(0f, 0f, 0f, 0.25f));
                GUI.Label(p, text, pill);
                EditorGUIUtility.AddCursorRect(p, MouseCursor.Link);
                if (Clicked(p, tip)) clicked = id;
            }
            GUILayout.Space(4f);
            return clicked;
        }

        /// <summary>A row of equal segments; -1 selects none (mixed). Returns the clicked or current index.</summary>
        public static int Segmented(GUIContent label, int selected, string[] options)
        {
            EnsureStyles();
            var row = EditorGUILayout.GetControlRect(true, 20f);
            var field = EditorGUI.PrefixLabel(row, label);
            float w = field.width / options.Length;
            int result = selected;
            for (int i = 0; i < options.Length; i++)
            {
                var s = new Rect(field.x + i * w, field.y, w + (i < options.Length - 1 ? 1f : 0f), field.height);
                bool on = i == selected;
                Fill(s, on ? SegmentOn : SegmentOff, SegmentBorder);
                var prev = centered.normal.textColor;
                centered.normal.textColor = on ? Color.white : ChipOffText;
                GUI.Label(s, options[i], centered);
                centered.normal.textColor = prev;
                if (Clicked(s, label.tooltip)) result = i;
            }
            return result;
        }

        /// <summary>One feature switch. <paramref name="on"/> null = mixed. Returns true when clicked.</summary>
        public static bool Chip(Rect r, string label, bool? on, string tierHint, string tooltip)
        {
            EnsureStyles();
            bool lit = on == true;
            Fill(r, lit ? ChipOn : ChipOff, lit ? ChipOnBorder : ChipOffBorder);

            var dot = new Rect(r.x + 7f, r.center.y - 4f, 8f, 8f);
            if (Repaint)
            {
                if (lit) EditorGUI.DrawRect(dot, ChipOnText);
                else if (on == null) EditorGUI.DrawRect(new Rect(dot.x, dot.center.y - 1f, dot.width, 2f), ChipOffText);
                else Fill(dot, ChipOff, ChipOffText);
            }

            var text = new Rect(dot.xMax + 5f, r.y, r.width - (dot.xMax + 5f - r.x) - 4f, r.height);
            var labelStyle = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip, normal = { textColor = lit ? ChipOnText : ChipOffText } };
            if (!string.IsNullOrEmpty(tierHint))
            {
                var prev = small.normal.textColor;
                small.normal.textColor = Gold;
                GUI.Label(text, tierHint, small);
                small.normal.textColor = prev;
                text.width -= small.CalcSize(new GUIContent(tierHint)).x + 2f;
            }
            GUI.Label(text, label, labelStyle);
            return Clicked(r, tooltip);
        }

        /// <summary>Four equal tab buttons. Returns the selected index.</summary>
        public static int Tabs(int selected, string[] names)
        {
            EnsureStyles();
            GUILayout.Space(6f);
            var row = GUILayoutUtility.GetRect(0f, 24f, GUILayout.ExpandWidth(true));
            float w = (row.width - 2f * (names.Length - 1)) / names.Length;
            int result = selected;
            for (int i = 0; i < names.Length; i++)
            {
                var t = new Rect(row.x + i * (w + 2f), row.y, w, row.height);
                bool on = i == selected;
                if (Repaint) EditorGUI.DrawRect(t, on ? TabOn : TabOff);
                var style = new GUIStyle(on ? EditorStyles.boldLabel : EditorStyles.label)
                {
                    alignment = TextAnchor.MiddleCenter, normal = { textColor = on ? (Pro ? Color.white : Color.black) : ChipOffText },
                };
                GUI.Label(t, names[i], style);
                if (Clicked(t, null)) result = i;
            }
            if (Repaint) EditorGUI.DrawRect(new Rect(row.x, row.yMax, row.width, 2f), TabOn);
            GUILayout.Space(8f);
            return result;
        }

        public static void SubHeading(string text)
        {
            EnsureStyles();
            GUILayout.Space(4f);
            GUILayout.Label(text.ToUpperInvariant(), subHeading);
        }

        public static void Note(string text)
        {
            EnsureStyles();
            EditorGUILayout.LabelField(text, note);
        }

        /// <summary>A coloured message box with a left bar: a warning, or an error.</summary>
        public static void Message(string text, bool error)
        {
            EnsureStyles();
            var content = new GUIContent(text);
            float width = EditorGUIUtility.currentViewWidth - 40f;
            float h = Mathf.Max(22f, boxText.CalcHeight(content, width - 14f) + 8f);
            var r = GUILayoutUtility.GetRect(0f, h, GUILayout.ExpandWidth(true));
            if (Repaint)
            {
                EditorGUI.DrawRect(r, error ? ErrorFill : WarnFill);
                EditorGUI.DrawRect(new Rect(r.x, r.y, 3f, r.height), error ? ErrorBar : WarnBar);
            }
            GUI.Label(new Rect(r.x + 9f, r.y + 4f, r.width - 14f, r.height - 8f), content, boxText);
        }

        /// <summary>Starts a card (rounded panel); pair with <see cref="EndCard"/>.</summary>
        public static void BeginCard()
        {
            var r = EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(6, 6, 4, 6), margin = new RectOffset(2, 2, 2, 4) });
            Fill(r, CardFill, CardBorder);
        }

        public static void EndCard() => EditorGUILayout.EndVertical();

        /// <summary>A compass dial: 0° points up, clockwise.</summary>
        public static void Dial(Rect r, float degrees, bool dim)
        {
            if (!Repaint) return;
            var c = new Vector3(r.center.x, r.center.y, 0f);
            float radius = Mathf.Min(r.width, r.height) * 0.5f - 1f;
            var prev = Handles.color;
            Handles.color = (Pro ? new Color(0.62f, 0.62f, 0.62f) : new Color(0.35f, 0.35f, 0.35f)) * (dim ? 0.6f : 1f);
            Handles.DrawWireDisc(c, Vector3.forward, radius);
            var d = WaterInspectorMath.AngleToDirection(degrees);
            Handles.color = dim ? Needle * 0.6f : Needle;
            Handles.DrawAAPolyLine(2.5f, c, c + new Vector3(d.x, -d.y, 0f) * (radius - 2f));
            Handles.color = prev;
        }
    }
}
