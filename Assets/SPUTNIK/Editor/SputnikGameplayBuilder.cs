using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Sputnik;
using Sputnik.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Adds stage-1 gameplay (player, touch HUD, clock, SHIFT END, doors) to the built S01 scene.
public static class SputnikGameplayBuilder
{
    const string ScreenMatPath = "Assets/SPUTNIK/Materials/Runtime/ShiftEnd_Screen.mat";

    public static string Wire(Dictionary<string, Transform> nodes, Dictionary<string, ObjectRecord> byName, Camera cam)
    {
        var log = new System.Text.StringBuilder();

        // ---- hinged parts ----
        int hinges = 0;
        foreach (var rec in byName.Values)
        {
            if (string.IsNullOrEmpty(rec.motion) || !rec.motion.StartsWith("Hinge")) continue;
            if (!nodes.TryGetValue(rec.name, out var t)) continue;
            bool axisX = rec.motion.StartsWith("Hinge local X");
            var f = new Vector3(rec.fwd[0], rec.fwd[1], rec.fwd[2]);
            var y = new Vector3(rec.up[0], rec.up[1], rec.up[2]);
            var z = -f;
            var x = Vector3.Cross(y, z);
            var axisB = axisX ? x : z;
            float angB = rec.openAngle != 0 ? rec.openAngle : -90f;
            var m = Regex.Match(rec.motion, @"open ([+-]?\d+(\.\d+)?) degrees");
            if (m.Success) angB = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (!t.TryGetComponent<HingedOpenable>(out var h)) h = t.gameObject.AddComponent<HingedOpenable>();
            h.worldAxis = BlenderSpace.Point(axisB).normalized;
            h.openAngle = -angB;               // mirror Blender (right-handed) -> Unity (left-handed)
            // These S01 leaves are modelled open. Their closed latch edges all point along house +X.
            if (rec.name == "D_Bathroom" || rec.name == "D_Utility" || rec.name == "D_Bedroom")
            {
                var leaf = t.GetComponent<MeshRenderer>();
                var openDirection = Vector3.ProjectOnPlane(leaf.bounds.center - t.position, h.worldAxis);
                var closedDirection = t.parent.right;
                h.openAngle = Mathf.Round(Vector3.SignedAngle(closedDirection, openDirection, h.worldAxis));
                h.startsOpen = true;
            }
            h.maxDistance = rec.name.StartsWith("Wagon") ? 2.4f : 2.0f;
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh && !mf.GetComponent<Collider>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            hinges++;
        }
        // Car side doors must swing outward. The Blender data gives the same sign for both sides,
        // so pick the sign that moves each door away from the car's centre line.
        {
            var carDoors = new List<HingedOpenable>();
            foreach (var h in Object.FindObjectsByType<HingedOpenable>(FindObjectsSortMode.None))
                if (h.name.StartsWith("Wagon_") && h.name.Contains("Door") && Mathf.Abs(h.worldAxis.y) > 0.9f) carDoors.Add(h);
            if (carDoors.Count > 0)
            {
                Vector3 mid = Vector3.zero; foreach (var h in carDoors) mid += h.transform.position; mid /= carDoors.Count;
                foreach (var h in carDoors)
                {
                    var r = h.GetComponentInChildren<Renderer>(); if (!r) continue;
                    var arm = r.bounds.center - h.transform.position; arm.y = 0;
                    var side = h.transform.position - mid; side.y = 0;
                    var opened = Quaternion.AngleAxis(h.openAngle, h.worldAxis) * arm;
                    if (Vector3.Dot(opened - arm, side) < 0) { h.openAngle = -h.openAngle; log.Append($"flipped {h.name}; "); }
                }
            }
        }
        log.Append($"hinges {hinges}; ");

        // ---- missing wall collision ----
        // Street/Garden façades have no COL_ object in S01_Collision; use the plaster shell
        // (it keeps the door and window openings) and block window glass.
        {
            var house = GameObject.Find("S01_House").transform;
            var names = new HashSet<string>();
            foreach (var t in house.GetComponentsInChildren<Transform>(true)) names.Add(t.name);
            int walls = 0, glass = 0;
            foreach (var r in house.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || r.GetComponent<Collider>()) continue;
                var b = r.bounds;
                bool inHouse = Mathf.Abs(b.center.x) < 7.4f && Mathf.Abs(b.center.z) < 4.5f;
                if (r.name.EndsWith("_Plaster") && !names.Contains("COL_" + r.name.Substring(0, r.name.Length - 8)))
                { r.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; walls++; }
                else if (inHouse && r.sharedMaterial && r.sharedMaterial.name.ToLowerInvariant().Contains("glass") && b.size.y > 0.4f && (b.size.x > 0.3f || b.size.z > 0.3f))
                { r.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; glass++; }
            }
            log.Append($"wallCols {walls}, glassCols {glass}; ");
        }

        // ---- anchors ----
        Pose Anchor(string n)
        {
            var p = nodes[n].position;
            var look = SputnikSceneBuilder.PropVec(byName[n], "LookAt_Blend");
            var dir = look.HasValue ? (look.Value - p) : Vector3.forward;
            return new Pose(p, Quaternion.LookRotation(dir.normalized, Vector3.up));
        }
        var seated = Anchor("Camera_Intro");
        var monitor = Anchor("Camera_Monitor");
        var stand = Anchor("Player_Stand_Desk");
        // Mobile: lean in so the monitor fills ~60% of a phone screen.
        {
            var dispC = nodes["PC_Monitor_Display_UV_16x9"].GetComponent<Renderer>().bounds.center;
            float d = Vector3.Distance(monitor.position, dispC);
            var p = Vector3.Lerp(monitor.position, dispC, Mathf.Clamp01(1f - 0.5f / d));
            monitor = new Pose(p, Quaternion.LookRotation((dispC - p).normalized, Vector3.up));
        }

