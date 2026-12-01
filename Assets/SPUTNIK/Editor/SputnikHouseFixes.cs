using System;
using System.Collections.Generic;
using Sputnik;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Small fixes on top of SPUTNIK_S01_House.fbx (safe to re-run; SputnikSceneBuilder calls it after the coat):
//  - the empty "Desk mug" by the PC is hidden: the only mug in the house is the kitchen one;
//  - the sink: the top of the cabinets under it (Sage) ran straight through the steel basin and looked like
//    standing water. It gets a hole the size of the worktop cut-out, a steel flange closes the corners between
//    the oval basin and the square frame;
//  - water for the kitchen (KitchenSnack): a disc in the basin and a stream from the tap, hidden until washing.
public static class SputnikHouseFixes
{
    const string MeshDir = "Assets/SPUTNIK/Meshes";
    const string WaterMatPath = "Assets/SPUTNIK/Materials/Kitchen_Water.mat";
    const string StreamMeshPath = "Assets/SPUTNIK/Models/Generated/Kitchen_CoffeeStream.asset";
    const string CutName = "BuiltInCabinetry_SinkCut";

    // sink geometry (world, metres), measured on the Work surface mesh
    static readonly Vector2 HoleMin = new Vector2(0.37f, 3.31f), HoleMax = new Vector2(1.10f, 3.80f);   // worktop cut-out (x, z)
    static readonly Vector2 BowlCenter = new Vector2(0.735f, 3.550f);
    static readonly Vector2 BowlRim = new Vector2(0.326f, 0.206f);   // oval basin half-axes at the flange height
    const float FlangeY = 0.851f, CabTopMin = 0.825f, CabTopMax = 0.840f;

    [MenuItem("SPUTNIK/Apply House Fixes")]
    static void Menu() { Debug.Log("[SPUTNIK] " + Build()); }

    public static string Build()
    {
        var log = new List<string>();
        log.Add(HideDeskMug());
        log.Add(CutSink());
        log.Add(Water());
        var any = GameObject.Find("Work surface");
        if (any) EditorSceneManager.MarkSceneDirty(any.scene);
        return "house fixes: " + string.Join("; ", log.ToArray());
    }

    static string HideDeskMug()
    {
        var m = GameObject.Find("Desk mug");
        if (!m) return "desk mug already hidden";
        m.SetActive(false);
        return "desk mug hidden";
    }

    // ---------- sink ----------
    static string CutSink()
    {
        var cab = GameObject.Find("Built in cabinetry");
        var ws = GameObject.Find("Work surface");
        if (!cab || !ws) return "sink: cabinetry / work surface not found";
        var mf = cab.GetComponent<MeshFilter>();
        string res;
        if (mf.sharedMesh.name == CutName) res = "sink: cabinet top already cut";
        else
        {
            int removed, added;
            var cut = CutHole(mf.sharedMesh, cab.transform, 0, out removed, out added);
            if (removed == 0) return "sink: no cabinet top faces under the basin";
            cut = Save(cut);
            mf.sharedMesh = cut;
            var mc = cab.GetComponent<MeshCollider>(); if (mc) mc.sharedMesh = cut;
            res = "sink: cabinet top cut (" + removed + " tris replaced by " + added + ")";
        }

        var old = GameObject.Find("Sink flange");
        if (old) UnityEngine.Object.DestroyImmediate(old);
        var go = new GameObject("Sink flange");
        go.transform.SetParent(ws.transform.parent, false);
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        go.isStatic = true;
        var flange = Save(Flange(go.transform));
        go.AddComponent<MeshFilter>().sharedMesh = flange;
        var r = go.AddComponent<MeshRenderer>();
        var wsMats = ws.GetComponent<MeshRenderer>().sharedMaterials;
        Material steel = null;
        foreach (var m in wsMats) if (m && m.name == "Steel") steel = m;
        r.sharedMaterial = steel ? steel : wsMats[0];
        r.shadowCastingMode = ShadowCastingMode.Off;
        return res + ", flange " + flange.vertexCount + " verts";
    }

    struct CV { public Vector3 w; public Vector3 b; }

