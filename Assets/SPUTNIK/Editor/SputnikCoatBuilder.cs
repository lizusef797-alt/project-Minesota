using System.Collections.Generic;
using Sputnik;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Splits the coat hanging on the hall peg rail (Moss + Leather sub-meshes of "Peg rail" from SPUTNIK_S01_House.fbx)
// into its own object Coat_Black: black wool, a trigger for "Надеть пальто" (HouseDeparture.Spot.Coat).
// The rail keeps the other sub-meshes. Meshes and materials are saved as assets; safe to re-run
// (SputnikSceneBuilder calls it after the car).
public static class SputnikCoatBuilder
{
    const string MeshDir = "Assets/SPUTNIK/Meshes";
    const string MatDir = "Assets/SPUTNIK/Materials/";
    static readonly HashSet<string> CoatMats = new HashSet<string> { "Moss", "Leather" };

    [MenuItem("SPUTNIK/Build Coat")]
    static void Menu() { Debug.Log("[SPUTNIK] " + Build()); }

    public static string Build()
    {
        var rail = GameObject.Find("Peg rail");
        if (!rail) return "coat: Peg rail not found";
        var mf = rail.GetComponent<MeshFilter>();
        var mr = rail.GetComponent<MeshRenderer>();
        var old = GameObject.Find("Coat_Black");
        if (mf.sharedMesh.name == "PegRail_NoCoat" && old) { Wire(old); return "coat: already split, re-wired"; }
        if (old) Object.DestroyImmediate(old);

        var src = mf.sharedMesh;
        var mats = mr.sharedMaterials;
        var keep = new List<int>(); var coat = new List<int>();
        for (int s = 0; s < src.subMeshCount; s++)
        {
            string n = s < mats.Length && mats[s] ? mats[s].name : "";
            if (CoatMats.Contains(n)) coat.Add(s); else keep.Add(s);
        }
        if (coat.Count == 0) return "coat: no Moss/Leather sub-mesh on Peg rail";

        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/SPUTNIK", "Meshes");
        var railMesh = Save(Extract(src, keep, "PegRail_NoCoat"));
        var coatMesh = Save(Extract(src, coat, "Coat_Black"));

        var railMats = new List<Material>(); foreach (var s in keep) railMats.Add(mats[s]);
        var coatMats = new List<Material>();
        foreach (var s in coat)
            coatMats.Add(mats[s].name == "Moss" ? Mat("Coat_Black", mats[s], new Color(0.012f, 0.012f, 0.013f), 0.1f)
                                              : Mat("Coat_Black_Placket", mats[s], new Color(0.03f, 0.03f, 0.032f), 0.22f));

        mf.sharedMesh = railMesh;
        mr.sharedMaterials = railMats.ToArray();
        var mc = rail.GetComponent<MeshCollider>(); if (mc) mc.sharedMesh = railMesh;

        var go = new GameObject("Coat_Black");
        go.transform.SetParent(rail.transform.parent, false);
        go.transform.localPosition = rail.transform.localPosition;
        go.transform.localRotation = rail.transform.localRotation;
        go.transform.localScale = rail.transform.localScale;
        go.AddComponent<MeshFilter>().sharedMesh = coatMesh;
        var cr = go.AddComponent<MeshRenderer>();
        cr.sharedMaterials = coatMats.ToArray();
        cr.shadowCastingMode = ShadowCastingMode.On;
        var bc = go.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.center = coatMesh.bounds.center;
        bc.size = coatMesh.bounds.size + new Vector3(0.04f, 0.04f, 0.04f);
        Wire(go);
        EditorSceneManager.MarkSceneDirty(rail.scene);
        var b = cr.bounds;
        return "coat: split " + coat.Count + " sub-meshes (" + coatMesh.vertexCount + " verts), rail keeps " + keep.Count
             + "; coat bounds " + b.min.ToString("F2") + ".." + b.max.ToString("F2");
    }

    static void Wire(GameObject coat)
    {
        var dep = Object.FindFirstObjectByType<HouseDeparture>();
        if (!dep) return;
        dep.coat = coat.transform;
        EditorUtility.SetDirty(dep);
    }

    static Mesh Extract(Mesh src, List<int> subs, string name)
    {
        var v = src.vertices; var nrm = src.normals; var uv = src.uv; var tan = src.tangents;
        var map = new Dictionary<int, int>();
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var nt = new List<Vector4>();
        var tris = new List<int[]>();
        foreach (var s in subs)
        {
            var t = src.GetTriangles(s);
            var o = new int[t.Length];
            for (int i = 0; i < t.Length; i++)
            {
                int k;
                if (!map.TryGetValue(t[i], out k))
                {
                    k = nv.Count; map[t[i]] = k;
                    nv.Add(v[t[i]]);
                    if (nrm.Length == v.Length) nn.Add(nrm[t[i]]);
                    if (uv.Length == v.Length) nu.Add(uv[t[i]]);
                    if (tan.Length == v.Length) nt.Add(tan[t[i]]);
                }
                o[i] = k;
            }
            tris.Add(o);
        }
        var m = new Mesh { name = name };
        m.indexFormat = nv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        m.SetVertices(nv);
        if (nn.Count == nv.Count) m.SetNormals(nn);
        if (nu.Count == nv.Count) m.SetUVs(0, nu);
        if (nt.Count == nv.Count) m.SetTangents(nt);
        m.subMeshCount = tris.Count;
        for (int i = 0; i < tris.Count; i++) m.SetTriangles(tris[i], i);
        m.RecalculateBounds();
        return m;
    }

    static Mesh Save(Mesh m)
    {
        string path = MeshDir + "/" + m.name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    static Material Mat(string name, Material from, Color c, float smooth)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(from) { name = name }; AssetDatabase.CreateAsset(m, path); }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
        // no sky reflections: they tinted the near-black wool green-grey under the hall light
        if (m.HasProperty("_EnvironmentReflections")) { m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
        EditorUtility.SetDirty(m);
        return m;
    }
}
