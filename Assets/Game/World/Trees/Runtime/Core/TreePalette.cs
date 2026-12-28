using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Painted colour scripts (sRGB): a crown runs from shade underneath to light on top.</summary>
    internal struct TreePalette
    {
        public Color shade, mid, light, bark;

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        private static TreePalette Make(int shade, int mid, int light, int bark) =>
            new TreePalette { shade = Hex(shade), mid = Hex(mid), light = Hex(light), bark = Hex(bark) };

        public static TreePalette For(TreeSettings s)
        {
            TreePalette p;
            switch (s.species)
            {
                case TreeSpecies.Oak: p = Make(0x35602F, 0x5F9238, 0xA8D548, 0x80604A); break;
                case TreeSpecies.Birch: p = Make(0x55803A, 0x8CB445, 0xD6E66A, 0xE6E0D2); break;
                case TreeSpecies.Pine: p = Make(0x234B42, 0x427456, 0x8DB460, 0x8E634A); break;
                case TreeSpecies.Spruce: p = Make(0x214A49, 0x3C705A, 0x83B36A, 0x6E5142); break;
                case TreeSpecies.Acacia: p = Make(0x46672A, 0x7C9E34, 0xC8D651, 0x8F6C4E); break;
                case TreeSpecies.Palm: p = Make(0x286544, 0x4F9E3C, 0xC2DE4A, 0xB08D64); break;
                default: p = Make(0xB0748A, 0xEFADB7, 0xFFEBDD, 0x6E5044); break;   // sakura
            }
            switch (s.colorway)
            {
                case TreeColorway.Autumn: p.shade = Hex(0x7A3E28); p.mid = Hex(0xCE7F35); p.light = Hex(0xFFC64E); break;
                case TreeColorway.Red: p.shade = Hex(0x61282C); p.mid = Hex(0xB04A38); p.light = Hex(0xFF7858); break;
                case TreeColorway.White: p.shade = Hex(0x879298); p.mid = Hex(0xCBCBC0); p.light = Hex(0xFFF8E2); break;
                case TreeColorway.Lilac: p.shade = Hex(0x675E92); p.mid = Hex(0xAC97C8); p.light = Hex(0xF8E2F8); break;
                case TreeColorway.Teal: p.shade = Hex(0x254855); p.mid = Hex(0x408978); p.light = Hex(0x93E8BC); break;
            }
            return p;
        }

        public Color Leaf(float t) => t < 0.5f ? Color.Lerp(shade, mid, t * 2f) : Color.Lerp(mid, light, t * 2f - 1f);
    }
}
