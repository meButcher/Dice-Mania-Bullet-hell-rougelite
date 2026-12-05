using UnityEditor;

namespace DiceMania.EditorTools
{
    /// <summary>
    /// Import settings for the codex clips (Resources/CodexClips, recorded by the CodexClipRecorder test): plain textures,
    /// no mipmaps, crunched so the web download stays small, loaded only while the codex shows them.
    /// </summary>
    public class CodexClipImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace("\\", "/").Contains("/Resources/CodexClips/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.mipmapEnabled = false;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            ti.filterMode = UnityEngine.FilterMode.Bilinear;
            ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.crunchedCompression = true;
            ti.compressionQuality = 60;
            ti.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
