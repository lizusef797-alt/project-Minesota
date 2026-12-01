using System.Collections.Generic;
using System.Text;
using Sputnik;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Puts the detailed wagon (Models/SPUTNIK_Wagon.fbx, built by blender/volvo240/build_volvo240.py) into the open
// S01 scene in place of Wagon_Root: project materials by name, hinges, COL_* colliders, cabin controls (CarCabin),
// headlamps and a LOD group, then re-wires HouseDeparture. Safe to re-run; SputnikSceneBuilder calls it after Wire.
// Model space (Unity import): +X = driver's side (left), -Y = front, -Z = up; ground at the origin.
public static class SputnikCarBuilder
{
    public const string FbxPath = "Assets/SPUTNIK/Models/SPUTNIK_Wagon.fbx";
    const string MatDir = "Assets/SPUTNIK/Materials/";
    // Ground point under the model origin: the rear bumper stays where the old car's was (z -6.90),
    // the HouseDeparture stow pose (player at z -6.4) keeps working.
    public static readonly Vector3 Ground = new Vector3(-5.09f, -0.334f, -9.293f);

    // Dropped at LOD1 (seen only through the windows; ~40% of the triangles).
    static readonly HashSet<string> Interior = new HashSet<string>
    {
        "Wagon_Rear_Seat", "Wagon_Seat_Driver", "Wagon_Seat_Passenger", "Wagon_Cabin_Extras", "Wagon_Dash_Details",
        "Wagon_Console_Details", "Wagon_Column_Details", "Wagon_Center_Stack", "Wagon_Binnacle", "Wagon_Cluster_Back",
        "Wagon_Floor_Mats", "Wagon_Radio", "Wagon_Radio_Display_UV", "Wagon_Instrument_Face", "Wagon_Climate_Panel",
        "Wagon_Speed_Needle", "Wagon_SteeringWheel", "Wagon_Steering_Column", "Wagon_Glovebox", "Wagon_Light_Switch",
    };

