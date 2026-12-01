using UnityEditor;
using UnityEngine;

namespace Shift.Integration
{
    // Preserve the supplied text edges, alpha and dimensions in the overlay images.
    public sealed class ShiftPresentationImports : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith("Assets/Shift/Resources/Presentation/UI/"))return;
            var texture=(TextureImporter)assetImporter;
            texture.textureType=TextureImporterType.Default;
            texture.alphaSource=TextureImporterAlphaSource.FromInput;
            texture.alphaIsTransparency=true;
            texture.mipmapEnabled=false;
            texture.maxTextureSize=4096;
            texture.textureCompression=TextureImporterCompression.Uncompressed;
        }
        void OnPreprocessAudio()
        {
            bool music=assetPath.StartsWith("Assets/Shift/Resources/Presentation/Music/");
            if(!music&&!assetPath.StartsWith("Assets/Shift/Resources/Presentation/Voice/"))return;
            var audio=(AudioImporter)assetImporter;
            audio.loadInBackground=false;
            var settings=audio.defaultSampleSettings;
            settings.preloadAudioData=true;
            settings.loadType=music?AudioClipLoadType.Streaming:AudioClipLoadType.DecompressOnLoad;
            audio.defaultSampleSettings=settings;
        }
    }
}
