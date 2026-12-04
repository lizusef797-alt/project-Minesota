using UnityEditor;

namespace Sputnik.Editor
{
    // Override the project's static-house defaults only for the second chapter's wildlife.
    public sealed class MillerAssetRules : AssetPostprocessor
    {
        public override int GetPostprocessOrder()=>800;
        void OnPreprocessModel()
        {
            if(assetPath!="Assets/SPUTNIK/Models/Stag/SPUTNIK_Stag.fbx")return;
            var model=(ModelImporter)assetImporter;
            model.animationType=ModelImporterAnimationType.Generic;
            model.importAnimation=true;
        }
        void OnPreprocessTexture()
        {
            bool forest=assetPath.StartsWith("Assets/SPUTNIK/Models/PineBend/");
            bool deer=assetPath.StartsWith("Assets/SPUTNIK/Models/Stag/");
            if(!forest&&!deer)return;
            var texture=(TextureImporter)assetImporter;
            if(deer&&assetPath.EndsWith("-normal.png"))texture.textureType=TextureImporterType.NormalMap;
            var android=texture.GetPlatformTextureSettings("Android");
            android.overridden=true;
            android.maxTextureSize=assetPath.EndsWith("tex_fc568eaa.jpg")?2048:1024;
            android.format=TextureImporterFormat.ASTC_6x6;
            texture.SetPlatformTextureSettings(android);
        }
    }
}