    // Removes the part of the cabinet tops (all three corners at the top height) inside the worktop cut-out.
    static Mesh CutHole(Mesh src, Transform tf, int sub, out int removed, out int added)
    {
        var v = new List<Vector3>(src.vertices); var n = new List<Vector3>(src.normals);
        var uv = new List<Vector2>(src.uv); var uv2 = new List<Vector2>(src.uv2); var tan = new List<Vector4>(src.tangents);
        int vc = v.Count;
        bool hasN = n.Count == vc, hasUv = uv.Count == vc, hasUv2 = uv2.Count == vc, hasT = tan.Count == vc;
        var subs = new List<int[]>();
        for (int s = 0; s < src.subMeshCount; s++) subs.Add(src.GetTriangles(s));
        var outTris = new List<int>();
        var t = subs[sub];
        removed = 0; added = 0;
        for (int i = 0; i < t.Length; i += 3)
        {
            int i0 = t[i], i1 = t[i + 1], i2 = t[i + 2];
            Vector3 a = tf.TransformPoint(v[i0]), b = tf.TransformPoint(v[i1]), c = tf.TransformPoint(v[i2]);
            bool top = InY(a) && InY(b) && InY(c);
            float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            bool overlap = maxX > HoleMin.x && minX < HoleMax.x && maxZ > HoleMin.y && minZ < HoleMax.y;
            if (!top || !overlap) { outTris.Add(i0); outTris.Add(i1); outTris.Add(i2); continue; }
            removed++;
            var poly = new List<CV> { new CV { w = a, b = new Vector3(1, 0, 0) }, new CV { w = b, b = new Vector3(0, 1, 0) }, new CV { w = c, b = new Vector3(0, 0, 1) } };
            var pieces = new List<List<CV>>();
            pieces.Add(Clip(poly, p => HoleMin.x - p.x));
            pieces.Add(Clip(poly, p => p.x - HoleMax.x));
            var mid = Clip(Clip(poly, p => p.x - HoleMin.x), p => HoleMax.x - p.x);
            pieces.Add(Clip(mid, p => HoleMin.y - p.z));
            pieces.Add(Clip(mid, p => p.z - HoleMax.y));
            foreach (var pc in pieces)
            {
                if (pc.Count < 3) continue;
                int baseIdx = v.Count;
                foreach (var q in pc)
                {
                    v.Add(v[i0] * q.b.x + v[i1] * q.b.y + v[i2] * q.b.z);
                    if (hasN) n.Add((n[i0] * q.b.x + n[i1] * q.b.y + n[i2] * q.b.z).normalized);
                    if (hasUv) uv.Add(uv[i0] * q.b.x + uv[i1] * q.b.y + uv[i2] * q.b.z);
                    if (hasUv2) uv2.Add(uv2[i0] * q.b.x + uv2[i1] * q.b.y + uv2[i2] * q.b.z);
                    if (hasT) tan.Add(tan[i0] * q.b.x + tan[i1] * q.b.y + tan[i2] * q.b.z);
                }
                for (int k = 1; k + 1 < pc.Count; k++)
                {
                    var area = Vector3.Cross(pc[k].w - pc[0].w, pc[k + 1].w - pc[0].w).magnitude;
                    if (area < 1e-9f) continue;
                    outTris.Add(baseIdx); outTris.Add(baseIdx + k); outTris.Add(baseIdx + k + 1); added++;
                }
            }
        }
        subs[sub] = outTris.ToArray();
        var m = new Mesh { name = CutName };
        m.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        m.SetVertices(v);
        if (hasN) m.SetNormals(n);
        if (hasUv) m.SetUVs(0, uv);
        if (hasUv2) m.SetUVs(1, uv2);
        if (hasT) m.SetTangents(tan);
        m.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) m.SetTriangles(subs[s], s);
        m.RecalculateBounds();
        return m;
    }

    static bool InY(Vector3 p) { return p.y >= CabTopMin && p.y <= CabTopMax; }

    // Sutherland-Hodgman against one half-plane (keeps f >= 0); barycentrics ride along for the attributes.
    static List<CV> Clip(List<CV> poly, Func<Vector3, float> f)
    {
        var res = new List<CV>();
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count];
            float fa = f(a.w), fb = f(b.w);
            if (fa >= 0f) res.Add(a);
            if ((fa >= 0f) != (fb >= 0f))
            {
                float k = fa / (fa - fb);
                res.Add(new CV { w = Vector3.Lerp(a.w, b.w, k), b = Vector3.Lerp(a.b, b.b, k) });
            }
        }
        return res;
    }

    // Steel ring between the oval basin rim and the square worktop cut-out.
    static Mesh Flange(Transform space)
    {
        Vector2 rc = (HoleMin + HoleMax) * 0.5f, rh = (HoleMax - HoleMin) * 0.5f;
        var angles = new List<float>();
        const int N = 72;
        for (int i = 0; i < N; i++) angles.Add(i * Mathf.PI * 2f / N);
        float cAng = Mathf.Atan2(rh.y / BowlRim.y, rh.x / BowlRim.x);   // rectangle corners, in ellipse parameter space
        foreach (var c in new[] { cAng, Mathf.PI - cAng, Mathf.PI + cAng, Mathf.PI * 2f - cAng }) angles.Add(c);
        angles.Sort();
        var v = new List<Vector3>(); var uv = new List<Vector2>();
        foreach (var th in angles)
        {
            var inner = BowlCenter + new Vector2(BowlRim.x * Mathf.Cos(th), BowlRim.y * Mathf.Sin(th));
            var d = new Vector2(BowlRim.x * Mathf.Cos(th), BowlRim.y * Mathf.Sin(th));
            float s = 1f / Mathf.Max(Mathf.Abs(d.x) / rh.x, Mathf.Abs(d.y) / rh.y);
            var outer = rc + d * s;
            v.Add(space.InverseTransformPoint(new Vector3(inner.x, FlangeY, inner.y)));
            v.Add(space.InverseTransformPoint(new Vector3(outer.x, FlangeY, outer.y)));
            uv.Add(inner * 4f); uv.Add(outer * 4f);
        }
        var tris = new List<int>();
        int cnt = angles.Count;
        for (int i = 0; i < cnt; i++)
        {
            int a = i * 2, b = a + 1, c = ((i + 1) % cnt) * 2, d = c + 1;
            AddUp(tris, v, space, a, b, c);
            AddUp(tris, v, space, c, b, d);
        }
        var m = new Mesh { name = "Sink_Flange" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        return m;
    }

    // keeps every triangle facing up (+Y) in world space
    static void AddUp(List<int> tris, List<Vector3> v, Transform space, int a, int b, int c)
    {
        var n = Vector3.Cross(space.TransformPoint(v[b]) - space.TransformPoint(v[a]), space.TransformPoint(v[c]) - space.TransformPoint(v[a]));
        if (n.sqrMagnitude < 1e-12f) return;
        if (n.y >= 0f) { tris.Add(a); tris.Add(b); tris.Add(c); }
        else { tris.Add(a); tris.Add(c); tris.Add(b); }
    }

    // ---------- water ----------
    static string Water()
    {
        var k = UnityEngine.Object.FindFirstObjectByType<KitchenSnack>();
        if (!k) return "water: no KitchenSnack";
        var mat = WaterMat();
        foreach (var nm in new[] { "Sink_Water", "Tap_Stream" })
        {
            foreach (Transform c in k.transform) if (c.name == nm) { UnityEngine.Object.DestroyImmediate(c.gameObject); break; }
        }

        var w = new GameObject("Sink_Water");
        w.transform.SetParent(k.transform, false);
        w.transform.position = new Vector3(BowlCenter.x, 0.733f, BowlCenter.y);
        w.AddComponent<MeshFilter>().sharedMesh = Save(Disc());
        var wr = w.AddComponent<MeshRenderer>(); wr.sharedMaterial = mat; wr.shadowCastingMode = ShadowCastingMode.Off;
        w.SetActive(false);

        var s = new GameObject("Tap_Stream");
        s.transform.SetParent(k.transform, false);
        s.transform.position = k.tapTip;
        var sm = AssetDatabase.LoadAssetAtPath<Mesh>(StreamMeshPath);
        s.AddComponent<MeshFilter>().sharedMesh = sm;
        var sr = s.AddComponent<MeshRenderer>(); sr.sharedMaterial = mat; sr.shadowCastingMode = ShadowCastingMode.Off;
        s.SetActive(false);

        k.sinkWater = w.transform; k.tapStream = s.transform;
        EditorUtility.SetDirty(k);
        return "water: basin disc + tap stream wired" + (sm ? "" : " (stream mesh missing!)");
    }

    static Mesh Disc()
    {
        const int N = 48;
        var v = new List<Vector3> { Vector3.zero }; var uv = new List<Vector2> { new Vector2(0.5f, 0.5f) };
        for (int i = 0; i < N; i++)
        {
            float a = i * Mathf.PI * 2f / N;
            v.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
            uv.Add(new Vector2(0.5f + 0.5f * Mathf.Cos(a), 0.5f + 0.5f * Mathf.Sin(a)));
        }
        var t = new List<int>();
        for (int i = 0; i < N; i++) { t.Add(0); t.Add(1 + (i + 1) % N); t.Add(1 + i); }   // clockwise seen from above
        var m = new Mesh { name = "Sink_Water" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    static Material WaterMat()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(WaterMatPath);
        if (!m)
        {
            var glass = AssetDatabase.LoadAssetAtPath<Material>("Assets/SPUTNIK/Materials/WindowGlass.mat");
            m = new Material(glass) { name = "Kitchen_Water" };
            AssetDatabase.CreateAsset(m, WaterMatPath);
        }
        var c = new Color(0.55f, 0.66f, 0.72f, 0.5f);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.95f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Mesh Save(Mesh m)
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/SPUTNIK", "Meshes");
        string path = MeshDir + "/" + m.name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }
}
