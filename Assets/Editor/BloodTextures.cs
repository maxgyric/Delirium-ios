// The blood's textures (Resources/Blood) are data, not colours: linear, their alpha as it is.
using UnityEditor;
using UnityEngine;

class BloodTextures : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("Resources/Blood/")) return;
        var t = (TextureImporter)assetImporter;
        t.sRGBTexture = false;
        t.alphaIsTransparency = false;
        t.mipmapEnabled = true;
        t.maxTextureSize = 2048;
        t.anisoLevel = 4;
        t.filterMode = FilterMode.Trilinear;
        t.wrapMode = assetPath.Contains("Noise") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        t.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}
