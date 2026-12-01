using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Sputnik;

// Stage 2 · kitchen snack. The Blender file has no kettle, tea bags, mug, sandwiches, plate or wrapper,
// so simple low-poly props are generated here with the project's materials. Meshes are saved as assets
// (updated in place on rebuild, never deleted). Coordinates are Unity world space of S01_House.
public static class SputnikKitchenBuilder
{
    const string MeshDir = "Assets/SPUTNIK/Models/Generated";
    const string MatDir = "Assets/SPUTNIK/Materials/";

    // ---------------- mesh helper ----------------
    class MB
    {
        public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<int>[] S;
        public MB(int subs) { S = new List<int>[subs]; for (int i = 0; i < subs; i++) S[i] = new List<int>(); }

        public int Vert(Vector3 p, Vector3 n) { V.Add(p); N.Add(n.normalized); UV.Add(new Vector2(p.x + p.z, p.y) * 4f); return V.Count - 1; }

        // Winding is chosen so the face points along its vertex normals (Unity: front = cross(b-a, c-a)).
        public void Tri(int s, int a, int b, int c)
        {
            Vector3 want = N[a] + N[b] + N[c];
            Vector3 got = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
            if (Vector3.Dot(got, want) < 0f) { S[s].Add(a); S[s].Add(c); S[s].Add(b); }
            else { S[s].Add(a); S[s].Add(b); S[s].Add(c); }
        }

        public void Poly(int s, Vector3 n, params Vector3[] p)
        {
            int b = V.Count;
            foreach (var q in p) Vert(q, n);
            for (int i = 1; i + 1 < p.Length; i++) Tri(s, b, b + i, b + i + 1);
        }

        public void Box(int s, Vector3 c, Vector3 size, Quaternion r)
        {
            Vector3 h = size * 0.5f;
            Vector3[] ax = { r * Vector3.right, r * Vector3.up, r * Vector3.forward };
            for (int a = 0; a < 3; a++)
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    Vector3 nrm = ax[a] * sg, u = ax[(a + 1) % 3], w = ax[(a + 2) % 3];
                    float hu = h[(a + 1) % 3], hw = h[(a + 2) % 3];
                    Vector3 fc = c + nrm * h[a];
                    Poly(s, nrm, fc - u * hu - w * hw, fc + u * hu - w * hw, fc + u * hu + w * hw, fc - u * hu + w * hw);
                }
        }
        public void Box(int s, Vector3 c, Vector3 size) { Box(s, c, size, Quaternion.identity); }

        // Thin box from a to b.
        public void Seg(int s, Vector3 a, Vector3 b, float t)
        {
            Vector3 d = b - a;
            Box(s, (a + b) * 0.5f, new Vector3(t, d.magnitude, t), Quaternion.FromToRotation(Vector3.up, d));
        }

        // Extruded polygon (xz outline, convex) between y0 and y1.
        public void Prism(int s, Vector2[] o, float y0, float y1, float scale)
        {
            Vector2 c = Vector2.zero; foreach (var p in o) c += p; c /= o.Length;
            var top = new Vector3[o.Length]; var bot = new Vector3[o.Length];
            for (int i = 0; i < o.Length; i++)
            {
                Vector2 p = c + (o[i] - c) * scale;
                top[i] = new Vector3(p.x, y1, p.y); bot[i] = new Vector3(p.x, y0, p.y);
            }
            Poly(s, Vector3.up, top);
            Poly(s, Vector3.down, bot);
            for (int i = 0; i < o.Length; i++)
            {
                int j = (i + 1) % o.Length;
                Vector3 mid = (top[i] + top[j]) * 0.5f; Vector3 n = mid - new Vector3(c.x, y1, c.y); n.y = 0f;
                Poly(s, n, bot[i], bot[j], top[j], top[i]);
            }
        }

