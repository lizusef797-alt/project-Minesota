using UnityEditor;
using UnityEngine;

// Import rules for assets exported from Blender (SPUTNIK_S01_House). Target platform: Android.
public class SputnikImportRules : AssetPostprocessor
{
    const string Root = "Assets/SPUTNIK/";

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Root)) return;
        var m = (ModelImporter)assetImporter;
        m.bakeAxisConversion = true;
        m.useFileScale = true;
        m.globalScale = 1f;
        m.importCameras = false;
        m.importLights = false;
        m.importVisibility = false;
        m.importAnimation = false;
        m.importBlendShapes = false;
        m.animationType = ModelImporterAnimationType.None;
        m.addCollider = false;
        m.isReadable = false;
        m.sortHierarchyByName = false;
        m.importNormals = ModelImporterNormals.Import;
        m.importTangents = ModelImporterTangents.CalculateMikk;
        m.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        m.materialLocation = ModelImporterMaterialLocation.InPrefab;
        m.meshOptimizationFlags = MeshOptimizationFlags.Everything;
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Root + "Textures/")) return;
        var t = (TextureImporter)assetImporter;
        string n = System.IO.Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
        bool normal = n.Contains("_nor_gl") || n.EndsWith("_normal");
        bool data = n.Contains("rough") || n.Contains("_metal") || n.Contains("_arm") || n.Contains("_spec") || n.EndsWith("_ms");
        if (normal) t.textureType = TextureImporterType.NormalMap;
        t.sRGBTexture = !(normal || data);
        t.mipmapEnabled = true;
        t.maxTextureSize = 2048;
        var a = t.GetPlatformTextureSettings("Android");
        a.overridden = true;
        a.maxTextureSize = data ? 512 : 1024;
        a.format = TextureImporterFormat.ASTC_6x6;
        a.compressionQuality = 50;
        t.SetPlatformTextureSettings(a);
    }
}
