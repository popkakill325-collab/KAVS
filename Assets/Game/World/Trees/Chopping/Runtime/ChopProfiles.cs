using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>Finds the profile for a tree by its object name.</summary>
    public static class ChopProfiles
    {
        private static readonly Dictionary<string, TreeProfile> Defaults = new Dictionary<string, TreeProfile>();

        public static TreeProfile ForName(string objectName, IList<TreeProfile> preferred = null)
        {
            if (preferred != null)
                foreach (var p in preferred)
                    if (p != null && Contains(objectName, p.matchName)) return p;
            foreach (var species in TreeProfile.BuiltInNames)
                if (Contains(objectName, species)) return Default(species);
            return Default("Oak");
        }

        private static readonly Dictionary<(TreeProfile, Color32, Color32, Color32), TreeProfile> Variants =
            new Dictionary<(TreeProfile, Color32, Color32, Color32), TreeProfile>();

        /// <summary>The species a generated tree states, otherwise whatever its name says.</summary>
        private static string SpeciesName(GameObject tree)
        {
            if (tree == null) return null;

            // Species lookup only needs the immutable Kit metadata. Do not construct TreeLink here:
            // TreeLink.Read copies the complete trunk-spine array, which is only needed when a tree is chopped.
            var info = tree.GetComponent<KAVS.World.Trees.KAVSTreeInfo>();
            if (info != null && info.contract == KAVS.World.Trees.KAVSTreeInfo.ContractVersion &&
                info.data != null && !string.IsNullOrEmpty(info.data.species))
                return info.data.species;

            return tree.name;
        }

        public static TreeProfile ForTree(GameObject tree, IList<TreeProfile> preferred = null) =>
            ForName(SpeciesName(tree), preferred);

        public static bool Recognises(GameObject tree, IList<TreeProfile> preferred = null) =>
            Recognises(SpeciesName(tree), preferred);

        /// <summary>
        /// The profile in the colours of one particular tree (autumn, tinted and so on). Trees with the same
        /// colours share one copy; the source is returned when nothing differs.
        /// </summary>
        public static TreeProfile Variant(TreeProfile source, Color bark, Color foliageA, Color foliageB)
        {
            if (!source.useTreeColors) return source;
            bool sameBark = Same(source.bark, bark);
            if (sameBark && Same(source.foliageA, foliageA) && Same(source.foliageB, foliageB)) return source;

            var key = (source, (Color32)bark, (Color32)foliageA, (Color32)foliageB);
            if (Variants.TryGetValue(key, out var copy) && copy != null) return copy;
            copy = Object.Instantiate(source);
            copy.name = source.name;
            copy.useTreeColors = false;   // already applied
            copy.bark = bark;
            copy.foliageA = foliageA;
            copy.foliageB = foliageB;
            // The authored watercolor material already contains the species colour. A per-tree bark tint
            // is applied as a multiplier on a private material instance; the shared source asset is untouched.
            if (!sameBark && copy.barkMaterial != null &&
                copy.barkMaterial.name == "WC_Bark_" + copy.matchName &&
                copy.barkMaterial.HasProperty("_BaseColor"))
            {
                Color baseBark = source.bark;
                Color tint = new Color(
                    baseBark.r > 0.001f ? bark.r / baseBark.r : 1f,
                    baseBark.g > 0.001f ? bark.g / baseBark.g : 1f,
                    baseBark.b > 0.001f ? bark.b / baseBark.b : 1f, 1f);
                var tinted = new Material(copy.barkMaterial)
                {
                    name = copy.barkMaterial.name + "_" + ColorUtility.ToHtmlStringRGB(bark)
                };
                tinted.SetColor("_BaseColor", tint);
                copy.barkMaterial = tinted;
            }
            else if (!sameBark && copy.barkMaterial != null && copy.barkMaterial.name == copy.matchName + "_Bark")
                copy.barkMaterial = null;
            return Variants[key] = copy;
        }

        private static bool Same(Color a, Color b)
        {
            Color32 x = a, y = b;
            return Mathf.Abs(x.r - y.r) <= 1 && Mathf.Abs(x.g - y.g) <= 1 && Mathf.Abs(x.b - y.b) <= 1;
        }

        /// <summary>True when the name says which tree it is.</summary>
        public static bool Recognises(string objectName, IList<TreeProfile> preferred = null)
        {
            if (preferred != null)
                foreach (var p in preferred)
                    if (p != null && Contains(objectName, p.matchName)) return true;
            foreach (var species in TreeProfile.BuiltInNames)
                if (Contains(objectName, species)) return true;
            return false;
        }

        private static bool Contains(string name, string part) =>
            !string.IsNullOrEmpty(part) && name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        private const string ProfileResourcePath = "KAVSTreeProfiles/";

        private static TreeProfile Default(string species)
        {
            if (!Defaults.TryGetValue(species, out var p) || p == null)
            {
                p = Resources.Load<TreeProfile>(ProfileResourcePath + species);
                if (p == null)
                    p = TreeProfile.CreateDefault(species);

                Defaults[species] = p;
            }

            return p;
        }
    }
}
