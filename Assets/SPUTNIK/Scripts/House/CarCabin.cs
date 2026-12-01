using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Sputnik
{
    // Driver's-seat controls of the wagon: radio, headlight switch, glovebox, speedometer and gauge lighting.
    // In the car the Interactor is off (it only works while walking), so the cabin casts its own ray from the
    // camera at the control triggers; HouseDeparture puts Focus on the main button instead of "Завести".
    // Wired by SputnikCarBuilder (SPUTNIK/Replace Car).
    public class CarCabin : MonoBehaviour
    {
        public enum Control { None, Radio, Lights, Glovebox }

        public static CarCabin I { get; private set; }

        [Header("Speedometer")]
        public Transform needle;                 // Wagon_Speed_Needle, points at Gauge_Speed_Zero at rest
        public Transform gaugeZero, gaugeHalf;   // Gauge_Speed_Zero / Gauge_Speed_Half
        public float sweepSeconds = 1.6f;
        [Tooltip("Share of the full scale the needle reaches while pulling away ('Поехать').")]
        public float driveFraction = 0.22f;
        [Header("Parts")]
        public Renderer instrumentFace;          // Wagon_Instrument_Face
        public Renderer radioDisplay;            // Wagon_Radio_Display_UV
        public Renderer headlights, tailLights;  // Wagon_Headlights / Wagon_TailLights
        public Collider radioTrigger, lightTrigger;
        public Collider gloveTrigger;            // static aim box over the closed lid
        public Transform lightKnob;              // Wagon_Light_Switch (local Z = knob axis)
        public HingedOpenable glovebox;          // Wagon_Glovebox
        public Light[] headlamps = new Light[0];
        [Header("Aim")]
        public float reach = 1.4f;
        public float radius = 0.03f;
        public string[] stations = { "FM 88.5", "AM 830", "FM 101.3" };

        public Control Focus { get; private set; }
        public bool LightsOn { get; private set; }
        public int Station { get; private set; } = -1;     // -1: radio off
        public bool Ignition { get; private set; }
        public bool Running { get; private set; }
        public bool Sweeping => sweepT >= 0f;
        public float NeedleAngle { get; private set; }
        public float MaxAngle { get; private set; }
        public bool GaugesLit => Ignition || LightsOn;

        HouseDeparture dep;
        Quaternion needleRest = Quaternion.identity, knobRest = Quaternion.identity;
        Vector3 needleAxis = Vector3.forward;
        float sweepT = -1f, driveT = -1f;
        Material faceOff, faceOn, lcdOff, lcdOn;
        Material[] headOff, headOn, tailOff, tailOn;
        readonly List<Material> made = new List<Material>();
        AudioSource radioSrc, clickSrc;
        AudioClip clClick, clTune;
        AudioClip[] clStations;
        const float RadioVolume = 0.5f;
        readonly RaycastHit[] hits = new RaycastHit[24];

        void Awake()
        {
            I = this;
            if (needle && gaugeZero && gaugeHalf)
            {
                Vector3 p = needle.position, z = gaugeZero.position - p, h = gaugeHalf.position - p;
                Vector3 n = Vector3.Cross(z, h).normalized;                       // zero -> half is a positive turn about n
                MaxAngle = 2f * Vector3.Angle(Vector3.ProjectOnPlane(z, n), Vector3.ProjectOnPlane(h, n));
                needleRest = needle.localRotation;
                needleAxis = Quaternion.Inverse(needle.rotation) * n;
            }
            if (lightKnob) knobRest = lightKnob.localRotation;

            var warm = new Color(1f, 0.82f, 0.55f);
            if (instrumentFace)
            {
                var src = instrumentFace.sharedMaterial;
                faceOff = Glow(src, warm * 0.03f, " (dark)");
                faceOn = Glow(src, warm * 1.15f, " (lit)");
            }
            if (radioDisplay)
            {
                var src = radioDisplay.sharedMaterial;
                lcdOff = Glow(src, Color.black, " (off)");
                lcdOn = Glow(src, new Color(0.45f, 1f, 0.8f) * 1.3f, " (on)");
            }
            if (headlights)
            {
                headOff = headlights.sharedMaterials;
                headOn = Swap(headOff, "Lens reflector", new Color(1f, 0.95f, 0.85f) * 5f, "Optical polycarbonate", new Color(1f, 0.96f, 0.88f) * 2.5f);
            }
            if (tailLights)
            {
                tailOff = tailLights.sharedMaterials;
                tailOn = Swap(tailOff, "Red tail lens", new Color(1f, 0.08f, 0.04f) * 4f, null, Color.black);
            }
            foreach (var l in headlamps) if (l) l.enabled = false;

            var go = new GameObject("CabinAudio");
            go.transform.SetParent(transform, false);
            go.transform.position = radioTrigger ? radioTrigger.bounds.center : transform.position + Vector3.up;
            radioSrc = Source(go, 0.6f, 0.6f, 8f);
            clickSrc = Source(go, 0.5f, 0.5f, 6f);
            clClick = CabinSfx.Click();
            ApplyGauges(); ApplyRadioDisplay(); ApplyLights();
        }

        void Start()
        {
            dep = HouseDeparture.I;
            if (dep != null) dep.Progress += OnProgress;
        }

        void OnDestroy()
        {
            if (I == this) I = null;
            if (dep != null) dep.Progress -= OnProgress;
            foreach (var m in made) if (m) Destroy(m);
        }

        Material Glow(Material src, Color emission, string suffix)
        {
            if (!src) return null;
            var m = new Material(src) { name = src.name + suffix };
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
            made.Add(m);
            return m;
        }

        Material[] Swap(Material[] src, string a, Color ea, string b, Color eb)
        {
            var r = (Material[])src.Clone();
            for (int i = 0; i < r.Length; i++)
            {
                if (!r[i]) continue;
                if (r[i].name == a) r[i] = Glow(src[i], ea, " (lit)");
                else if (b != null && r[i].name == b) r[i] = Glow(src[i], eb, " (lit)");
            }
            return r;
        }

        static AudioSource Source(GameObject go, float blend, float min, float max)
        {
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.spatialBlend = blend;
            a.minDistance = min; a.maxDistance = max; a.rolloffMode = AudioRolloffMode.Linear;
            return a;
        }

        static void Toast(string m, float s) { if (MobileControls.I) MobileControls.I.Toast(m, s); }

        void OnProgress(string what)
        {
            switch (what)
            {
                case "attempt":
                    if (!Ignition) { Ignition = true; sweepT = 0f; ApplyGauges(); }   // key to ON: the needle sweeps
                    break;
                case "started": Running = true; break;
                case "drive": driveT = 0f; break;
                case "card": if (Station >= 0) StartCoroutine(FadeRadio(2.5f)); break;
            }
        }

        // ---------- aim ----------
        void Update()
        {
            UpdateNeedle();
            Focus = Probe();
        }

        public bool CanAim
        {
            get
            {
                var gs = GameState.I;
                return dep != null && gs != null && gs.Mode == PlayMode.InCar && !gs.Paused && dep.Seated && !dep.Done && !dep.Busy
                    && dep.player != null && !dep.player.Busy && dep.player.cam != null;
            }
        }

        // The control the camera centre points at (nearest along a thin sphere cast; solid parts are ignored,
        // nothing stands between the driver's eyes and the dashboard).
        Control Probe()
        {
            if (!CanAim) return Control.None;
            var cam = dep.player.cam.transform;
            int n = Physics.SphereCastNonAlloc(cam.position, radius, cam.forward, hits, reach, ~0, QueryTriggerInteraction.Collide);
            Control best = Control.None; float bestD = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var w = Which(hits[i].collider);
                if (w != Control.None && hits[i].distance < bestD) { bestD = hits[i].distance; best = w; }
            }
            return best;
        }

        Control Which(Collider c)
        {
            if (c == null) return Control.None;
            if (c == radioTrigger) return Control.Radio;
            if (c == lightTrigger) return Control.Lights;
            if (c == gloveTrigger) return Control.Glovebox;
            if (glovebox && c.transform.IsChildOf(glovebox.transform)) return Control.Glovebox;
            return Control.None;
        }

        public string FocusLabel => LabelFor(Focus);

        public string LabelFor(Control c)
        {
            switch (c)
            {
                case Control.Radio:
                    return Station < 0 ? "Радио: включить" : Station < stations.Length - 1 ? "Радио: следующая станция" : "Радио: выключить";
                case Control.Lights: return LightsOn ? "Фары: выключить" : "Фары: включить";
                case Control.Glovebox: return glovebox != null && glovebox.IsOpen ? "Бардачок: закрыть" : "Бардачок: открыть";
            }
            return null;
        }

        public void UseFocus() { Use(Focus); }

        public void Use(Control c)
        {
            switch (c)
            {
                case Control.Radio: NextStation(); break;
                case Control.Lights: SetLights(!LightsOn); break;
                case Control.Glovebox:
                    if (glovebox == null) break;
                    glovebox.SetOpen(!glovebox.IsOpen);
                    if (clickSrc) clickSrc.PlayOneShot(clClick, 0.7f);
                    break;
            }
        }

        // ---------- radio ----------
        void NextStation()
        {
            Station = Station + 1 >= stations.Length ? -1 : Station + 1;
            if (clickSrc) clickSrc.PlayOneShot(clClick, 1f);
            if (Station < 0)
            {
                if (radioSrc) radioSrc.Stop();
                Toast("Радио выключено", 2f);
            }
            else
            {
                if (clStations == null) { clTune = CabinSfx.Tune(); clStations = new[] { CabinSfx.Music(), CabinSfx.Talk(), CabinSfx.Static() }; }
                if (radioSrc)
                {
                    radioSrc.Stop();
                    radioSrc.clip = clStations[Mathf.Min(Station, clStations.Length - 1)];
                    radioSrc.loop = true; radioSrc.volume = RadioVolume;
                    radioSrc.PlayDelayed(clTune ? clTune.length * 0.8f : 0.2f);
                }
                if (clickSrc && clTune) clickSrc.PlayOneShot(clTune, 0.6f);
                Toast("Радио · " + stations[Station], 2f);
            }
            ApplyRadioDisplay();
        }

        public bool RadioPlaying => radioSrc && radioSrc.isPlaying;

        IEnumerator FadeRadio(float sec)
        {
            float v0 = radioSrc ? radioSrc.volume : 0f;
            for (float t = 0f; t < sec && radioSrc; t += Time.deltaTime)
            {
                radioSrc.volume = v0 * (1f - t / sec);
                yield return null;
            }
            if (radioSrc) radioSrc.Stop();
        }

        void ApplyRadioDisplay()
        {
            if (radioDisplay && lcdOff && lcdOn) radioDisplay.sharedMaterial = Station >= 0 ? lcdOn : lcdOff;
        }

        // ---------- lights ----------
        public void SetLights(bool on)
        {
            LightsOn = on;
            if (clickSrc) clickSrc.PlayOneShot(clClick, 1f);
            if (lightKnob) lightKnob.localRotation = knobRest * Quaternion.Euler(0f, 0f, on ? -70f : 0f);
            ApplyLights(); ApplyGauges();
        }

        void ApplyLights()
        {
            foreach (var l in headlamps) if (l) l.enabled = LightsOn;
            if (headlights && headOn != null) headlights.sharedMaterials = LightsOn ? headOn : headOff;
            if (tailLights && tailOn != null) tailLights.sharedMaterials = LightsOn ? tailOn : tailOff;
        }

        void ApplyGauges()
        {
            if (instrumentFace && faceOff && faceOn) instrumentFace.sharedMaterial = GaugesLit ? faceOn : faceOff;
        }

        // ---------- speedometer ----------
        void UpdateNeedle()
        {
            if (!needle) return;
            float a = 0f;
            if (sweepT >= 0f)
            {
                sweepT += Time.deltaTime;
                float u = sweepT / Mathf.Max(0.1f, sweepSeconds);
                if (u >= 1f) sweepT = -1f;
                else a = MaxAngle * Mathf.SmoothStep(0f, 1f, u < 0.45f ? u / 0.45f : u < 0.55f ? 1f : (1f - u) / 0.45f);
            }
            else if (driveT >= 0f)
            {
                // pulling away: the needle climbs and wobbles a little on the road
                driveT += Time.deltaTime;
                float len = dep != null ? Mathf.Max(0.5f, dep.driveBeforeFade) : 3f;
                float t = Time.time;
                a = 2f + MaxAngle * driveFraction * Mathf.SmoothStep(0f, 1f, Mathf.Min(1.4f, driveT / len) / 1.4f)
                    + 1.5f * (Mathf.PerlinNoise(t * 3f, 0.71f) - 0.5f);
            }
            else if (Running)
            {
                // idling: the needle trembles just off the stop pin
                float t = Time.time;
                a = 1.2f + 2.2f * Mathf.PerlinNoise(t * 5f, 0.37f) + 0.6f * Mathf.Sin(t * 31f);
            }
            NeedleAngle = a;
            needle.localRotation = needleRest * Quaternion.AngleAxis(a, needleAxis);
        }
    }

    // Synthesized cabin sounds (22 kHz mono): switch click, tuning sweep and three radio stations.
    static class CabinSfx
    {
        const int Rate = 22050;
        const float TAU = Mathf.PI * 2f;
        static readonly System.Random rng = new System.Random(41);
        static float N() { return (float)(rng.NextDouble() * 2.0 - 1.0); }

        static AudioClip Clip(string name, float[] d)
        {
            for (int i = 0; i < d.Length; i++) d[i] = Mathf.Clamp(d[i], -1f, 1f);
            var c = AudioClip.Create(name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        // Bakelite switch: a dry tick and a short spring ring.
        public static AudioClip Click()
        {
            int n = (int)(0.09f * Rate);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                d[i] = 0.8f * N() * Mathf.Exp(-t * 400f) + 0.25f * Mathf.Sin(TAU * 1850f * t) * Mathf.Exp(-t * 90f)
                     + 0.4f * Mathf.Sin(TAU * 140f * t) * Mathf.Exp(-t * 120f);
            }
            return Clip("cabin_click", d);
        }

        // Dial between stations: hiss with a sliding heterodyne whistle.
        public static AudioClip Tune()
        {
            int n = (int)(0.4f * Rate);
            var d = new float[n];
            float ph = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, u = t / 0.4f;
                lp += (N() - lp) * 0.5f;
                ph += TAU * Mathf.Lerp(2600f, 500f, u) / Rate;
                float env = Mathf.Min(1f, t * 80f) * Mathf.Min(1f, (0.4f - t) * 30f);
                d[i] = env * (0.35f * lp + 0.12f * Mathf.Sin(ph));
            }
            return Clip("radio_tune", d);
        }

        // "FM 88.5": a slow minor-pentatonic tune on an electric-piano-like voice with a bass, a little hiss.
        // Notes are written with wrap-around so the loop is seamless.
        public static AudioClip Music()
        {
            int[] mel = { 0, 3, 7, 10, 12, 10, 7, 3, 5, 8, 12, 15, 12, 10, 7, 3, 0, 3, 7, 12, 10, 7, 5, 3, -2, 3, 5, 7, 5, 3, 0, -5 };
            int[] bass = { 0, 0, 5, 5, 0, 0, -2, -5 };
            float step = 0.36f;
            int stepN = (int)(step * Rate), n = stepN * mel.Length;
            var d = new float[n];
            for (int s = 0; s < mel.Length; s++)
            {
                float f = 220f * Mathf.Pow(2f, mel[s] / 12f);
                int len = stepN * 3;
                for (int j = 0; j < len; j++)
                {
                    float t = j / (float)Rate;
                    float env = Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * 3.2f);
                    float v = Mathf.Sin(TAU * f * t) + 0.35f * Mathf.Sin(TAU * 2f * f * t) * Mathf.Exp(-t * 6f) + 0.1f * Mathf.Sin(TAU * 3f * f * t);
                    d[(s * stepN + j) % n] += 0.16f * env * v;
                }
                if (s % 4 == 0)
                {
                    float fb = 55f * Mathf.Pow(2f, bass[(s / 4) % bass.Length] / 12f);
                    for (int j = 0; j < stepN * 4; j++)
                    {
                        float t = j / (float)Rate;
                        float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * 1.6f);
                        d[(s * stepN + j) % n] += 0.22f * env * (Mathf.Sin(TAU * fb * t) + 0.3f * Mathf.Sin(TAU * 2f * fb * t));
                    }
                }
            }
            float lp = 0f, hiss = 0f;
            for (int i = 0; i < n; i++)
            {
                hiss += (N() - hiss) * 0.6f;
                lp += (d[i] - lp) * 0.45f;                   // a dashboard speaker: no sparkle
                d[i] = lp * 0.9f + 0.015f * hiss;
            }
            return Clip("radio_music", d);
        }

        // "AM 830": a late-night talk host: glottal pulses through vowel formants, syllables and pauses, AM band.
        public static AudioClip Talk()
        {
            float dur = 7f;
            int n = (int)(dur * Rate);
            var d = new float[n];
            float[,] vowels = { { 730f, 1090f }, { 530f, 1840f }, { 300f, 2200f }, { 570f, 840f }, { 440f, 1020f } };
            var r = new System.Random(7);
            float t0 = 0.15f;
            float y1a = 0f, y2a = 0f, y1b = 0f, y2b = 0f, ph = 0f;
            while (t0 < dur - 0.6f)
            {
                int words = 2 + r.Next(4);
                for (int w = 0; w < words && t0 < dur - 0.5f; w++)
                {
                    int syl = 1 + r.Next(3);
                    for (int s = 0; s < syl; s++)
                    {
                        float len = 0.12f + 0.12f * (float)r.NextDouble();
                        int v = r.Next(5);
                        float f0 = 105f + 25f * (float)r.NextDouble();
                        int i0 = (int)(t0 * Rate), i1 = Mathf.Min(n, (int)((t0 + len) * Rate));
                        float fa = vowels[v, 0], fb = vowels[v, 1];
                        float ca = 2f * 0.985f * Mathf.Cos(TAU * fa / Rate), cb = 2f * 0.98f * Mathf.Cos(TAU * fb / Rate);
                        for (int i = i0; i < i1; i++)
                        {
                            float u = (i - i0) / (float)(i1 - i0);
                            float f = f0 * (1f + 0.08f * (0.5f - u));
                            ph += f / Rate;
                            float x = ph - Mathf.Floor(ph) < 0.08f ? 1f : 0f;    // glottal pulse
                            x += 0.05f * N();
                            float ya = x + ca * y1a - 0.970f * y2a; y2a = y1a; y1a = ya;
                            float yb = x + cb * y1b - 0.960f * y2b; y2b = y1b; y1b = yb;
                            float env = Mathf.Sin(Mathf.PI * u);
                            d[i] += env * (0.012f * ya + 0.008f * yb);
                        }
                        t0 += len;
                    }
                    t0 += 0.06f + 0.1f * (float)r.NextDouble();
                }
                t0 += 0.35f + 0.4f * (float)r.NextDouble();
            }
            float lp = 0f, hp = 0f, hiss = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                hiss += (N() - hiss) * 0.4f;
                lp += (d[i] - lp) * 0.35f;
                hp += (lp - hp) * 0.02f;
                float fade = Mathf.Min(1f, t * 20f) * Mathf.Min(1f, (dur - t) * 20f);
                d[i] = (lp - hp) * 1.2f * fade + 0.03f * hiss;
            }
            float peak = 1e-4f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            float g = 0.5f / peak;                                       // normalise: the formants ring hot
            for (int i = 0; i < n; i++) d[i] *= g;
            return Clip("radio_talk", d);
        }

        // "FM 101.3": nothing but the night: hiss, crackles and a faint carrier whistle; seamless loop.
        public static AudioClip Static()
        {
            int n = 4 * Rate, k = Rate / 10;
            var raw = new float[n + k];
            float lp = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                lp += (N() - lp) * 0.55f;
                float crack = rng.NextDouble() < 0.0007 ? N() * 0.5f : 0f;
                raw[i] = 0.22f * lp + crack + 0.025f * Mathf.Sin(TAU * (1180f + 30f * Mathf.Sin(TAU * 0.25f * t)) * t);
            }
            var d = new float[n];
            for (int i = 0; i < n; i++)
                d[i] = i < k ? raw[i] * (i / (float)k) + raw[n + i] * (1f - i / (float)k) : raw[i];
            return Clip("radio_static", d);
        }
    }
}
