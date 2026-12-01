using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Sputnik
{
    // Scene 01 · step 5 «Допить и собраться». Starts a few seconds after Sam answers the player's reply:
    // finish the drink (only if one was started), take the car keys from the dining table and
    // the compass from the PC desk. The phone is always in the pocket and is not part of the gear.
    // Before the step starts the keys and the compass are plain props (no prompt).
    public class HouseGearUp : MonoBehaviour
    {
        public enum Item { Keys, Compass }

        public static HouseGearUp I { get; private set; }

        [Header("Scene (filled by SputnikGameplayBuilder)")]
        public PlayerController player;
        public Transform keys, compass;          // pickup roots: CarKeys_Pickup, Compass_Pickup

        [Header("Tuning")]
        [Tooltip("Game seconds between Sam's answer and the start of the step.")]
        public float startDelay = 3f;
        public float pocketSeconds = 0.3f;

        bool active, hasKeys, hasCompass, ready, busy;
        float startIn = -1f, hintIn = -1f;
        string drinkNews;                         // "Чай допит" when the drink was finished just now
        AudioSource handSrc;
        AudioClip clKeys, clCompass;

        // ---------- read-only API (tests, step 6) ----------
        public event Action<Item> Taken;
        public event Action Completed;
        public bool Active => active;
        public bool HasKeys => hasKeys;
        public bool HasCompass => hasCompass;
        public bool Ready => ready;
        public bool Has(Item i) { return i == Item.Keys ? hasKeys : hasCompass; }

        void Awake()
        {
            I = this;
            clKeys = GearSfx.Keys(); clCompass = GearSfx.Compass();
            Ensure(keys, Item.Keys);
            Ensure(compass, Item.Compass);
        }

        void Ensure(Transform root, Item it)
        {
            if (!root) return;
            var p = root.GetComponent<GearPickup>();
            if (!p) p = root.gameObject.AddComponent<GearPickup>();
            p.gear = this; p.item = it; p.maxDistance = 2.0f;
        }

        void Start()
        {
            if (player && player.cam)
            {
                var go = new GameObject("GearAudio");
                go.transform.SetParent(player.cam.transform, false);
                handSrc = go.AddComponent<AudioSource>();
                handSrc.playOnAwake = false; handSrc.spatialBlend = 0f; handSrc.volume = 0.6f;
            }
            if (GameState.I != null) GameState.I.ModeChanged += OnMode;
            if (KitchenSnack.I != null) KitchenSnack.I.Progress += OnSnack;
        }

        void OnDestroy()
        {
            if (GameState.I != null) GameState.I.ModeChanged -= OnMode;
            if (KitchenSnack.I != null) KitchenSnack.I.Progress -= OnSnack;
            if (I == this) I = null;
        }

        static void Toast(string m, float s) { if (MobileControls.I) MobileControls.I.Toast(m, s); }
        PlayMode Mode => GameState.I != null ? GameState.I.Mode : PlayMode.Walking;
        void Hand(AudioClip c) { if (handSrc && c) handSrc.PlayOneShot(c); }

        // ---------- flow ----------
        void Update()
        {
            float dt = Time.deltaTime;                       // stops while paused (timeScale 0)
            if (!active)
            {
                var cs = ChatService.I;
                if (startIn < 0f && cs != null && cs.ReplySent)
                {
                    var sam = cs.Get("sam");
                    if (sam == null || !sam.typing) startIn = startDelay;
                }
                if (startIn >= 0f) { startIn -= dt; if (startIn <= 0f) Begin(); }
                return;
            }
            if (ready) return;
            if (hintIn >= 0f) { hintIn -= dt; if (hintIn <= 0f) { hintIn = -1f; ShowHint(); } }
            if (hasKeys && hasCompass && DrinkOk) Finish();
        }

        // Starts the step (called automatically after Sam's answer; public for tests and later stages).
        public void Begin()
        {
            if (active) return;
            active = true; startIn = -1f;
            if (Mode == PlayMode.Walking) ShowHint();       // otherwise shown when the player is back on foot
        }

        void OnMode(PlayMode old, PlayMode m)
        {
            // short delay: lands after any other toast of the same mode change (the kitchen stays quiet while this step is active)
            if (active && !ready && m == PlayMode.Walking && old != PlayMode.Walking) hintIn = 0.6f;
        }

        void OnSnack(string what)
        {
            // Progress("drink") fires on every sip; react only when the drink is finished.
            var k = KitchenSnack.I;
            if (what != "drink" || !active || ready || k == null || !k.DrinkDone) return;
            drinkNews = (k.ChosenDrink == KitchenSnack.Drink.Coffee ? "Кофе" : "Чай") + " допит · кружку — в раковину";
            if (!(hasKeys && hasCompass)) hintIn = 2.6f;   // "Чай допит" stays for 2.5 s, then the rest of the list
        }

        void ShowHint() { drinkNews = null; var h = NextHint; if (h != null) Toast(h, 5f); }

        void Finish()
        {
            if (ready) return;
            ready = true; hintIn = -1f;
            // one toast instead of "Чай допит" being replaced in the same frame
            var ks = KitchenSnack.I; string dirty = ks != null ? ks.DirtyDishes : null;
            string go = dirty != null ? "всё собрано · помойте " + dirty + " и выходите" : "всё собрано, пора выходить";
            string news = drinkNews != null ? drinkNews.Replace(" · кружку — в раковину", "") : null;
            Toast(news != null ? news + " · " + go : char.ToUpper(go[0]) + go.Substring(1), 4f);
            drinkNews = null;
            if (Completed != null) Completed();
        }

        // Nothing to finish if no drink was started; a started one has to be drunk to the bottom.
        public bool DrinkOk
        {
            get
            {
                var k = KitchenSnack.I;
                return k == null || k.DrinkDone || (k.ChosenDrink == KitchenSnack.Drink.None && k.Level <= 0.001f && !k.Brewing);
            }
        }

        string DrinkTodo
        {
            get
            {
                var k = KitchenSnack.I;
                string n = k.ChosenDrink == KitchenSnack.Drink.Tea ? "чай" : "кофе";
                if (k.Brewing) return "дождитесь кофе и допейте";
                if (k.Level > 0.001f) return "допейте " + n;
                return "доделайте и допейте " + n;
            }
        }

        // What is still missing, e.g. "допейте чай · компас у ПК", or null.
        public string Remaining
        {
            get
            {
                var parts = new List<string>(3);
                if (!DrinkOk) parts.Add(DrinkTodo);
                if (!hasKeys) parts.Add("ключи на обеденном столе");
                if (!hasCompass) parts.Add("компас у ПК");
                return parts.Count == 0 ? null : string.Join(" · ", parts.ToArray());
            }
        }

        public string NextHint
        {
            get
            {
                if (!active || ready) return null;
                var r = Remaining;
                if (r == null) return null;
                var ks = KitchenSnack.I; string dirty = ks != null ? ks.DirtyDishes : null;
                return "Собраться: " + r + (dirty != null ? " · помойте " + dirty : "");
            }
        }

        // ---------- pickups ----------
        public string PromptFor(Item i)
        {
            if (!active || busy || Has(i)) return null;
            return i == Item.Keys ? "Взять ключи от машины" : "Взять компас";
        }

        public bool CanTake(Item i) { return PromptFor(i) != null; }

        public void Take(Item i)
        {
            if (!CanTake(i)) return;
            if (i == Item.Keys) hasKeys = true; else hasCompass = true;
            Hand(i == Item.Keys ? clKeys : clCompass);
            var root = i == Item.Keys ? keys : compass;
            if (root) StartCoroutine(Pocket(root));
            drinkNews = null;
            if (Taken != null) Taken(i);
            var rest = Remaining;
            if (rest == null) Finish();
            else Toast((i == Item.Keys ? "Ключи от машины в кармане" : "Компас в кармане") + " · осталось: " + rest, 4f);
        }

        // The prop flies towards the camera, shrinks and disappears (into the pocket).
        IEnumerator Pocket(Transform t)
        {
            busy = true;
            foreach (var c in t.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            Vector3 p0 = t.position, s0 = t.localScale;
            Transform cam = player && player.cam ? player.cam.transform : null;
            for (float a = 0f; a < 1f; a += Time.deltaTime / Mathf.Max(0.05f, pocketSeconds))
            {
                Vector3 to = cam ? cam.position + cam.forward * 0.3f - cam.up * 0.25f : p0 + Vector3.up * 0.2f;
                float e = Mathf.SmoothStep(0f, 1f, a);
                t.position = Vector3.Lerp(p0, to, e);
                t.localScale = s0 * (1f - 0.6f * e);
                yield return null;
            }
            t.gameObject.SetActive(false);
            t.position = p0; t.localScale = s0;
            busy = false;
        }
    }

    // Small synthesized sounds for the pickups (22 kHz mono, generated once at load).
    static class GearSfx
    {
        const int Rate = 22050;
        const float TAU = Mathf.PI * 2f;
        static readonly System.Random rng = new System.Random(11);
        static float N() { return (float)(rng.NextDouble() * 2.0 - 1.0); }

        static AudioClip Make(string name, float dur, Func<float, float> f)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        // A key ring lifted off the table: a few short metallic pings.
        public static AudioClip Keys()
        {
            var at = new float[7]; var fr = new float[7];
            for (int i = 0; i < at.Length; i++) { at[i] = 0.02f + 0.35f * (float)rng.NextDouble(); fr[i] = 2400f + 3200f * (float)rng.NextDouble(); }
            return Make("keys", 0.6f, t =>
            {
                float s = 0f;
                for (int i = 0; i < at.Length; i++)
                {
                    float d = t - at[i];
                    if (d < 0f) continue;
                    s += (Mathf.Sin(TAU * fr[i] * d) + 0.4f * Mathf.Sin(TAU * fr[i] * 2.71f * d)) * Mathf.Exp(-d * 28f);
                }
                return s * 0.18f;
            });
        }

        // Soft click of the case plus a short rattle of the needle.
        public static AudioClip Compass()
        {
            return Make("compass", 0.35f, t =>
            {
                float click = (N() * 0.5f + Mathf.Sin(TAU * 1700f * t) * 0.5f) * Mathf.Exp(-t * 70f);
                float d = t - 0.08f;
                float rattle = d > 0f ? Mathf.Sin(TAU * 3100f * d) * Mathf.Exp(-d * 35f) * 0.35f * (0.6f + 0.4f * Mathf.Sin(TAU * 40f * d)) : 0f;
                return (click + rattle) * 0.45f;
            });
        }
    }
}
