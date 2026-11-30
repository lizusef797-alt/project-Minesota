using System.Collections.Generic;
using System.IO;
using Sputnik.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Builds URP Lit materials from Blender material data and remaps the FBX to them.
public static class SputnikMaterialBuilder
{
    const string DataPath = "Assets/SPUTNIK/Data/S01_materials.json";
    const string TexDir = "Assets/SPUTNIK/Textures/";
    const string PackedDir = "Assets/SPUTNIK/Textures/Packed/";
    const string MatDir = "Assets/SPUTNIK/Materials/";
    public const string ModelPath = "Assets/SPUTNIK/Models/SPUTNIK_S01_House.fbx";

    [MenuItem("SPUTNIK/Build Materials")]
    public static void Build()
    {
        var list = JsonUtility.FromJson<MaterialList>(File.ReadAllText(DataPath));
        Directory.CreateDirectory(PackedDir);
        Directory.CreateDirectory(MatDir);

        // 1. packed metallic(R)/smoothness(A) maps
        var packedNames = new Dictionary<string, string>();
        foreach (var m in list.materials)
        {
            if (string.IsNullOrEmpty(m.roughTex)) continue;
            string key = PackedName(m);
            if (packedNames.ContainsKey(key)) continue;
            string outPath = PackedDir + key + ".png";
            if (!File.Exists(outPath)) WritePacked(m, outPath);
            packedNames[key] = outPath;
        }
        AssetDatabase.Refresh();

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        int made = 0;
        var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        foreach (var m in list.materials)
        {
            string path = MatDir + Safe(m.name) + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); made++; }
            mat.shader = shader;
            Configure(mat, m);
            EditorUtility.SetDirty(mat);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
        }
        AssetDatabase.SaveAssets();
        importer.SaveAndReimport();
        Debug.Log($"[SPUTNIK] Materials: {list.materials.Length} total, {made} new, packed maps {packedNames.Count}");
    }

    static string PackedName(MaterialRecord m) =>
        Path.GetFileNameWithoutExtension(m.roughTex) + (string.IsNullOrEmpty(m.metalTex) ? "" : "_m") + "_MS";

    static string Safe(string n)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
        return n.Replace('|', '_');
    }

    static Texture2D Tex(string file) => string.IsNullOrEmpty(file) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + file);

    static int Chan(string c) => c == "Red" || c == "R" ? 0 : c == "Green" || c == "G" ? 1 : c == "Blue" || c == "B" ? 2 : -1;

    static Texture2D Load(string file)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        t.LoadImage(File.ReadAllBytes(TexDir + file));
        return t;
    }

    static float Get(Color c, int ch) => ch == 0 ? c.r : ch == 1 ? c.g : ch == 2 ? c.b : c.grayscale;

    static void WritePacked(MaterialRecord m, string outPath)
    {
        var rough = Load(m.roughTex);
        var metal = string.IsNullOrEmpty(m.metalTex) ? null : (m.metalTex == m.roughTex ? rough : Load(m.metalTex));
        int size = Mathf.Min(512, rough.width);
        var o = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        int rc = Chan(m.roughChan), mc = Chan(m.metalChan);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                float r = Get(rough.GetPixelBilinear(u, v), rc);
                float me = metal ? Get(metal.GetPixelBilinear(u, v), mc) : m.metallic;
                px[y * size + x] = new Color(me, 0, 0, 1f - r);
            }
        o.SetPixels(px);
        File.WriteAllBytes(outPath, o.EncodeToPNG());
        Object.DestroyImmediate(o); Object.DestroyImmediate(rough);
        if (metal && metal != rough) Object.DestroyImmediate(metal);
    }

    static Color Lin(float[] c, float a = 1f) =>
        c == null || c.Length < 3 ? Color.white : new Color(c[0], c[1], c[2], a).gamma;

    static void Configure(Material mat, MaterialRecord m)
    {
        foreach (var k in mat.shaderKeywords) mat.DisableKeyword(k);
        var baseTex = Tex(m.baseTex);
        mat.SetTexture("_BaseMap", baseTex);
        Color bc = baseTex ? Color.white : Lin(m.baseColor);

        bool glass = m.name.ToLowerInvariant().Contains("glass") || m.alpha < 0.99f || m.transmission > 0.5f;
        float alpha = m.alpha < 0.99f ? m.alpha : (glass ? 0.22f : 1f);
        bc.a = alpha;
        mat.SetColor("_BaseColor", bc);

        var nrm = Tex(m.normalTex);
        mat.SetTexture("_BumpMap", nrm);
        if (nrm) mat.EnableKeyword("_NORMALMAP");
        mat.SetFloat("_BumpScale", 1f);

        Texture2D ms = string.IsNullOrEmpty(m.roughTex) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(PackedDir + PackedName(m) + ".png");
        mat.SetTexture("_MetallicGlossMap", ms);
        if (ms) { mat.EnableKeyword("_METALLICSPECGLOSSMAP"); mat.SetFloat("_Smoothness", 1f); mat.SetFloat("_Metallic", 1f); }
        else { mat.SetFloat("_Smoothness", 1f - Mathf.Clamp01(m.roughness)); mat.SetFloat("_Metallic", Mathf.Clamp01(m.metallic)); }
        mat.SetFloat("_SmoothnessTextureChannel", 0f);

        bool emissive = m.emissionStrength > 0.001f && (m.emission != null && (m.emission[0] + m.emission[1] + m.emission[2]) > 0.001f || !string.IsNullOrEmpty(m.emissionTex));
        if (emissive)
        {
            var et = Tex(m.emissionTex);
            float s = Mathf.Min(m.emissionStrength, 4f);
            var ec = m.emission != null ? new Color(m.emission[0] * s, m.emission[1] * s, m.emission[2] * s) : Color.white * s;
            mat.SetColor("_EmissionColor", ec);
            mat.SetTexture("_EmissionMap", et);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        }
        else
        {
            mat.SetColor("_EmissionColor", Color.black);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        bool twoSided = m.name.Contains("Leaf") || m.name.Contains("leaves") || m.name.Contains("Linen");
        mat.SetFloat("_Cull", twoSided ? (float)CullMode.Off : (float)CullMode.Back);

        if (glass)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }
        else
        {
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetOverrideTag("RenderType", "Opaque");
            mat.renderQueue = -1;
        }
        mat.enableInstancing = true;
    }
}