        // Surface of revolution of an (r, y) profile; smooth around, hard between profile edges.
        public void Lathe(int s, Vector2[] prof, int seg, Vector3 off)
        {
            for (int i = 0; i + 1 < prof.Length; i++)
            {
                Vector2 d = prof[i + 1] - prof[i];
                if (d.sqrMagnitude < 1e-12f) continue;
                Vector2 n2 = new Vector2(d.y, -d.x).normalized;
                int b = V.Count;
                for (int j = 0; j <= seg; j++)
                {
                    float a = j * Mathf.PI * 2f / seg, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    Vector3 n = new Vector3(n2.x * ca, n2.y, n2.x * sa);
                    Vert(off + new Vector3(prof[i].x * ca, prof[i].y, prof[i].x * sa), n);
                    Vert(off + new Vector3(prof[i + 1].x * ca, prof[i + 1].y, prof[i + 1].x * sa), n);
                }
                for (int j = 0; j < seg; j++)
                {
                    int p0 = b + j * 2, p1 = p0 + 1, q0 = p0 + 2, q1 = p0 + 3;
                    if (prof[i].x > 1e-6f) Tri(s, p0, q0, q1);
                    if (prof[i + 1].x > 1e-6f) Tri(s, p0, q1, p1);
                    else if (prof[i].x <= 1e-6f) { }
                }
            }
        }

