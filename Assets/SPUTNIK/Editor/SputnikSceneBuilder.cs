using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sputnik.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Rebuilds Assets/SPUTNIK/Scenes/S01_House.unity from the Blender export. Safe to re-run.
public static class SputnikSceneBuilder
{
    public const string ScenePath = "Assets/SPUTNIK/Scenes/S01_House.unity";
    const string ObjectsPath = "Assets/SPUTNIK/Data/S01_objects.json";
    const string VolumePath = "Assets/SPUTNIK/Settings/S01_Volume.asset";

    // Global light calibration (Cycles watts -> URP intensity). Tuned against renders.
    public static float PointScale = 1f / 39.5f;
    public static float AreaScale = 1f / 9.87f;
    public static float Exposure = 1f;

    // Blender nodes not used in the game.
    static readonly string[] RemovedNodes = { "Phone_Handset", "Use_Phone" };

    // Parts of merged Blender props removed by material: the full cup of coffee on the coffee table
    // duplicated the kitchen mug the player carries.
    static readonly Dictionary<string, string[]> StrippedParts = new Dictionary<string, string[]>
    {
        { "Coffee table objects", new[] { "Tile", "Coffee" } },
    };
    const string StrippedDir = "Assets/SPUTNIK/Models/Stripped";

    [MenuItem("SPUTNIK/Rebuild Scene S01")]
    public static void Build()
    {
        var data = JsonUtility.FromJson<ObjectList>(File.ReadAllText(ObjectsPath));
        var byName = data.objects.ToDictionary(o => o.name, o => o);
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        Directory.CreateDirectory(Path.GetDirectoryName(VolumePath));

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SputnikMaterialBuilder.ModelPath);
        var house = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        house.name = "S01_House";
        PrefabUtility.UnpackPrefabInstance(house, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var all = house.GetComponentsInChildren<Transform>(true).ToList();
        var nodes = new Dictionary<string, Transform>();
        foreach (var t in all) if (!nodes.ContainsKey(t.name)) nodes[t.name] = t;

        // Phone lives in the pocket (PhoneUI), so the desk handset and its use marker are removed.
        foreach (var n in RemovedNodes)
        {
            if (!nodes.TryGetValue(n, out var gone)) continue;
            all.RemoveAll(x => x.IsChildOf(gone));
            foreach (var k in nodes.Where(kv => kv.Value.IsChildOf(gone)).Select(kv => kv.Key).ToList()) nodes.Remove(k);
            Object.DestroyImmediate(gone.gameObject);
        }

        Debug.Log("[SPUTNIK] " + StripParts(nodes));

        int colliders = 0, lods = 0, statics = 0;
        foreach (var t in all)
        {
            if (t == house.transform || !byName.TryGetValue(t.name, out var rec)) continue;
            bool moving = IsMoving(t, byName);
            if (!moving)
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                    StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
                statics++;
            }
            var r = t.GetComponent<MeshRenderer>();
            if (rec.collection == "S01_Collision")
            {
                var mf = t.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh)
                {
                    var mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    colliders++;
                }
                if (r) Object.DestroyImmediate(r);
                if (mf) Object.DestroyImmediate(mf);
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            }
            else if (rec.collection == "S01_References")
            {
                t.gameObject.SetActive(false);
            }
        }

        // Mobile LODs: alternative becomes LOD1 of its source
        foreach (var rec in data.objects.Where(o => o.collection == "Mobile LOD alternatives"))
        {
            var src = Prop(rec, "LOD_Source");
            if (src == null || !nodes.TryGetValue(rec.name, out var alt) || !nodes.TryGetValue(src, out var source)) continue;
            alt.SetParent(source, true);
            if (!source.TryGetComponent<LODGroup>(out var lg)) lg = source.gameObject.AddComponent<LODGroup>();
            var lod0 = source.GetComponentsInChildren<Renderer>(true).Where(x => x.transform != alt && !x.transform.IsChildOf(alt)).ToArray();
            var lod1 = alt.GetComponentsInChildren<Renderer>(true);
            lg.SetLODs(new[] { new LOD(0.35f, lod0), new LOD(0.01f, lod1) });
            lg.RecalculateBounds();
            lods++;
        }

        // Lights
        var lightRoot = new GameObject("S01_Lights");
        int lights = 0;
        foreach (var rec in data.objects.Where(o => o.type == "LIGHT"))
        {
            var go = new GameObject(rec.name);
            go.transform.SetParent(lightRoot.transform);
            go.transform.SetPositionAndRotation(rec.Position, rec.Rotation);
            var l = go.AddComponent<Light>();
            var col = new Color(rec.lightColor[0], rec.lightColor[1], rec.lightColor[2]);
            l.color = col;
            if (rec.lightType == "AREA")
            {
                l.type = LightType.Spot;
                l.spotAngle = 150f;
                l.innerSpotAngle = 60f;
                l.intensity = rec.lightEnergy * AreaScale * Exposure;
                l.range = Mathf.Clamp(Mathf.Sqrt(rec.lightEnergy) * 1.2f, 3f, 25f);
            }
            else
            {
                l.type = rec.lightType == "SPOT" ? LightType.Spot : LightType.Point;
                l.intensity = rec.lightEnergy * PointScale * Exposure;
                l.range = Mathf.Clamp(Mathf.Sqrt(rec.lightEnergy) * 1.0f, 2f, 15f);
            }
            l.shadows = LightShadows.None;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            lights++;
        }

        // Environment
        var wc = data.worldColor ?? new float[] { 0, 0, 0, 1 };
        var sky = new Color(wc[0], wc[1], wc[2]) * Mathf.Max(data.worldStrength, 0.0001f);
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = (sky * 6f).gamma;
        RenderSettings.fog = false;

        // Camera at the intro anchor
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = (sky * 2f).gamma;
        cam.nearClipPlane = 0.03f;
        cam.farClipPlane = 300f;
        cam.fieldOfView = 60f;
        camGo.AddComponent<AudioListener>();
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        if (nodes.TryGetValue("Camera_Intro", out var intro))
        {
            camGo.transform.position = intro.position;
            var look = PropVec(byName["Camera_Intro"], "LookAt_Blend");
            if (look.HasValue) camGo.transform.rotation = Quaternion.LookRotation(look.Value - intro.position, Vector3.up);
        }

        // Post-processing volume
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumePath);
            var tm = profile.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true); bloom.threshold.Override(1.1f); bloom.intensity.Override(0.35f);
            var ca = profile.Add<ColorAdjustments>(true); ca.postExposure.Override(0.6f);
            var vg = profile.Add<Vignette>(true); vg.intensity.Override(0.22f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }
        var volGo = new GameObject("Global Volume");
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true; vol.sharedProfile = profile;

        Debug.Log("[SPUTNIK] " + SputnikGameplayBuilder.Wire(nodes, byName, cam));
        Debug.Log("[SPUTNIK] " + SputnikCarBuilder.Replace());
        Debug.Log("[SPUTNIK] " + SputnikCoatBuilder.Build());   // the detailed wagon replaces the house file's car
        Debug.Log("[SPUTNIK] " + SputnikHouseFixes.Build());    // desk mug, sink cut-out, sink water
        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        Debug.Log($"[SPUTNIK] Scene built: nodes {all.Count}, static {statics}, colliders {colliders}, lods {lods}, lights {lights}");
    }

    // Replaces the mesh of every StrippedParts node with a copy without the submeshes of the listed materials
    // (saved under StrippedDir). Vertices are kept as is, so lightmap UVs stay valid. Safe to re-run.
    public static string StripParts(Dictionary<string, Transform> nodes)
    {
        var report = new List<string>();
        foreach (var kv in StrippedParts)
        {
            if (!nodes.TryGetValue(kv.Key, out var t)) { report.Add(kv.Key + ": missing"); continue; }
            var mf = t.GetComponent<MeshFilter>();
            var mr = t.GetComponent<MeshRenderer>();
            if (!mf || !mr || !mf.sharedMesh) { report.Add(kv.Key + ": no mesh"); continue; }
            var src = mf.sharedMesh;
            var mats = mr.sharedMaterials;
            var keep = new List<int>();
            for (int s = 0; s < src.subMeshCount; s++)
                if (s >= mats.Length || !mats[s] || System.Array.IndexOf(kv.Value, mats[s].name) < 0) keep.Add(s);
            if (keep.Count == src.subMeshCount) { report.Add(kv.Key + ": already stripped"); continue; }

            var mesh = Object.Instantiate(src);
            mesh.name = src.name + " (stripped)";
            mesh.subMeshCount = keep.Count;
            for (int i = 0; i < keep.Count; i++) mesh.SetTriangles(src.GetTriangles(keep[i]), i, false);
            mesh.RecalculateBounds();

            Directory.CreateDirectory(StrippedDir);
            string path = StrippedDir + "/" + src.name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (asset) { EditorUtility.CopySerialized(mesh, asset); Object.DestroyImmediate(mesh); }
            else { AssetDatabase.CreateAsset(mesh, path); asset = mesh; }
            AssetDatabase.SaveAssets();

            mf.sharedMesh = asset;
            mr.sharedMaterials = keep.Where(s => s < mats.Length).Select(s => mats[s]).ToArray();
            report.Add(kv.Key + ": -" + (src.subMeshCount - keep.Count) + " parts");
        }
        return "stripped " + string.Join(", ", report);
    }

    static bool IsMoving(Transform t, Dictionary<string, ObjectRecord> byName)
    {
        for (var p = t; p != null; p = p.parent)
        {
            if (!byName.TryGetValue(p.name, out var r)) continue;
            if (!string.IsNullOrEmpty(r.motion) || r.collection == "S01_Interactive" || r.collection == "S01_Vehicle" || r.name == "Wagon_Root") return true;
        }
        return false;
    }

    public static string Prop(ObjectRecord r, string key)
    {
        if (string.IsNullOrEmpty(r.props)) return null;
        string k = "\"" + key + "\": ";
        int i = r.props.IndexOf(k);
        if (i < 0) return null;
        i += k.Length;
        if (r.props[i] == '"') { int e = r.props.IndexOf('"', i + 1); return r.props.Substring(i + 1, e - i - 1); }
        int end = r.props.IndexOfAny(new[] { ',', '}' }, i);
        if (r.props[i] == '[') end = r.props.IndexOf(']', i) + 1;
        return r.props.Substring(i, end - i).Trim();
    }

    public static Vector3? PropVec(ObjectRecord r, string key)
    {
        var s = Prop(r, key);
        if (s == null) return null;
        var p = s.Trim('[', ']').Split(',').Select(x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return BlenderSpace.Point(p);
    }
}
