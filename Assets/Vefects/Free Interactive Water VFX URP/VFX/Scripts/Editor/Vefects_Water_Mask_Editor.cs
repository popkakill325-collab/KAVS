using UnityEditor;
using UnityEngine;

namespace Vefects
{
    /// <summary>The brush of the mask: Paint in the inspector, then drag in the Scene view. Hold Shift to give the waves back.</summary>
    [CustomEditor(typeof(Vefects_Water_Mask))]
    class Vefects_Water_Mask_Editor : Editor
    {
        static float radius = 2, strength = 0.35f; static bool painting;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector(); var mask = (Vefects_Water_Mask)target; EditorGUILayout.Space();
            painting = GUILayout.Toggle(painting, "Paint", "Button", GUILayout.Height(26));
            radius = EditorGUILayout.Slider("Brush Size", radius, 0.1f, 50); strength = EditorGUILayout.Slider("Brush Strength", strength, 0.01f, 1);
            using (new EditorGUILayout.HorizontalScope()) { if (GUILayout.Button("All waves")) Change(mask, () => mask.Fill(p => 0)); if (GUILayout.Button("All calm")) Change(mask, () => mask.Fill(p => 1)); }
            EditorGUILayout.HelpBox("Drag in the Scene view to calm the water. Hold Shift to give the waves back.", MessageType.None);
        }

        static void Change(Vefects_Water_Mask mask, System.Action action) { Undo.RegisterCompleteObjectUndo(mask, "Paint Water Mask"); action(); EditorUtility.SetDirty(mask); }

        void OnEnable() => Undo.undoRedoPerformed += Undone;
        void OnDisable() { Undo.undoRedoPerformed -= Undone; painting = false; }
        void Undone() { if (target) ((Vefects_Water_Mask)target).Refresh(); }

        void OnSceneGUI()
        {
            if (!painting) return; var mask = (Vefects_Water_Mask)target; Event e = Event.current; int id = GUIUtility.GetControlID(FocusType.Passive); if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition); if (!new Plane(Vector3.up, mask.transform.position).Raycast(ray, out float far)) return; Vector3 at = ray.GetPoint(far);
            Handles.color = e.shift ? Color.white : new Color(1, 0.2f, 0.2f); Handles.DrawWireDisc(at, Vector3.up, radius);
            if (e.button == 0 && !e.alt && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag)) { if (e.type == EventType.MouseDown) Undo.RegisterCompleteObjectUndo(mask, "Paint Water Mask"); mask.Paint(at, radius, strength, e.shift ? 0 : 1); EditorUtility.SetDirty(mask); e.Use(); }
            if (e.type == EventType.MouseMove) SceneView.RepaintAll();
        }
    }
}