        // Round tube along a path lying in the XY plane.
        public void Tube(int s, Vector3[] path, float rad, int sides)
        {
            int b = V.Count;
            for (int i = 0; i < path.Length; i++)
            {
                Vector3 t = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 bn = Vector3.forward, nn = Vector3.Cross(t, bn).normalized;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    Vector3 n = nn * Mathf.Cos(a) + bn * Mathf.Sin(a);
                    Vert(path[i] + n * rad, n);
                }
            }
            int ring = sides + 1;
            for (int i = 0; i + 1 < path.Length; i++)
                for (int k = 0; k < sides; k++)
                {
                    int a0 = b + i * ring + k, a1 = a0 + 1, b0 = a0 + ring, b1 = b0 + 1;
                    Tri(s, a0, b0, b1); Tri(s, a0, b1, a1);
                }
        }

        public void Fill(Mesh m)
        {
            m.Clear();
            m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV);
            m.subMeshCount = S.Length;
            for (int i = 0; i < S.Length; i++) m.SetTriangles(S[i], i);
            m.RecalculateBounds();
        }
    }

    static Mesh Save(string name, MB mb)
    {
        string path = MeshDir + "/Kitchen_" + name + ".asset";
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (m != null) { mb.Fill(m); EditorUtility.SetDirty(m); return m; }
        m = new Mesh { name = "Kitchen_" + name };
        mb.Fill(m);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static GameObject Obj(string name, Transform parent, Vector3 pos, Quaternion rot, Mesh mesh, bool shadows, params Material[] mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        if (mesh != null)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
        }
        return go;
    }

    static GameObject Local(string name, Transform parent, Vector3 lpos, Quaternion lrot, Mesh mesh, params Material[] mats)
    {
        var go = Obj(name, parent, Vector3.zero, Quaternion.identity, mesh, false, mats);
        go.transform.localPosition = lpos; go.transform.localRotation = lrot;
        return go;
    }

    static KitchenSpot Spot(KitchenSnack k, GameObject go, KitchenSnack.Spot id, Vector3 center, Vector3 size)
    {
        var bc = go.AddComponent<BoxCollider>();
        bc.isTrigger = true; bc.center = center; bc.size = size;
        var s = go.AddComponent<KitchenSpot>();
        s.snack = k; s.id = id; s.maxDistance = 2.0f;
        return s;
    }

    static Transform Anchor(Transform parent, string name, Vector3 pos, float yaw)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        return t;
    }

    static HingedOpenable Door(Dictionary<string, Transform> nodes, string name)
    {
        Transform t = null;
        if (nodes == null || !nodes.TryGetValue(name, out t) || t == null)
        {
            var go = GameObject.Find(name); if (go) t = go.transform;
        }
        return t ? t.GetComponent<HingedOpenable>() : null;
    }

    public static string Build(Dictionary<string, Transform> nodes, PlayerController pc)
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/SPUTNIK/Models", "Generated");
        Material M(string n)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + n + ".mat");
            if (m == null) Debug.LogWarning("[SPUTNIK] kitchen: material missing " + n);
            return m;
        }
        var porcelain = M("Porcelain"); var steel = M("Steel"); var ink = M("Ink"); var ivory = M("Ivory");
        var ochre = M("Ochre"); var rust = M("Rust"); var moss = M("Moss"); var paper = M("Paper");
        var coffee = M("Coffee"); var sage = M("Sage"); var chalk = M("Chalk"); var lamp = M("Ice blue status");

        var old = GameObject.Find("S01_Kitchen");
        if (old) Object.DestroyImmediate(old);
        var root = new GameObject("S01_Kitchen");
        var k = root.AddComponent<KitchenSnack>();
        k.player = pc;
        k.fridgeDoor = Door(nodes, "Fridge_Door");
        k.microwaveDoor = Door(nodes, "Microwave_Door");
        k.teaMat = rust; k.coffeeMat = coffee; k.lampOff = ink; k.lampOn = lamp;
        var R = root.transform;
        const float counter = 0.901f, table = 0.756f;   // measured: granite 0.900, dining oak 0.755

        // ---------- meshes ----------
        var mb = new MB(2);
        mb.Lathe(0, new[] { new Vector2(0f, 0f), new Vector2(0.036f, 0f), new Vector2(0.04f, 0.005f), new Vector2(0.04f, 0.095f) }, 18, Vector3.zero);
        mb.Lathe(1, new[] { new Vector2(0.04f, 0.095f), new Vector2(0.035f, 0.095f), new Vector2(0.035f, 0.012f), new Vector2(0f, 0.012f) }, 18, Vector3.zero);
        var arc = new Vector3[9];
        for (int i = 0; i < arc.Length; i++) { float a = Mathf.Lerp(-80f, 80f, i / 8f) * Mathf.Deg2Rad; arc[i] = new Vector3(0.038f + 0.026f * Mathf.Cos(a), 0.05f + 0.026f * Mathf.Sin(a), 0f); }
        mb.Tube(0, arc, 0.0055f, 6);
        var mugMesh = Save("Mug", mb);

        mb = new MB(1);
        mb.Lathe(0, new[] { new Vector2(0f, 0f), new Vector2(0.0345f, 0f), new Vector2(0.0345f, 0.003f), new Vector2(0f, 0.003f) }, 18, Vector3.zero);
        var liquidMesh = Save("MugLiquid", mb);

        mb = new MB(2);
        mb.Box(0, new Vector3(-0.006f, 0.045f, 0.004f), new Vector3(0.032f, 0.04f, 0.006f), Quaternion.Euler(0f, 20f, 12f));
        mb.Seg(0, new Vector3(-0.012f, 0.064f, 0f), new Vector3(-0.036f, 0.097f, 0f), 0.0015f);
        mb.Seg(0, new Vector3(-0.036f, 0.097f, 0f), new Vector3(-0.046f, 0.072f, 0f), 0.0015f);
        mb.Box(1, new Vector3(-0.047f, 0.06f, 0f), new Vector3(0.003f, 0.024f, 0.02f));
        var bagMesh = Save("TeaBag", mb);

        mb = new MB(2);
        mb.Box(0, new Vector3(0f, 0.055f, 0f), new Vector3(0.075f, 0.11f, 0.065f));
        mb.Box(1, new Vector3(0f, 0.062f, -0.0335f), new Vector3(0.056f, 0.042f, 0.002f));
        var teaBoxMesh = Save("TeaBox", mb);

        mb = new MB(2);
        mb.Lathe(0, new[] { new Vector2(0f, 0.012f), new Vector2(0.072f, 0.012f), new Vector2(0.08f, 0.03f), new Vector2(0.078f, 0.14f), new Vector2(0.06f, 0.168f), new Vector2(0.03f, 0.178f), new Vector2(0f, 0.18f) }, 20, Vector3.zero);
        mb.Seg(0, new Vector3(0.068f, 0.08f, 0f), new Vector3(0.125f, 0.15f, 0f), 0.02f);
        mb.Box(1, new Vector3(-0.098f, 0.10f, 0f), new Vector3(0.018f, 0.125f, 0.024f));
        mb.Box(1, new Vector3(-0.078f, 0.162f, 0f), new Vector3(0.05f, 0.016f, 0.024f));
        mb.Box(1, new Vector3(-0.088f, 0.045f, 0f), new Vector3(0.03f, 0.016f, 0.024f));
        mb.Lathe(1, new[] { new Vector2(0f, 0.178f), new Vector2(0.012f, 0.178f), new Vector2(0.012f, 0.19f), new Vector2(0f, 0.193f) }, 10, Vector3.zero);
        var kettleMesh = Save("Kettle", mb);

        mb = new MB(1);
        mb.Box(0, Vector3.zero, new Vector3(0.016f, 0.01f, 0.006f));
        var lampMesh = Save("KettleLamp", mb);

        mb = new MB(1);
        mb.Lathe(0, new[] { new Vector2(0f, 0f), new Vector2(0.088f, 0f), new Vector2(0.088f, 0.012f), new Vector2(0f, 0.012f) }, 20, Vector3.zero);
        var kettleBaseMesh = Save("KettleBase", mb);

        mb = new MB(1);
        mb.Box(0, new Vector3(0f, 0.03f, 0.065f), new Vector3(0.05f, 0.03f, 0.15f));
        mb.Box(0, new Vector3(0f, 0.012f, 0f), new Vector3(0.022f, 0.02f, 0.022f));
        var spoutMesh = Save("CoffeeSpout", mb);

        mb = new MB(1);
        mb.Lathe(0, new[] { new Vector2(0f, 0f), new Vector2(0.003f, 0f), new Vector2(0.003f, -1f), new Vector2(0f, -1f) }, 8, Vector3.zero);
        var streamMesh = Save("CoffeeStream", mb);

        mb = new MB(1);
        mb.Lathe(0, new[] { new Vector2(0f, 0f), new Vector2(0.064f, 0f), new Vector2(0.066f, 0.006f), new Vector2(0.105f, 0.018f), new Vector2(0.105f, 0.021f), new Vector2(0.098f, 0.021f), new Vector2(0.066f, 0.01f), new Vector2(0f, 0.01f) }, 28, Vector3.zero);
        var plateMesh = Save("Plate", mb);

        var half = new[] { new Vector2(-0.055f, -0.055f), new Vector2(-0.055f, 0.055f), new Vector2(0.055f, -0.055f) };
        mb = new MB(3);
        mb.Prism(0, half, 0f, 0.012f, 1f); mb.Prism(2, half, 0.012f, 0.015f, 1.07f); mb.Prism(1, half, 0.015f, 0.024f, 1.02f); mb.Prism(0, half, 0.024f, 0.036f, 1f);
        var turkeyHalf = Save("SandwichHalf_Turkey", mb);
        mb = new MB(2);
        mb.Prism(0, half, 0f, 0.012f, 1f); mb.Prism(1, half, 0.012f, 0.018f, 1.06f); mb.Prism(0, half, 0.018f, 0.030f, 1f);
        var cheeseHalf = Save("SandwichHalf_Cheese", mb);

        mb = new MB(2);
        mb.Box(0, new Vector3(0f, 0.021f, 0f), new Vector3(0.13f, 0.042f, 0.13f));
        mb.Box(1, new Vector3(0f, 0.0425f, 0f), new Vector3(0.06f, 0.002f, 0.035f));
        var wrapMesh = Save("Wrapper", mb);

        mb = new MB(1);
        {
            var rnd = new System.Random(11);
            const int lat = 4, lon = 7;
            var P = new Vector3[lat + 1, lon];
            for (int i = 0; i <= lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    float th = Mathf.PI * i / lat, ph = Mathf.PI * 2f * j / lon + (float)rnd.NextDouble() * 0.4f;
                    float r = 0.024f + 0.016f * (float)rnd.NextDouble();
                    P[i, j] = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph) * r, 0.022f + Mathf.Cos(th) * r * 0.6f, Mathf.Sin(th) * Mathf.Sin(ph) * r);
                }
            var cen = new Vector3(0f, 0.022f, 0f);
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int j2 = (j + 1) % lon;
                    Vector3 a = P[i, j], b = P[i, j2], c = P[i + 1, j2], d = P[i + 1, j];
                    Vector3 n1 = (a + b + c) / 3f - cen, n2 = (a + c + d) / 3f - cen;
                    mb.Poly(0, n1, a, b, c); mb.Poly(0, n2, a, c, d);
                }
        }
        var crumpleMesh = Save("WrapperCrumpled", mb);

        mb = new MB(1);
        {
            var rnd = new System.Random(5);
            for (int i = 0; i < 12; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f, r = 0.02f + 0.05f * (float)rnd.NextDouble(), s = 0.003f + 0.004f * (float)rnd.NextDouble();
                mb.Box(0, new Vector3(Mathf.Cos(a) * r, 0.0115f + s * 0.4f, Mathf.Sin(a) * r), new Vector3(s, s * 0.7f, s * 1.2f), Quaternion.Euler(0f, a * 57f, 0f));
            }
        }
        var crumbsMesh = Save("Crumbs", mb);

        // ---------- anchors ----------
        k.mugHome = Anchor(R, "A_MugHome", new Vector3(1.42f, counter, 3.29f), 60f);
        k.coffeeSpot = Anchor(R, "A_CoffeeSpot", new Vector3(1.75f, counter, 3.31f), 60f);
        k.teaSpot = Anchor(R, "A_TeaSpot", new Vector3(2.02f, counter, 3.32f), 60f);
        k.prepSpot = Anchor(R, "A_Prep", new Vector3(0.235f, counter, 3.48f), 0f);   // free granite between the cutting board and the sink
        k.wrapperSpot = Anchor(R, "A_Wrapper", new Vector3(0.24f, counter, 3.29f), 35f);    // right of the cutting board, left of the sink
        k.turntable = Anchor(R, "A_Turntable", new Vector3(-0.61f, 0.953f, 3.54f), 0f);    // turntable glass top 0.952
        k.tablePlate = Anchor(R, "A_TablePlate", new Vector3(0.00f, table, 1.72f), 0f);      // placemats/tiles occupy z 1.3-1.5
        k.tableMug = Anchor(R, "A_TableMug", new Vector3(0.24f, table, 1.74f), 60f);
        k.coffeeTip = Anchor(R, "A_CoffeeTip", new Vector3(1.75f, 1.102f, 3.31f), 0f);

        // ---------- props ----------
        var mug = Obj("Mug", R, k.mugHome.position, k.mugHome.rotation, mugMesh, false, sage, chalk);
        Spot(k, mug, KitchenSnack.Spot.Mug, new Vector3(0.01f, 0.05f, 0f), new Vector3(0.12f, 0.11f, 0.11f));
        k.mug = mug.transform;
        var liq = Local("Liquid", mug.transform, new Vector3(0f, 0.012f, 0f), Quaternion.identity, liquidMesh, coffee);
        k.mugLiquid = liq.transform; k.liquidRenderer = liq.GetComponent<Renderer>();
        k.teaBagInMug = Local("TeaBag", mug.transform, Vector3.zero, Quaternion.identity, bagMesh, paper, ochre);

        var teaBox = Obj("TeaBox", R, new Vector3(2.10f, counter, 3.44f), Quaternion.Euler(0f, -12f, 0f), teaBoxMesh, false, moss, ivory);
        Spot(k, teaBox, KitchenSnack.Spot.TeaBags, new Vector3(0f, 0.06f, 0f), new Vector3(0.1f, 0.13f, 0.09f));

        Obj("KettleBase", R, new Vector3(2.02f, counter, 3.60f), Quaternion.identity, kettleBaseMesh, false, ink);
        var kettle = Obj("Kettle", R, new Vector3(2.02f, counter, 3.60f), Quaternion.Euler(0f, 180f, 0f), kettleMesh, true, steel, ink);
        Spot(k, kettle, KitchenSnack.Spot.Kettle, new Vector3(0f, 0.1f, 0f), new Vector3(0.22f, 0.2f, 0.19f));
        k.kettle = kettle.transform;
        k.kettleLamp = Local("Lamp", kettle.transform, new Vector3(0f, 0.03f, 0.081f), Quaternion.identity, lampMesh, ink).GetComponent<Renderer>();

        Obj("CoffeeSpout", R, new Vector3(1.75f, 1.10f, 3.31f), Quaternion.identity, spoutMesh, false, ink);
        var stream = Obj("CoffeeStream", R, k.coffeeTip.position, Quaternion.identity, streamMesh, false, coffee);
        k.coffeeStream = stream.transform;
        var machine = new GameObject("Spot_CoffeeMachine"); machine.transform.SetParent(R, false);
        Spot(k, machine, KitchenSnack.Spot.CoffeeMachine, new Vector3(1.75f, 1.08f, 3.50f), new Vector3(0.26f, 0.34f, 0.24f));

        var plate = Obj("Plate", R, k.prepSpot.position, k.prepSpot.rotation, plateMesh, false, porcelain);
        Spot(k, plate, KitchenSnack.Spot.Plate, new Vector3(0f, 0.025f, 0f), new Vector3(0.22f, 0.05f, 0.22f));
        k.plate = plate.transform;
        k.plateFood = new GameObject("FoodAnchor").transform;
        k.plateFood.SetParent(plate.transform, false); k.plateFood.localPosition = new Vector3(0f, 0.0105f, 0f);
        k.crumbs = Local("Crumbs", plate.transform, Vector3.zero, Quaternion.identity, crumbsMesh, ochre);

        Vector3[] shelf = { new Vector3(-1.62f, 0.687f, 3.42f), new Vector3(-1.17f, 0.687f, 3.42f) };   // glass shelf top 0.686
        Mesh[] halves = { turkeyHalf, cheeseHalf };
        Material[][] fill = { new[] { ivory, rust, moss }, new[] { ivory, ochre } };
        Material[] label = { rust, ochre };
        string[] names = { "Sandwich_Turkey", "Sandwich_Cheese" };
        for (int i = 0; i < 2; i++)
        {
            var sw = Obj(names[i], R, shelf[i], Quaternion.Euler(0f, i == 0 ? 8f : -6f, 0f), null, false);
            Spot(k, sw, i == 0 ? KitchenSnack.Spot.Sandwich0 : KitchenSnack.Spot.Sandwich1, new Vector3(0f, 0.025f, 0f), new Vector3(0.14f, 0.06f, 0.14f));
            Local("Wrap", sw.transform, Vector3.zero, Quaternion.identity, wrapMesh, paper, label[i]);
            var food = new GameObject("Food").transform; food.SetParent(sw.transform, false);
            Local("HalfA", food, new Vector3(-0.004f, 0.002f, -0.004f), Quaternion.identity, halves[i], fill[i]);
            Local("HalfB", food, new Vector3(0.004f, 0.002f, 0.004f), Quaternion.Euler(0f, 180f, 0f), halves[i], fill[i]);
            k.sandwiches[i] = sw.transform;
        }
        k.looseWrapper = Obj("WrapperCrumpled", R, k.wrapperSpot.position, k.wrapperSpot.rotation, crumpleMesh, false, paper);

        // ---------- touch spots ----------
        GameObject S(string n) { var g = new GameObject(n); g.transform.SetParent(R, false); return g; }
        Spot(k, S("Spot_MugHome"), KitchenSnack.Spot.MugHome, k.mugHome.position + new Vector3(0f, 0.06f, 0f), new Vector3(0.15f, 0.12f, 0.15f));
        Spot(k, S("Spot_CoffeeSpot"), KitchenSnack.Spot.CoffeeSpot, k.coffeeSpot.position + new Vector3(0f, 0.06f, 0f), new Vector3(0.14f, 0.12f, 0.14f));
        Spot(k, S("Spot_TeaSpot"), KitchenSnack.Spot.TeaSpot, k.teaSpot.position + new Vector3(0f, 0.06f, 0f), new Vector3(0.14f, 0.12f, 0.14f));
        Spot(k, S("Spot_Prep"), KitchenSnack.Spot.Prep, new Vector3(0.04f, counter + 0.045f, 3.42f), new Vector3(0.66f, 0.09f, 0.36f));
        Spot(k, S("Spot_TablePlate"), KitchenSnack.Spot.TablePlate, k.tablePlate.position + new Vector3(0f, 0.04f, 0f), new Vector3(0.28f, 0.08f, 0.28f));
        Spot(k, S("Spot_TableMug"), KitchenSnack.Spot.TableMug, k.tableMug.position + new Vector3(0f, 0.06f, 0f), new Vector3(0.16f, 0.12f, 0.16f));
        Spot(k, S("Spot_MicrowaveInside"), KitchenSnack.Spot.MicrowaveInside, k.turntable.position + new Vector3(0f, 0.1f, -0.01f), new Vector3(0.36f, 0.2f, 0.28f));
        Spot(k, S("Spot_MicrowavePanel"), KitchenSnack.Spot.MicrowavePanel, new Vector3(-0.35f, 1.10f, 3.30f), new Vector3(0.10f, 0.16f, 0.08f));

        // ---------- microwave light (realtime, no shadows; only on while heating) ----------
        var lgo = new GameObject("MicrowaveLight"); lgo.transform.SetParent(R, false);
        lgo.transform.position = k.turntable.position + new Vector3(0f, 0.13f, 0f);
        var light = lgo.AddComponent<Light>();
        light.type = LightType.Point; light.range = 0.45f; light.intensity = 1.2f;
        light.color = new Color(1f, 0.86f, 0.62f); light.shadows = LightShadows.None;
        light.enabled = false;
        k.microwaveLight = light;

        AssetDatabase.SaveAssets();
        return "kitchen: fridge=" + (k.fridgeDoor != null) + " microwave=" + (k.microwaveDoor != null) + " spots=" + root.GetComponentsInChildren<KitchenSpot>(true).Length;
    }
}
