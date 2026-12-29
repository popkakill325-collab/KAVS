using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Vefects
{
    /// <summary>Demo only: fly with WASD, E and Q, and try the water.</summary>
    public class Demo_Water_Camera : MonoBehaviour
    {
        [Tooltip("Metres per second. Hold Shift to go three times faster")]
        public float Speed = 6;
        public float Look_Speed = 0.12f;
        [Tooltip("Right click throws one of these")]
        public GameObject[] Things;
        public enum Place { Water, Property_Room, Extra }
        [Tooltip("Where this camera is: it changes what F and B do")]
        public Place Where;
        public string Main_Scene, Room_Scene, Extra_Scene;
        [Tooltip("Page that F opens in the Extra scene. Only when F is pressed")]
        public string More_Water_Page;
        [Tooltip("Font of the keys on screen")]
        public Font Key_Font;

        bool show_keys = true;
        Vector2 look; Vector3 speed; float since; Vefects_Water water;

        void Start()
        {
            Vector3 e = transform.eulerAngles; look = new Vector2(e.y, Mathf.DeltaAngle(0, e.x)); Cursor.lockState = CursorLockMode.Locked;
        }

        void Update()
        {
            since += Time.deltaTime; float delta = Mathf.Min(Time.deltaTime, 0.05f);
            // Look. The first moments are ignored: the mouse jumps when the cursor locks
            Vector2 mouse = Mouse_Move(); if (since > 0.3f && Cursor.lockState == CursorLockMode.Locked) look += new Vector2(mouse.x, -mouse.y) * Look_Speed; look.y = Mathf.Clamp(look.y, -89, 89); transform.rotation = Quaternion.Euler(look.y, look.x, 0);
            // Fly
            Vector3 way = transform.right * (Held('d') - Held('a')) + transform.forward * (Held('w') - Held('s')) + Vector3.up * (Held('e') - Held('q')); speed = Vector3.Lerp(speed, Vector3.ClampMagnitude(way, 1) * Speed * (Fast() ? 3 : 1), 1 - Mathf.Exp(-6 * delta)); Move(speed * delta);
            // Try the water you are looking at
            if (Pressed(27)) Cursor.lockState = CursorLockMode.None;
            if (Clicked(0)) { if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked; else if (Find_Water(out Vector3 spot)) water.Add_Ripple(spot, 1); }
            if (Clicked(1)) Throw();
            for (int i = 0; i < 6; i++) if (Pressed('1' + i)) { Find_Water(out _); if (water) water.Set_Intensity(i); }
            // Go somewhere else
            if (Pressed('f')) { if (Where == Place.Extra) Application.OpenURL(More_Water_Page); else Open(Extra_Scene); }
            if (Pressed('b')) Open(Where == Place.Water ? Room_Scene : Main_Scene);
            if (Pressed('h')) show_keys = !show_keys;
        }

        /// <summary>Slides along the walls instead of going through them.</summary>
        void Move(Vector3 step)
        {
            for (int i = 0; i < 3 && step.sqrMagnitude > 1e-8f; i++)
            {
                if (!Physics.SphereCast(transform.position, 0.25f, step.normalized, out RaycastHit hit, step.magnitude + 0.02f, ~0, QueryTriggerInteraction.Ignore) || hit.rigidbody) { transform.position += step; return; }
                float free = Mathf.Max(hit.distance - 0.02f, 0); transform.position += step.normalized * free; step = Vector3.ProjectOnPlane(step - step.normalized * free, hit.normal);
            }
        }

        /// <summary>The nearest water that the view goes through. If there is none, the last one stays.</summary>
        bool Find_Water(out Vector3 spot)
        {
            Vector3 eye = transform.position, ray = transform.forward; float best = 80; bool found = false; spot = eye; if (!water) water = Vefects_Water.Instance;
            foreach (var one in Vefects_Water.All)
            {
                float far = (one.transform.position.y - eye.y) / (Mathf.Abs(ray.y) > 0.001f ? ray.y : -0.001f); Vector3 at = eye + ray * far;
                if (far > 0 && far < best && one.Is_Inside(at)) { best = far; water = one; spot = at; found = true; }
            }
            return found;
        }

        /// <summary>A random toy, forwards.</summary>
        void Throw()
        {
            if (Things == null || Things.Length == 0) return;
            var thing = Instantiate(Things[Random.Range(0, Things.Length)], transform.position + transform.forward * 1.8f, transform.rotation); if (thing.TryGetComponent(out Rigidbody body)) body.linearVelocity = transform.forward * 9;
        }

        static void Open(string path)
        {
            if (string.IsNullOrEmpty(path)) return; Cursor.lockState = CursorLockMode.None;
            #if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            #else
            SceneManager.LoadScene(System.IO.Path.GetFileNameWithoutExtension(path)); // it has to be in the Build Settings
            #endif
        }

        void OnGUI()
        {
            if (!show_keys) return; float k = Screen.height / 1080f; var style = new GUIStyle { font = Key_Font, fontSize = Mathf.RoundToInt(32 * k) };
            void Line(string text, float y, bool right = false)
            {
                var place = new Rect(20 * k, y * k, Screen.width - 40 * k, 48 * k); style.alignment = right ? TextAnchor.UpperRight : TextAnchor.UpperLeft; style.normal.textColor = new Color(0, 0.15f, 0.19f, 0.75f);
                GUI.Label(new Rect(place.x + 2 * k, place.y + 2 * k, place.width, place.height), text, style); style.normal.textColor = Color.white; GUI.Label(place, text, style);
            }
            if (Where == Place.Extra) { Line("Press B to go back to the water", 24); Line("Press F to see Realistic Water VFX on the Asset Store!", 72); Line("Use WASD, E and Q to Fly", 120); }
            else
            {
                Line("Use 1 to 6 to change the Intensity of the water!", 24); Line("Left Click for Ripples, Right Click to throw Floating Objects", 72); Line("Use WASD, E and Q to Fly and Dive", 120);
                Line(Where == Place.Property_Room ? "Press B for the Main Scene" : "Press B for the Property Room", 168); Line("Press F for more Water VFX", 216);
            }
            Line("Press H to Hide", 24, true);
        }

        #region Both input systems
        #if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        static Key Code(int c) => c == 27 ? Key.Escape : c >= '1' && c <= '9' ? Key.Digit1 + (c - '1') : Key.A + (c - 'a');
        static float Held(char c) => Keyboard.current != null && Keyboard.current[Code(c)].isPressed ? 1 : 0;
        static bool Pressed(int c) => Keyboard.current != null && Keyboard.current[Code(c)].wasPressedThisFrame;
        static bool Fast() => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        static bool Clicked(int b) => Mouse.current != null && (b == 0 ? Mouse.current.leftButton : Mouse.current.rightButton).wasPressedThisFrame;
        static Vector2 Mouse_Move() => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        #else
        static float Held(char c) => Input.GetKey((KeyCode)c) ? 1 : 0;
        static bool Pressed(int c) => Input.GetKeyDown((KeyCode)c);
        static bool Fast() => Input.GetKey(KeyCode.LeftShift);
        static bool Clicked(int b) => Input.GetMouseButtonDown(b);
        static Vector2 Mouse_Move() => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 20;
        #endif
        #endregion
    }
}
