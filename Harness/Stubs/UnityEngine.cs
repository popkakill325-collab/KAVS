// Минимальные заглушки UnityEngine: только то, что нужно, чтобы скомпилировать и прогнать код ландшафта вне Unity.
using System;
using System.Collections.Generic;
using Unity.Collections;

namespace UnityEngine
{
    public class PropertyAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.All)] public class HeaderAttribute : Attribute { public HeaderAttribute(string s) { } }
    [AttributeUsage(AttributeTargets.All)] public class TooltipAttribute : Attribute { public TooltipAttribute(string s) { } }
    [AttributeUsage(AttributeTargets.All)] public class MinAttribute : Attribute { public MinAttribute(float f) { } }
    [AttributeUsage(AttributeTargets.All)] public class RangeAttribute : Attribute { public RangeAttribute(float a, float b) { } }
    [AttributeUsage(AttributeTargets.All)] public class DisallowMultipleComponent : Attribute { }
    [AttributeUsage(AttributeTargets.All)] public class ContextMenu : Attribute { public ContextMenu(string s) { } }
    [AttributeUsage(AttributeTargets.All)] public class RequireComponent : Attribute { public RequireComponent(Type t) { } }

    public static class Mathf
    {
        public const float PI = 3.14159265f;
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static int NextPowerOfTwo(int value)
        {
            if (value <= 1) return 1;
            value--;
            value |= value >> 1;
            value |= value >> 2;
            value |= value >> 4;
            value |= value >> 8;
            value |= value >> 16;
            return value + 1;
        }
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
        public static int Clamp(int v, int a, int b) => v < a ? a : (v > b ? b : v);
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);
        public static float Round(float v) => (float)Math.Round(v, MidpointRounding.ToEven);
        public static int RoundToInt(float v) => (int)Math.Round(v, MidpointRounding.ToEven);
        public static int FloorToInt(float v) => (int)Math.Floor(v);
        public static int CeilToInt(float v) => (int)Math.Ceiling(v);
        public static float Floor(float v) => (float)Math.Floor(v);
        public static float Sqrt(float v) => (float)Math.Sqrt(v);
        public static float Pow(float a, float b) => (float)Math.Pow(a, b);
        public static float Abs(float v) => Math.Abs(v);
        public static int Abs(int v) => Math.Abs(v);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 1e-6f;
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Sin(float v) => (float)Math.Sin(v);
        public static float Cos(float v) => (float)Math.Cos(v);
        public static float LinearToGammaSpace(float v) => (float)Math.Pow(v, 1 / 2.2);
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator *(Vector2 a, float s) => new Vector2(a.x * s, a.y * s);
        public static Vector2 zero => new Vector2(0, 0);
        public static Vector2 one => new Vector2(1, 1);
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator *(Vector3 a, float s) => new Vector3(a.x * s, a.y * s, a.z * s);
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public static Vector3 zero => new Vector3(0, 0, 0);
        public static Vector3 up => new Vector3(0, 1, 0);
        public static Vector3 right => new Vector3(1, 0, 0);
        public static Vector3 forward => new Vector3(0, 0, 1);
        public static Vector3 one => new Vector3(1, 1, 1);
        public Vector3 normalized => magnitude > 1e-20f ? this * (1f / magnitude) : zero;
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Cross(Vector3 a, Vector3 b) =>
            new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) =>
            a + (b - a) * Mathf.Clamp01(t);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator /(Vector3 a, float s) => new Vector3(a.x / s, a.y / s, a.z / s);
    }

    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Vector4 zero => new Vector4(0, 0, 0, 0);
        public static Vector4 one => new Vector4(1, 1, 1, 1);
        public float this[int i] => i == 0 ? x : i == 1 ? y : i == 2 ? z : w;
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);
    }

    public struct Matrix4x4
    {
        public Matrix4x4(Vector4 a, Vector4 b, Vector4 c, Vector4 d) { }
        public Vector4 GetColumn(int i) => default;
    }

    public struct Bounds
    {
        public Vector3 min, max;
        public Bounds(Vector3 center, Vector3 size) { min = center - size * 0.5f; max = center + size * 0.5f; }
        public void SetMinMax(Vector3 a, Vector3 b) { min = a; max = b; }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public Color linear => new Color((float)Math.Pow(r, 2.2), (float)Math.Pow(g, 2.2), (float)Math.Pow(b, 2.2), a);
        public static Color white => new Color(1, 1, 1, 1);
        public static Color operator *(Color c, float s) => new Color(c.r * s, c.g * s, c.b * s, c.a * s);
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color32(Color c) => new Color32(
            (byte)Math.Round(Mathf.Clamp01(c.r) * 255f),
            (byte)Math.Round(Mathf.Clamp01(c.g) * 255f),
            (byte)Math.Round(Mathf.Clamp01(c.b) * 255f),
            (byte)Math.Round(Mathf.Clamp01(c.a) * 255f));
    }

    public enum ColorSpace { Gamma, Linear }
    public static class QualitySettings { public static ColorSpace activeColorSpace => ColorSpace.Gamma; }

    public enum TextureFormat { RGBA32 }
    public enum TextureWrapMode { Repeat, Clamp }
    public enum FilterMode { Point, Bilinear, Trilinear }
    [Flags] public enum HideFlags { None = 0, HideInHierarchy = 1, HideAndDontSave = 61 }

    public class Object
    {
        public string name;
        public HideFlags hideFlags;
        public static void Destroy(Object o) { }
        public static void DestroyImmediate(Object o) { }
        public static T FindFirstObjectByType<T>() where T : Object => null;
        public static implicit operator bool(Object o) => o != null;
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject?.transform;
        public T GetComponent<T>() where T : class => null;
    }

    public class Behaviour : Component { public bool enabled = true; public bool isActiveAndEnabled => enabled; }
    public class MonoBehaviour : Behaviour { }

    public class Transform : Component
    {
        public Vector3 position, localPosition, localScale = new Vector3(1, 1, 1);
        public Quaternion rotation = Quaternion.identity;
        public void SetParent(Transform p, bool worldPositionStays) { parent = p; }
        public Transform parent;
        public Vector3 InverseTransformPoint(Vector3 p) => p - position;
        public Vector3 TransformPoint(Vector3 p) => p + position;
    }

    public class GameObject : Object
    {
        public Transform transform = new Transform();
        public bool activeSelf = true;
        public bool activeInHierarchy => activeSelf &&
            (transform.parent == null || transform.parent.gameObject == null ||
             transform.parent.gameObject.activeInHierarchy);
        public GameObject() { transform.gameObject = this; }
        public GameObject(string n) : this() { name = n; }
        public void SetActive(bool b) { activeSelf = b; }
        readonly List<Component> comps = new List<Component>();
        public T AddComponent<T>() where T : Component, new() { var c = new T { gameObject = this }; comps.Add(c); return c; }
        public T GetComponent<T>() where T : Component { foreach (var c in comps) if (c is T t) return t; return null; }
    }

    public class Material : Object
    {
        readonly Dictionary<string, Texture> textures = new Dictionary<string, Texture>();
        readonly Dictionary<string, Vector2> textureScales = new Dictionary<string, Vector2>();
        readonly Dictionary<string, Vector2> textureOffsets = new Dictionary<string, Vector2>();
        readonly Dictionary<string, float> floats = new Dictionary<string, float>();

        public Shader shader;
        public Material(Shader s) { shader = s; }
        public Material(Material m) { shader = m.shader; CopyPropertiesFromMaterial(m); }
        public void CopyPropertiesFromMaterial(Material m)
        {
            foreach (var p in m.floats) floats[p.Key] = p.Value;
            foreach (var p in m.textures) textures[p.Key] = p.Value;
        }
        public void SetFloat(string n, float v) { floats[n] = v; }
        public void SetColor(string n, Color c) { }
        public void SetTexture(string n, Texture t) { textures[n] = t; }
        public void SetTextureScale(string n, Vector2 v) { textureScales[n] = v; }
        public void SetTextureOffset(string n, Vector2 v) { textureOffsets[n] = v; }
        public void SetVector(string n, Vector4 v) { }
        public void EnableKeyword(string keyword) { }
        public Texture GetTexture(string n) => textures.TryGetValue(n, out var value) ? value : null;
        public Vector2 GetTextureScale(string n) => textureScales.TryGetValue(n, out var value) ? value : Vector2.one;
        public Vector2 GetTextureOffset(string n) => textureOffsets.TryGetValue(n, out var value) ? value : Vector2.zero;
        public float GetFloat(string n) => floats.TryGetValue(n, out var value) ? value : 0f;
        public bool HasProperty(string n) => true;
    }

    public class Shader : Object { public static Shader Find(string n) => new Shader(); }
    public class Texture : Object { }
    public class Texture2D : Texture
    {
        public FilterMode filterMode; public TextureWrapMode wrapMode; public int anisoLevel; public int width, height;
        public static Texture2D blackTexture => null;
        public static Texture2D whiteTexture => null;
        public void ReadPixels(Rect r, int x, int y, bool mips) { }
        public Texture2D(int w, int h, TextureFormat f, bool mip, bool linear) { width = w; }
        public void SetPixels32(Color32[] c) { }
        public void SetPixel(int x, int y, Color c) { }
        public void Apply(bool a, bool b) { }
        public void Apply(bool a) { }
    }

    public class Renderer : Component
    {
        public Material sharedMaterial;
        public Rendering.ShadowCastingMode shadowCastingMode;
        public bool receiveShadows;
        public bool enabled = true;
    }
    public class MeshRenderer : Renderer { }
    public class MeshFilter : Component { public Mesh sharedMesh; }
    public class Collider : Component { public bool enabled = true; }
    public class MeshCollider : Collider { public Mesh sharedMesh; }

    public class Mesh : Object
    {
        public Rendering.IndexFormat indexFormat;
        public Bounds bounds;
        public int vertexCount;
        public void Clear() { vertexCount = 0; }
        public void Clear(bool keep) { vertexCount = 0; }
        public void MarkDynamic() { }
        public Vector3[] vertices; public Vector3[] normals; public int[] triangles;
        public void SetVertices<T>(NativeArray<T> a, int start, int len) where T : struct { vertexCount = len; }
        public void SetNormals<T>(NativeArray<T> a, int start, int len) where T : struct { }
        public void SetColors<T>(NativeArray<T> a, int start, int len) where T : struct { }
        public void SetUVs<T>(int ch, NativeArray<T> a, int start, int len) where T : struct { }
        public void SetVertices(List<Vector3> l) { vertexCount = l.Count; }
        public void SetColors(List<Color32> l) { }
        public void SetTriangles(List<int> t, int sub, bool recalc) { }
        public void SetIndices<T>(NativeArray<T> a, int start, int len, MeshTopology t, int sub, bool recalc) where T : struct { }
    }
    public enum MeshTopology { Triangles }

    public enum CameraClearFlags { SolidColor }
    public class Camera : Behaviour
    {
        public static Camera main;
        public float farClipPlane; public CameraClearFlags clearFlags; public Color backgroundColor;
    }

    public enum FogMode { Linear }
    public static class RenderSettings
    {
        public static bool fog;
        public static FogMode fogMode;
        public static float fogStartDistance, fogEndDistance, fogDensity;
        public static Color fogColor;
    }

    public static class Application { public static bool isPlaying = true; public static bool isMobilePlatform = false; }
    public static class Time
    {
        public static float unscaledTime;
        public static float deltaTime;
        public static double realtimeSinceStartupAsDouble => unscaledTime;
    }
    public static class Debug { public static void LogError(string s) { Console.Error.WriteLine(s); } public static void LogWarning(string s) { Console.Error.WriteLine(s); } public static void Log(string s) { Console.WriteLine(s); }
        public static void LogError(string s, Object context) { LogError(s); }
        public static void LogWarning(string s, Object context) { LogWarning(s); }
        public static void LogException(Exception e, Object context = null) { Console.Error.WriteLine(e); } }
    public struct Rect { public Rect(float x, float y, float w, float h) { } }
    public static class SystemInfo { public static int maxTextureSize => 4096; public static bool SupportsRenderTextureFormat(RenderTextureFormat f) => true; }
    public enum RenderTextureFormat { ARGB32, Default }
    public enum RenderTextureReadWrite { Linear }
    public class RenderTexture : Texture
    {
        public static RenderTexture active;
        public FilterMode filterMode; public TextureWrapMode wrapMode;
        public static RenderTexture GetTemporary(int w, int h, int d, RenderTextureFormat f, RenderTextureReadWrite rw, int aa) => new RenderTexture();
        public static void ReleaseTemporary(RenderTexture t) { }
    }
    public static class GL { public static bool sRGBWrite; }
    public static class Graphics { public static void Blit(Texture s, RenderTexture d, Material m) { } }
    public static class Random { public static int Range(int a, int b) => a; }
    public class Physics { }

    public static class GraphicsSettings { public static Rendering.RenderPipelineAsset currentRenderPipeline => null; }
    public static class Resources { public static T Load<T>(string path) where T : Object => null; }
}

namespace UnityEngine.Rendering
{
    public enum IndexFormat { UInt16, UInt32 }
    public enum ShadowCastingMode { Off, On }
    public class RenderPipelineAsset : UnityEngine.Object { }
}

namespace UnityEngine.Serialization
{
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public sealed class FormerlySerializedAsAttribute : Attribute
    {
        public FormerlySerializedAsAttribute(string oldName) { }
    }
}

