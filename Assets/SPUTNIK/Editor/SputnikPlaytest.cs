#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sputnik.EditorTools
{
    /// <summary>
    /// Editor-only scripted playtest driver. Teleports the player in front of a target, aims the camera,
    /// waits for Interactor to pick it up, checks the touch button label and presses Action/Secondary
    /// exactly like a finger would (through MobileControls). Steps:
    ///   A|Target|expected label part   — aim and press Action (only if label matches)
    ///   P|Target|expected label part   — aim and check label only (no press)
    ///   X|Target                       — aim and press Action, expect NO kitchen state change
    ///   S                              — log button labels
    ///   SEC                            — press Secondary once
    ///   WK / WH / WB                   — wait kettle boiled / food heated / coffee brewed
    ///   WT|sec                         — wait game seconds
    ///   SIP / EAT                      — press Secondary until drink / food is finished
    /// Usage (play mode): SputnikPlaytest.Run(steps); poll SputnikPlaytest.Log / Finished.
    /// </summary>
    public static class SputnikPlaytest
    {
        public static readonly StringBuilder Log = new StringBuilder();
        public static bool Finished { get; private set; }
        public static readonly List<string> Reports = new List<string>();

        const BindingFlags BF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static List<string> steps;
        static int si, phase, wait, guard, cand;
        static float t0;
        static List<Vector3> candidates = new List<Vector3>();
        static string before;
        static int presses;
        static bool wasHeated; static float ttPrev, ttTravel; static int fxStarts; static bool fxWasPlaying;

        static KitchenSnack ks; static PlayerController pc; static Interactor it; static MobileControls mc;

        public static void Run(IList<string> s)
        {
            Stop();
            steps = new List<string>(s);
            si = phase = wait = guard = cand = presses = 0;
            Log.Length = 0; Reports.Clear(); Finished = false;
            ks = UnityEngine.Object.FindFirstObjectByType<KitchenSnack>();
            pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            it = UnityEngine.Object.FindFirstObjectByType<Interactor>();
            mc = MobileControls.I;
            if (ks != null)
            {
                var pf = typeof(KitchenSnack).GetField("Progress", BF | BindingFlags.Static);
                if (pf != null)
                {
                    Action<string> rep = w => Reports.Add(w);
                    pf.SetValue(pf.IsStatic ? null : ks, Delegate.Combine((Delegate)pf.GetValue(pf.IsStatic ? null : ks), rep));
                }
            }
            Log.AppendLine("START " + State());
            EditorApplication.update += Tick;
        }

        public static void Stop() { EditorApplication.update -= Tick; }

        static object P(string n) { var p = typeof(KitchenSnack).GetProperty(n, BF); return p == null ? null : p.GetValue(ks, null); }
        static T F<T>(object o, string n) where T : class { var f = o.GetType().GetField(n, BF); return f == null ? null : f.GetValue(o) as T; }

        public static string State()
        {
            if (ks == null) return "(no kitchen)";
            return "held=" + P("HeldItem") + " mug=" + P("MugLocation") + " plate=" + P("PlateLocation") + " kettle=" + P("Kettle")
                + " drink=" + P("ChosenDrink") + " lvl=" + ((float)P("Level")).ToString("F2") + " sips=" + P("SipsLeft")
                + " brewing=" + P("Brewing") + " wrapped=" + P("Wrapped") + " onPlate=" + P("OnPlate") + " heatSt=" + P("HeatStarted")
                + " heating=" + P("Heating") + " heated=" + P("Heated") + " left=" + ((float)P("HeatLeft")).ToString("F1")
                + " drinkDone=" + P("DrinkDone") + " foodDone=" + P("FoodDone") + " done=" + P("Done");
        }

        static string Label(string field, string btn)
        {
            var t = F<UnityEngine.UI.Text>(mc, field); var b = F<Component>(mc, btn);
            return b != null && b.gameObject.activeInHierarchy && t != null ? t.text : "";
        }

        public static string Buttons()
        {
            return "act=[" + Label("actionLabel", "actionBtn") + "] sec=[" + Label("secondaryLabel", "secondaryBtn") + "] cur=" + (it != null && it.Current ? it.Current.name : "none");
        }

        public static string Microwave()
        {
            var l = F<Light>(ks, "microwaveLight"); var hum = F<AudioSource>(ks, "mwSrc"); var tt = F<Transform>(ks, "turntable");
            return "mw light=" + (l ? l.enabled.ToString() : "null") + " hum=" + (hum ? hum.isPlaying.ToString() : "null") + " tt=" + (tt ? tt.localEulerAngles.y.ToString("F0") : "null");
        }

        static void Invoke(string m) { typeof(MobileControls).GetMethod(m, BF).Invoke(mc, null); }
        static bool Busy() { return (bool)P("IsBusy") || pc.Busy; }

        static void Next() { phase = 0; cand = 0; si++; }

        static void BuildCandidates(Vector3 c)
        {
            candidates.Clear();
            foreach (var dist in new[] { 0.55f, 0.7f, 0.85f, 1.0f, 1.2f })
                for (int ai = 0; ai < 24; ai++)
                {
                    float a = (180f + ((ai % 2 == 0) ? 1 : -1) * ((ai + 1) / 2) * 15f) * Mathf.Deg2Rad;
                    var p = c + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * dist; p.y = 0.05f;
                    if (Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.5f, 0.28f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    var eye = p + Vector3.up * 1.62f;
                    if (Physics.Linecast(eye, c + (eye - c).normalized * 0.12f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue; // solid obstacle
                    candidates.Add(p);
                    if (candidates.Count >= 14) return;
                }
        }

        static void Place(Vector3 p, Vector3 c)
        {
            var cc = pc.GetComponent<CharacterController>();
            cc.enabled = false; pc.transform.position = p; cc.enabled = true;
            var d = c - (p + Vector3.up * 1.62f);
            typeof(PlayerController).GetField("yaw", BF).SetValue(pc, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            typeof(PlayerController).GetField("pitch", BF).SetValue(pc, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
        }

        static void Tick()
        {
            try
            {
                if (!EditorApplication.isPlaying || pc == null || ks == null) { Log.AppendLine("ABORT (not playing)"); Finish(); return; }
                bool heated = (bool)P("Heated"); if (heated && !wasHeated) Log.AppendLine("  [heated] " + Microwave()); wasHeated = heated;
                var tt = F<Transform>(ks, "plate"); if (tt) { ttTravel += Mathf.Abs(Mathf.DeltaAngle(ttPrev, tt.localEulerAngles.y)); ttPrev = tt.localEulerAngles.y; }
                var fx = F<AudioSource>(ks, "mwFx"); bool fxp = fx && fx.isPlaying; if (fxp && !fxWasPlaying) fxStarts++; fxWasPlaying = fxp;
                if (wait > 0) { wait--; return; }
                if (++guard > 40000) { Log.AppendLine("TIMEOUT at " + (si < steps.Count ? steps[si] : "?")); Finish(); return; }
                if (si >= steps.Count) { Finish(); return; }
                var parts = steps[si].Split('|'); string k = parts[0];
                string expect = parts.Length > 2 ? parts[2] : "";
                switch (k)
                {
                    case "A": case "P": case "X":
                    {
                        var go = GameObject.Find(parts[1]);
                        if (phase == 0)
                        {
                            if (Busy()) return;
                            if (!go) { Log.AppendLine("MISSING " + parts[1]); Next(); return; }
                            var col = go.GetComponentInChildren<Collider>();
                            var c = col ? col.bounds.center : go.transform.position;
                            BuildCandidates(c); cand = 0;
                            if (candidates.Count == 0) { Log.AppendLine("NO STANDING SPOT " + parts[1]); Next(); return; }
                            Place(candidates[0], c); phase = 1; wait = 8; return;
                        }
                        if (phase == 1)
                        {
                            string lbl = Label("actionLabel", "actionBtn");
                            bool targeted = it.Current && (it.Current.gameObject == go || it.Current.transform.IsChildOf(go.transform) || (expect.Length > 0 && lbl.Contains(expect)));
                            bool match = expect.Length == 0 ? targeted : lbl.Contains(expect);
                            if (!match && cand + 1 < candidates.Count)
                            {
                                cand++; var col = go.GetComponentInChildren<Collider>();
                                Place(candidates[cand], col ? col.bounds.center : go.transform.position); wait = 8; return;
                            }
                            Log.AppendLine((k == "A" ? (match ? "OK    " : "FAIL  ") : k == "P" ? (match ? "SEE   " : "MISS  ") : "PRESS ") + steps[si] + " | " + Buttons() + " | try " + (cand + 1) + "/" + candidates.Count + (k != "A" ? " | hint=" + P("NextHint") : ""));
                            if (k == "P" || !match) { Next(); return; } // X presses only when the target is really under the crosshair
                            before = State(); Invoke("InvokeAction"); phase = 2; wait = 3; return;
                        }
                        if (Busy()) return;
                        if (go && go.GetComponent<HingedOpenable>() && phase == 2) { phase = 3; wait = 40; return; }
                        string now = State();
                        Log.AppendLine("   -> " + (k == "X" ? (now == before ? "(no change, ok) " : "(STATE CHANGED!) ") : "") + now + (parts[1].Contains("Microwave") ? " | " + Microwave() : ""));
                        Next(); return;
                    }
                    case "S": Log.AppendLine("BUTTONS " + Buttons() + " | hint=" + P("NextHint")); Next(); return;
                    case "SEC": if (Busy()) return; Log.AppendLine("SEC " + Buttons()); Invoke("InvokeSecondary"); wait = 3; Next(); return;
                    case "WK": case "WH": case "WB":
                    {
                        if (phase == 0) { t0 = Time.time; phase = 1; ttTravel = 0; fxStarts = 0; Log.AppendLine("  wait " + k + " start: " + Buttons() + (k == "WH" ? " | " + Microwave() + " left=" + ((float)P("HeatLeft")).ToString("F1") : "")); }
                        bool done = k == "WK" ? P("Kettle").ToString() == "Boiled" : k == "WH" ? (bool)P("Heated") : !(bool)P("Brewing") && Time.time - t0 > 0.5f;
                        if (!done) return;
                        if (phase == 1) { phase = 2; t0 = Time.time - t0; wait = 90; return; }
                        Log.AppendLine(k + " done after " + t0.ToString("F1") + "s" + (k == "WH" ? ", plate rotated " + ttTravel.ToString("F0") + "deg, fx starts=" + fxStarts + ", " + Microwave() : "") + " | " + Buttons());
                        Next(); return;
                    }
                    case "WT":
                        if (phase == 0) { t0 = Time.time; phase = 1; }
                        if (Time.time - t0 < float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)) return;
                        Log.AppendLine("WT " + parts[1] + "s: " + State() + " | " + Microwave()); Next(); return;
                    case "SIP": case "EAT":
                    {
                        if (Busy()) return;
                        bool fin = (bool)P(k == "SIP" ? "DrinkDone" : "FoodDone");
                        if (fin)
                        {
                            string st = State(); string b = Buttons(); Invoke("InvokeSecondary");
                            Log.AppendLine(k + " finished after " + presses + " presses; then " + b + "; extra press -> " + (State() == st ? "no change" : "CHANGED") + " | " + st);
                            presses = 0; wait = 5; Next(); return;
                        }
                        if (++presses > 30) { Log.AppendLine(k + " LOOP " + State()); presses = 0; Next(); return; }
                        if (presses <= 2) Log.AppendLine("  " + k + " press " + presses + ": " + Buttons() + " lvl=" + ((float)P("Level")).ToString("F2") + " sipsLeft=" + P("SipsLeft"));
                        Invoke("InvokeSecondary"); wait = 3; return;
                    }
                    default: Log.AppendLine("UNKNOWN " + steps[si]); Next(); return;
                }
            }
            catch (Exception e) { Log.AppendLine("EXC " + e); Finish(); }
        }

        static void Finish()
        {
            if (ks != null) Log.AppendLine("END " + State() + " | reports=" + string.Join(",", Reports.ToArray()) + " | hint=" + P("NextHint") + " | " + Buttons());
            Finished = true; Stop();
        }
    }
}
#endif
