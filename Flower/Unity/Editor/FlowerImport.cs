using UnityEditor;
using UnityEngine;

// Настройки атласа импостеров: без них цветы вдали «тают» и получают кайму.
public class FlowerImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/Flowers/")) return;
        var texture = (TextureImporter)assetImporter;
        texture.alphaIsTransparency = true;
        texture.mipMapsPreserveCoverage = true;
        texture.alphaTestReferenceValue = 0.35f;
        texture.wrapMode = TextureWrapMode.Clamp;
    }
}
