using System;
using UnityEngine;

namespace KAVS.World
{
    [CreateAssetMenu(menuName = "KAVS/Лаборатория/Каталог текстур", fileName = "KAVSGeneratorLabTextures")]
    public sealed class KAVSGeneratorLabCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class TextureEntry
        {
            public string displayName;
            public Texture2D albedo;
            public Texture2D normal;
        }

        public TextureEntry[] entries = Array.Empty<TextureEntry>();
    }
}
