using UnityEditor;
using UnityEngine;

namespace HardArtcore.ShoreLine.Editor
{
    /// <summary>
    /// One Gerstner wave as a card: direction dial and summary in the header; Direction, Steepness and Wavelength
    /// below. Edits write only the changed component on each selected material.
    /// </summary>
    internal static class WaveCardDrawer
    {
        static readonly string[] Letters = { "A", "B", "C", "D" };
        static GUIStyle tag;

        /// <summary>Draws wave <paramref name="index"/> (0 = A). <paramref name="used"/> false greys it as beyond Wave Count.</summary>
        public static void Draw(Material[] targets, MaterialProperty prop, int index, bool used)
        {
            string property = "_Wave" + Letters[index];
            if (targets.Length == 0 || !targets[0].HasProperty(property)) return;
            var first = targets[0].GetVector(property);

            bool Mixed(System.Func<Vector4, float> read)
            {
                for (int i = 1; i < targets.Length; i++)
                    if (Mathf.Abs(read(targets[i].GetVector(property)) - read(first)) > 1e-4f) return true;
                return false;
            }
            float Angle(Vector4 v) => WaterInspectorMath.DirectionToAngle(new Vector2(v.x, v.y));

            float angle = Mathf.Round(Angle(first) * 10f) / 10f;   // shown to 0.1°; only written when edited
            string key = "HAW.ShoreLine.Inspector.Wave." + Letters[index];
            bool open = SessionState.GetBool(key, used);

            var color = GUI.color;
            if (!used) GUI.color = new Color(color.r, color.g, color.b, color.a * 0.6f);
            WaterInspectorStyles.BeginCard();

            var header = GUILayoutUtility.GetRect(0f, 24f, GUILayout.ExpandWidth(true));
            WaterInspectorStyles.Dial(new Rect(header.x + 2f, header.y + 1f, 22f, 22f), angle, !used);
            GUI.Label(new Rect(header.x + 30f, header.y, 80f, header.height), "Wave " + Letters[index], EditorStyles.boldLabel);
            tag ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            string summary = used
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.#} m · {1:0.00}", first.w, first.z)
                : "unused";
            GUI.Label(new Rect(header.x, header.y, header.width - 18f, header.height), summary, tag);
            GUI.Label(new Rect(header.xMax - 14f, header.y, 14f, header.height), open ? "▾" : "▸", EditorStyles.label);
            if (GUI.Button(header, new GUIContent(string.Empty, "Show or hide this wave's settings."), GUIStyle.none))
            {
                open = !open;
                SessionState.SetBool(key, open);
            }

            if (open && prop != null) MaterialEditor.BeginProperty(prop);   // material-variant override bar, revert and lock
            if (open)
            {
                EditorGUI.showMixedValue = Mixed(Angle);
                EditorGUI.BeginChangeCheck();
                float a = EditorGUILayout.Slider(new GUIContent("Direction (°)", "Direction the wave travels: 0° = +Z (forward), 90° = +X, clockwise."), angle, 0f, 360f);
                if (EditorGUI.EndChangeCheck()) WaterInspectorMath.ApplyDirection(targets, property, a);

                EditorGUI.showMixedValue = Mixed(v => v.z);
                EditorGUI.BeginChangeCheck();
                float s = EditorGUILayout.Slider(new GUIContent("Steepness", "How sharp the crests are, 0-1. The steepness of all used waves is scaled down when it adds up past 1."), first.z, 0f, 1f);
                if (EditorGUI.EndChangeCheck()) WaterInspectorMath.ApplyVectorComponent(targets, property, 2, s);

                EditorGUI.showMixedValue = Mixed(v => v.w);
                EditorGUI.BeginChangeCheck();
                float w = EditorGUILayout.FloatField(new GUIContent("Wavelength (m)", "Distance between two crests, in meters."), first.w);
                if (EditorGUI.EndChangeCheck()) WaterInspectorMath.ApplyVectorComponent(targets, property, 3, Mathf.Max(0.1f, w));
                EditorGUI.showMixedValue = false;
            }
            if (open && prop != null) MaterialEditor.EndProperty();

            WaterInspectorStyles.EndCard();
            GUI.color = color;
        }
    }
}