        // ---- player ----
        var player = new GameObject("Player");
        player.transform.position = stand.position;
        player.AddComponent<CharacterController>();
        var pc = player.AddComponent<PlayerController>();
        pc.cam = cam;
        pc.seatedEye = seated.position; (pc.seatedYaw, pc.seatedPitch) = YawPitch(seated.rotation);
        pc.monitorEye = monitor.position; (pc.monitorYaw, pc.monitorPitch) = YawPitch(monitor.rotation);
        pc.standFeet = stand.position; pc.standYaw = YawPitch(stand.rotation).Item1;
        cam.transform.SetPositionAndRotation(monitor.position, monitor.rotation);
        cam.nearClipPlane = 0.03f;

        // ---- SHIFT END on the monitor ----
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScreenMatPath));
        var screenMat = AssetDatabase.LoadAssetAtPath<Material>(ScreenMatPath);
        if (screenMat == null)
        {
            screenMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(screenMat, ScreenMatPath);
        }
        var display = nodes["PC_Monitor_Display_UV_16x9"];
        var shift = new GameObject("SHIFT_END");
        shift.transform.SetPositionAndRotation(display.position, display.rotation);
        var game = shift.AddComponent<ShiftEndGame>();
        game.screen = null;   // SHIFT END is shown inside the PC desktop (PcDesktop)
        game.screenMaterial = screenMat;
        game.gameAudio = Audio(shift.transform, "GameAudio", display.position, 0.45f);
        game.keyboardAudio = Audio(shift.transform, "KeyboardAudio", seated.position + Vector3.down * 0.45f + seated.rotation * Vector3.forward * 0.35f, 0.35f);
        if (!display.GetComponent<Collider>()) display.gameObject.AddComponent<BoxCollider>();
        var station = display.gameObject.AddComponent<ComputerStation>();
        station.maxDistance = 2.2f;
        var surf = display.gameObject.AddComponent<ScreenSurface>();
        surf.Bake();
        pc.monitorSurface = surf;

        // ---- systems ----
        var sys = new GameObject("S01_Game");
        sys.AddComponent<GameState>();
        sys.AddComponent<GameClock>();
        sys.AddComponent<MobileControls>();
        var inter = sys.AddComponent<Interactor>();
        inter.player = pc;
        inter.mask = ~(1 << 2);
        var dir = sys.AddComponent<SceneDirector>();
        dir.player = pc; dir.shiftEnd = game;
        sys.AddComponent<ChatService>();
        sys.AddComponent<PhoneUI>();

        // ---- scene 01 step 5: gear up (keys on the dining table, compass at the PC) ----
        var gear = sys.AddComponent<HouseGearUp>();
        gear.player = pc;
        nodes.TryGetValue("CarKeys_Pickup", out gear.keys);
        nodes.TryGetValue("Compass_Pickup", out gear.compass);
        if (!gear.keys || !gear.compass) log.AppendLine("WARN: CarKeys_Pickup / Compass_Pickup not found");

        // ---- scene 01 step 6: shovel -> car (key fob, liftgate, driver's seat, engine) ----
        var dep = sys.AddComponent<HouseDeparture>();
        dep.player = pc;
        nodes.TryGetValue("Shovel_Pickup", out dep.shovel);
        nodes.TryGetValue("Wagon_Root", out dep.car);
        nodes.TryGetValue("Mount_Cargo_Floor", out dep.cargoMount);
        nodes.TryGetValue("Mount_Driver_Seat", out dep.driverSeat);
        if (!dep.shovel || !dep.car || !dep.cargoMount || !dep.driverSeat) log.AppendLine("WARN: Shovel_Pickup / Wagon_Root / Mount_Cargo_Floor / Mount_Driver_Seat not found");

        // ---- endings: no reply to Sam within 1 house-clock hour -> "never went" ----
        sys.AddComponent<Endings>();
        var deskGo = new GameObject("PC_Desktop");
        deskGo.transform.SetParent(sys.transform, false);
        var desk = deskGo.AddComponent<PcDesktop>();
        desk.surface = surf;
        desk.display = display.GetComponent<Renderer>();
        desk.screenMaterial = screenMat;
        desk.shiftEnd = game;
        desk.player = pc;
        desk.sfx = Audio(deskGo.transform, "DesktopAudio", display.position, 0.5f);
        player.layer = 2; // Ignore Raycast
        log.Append(SputnikKitchenBuilder.Build(nodes, pc)).Append("; ");

        log.Append("player, HUD, clock, SHIFT END wired");
        return log.ToString();
    }

    static (float, float) YawPitch(Quaternion q)
    {
        var d = q * Vector3.forward;
        return (Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Asin(Mathf.Clamp(d.y, -1, 1)) * Mathf.Rad2Deg);
    }

    static AudioSource Audio(Transform parent, string name, Vector3 pos, float vol)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false; a.spatialBlend = 0.8f; a.minDistance = 0.6f; a.maxDistance = 10f; a.volume = vol;
        a.rolloffMode = AudioRolloffMode.Linear;
        return a;
    }

    [MenuItem("SPUTNIK/Apply Android Settings")]
    public static void ApplyAndroidSettings()
    {
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        // Forward+ so a room can use more than 4 realtime lights per object until lighting is baked.
        foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.Contains("Mobile")) continue;
            var so = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));
            var p = so.FindProperty("m_RenderingMode");
            if (p != null) { p.intValue = 2; so.ApplyModifiedProperties(); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[SPUTNIK] Android settings applied");
    }
}