    [MenuItem("SPUTNIK/Replace Car")]
    public static void ReplaceMenu()
    {
        Debug.Log("[SPUTNIK] " + Replace());
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    public static string Replace()
    {
        var log = new StringBuilder("Replace Car: ");
        RemapMaterials(log);
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (!src) return log + FbxPath + " not found";

        Transform parent = null;
        var old = GameObject.Find("Wagon_Root");
        if (old) { parent = old.transform.parent; Object.DestroyImmediate(old); log.Append("old car removed; "); }
        else { var house = GameObject.Find("S01_House"); if (house) parent = house.transform; }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Wagon_Root";
        var car = go.transform;
        car.SetParent(parent, false);
        car.SetPositionAndRotation(Ground, src.transform.rotation);

        var n = new Dictionary<string, Transform>();
        foreach (var t in car.GetComponentsInChildren<Transform>(true)) n[t.name] = t;

        Vector3 fwd = Vector3.ProjectOnPlane(car.rotation * Vector3.down, Vector3.up).normalized;  // model front is -Y
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        // collision: COL_* meshes become invisible mesh colliders
        int cols = 0;
        foreach (var t in new List<Transform>(n.Values))
        {
            if (!t.name.StartsWith("COL_")) continue;
            var mf = t.GetComponent<MeshFilter>(); var mr = t.GetComponent<MeshRenderer>();
            var mc = t.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf ? mf.sharedMesh : null;
            if (mr) Object.DestroyImmediate(mr);
            if (mf) Object.DestroyImmediate(mf);
            cols++;
        }
        log.Append(cols + " colliders; ");

        // mounts face the front of the car (HouseDeparture uses Mount_Driver_Seat.forward)
        foreach (var t in n.Values)
            if (t.name.StartsWith("Mount_")) t.rotation = Quaternion.LookRotation(fwd, Vector3.up);

        // hinges: the sign is picked from the geometry (doors swing out, the liftgate up and back,
        // the glovebox lid falls toward the passenger)
        System.Func<Transform, Vector3> outward = t => Vector3.Dot(t.position - car.position, right) > 0f ? right : -right;
        foreach (var name in new[] { "Wagon_Driver_FrontDoor", "Wagon_Passenger_FrontDoor", "Wagon_Driver_RearDoor", "Wagon_Passenger_RearDoor" })
            if (n.TryGetValue(name, out var d)) log.Append(Hinge(d, Vector3.up, 70f, v => Vector3.Dot(v, outward(d)) > 0f));
        if (n.TryGetValue("Wagon_Liftgate", out var lg)) log.Append(Hinge(lg, right, 120f, v => Vector3.Dot(v, -fwd) > 0f));
        HingedOpenable glove = null;
        if (n.TryGetValue("Wagon_Glovebox", out var gb))
        {
            log.Append(Hinge(gb, right, 58f, v => Vector3.Dot(v, -fwd) > 0f));
            glove = gb.GetComponent<HingedOpenable>();
            glove.openLabel = "Открыть бардачок"; glove.closeLabel = "Закрыть бардачок";
        }

        // cabin controls
        var cab = go.AddComponent<CarCabin>();
        cab.needle = Get(n, "Wagon_Speed_Needle");
        cab.gaugeZero = Get(n, "Gauge_Speed_Zero");
        cab.gaugeHalf = Get(n, "Gauge_Speed_Half");
        cab.instrumentFace = Ren(n, "Wagon_Instrument_Face");
        cab.radioDisplay = Ren(n, "Wagon_Radio_Display_UV");
        cab.headlights = Ren(n, "Wagon_Headlights");
        cab.tailLights = Ren(n, "Wagon_TailLights");
        cab.glovebox = glove;
        var radio = Get(n, "Wagon_Radio");
        if (radio && radio.GetComponent<MeshFilter>())
        {
            var b = radio.GetComponent<MeshFilter>().sharedMesh.bounds;
            var bc = radio.gameObject.AddComponent<BoxCollider>();
            bc.isTrigger = true; bc.center = b.center; bc.size = b.size + Vector3.one * 0.02f;
            cab.radioTrigger = bc;
        }
        var knob = LightSwitch(car, fwd);
        cab.lightKnob = knob;
        cab.lightTrigger = knob.GetComponent<Collider>();
        // a static aim box over the closed glovebox lid: the label stays when the lid swings out of the ray
        if (glove && glove.GetComponent<Renderer>())
        {
            var gbb = glove.GetComponent<Renderer>().bounds;
            var aim = new GameObject("Wagon_Glovebox_Aim");
            aim.transform.SetParent(car, false);
            aim.transform.SetPositionAndRotation(gbb.center, Quaternion.identity);
            var abc = aim.AddComponent<BoxCollider>();
            abc.isTrigger = true;
            abc.size = (gbb.size + Vector3.one * 0.03f) / Mathf.Max(1e-4f, aim.transform.lossyScale.x);
            cab.gloveTrigger = abc;
        }
        cab.headlamps = Headlamps(car, cab.headlights, fwd, right);
        log.Append("cabin: radio " + (cab.radioTrigger != null) + ", needle " + (cab.needle != null) + ", glovebox " + (glove != null) + "; ");

        // LOD: LOD0 everything, LOD1 the shell without the interior
        var all = new List<Renderer>(); var shell = new List<Renderer>();
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            all.Add(r);
            if (!IsInterior(r.transform, car)) shell.Add(r);
        }
        var lod = go.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(0.4f, all.ToArray()), new LOD(0.015f, shell.ToArray()) });
        lod.RecalculateBounds();
        log.Append("LOD " + all.Count + "/" + shell.Count + " renderers; ");

        // gameplay
        var dep = Object.FindAnyObjectByType<HouseDeparture>(FindObjectsInactive.Include);
        if (dep)
        {
            dep.car = car;
            dep.cargoMount = Get(n, "Mount_Cargo_Floor");
            dep.driverSeat = Get(n, "Mount_Driver_Seat");
            EditorUtility.SetDirty(dep);
            log.Append("HouseDeparture re-wired; ");
        }
        else log.Append("HouseDeparture missing; ");

        Physics.SyncTransforms();
        log.Append(Clearance(car));
        return log.ToString();
    }

    // FBX materials -> Assets/SPUTNIK/Materials/<same name>.mat (importer remap, survives re-import)
    static void RemapMaterials(StringBuilder log)
    {
        var imp = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (imp == null) { log.Append("no importer; "); return; }
        var existing = imp.GetExternalObjectMap();
        int added = 0; var missing = new List<string>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
        {
            if (!(o is Material m)) continue;
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name);
            var target = AssetDatabase.LoadAssetAtPath<Material>(MatDir + m.name + ".mat");
            if (!target) { missing.Add(m.name); continue; }
            if (existing.TryGetValue(id, out var cur) && cur == target) continue;
            imp.AddRemap(id, target); added++;
        }
        if (added > 0) imp.SaveAndReimport();
        log.Append("materials remapped +" + added + (missing.Count > 0 ? " (no project material: " + string.Join(", ", missing) + ")" : "") + "; ");
    }

    static string Hinge(Transform t, Vector3 axis, float angle, System.Func<Vector3, bool> good)
    {
        var h = t.GetComponent<HingedOpenable>();
        if (!h) h = t.gameObject.AddComponent<HingedOpenable>();
        var r = t.GetComponent<Renderer>();
        Vector3 arm = (r ? r.bounds.center : t.position) - t.position;
        Vector3 moved = Quaternion.AngleAxis(angle, axis) * arm - arm;
        if (!good(moved)) angle = -angle;
        h.worldAxis = axis; h.openAngle = angle; h.maxDistance = 2.4f;
        return t.name + " " + angle.ToString("0") + "; ";
    }

    // A round headlight knob on the dash face left of the binnacle, under the left vent (Volvo 240 style).
    // Blender point (0.695, -0.44, 0.70) is on the dash face; +Y there faces the driver.
    static Transform LightSwitch(Transform car, Vector3 fwd)
    {
        var root = new GameObject("Wagon_Light_Switch").transform;
        root.SetParent(car, false);
        root.position = car.TransformPoint(new Vector3(0.695f, -0.44f, -0.70f));
        root.rotation = Quaternion.LookRotation(-fwd, Vector3.up);       // local Z: the knob axis, toward the driver
        var ink = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "Ink.mat");
        var satin = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "Instrument satin.mat");
        Part(root, PrimitiveType.Cylinder, "Knob", new Vector3(0f, 0f, 0.011f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.036f, 0.011f, 0.036f), ink);
        Part(root, PrimitiveType.Cylinder, "Bezel", new Vector3(0f, 0f, 0.002f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.05f, 0.002f, 0.05f), satin);
        Part(root, PrimitiveType.Cube, "Mark", new Vector3(0f, 0.009f, 0.0225f), Quaternion.identity, new Vector3(0.004f, 0.012f, 0.002f), satin);
        var bc = root.gameObject.AddComponent<BoxCollider>();
        bc.isTrigger = true; bc.center = new Vector3(0f, 0f, 0.015f); bc.size = new Vector3(0.075f, 0.075f, 0.06f);
        return root;
    }

    static void Part(Transform parent, PrimitiveType type, string name, Vector3 lp, Quaternion lr, Vector3 ls, Material m)
    {
        var g = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lp; g.transform.localRotation = lr; g.transform.localScale = ls;
        var r = g.GetComponent<MeshRenderer>();
        if (m) r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    // Two spot lights just ahead of the headlamp lenses, aimed slightly down the road.
    static Light[] Headlamps(Transform car, Renderer lamps, Vector3 fwd, Vector3 right)
    {
        if (!lamps) return new Light[0];
        var b = lamps.bounds;
        float half = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(right.x), Mathf.Abs(right.y), Mathf.Abs(right.z))));
        var res = new Light[2];
        for (int i = 0; i < 2; i++)
        {
            var g = new GameObject(i == 0 ? "Wagon_Headlamp_R" : "Wagon_Headlamp_L");
            g.transform.SetParent(car, false);
            g.transform.position = b.center + (i == 0 ? 1f : -1f) * right * half * 0.72f + fwd * 0.06f;
            g.transform.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(4f, right) * fwd, Vector3.up);
            var l = g.AddComponent<Light>();
            l.type = LightType.Spot; l.color = new Color(1f, 0.93f, 0.8f);
            l.intensity = 6f; l.range = 24f; l.spotAngle = 58f; l.innerSpotAngle = 30f;
            l.shadows = LightShadows.None; l.enabled = false;
            res[i] = l;
        }
        return res;
    }

    static bool IsInterior(Transform t, Transform car)
    {
        for (; t != null && t != car; t = t.parent)
            if (Interior.Contains(t.name) || t.name.EndsWith("_Card")) return true;
        return false;
    }

    static Transform Get(Dictionary<string, Transform> n, string k) { return n.TryGetValue(k, out var t) ? t : null; }
    static Renderer Ren(Dictionary<string, Transform> n, string k) { var t = Get(n, k); return t ? t.GetComponent<Renderer>() : null; }

    // Scene colliders that stick into the car's box above the ground (fences, steps, walls).
    static string Clearance(Transform car)
    {
        var lod = car.GetComponent<LODGroup>();
        Bounds b = new Bounds(car.position, Vector3.zero); bool first = true;
        foreach (var r in car.GetComponentsInChildren<Renderer>())
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        var hits = Physics.OverlapBox(b.center + Vector3.up * 0.04f, b.extents - new Vector3(0f, 0.04f, 0f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        var other = new List<string>();
        foreach (var c in hits) if (!c.transform.IsChildOf(car)) other.Add(c.name);
        return "bounds " + b.size.ToString("F2") + " at " + b.center.ToString("F2") + ", intruders: " + (other.Count == 0 ? "none" : string.Join(", ", other));
    }
}
