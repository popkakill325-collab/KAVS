using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace HardArtcore.ShoreLine.Editor
{
    [CustomEditor(typeof(WaterSurface))]
    public class WaterSurfaceEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "meshSource", "waveDistance");
            var ocean = serializedObject.FindProperty("oceanMode");
            var source = serializedObject.FindProperty("meshSource");
            bool generated = source.hasMultipleDifferentValues || source.enumValueIndex == (int)MeshSource.Generated;
            // A generated mesh is an ocean that follows the camera: offered with Ocean Mode, kept visible once chosen so it can be undone.
            if (generated || ocean.hasMultipleDifferentValues || ocean.boolValue) EditorGUILayout.PropertyField(source);
            if (generated) EditorGUILayout.PropertyField(serializedObject.FindProperty("waveDistance"));
            var ws = (WaterSurface)target;

            if (ws.MeshSource == MeshSource.Generated)
            {
                if (!ws.OceanMode)
                    EditorGUILayout.HelpBox("A generated mesh is a 4 km ocean that follows the camera: turn on Ocean Mode, " +
                                            "or set Mesh Source back to Asset for a lake or pool.", MessageType.Warning);
                if (ws.GeneratedVertexCount > 0)
                {
                    string level = ws.WaveDistance == WaveDistance.Auto
                        ? $"Auto → {ws.ResolvedWaveDistance} on this platform"
                        : ws.ResolvedWaveDistance.ToString();
                    EditorGUILayout.LabelField(" ", $"{level} · {ws.GeneratedVertexCount.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ')} vertices");
                }
            }
            else if (ws.OceanMode)
            {
                if (ws.GridStep <= 0f)
                    EditorGUILayout.HelpBox("Ocean Mode needs a mesh made with Tools > HardArtcore > ShoreLine > Create Water Mesh " +
                                            "(Ocean Ring on), with Read/Write enabled.", MessageType.Warning);
                else if (!ws.WaveFadeFitsGrid)
                    EditorGUILayout.HelpBox($"Waves reach past the fine inner grid ({ws.WaveFadeLimit:0.#} m). " +
                                            "Lower the material's Wave Fade End or use a larger inner grid, or distant waves will look smeared.",
                                            MessageType.Warning);
                if (GUILayout.Button("Use a generated mesh (Wave Distance)"))
                    source.enumValueIndex = (int)MeshSource.Generated;
            }
            serializedObject.ApplyModifiedProperties();
        }

        // Play mode parity check: spheres at SampleHeight should sit on the visible wave surface.
        [DrawGizmo(GizmoType.Selected)]
        static void DrawHeightGizmos(WaterSurface ws, GizmoType type)
        {
            if (!Application.isPlaying) return;
            Gizmos.color = Color.yellow;
            var center = ws.transform.position;
            for (int x = -2; x <= 2; x++)
                for (int z = -2; z <= 2; z++)
                {
                    var p = center + new Vector3(x * 2f, 0f, z * 2f);
                    p.y = ws.SampleHeight(p);
                    Gizmos.DrawSphere(p, 0.15f);
                }
        }
    }
}
