using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>Strokes = deep furrows (oak). New values go at the end so saved assets keep theirs.</summary>
    public enum BarkPattern { Strokes, Birch, Rings, Lenticels, Plates, Scales, Fine }
    public enum FoliageKind { Leaves, Petals, Needles, Fronds }

    /// <summary>Everything that differs between tree types. Animation and physics are shared by all.</summary>
    [CreateAssetMenu(menuName = "KAVS/Tree Profile", fileName = "TreeProfile")]
    public class TreeProfile : ScriptableObject
    {
        public static readonly string[] BuiltInNames = { "Oak", "Birch", "Pine", "Spruce", "Acacia", "Sakura", "Palm" };

        [Tooltip("A tree uses this profile when its object name contains this text.")]
        public string matchName = "Oak";

        [Header("Wood")]
        public BarkPattern barkPattern = BarkPattern.Strokes;
        public Color bark = Hex(0x80604A);
        public Color sapwood = new Color(0.85f, 0.66f, 0.42f);
        public Color ring = new Color(0.66f, 0.44f, 0.25f);
        public Color core = new Color(0.54f, 0.34f, 0.19f);

        [Header("PBR materials (empty = generated at run time; fill with menu 4 or your own URP Lit)")]
        public Material barkMaterial;
        public Material endGrainMaterial;
        public Material splitMaterial;

        [Header("Foliage")]
        public FoliageKind foliage = FoliageKind.Leaves;
        public Color foliageA = Hex(0x5F9238);
        public Color foliageB = Hex(0xA8D548);
        [Tooltip("Take bark and foliage colours from a generated tree (autumn, tints). Off = always use this profile.")]
        public bool useTreeColors = true;

        [Header("Size at scale 1, metres")]
        public float height = 10f;
        public float trunkRadius = 0.46f;
        public float crownRadius = 5.3f;
        [Tooltip("Share of the height that turns into logs.")]
        [Range(0.2f, 0.85f)] public float logShare = 0.48f;
        [Range(1, 6)] public int logCount = 3;
        public float stumpHeight = 0.55f;
        [Tooltip("Broken branch stubs per log, picked at random. Palms never have them.")]
        [Range(0, 6)] public int knotsMin = 1;
        [Range(0, 6)] public int knotsMax = 3;
        [Tooltip("One leafy branch on the top log. It drops off when that log is split.")]
        public bool logBranch = true;

        [Header("Health (hits)")]
        public int treeHealth = 5;
        public int logHealth = 2;
        public int stumpHealth = 2;

        [Header("Fall and clean up")]
        public float fallDuration = 1.05f;
        [Range(60f, 90f)] public float breakAngle = 80f;
        [Range(0, 24)] public int branchCount = 12;
        public float branchLifetime = 5f;
        [Tooltip("0 keeps the stump until it is chopped.")]
        public float stumpLifetime = 0f;
        public int woodPerLog = 2;

        [Header("Particle amounts")]
        public int hitChips = 7;
        public int hitFoliage = 6;
        public int logChips = 10;
        public int vanishBits = 7;
        public int crownBurst = 70;

        [Header("Optional overrides")]
        [Tooltip("Replaces the shared sprig. Sub mesh 0 is wood, sub mesh 1 foliage.")]
        public Mesh branchMesh;
        public ParticleSystem hitPrefab;
        public ParticleSystem chopPrefab;
        public ParticleSystem vanishPrefab;

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        /// <summary>Ready made profile for the generator's species plus Palm.</summary>
        public static TreeProfile CreateDefault(string species)
        {
            var p = CreateInstance<TreeProfile>();
            p.name = species;
            p.matchName = species;
            switch (species)
            {
                case "Birch":
                    p.barkPattern = BarkPattern.Birch;
                    p.Wood(0xE6E0D2, 0xF0D8A8, 0xD3AE74, 0xB68C55);
                    p.Leaves(FoliageKind.Leaves, 0x8CB445, 0xD6E66A);
                    p.Size(10.1f, 0.24f, 2.75f, 0.6f, 3);
                    p.treeHealth = 3; p.branchCount = 9;
                    break;
                case "Pine":
                    p.barkPattern = BarkPattern.Plates;
                    p.Wood(0x8E634A, 0xE8B878, 0xC08A4E, 0x9A6436);
                    p.Leaves(FoliageKind.Needles, 0x427456, 0x8DB460);
                    p.Size(10.4f, 0.38f, 5.3f, 0.62f, 3);
                    p.treeHealth = 4; p.branchCount = 9;
                    break;
                case "Spruce":
                    p.barkPattern = BarkPattern.Scales;
                    p.Wood(0x6E5142, 0xDDB47C, 0xB0854F, 0x8C6238);
                    p.Leaves(FoliageKind.Needles, 0x3C705A, 0x83B36A);
                    p.Size(10.7f, 0.3f, 3.25f, 0.65f, 3);
                    p.treeHealth = 4;
                    break;
                case "Acacia":
                    p.barkPattern = BarkPattern.Fine;
                    p.Wood(0x8F6C4E, 0xE0AE6A, 0xB57F42, 0x925F2C);
                    p.Leaves(FoliageKind.Leaves, 0x7C9E34, 0xC8D651);
                    p.Size(8.1f, 0.38f, 5.6f, 0.42f, 2);
                    p.treeHealth = 4; p.branchCount = 10;
                    break;
                case "Sakura":
                    p.barkPattern = BarkPattern.Lenticels;
                    p.Wood(0x6E5044, 0xEBC3A8, 0xC99479, 0xA8705C);
                    p.Leaves(FoliageKind.Petals, 0xEFADB7, 0xFFEBDD);
                    p.Size(8.5f, 0.45f, 6.15f, 0.44f, 2);
                    p.branchCount = 12;
                    break;
                case "Palm":
                    p.barkPattern = BarkPattern.Rings;
                    p.Wood(0xB08D64, 0xD8C08A, 0xB89A66, 0xC9AE78);
                    p.Leaves(FoliageKind.Fronds, 0x4F9E3C, 0xC2DE4A);
                    p.Size(13f, 0.3f, 6.9f, 0.7f, 4);
                    p.treeHealth = 4; p.branchCount = 7;
                    break;
                default:   // Oak keeps the field defaults: the dark bark tree
                    break;
            }
            // The authored bark material is shared by generated trees and chopped wood.
            // End-grain and split materials remain profile-owned and keep their original ring patterns.
            p.barkMaterial = Resources.Load<Material>(
                "WatercolorBark/" + species + "/WC_Bark_" + species);
            return p;
        }

        private void Wood(int b, int s, int r, int c) { bark = Hex(b); sapwood = Hex(s); ring = Hex(r); core = Hex(c); }
        private void Leaves(FoliageKind kind, int a, int b) { foliage = kind; foliageA = Hex(a); foliageB = Hex(b); }
        private void Size(float h, float r, float crown, float share, int logs)
        {
            height = h; trunkRadius = r; crownRadius = crown; logShare = share; logCount = logs;
        }
    }
}
