// The blood's and the dust's textures (Resources/Blood, Resources/Fx) are data, not colours: linear, their alpha as it is.
using UnityEditor;
using UnityEngine;

class BloodTextures : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("Resources/Blood/") && !assetPath.Contains("Resources/Fx/")) return;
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
