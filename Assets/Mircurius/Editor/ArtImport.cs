using UnityEditor;
using UnityEngine;

namespace Mircurius.EditorTools
{
    /// <summary>
    /// Настройки импорта иллюстраций и музыки: картинки без mip-карт и со сжатием,
    /// музыка — потоком из файла (Vorbis), чтобы не занимать память целиком.
    /// </summary>
    public sealed class ArtImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/Art/")) return;
            var imp = (TextureImporter)assetImporter;
            imp.textureType = TextureImporterType.Default;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.alphaSource = TextureImporterAlphaSource.None;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.maxTextureSize = assetPath.Contains("/Menu/") ? 2048 : 1024;
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.sRGBTexture = true;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.Contains("/Resources/Audio/Music/")) return;
            var imp = (AudioImporter)assetImporter;
            var s = imp.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.45f;
            imp.defaultSampleSettings = s;
            imp.loadInBackground = true;
        }
    }
}
