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
            if (assetPath.EndsWith("/CoastDistance.png", System.StringComparison.Ordinal))
            {
                imp.textureType = TextureImporterType.SingleChannel;
                var settings = new TextureImporterSettings();
                imp.ReadTextureSettings(settings);
                settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
                imp.SetTextureSettings(settings);
                imp.sRGBTexture = false;
                imp.mipmapEnabled = true;
                imp.wrapModeU = TextureWrapMode.Repeat;
                imp.wrapModeV = TextureWrapMode.Clamp;
                imp.filterMode = FilterMode.Trilinear;
                imp.maxTextureSize = 4096;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            imp.textureType = TextureImporterType.Default;
            bool relief = assetPath.EndsWith("/LandRelief.jpg", System.StringComparison.Ordinal);
            imp.mipmapEnabled = relief;
            if (relief) imp.filterMode = FilterMode.Trilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.alphaSource = TextureImporterAlphaSource.None;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.maxTextureSize = relief || assetPath.Contains("/Menu/") ? 2048 : 1024;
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
