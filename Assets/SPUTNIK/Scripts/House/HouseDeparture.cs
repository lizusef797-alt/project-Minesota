using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sputnik
{
    // Scene 01, step 6: out to the porch and off in the car.
    // Shovel by the front door (only after step 5 and with free hands) -> key fob opens the car (beep,
    // indicators blink twice) -> liftgate -> shovel onto the cargo floor -> liftgate closed -> driver's seat ->
    // the engine catches on the third try -> "Поехать" (revs up, the speedometer climbs) -> fade to black,
    // "35 минут спустя" (Endings.ShowCard).
    public class HouseDeparture : MonoBehaviour
    {
        public enum Spot { Shovel, Cargo, Seat, Coat }

        public static HouseDeparture I { get; private set; }

        public PlayerController player;
        public Transform shovel;                 // Shovel_Pickup
        public Transform car;                    // Wagon_Root
        public Transform cargoMount;             // Mount_Cargo_Floor
        public Transform driverSeat;             // Mount_Driver_Seat
        [Tooltip("World Z of the front wall: the player is outside (porch, yard) below it.")]
        public float frontWallZ = -4.2f;
        public Transform coat;                   // Coat_Black on the hall peg rail (SputnikCoatBuilder)
        // invisible gate just outside the front door: no going out without the coat (and a washed plate)
        public Vector3 doorwayCenter = new Vector3(0.55f, 1.05f, -4.24f);
        public Vector3 doorwaySize = new Vector3(1.0f, 2.1f, 0.06f);
        // shovel resting on the cargo floor in Wagon_Root space: blade and handle end both on the deck (measured from the mesh)
        public Vector3 stowLocalPos = new Vector3(0.1565f, 1.7262f, -0.5866f);
        public Quaternion stowLocalRot = new Quaternion(0.44619f, -0.44619f, -0.54855f, 0.54855f);
        [Tooltip("Key fob range, metres from the car (horizontal).")]
        public float fobRange = 14f;
        [Tooltip("Failed starts before the engine catches.")]
        public int failedStarts = 2;
        [Tooltip("Seconds of pulling away (engine revs up, the needle climbs) before the fade.")]
        public float driveBeforeFade = 3f;
        public string cardTitle = "35 минут спустя";
        [Header("Shovel in hand (camera space)")]
        public Vector3 holdTop = new Vector3(0.36f, -0.40f, 0.34f);       // end of the handle, below the bottom-right corner
        public Vector3 holdBlade = new Vector3(-0.24f, -0.16f, 0.96f);   // handle -> blade: carried low, blade ahead
        [Header("Driver's seat")]
        public float seatEyeHeight = 0.68f;      // above Mount_Driver_Seat
        public float seatEyeBack = 0.08f;
        public float seatPitch = 12f;            // the steering wheel and the gauges in view

        public bool ShovelHeld { get; private set; }
        public bool ShovelStowed { get; private set; }
        public bool Unlocked { get; private set; }
        public bool Seated { get; private set; }
        public bool EngineRunning { get; private set; }
        public int StartAttempts { get; private set; }
        public bool Driving { get; private set; }
        public bool Done { get; private set; }
        public bool Busy => busy || cranking || Driving;
        public event Action<string> Progress;    // shovel, unlocked, stowed, seated, attempt, started, drive, card

        public const string FobLabel = "Открыть машину";
        public const string StartLabel = "Завести";
        public const string DriveLabel = "Поехать";

        HingedOpenable driverDoor, liftgate;
        HingedOpenable[] carLocks = new HingedOpenable[0];
        Renderer[] signals = new Renderer[0];
        Material[] signalOff; Material signalOn;
        Light[] signalLights = new Light[0];
        Renderer shovelRenderer;
        Vector3 shovelLongLocal = Vector3.up;
        float topFromPivot = 0.43f;
        AudioSource handSrc, carSrc, engineSrc;
        AudioClip clRustle, clShovel, clStow, clChirp, clDoor, clCrankFail, clCrankCatch, clIdle;
        bool busy, cranking, outsideHint, nearHint;
        BoxCollider doorway; float doorHintT = -99f;
        const string CoatLabel = "Надеть пальто";

        public bool CoatOn { get; private set; }
        // going out needs the coat on and, once the sandwich is eaten, the plate washed
        public bool CanLeave { get { var k = KitchenSnack.I; return CoatOn && (k == null || k.DishesClean); } }
        static string LeaveBlock(bool coatOn) { var k = KitchenSnack.I; string d = k != null ? k.DirtyDishes : null; return coatOn ? "Сначала помойте " + (d ?? "посуду") + " · раковина на кухне" : "На улице -3 °C · наденьте пальто, оно на вешалке у двери"; }

        void Awake()
        {
            I = this;
            clRustle = DepartureSfx.Rustle(); clShovel = DepartureSfx.Shovel(); clStow = DepartureSfx.Stow(); clChirp = DepartureSfx.Chirp();
            clDoor = DepartureSfx.Door(); clCrankFail = DepartureSfx.Crank(1.6f, false);
            clCrankCatch = DepartureSfx.Crank(1.0f, true); clIdle = DepartureSfx.Idle();

            if (shovel)
            {
                Spotify(shovel.gameObject, Spot.Shovel, 2.0f);
                shovelRenderer = shovel.GetComponent<Renderer>();
                shovelLongLocal = Quaternion.Inverse(shovel.rotation) * Vector3.up;       // it stands upright by the door
                if (shovelRenderer) topFromPivot = Mathf.Max(0.05f, shovelRenderer.bounds.max.y - shovel.position.y);
            }
            if (!coat) { var cg = GameObject.Find("Coat_Black"); if (cg) coat = cg.transform; }
            if (coat) Spotify(coat.gameObject, Spot.Coat, 2.2f);
            var gate = new GameObject("Doorway_Gate");
            gate.layer = 2;   // Ignore Raycast: never steals the interaction ray
            gate.transform.position = doorwayCenter;
            doorway = gate.AddComponent<BoxCollider>(); doorway.size = doorwaySize;
            if (car)
            {
                foreach (var h in car.GetComponentsInChildren<HingedOpenable>(true))
                {
                    if (h.name == "Wagon_Driver_FrontDoor") driverDoor = h;
                    else if (h.name == "Wagon_Liftgate") liftgate = h;
                }
                var sig = new System.Collections.Generic.List<Renderer>();
                foreach (var r in car.GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("Wagon_Signal_")) sig.Add(r);
                signals = sig.ToArray();
                MakeSignals();
                var audio = new GameObject("DepartureCarAudio");
                audio.transform.SetParent(car, false);
                audio.transform.position = car.position + Vector3.up * 0.6f;
                carSrc = Source(audio, 1f, 2f, 30f, 0.9f);
                engineSrc = Source(audio, 0.6f, 1.5f, 40f, 0.85f);
            }
            if (cargoMount && car) Trigger("Spot_CargoShovel", cargoMount.position + Vector3.up * 0.2f, new Vector3(1.2f, 0.4f, 0.8f), Spot.Cargo);
            if (driverSeat && car) Trigger("Spot_DriverSeat", driverSeat.position + new Vector3(0.21f, 0.27f, -0.19f), new Vector3(0.35f, 0.8f, 0.9f), Spot.Seat);
        }

        void Start()
        {
            if (player && player.cam)
            {
                var go = new GameObject("DepartureHandAudio");
                go.transform.SetParent(player.cam.transform, false);
                handSrc = Source(go, 0f, 1f, 10f, 0.6f);
            }
            // the car is locked until the key fob: doors and liftgate say "Заперто"
            if (car)
            {
                var locks = new System.Collections.Generic.List<HingedOpenable>();
                foreach (var h in car.GetComponentsInChildren<HingedOpenable>(true))
                    if (h.name.Contains("Door") || h.name.Contains("Liftgate")) { h.locked = true; locks.Add(h); }
                carLocks = locks.ToArray();
            }
        }

        void OnDestroy()
        {
            if (I == this) I = null;
            if (signalOn) Destroy(signalOn);
        }

        void Spotify(GameObject go, Spot s, float reach)
        {
            var p = go.GetComponent<DepartureSpot>();
            if (!p) p = go.AddComponent<DepartureSpot>();
            p.dep = this; p.spot = s; p.maxDistance = reach;
        }

        void Trigger(string name, Vector3 pos, Vector3 size, Spot s)
        {
            var go = new GameObject(name);
            go.transform.SetParent(car, true);
            go.transform.SetPositionAndRotation(pos, Quaternion.identity);
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = size;
            Spotify(go, s, 2.2f);
        }

        static AudioSource Source(GameObject go, float blend, float min, float max, float vol)
        {
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.spatialBlend = blend; a.volume = vol;
            a.minDistance = min; a.maxDistance = max; a.rolloffMode = AudioRolloffMode.Linear;
            return a;
        }

        static void Toast(string m, float s) { if (MobileControls.I) MobileControls.I.Toast(m, s); }
        void Fire(string what) { if (Progress != null) Progress(what); }
        static void Play(AudioSource src, AudioClip c) { if (src && c) src.PlayOneShot(c); }

        float CarDistance(Vector3 p)
        {
            if (!car) return float.MaxValue;
            var d = p - car.position; d.y = 0f;
            return d.magnitude;
        }

        // ---------- flow ----------
        void Update()
        {
            var gs = GameState.I;
            if (gs == null || !player) return;
            // like the kitchen mug: the shovel in hand is only drawn while walking (not behind the phone)
            if (ShovelHeld && shovel && !busy) shovel.gameObject.SetActive(gs.Mode == PlayMode.Walking);
            if (gs.Mode != PlayMode.Walking || gs.Paused) return;

            var gear = HouseGearUp.I;
            Vector3 p = player.transform.position;
            bool leave = CanLeave, inside = p.z > doorwayCenter.z;
            if (doorway) doorway.enabled = !leave && inside;   // never shuts the player outside
            if (!leave && inside && p.z < doorwayCenter.z + 0.9f && Mathf.Abs(p.x - doorwayCenter.x) < 0.9f && Time.time - doorHintT > 5f)
            {
                doorHintT = Time.time;
                Toast(LeaveBlock(CoatOn), 3.5f);
            }
            if (!outsideHint && gear != null && gear.Ready && !ShovelHeld && !ShovelStowed && p.z < frontWallZ)
            {
                outsideHint = true;
                Toast("Возьмите лопату · она стоит у двери", 4f);
            }
            if (!nearHint && !Unlocked && gear != null && gear.HasKeys && p.z < frontWallZ && CarDistance(p) <= fobRange * 0.6f)
            {
                nearHint = true;
                Toast("Машина заперта · откройте её брелоком", 4f);
            }
        }

        // Buttons: the key fob (secondary, near the locked car) and "Завести" in the driver's seat.
        // They are re-asserted every frame because the kitchen and the director also drive these buttons.
        void LateUpdate()
        {
            var gs = GameState.I; var mc = MobileControls.I;
            if (gs == null || mc == null || !player) return;
            if (Driving && !Done) Rumble();

            var gear = HouseGearUp.I; var k = KitchenSnack.I;
            bool fob = gs.Mode == PlayMode.Walking && !gs.Paused && !busy && !player.Busy && !Unlocked
                && gear != null && gear.HasKeys && player.transform.position.z < frontWallZ   // outside only
                && CarDistance(player.transform.position) <= fobRange
                && (k == null || k.HeldItem == KitchenSnack.Held.None);   // the kitchen owns that button while something is in hand
            string sec = mc.SecondaryShown;
            if (fob && sec != FobLabel) mc.SetSecondary(FobLabel, UseFob);
            else if (!fob && sec == FobLabel) mc.SetSecondary(null, null);

            if (gs.Mode == PlayMode.InCar && Seated && !Done)
            {
                // the cabin control under the crosshair (radio, lights, glovebox) takes the button over "Завести"
                var cab = CarCabin.I;
                string cabin = cab != null && !cranking && !Driving ? cab.FocusLabel : null;
                string want = cabin ?? (cranking || Driving ? null : EngineRunning ? DriveLabel : StartLabel);
                if (mc.ActionShown != want)
                {
                    if (want == null) mc.SetAction(null, null);
                    else if (cabin != null) mc.SetAction(want, cab.UseFocus);
                    else if (want == DriveLabel) mc.SetAction(want, Drive);
                    else mc.SetAction(want, TryStart);
                }
            }
        }

        // ---------- prompts ----------
        public string PromptFor(Spot s)
        {
            if (busy || Done || (player && player.Busy)) return null;
            var gear = HouseGearUp.I;
            switch (s)
            {
                case Spot.Shovel:
                    if (ShovelHeld || ShovelStowed || gear == null || !gear.Ready) return null;
                    var k = KitchenSnack.I;
                    if (k != null && k.HeldItem != KitchenSnack.Held.None) return "Руки заняты · оставьте " + HeldName(k.HeldItem);
                    if (!CanLeave) return LeaveBlock(CoatOn);
                    return "Взять лопату";
                case Spot.Coat:
                    if (CoatOn || ShovelHeld) return null;
                    var kc = KitchenSnack.I;
                    if (kc != null && kc.HeldItem != KitchenSnack.Held.None) return "Руки заняты · оставьте " + HeldName(kc.HeldItem);
                    return CoatLabel;
                case Spot.Cargo:
                    if (!ShovelHeld || liftgate == null || !liftgate.IsOpen) return null;
                    return "Положить лопату";
                case Spot.Seat:
                    if (Seated || !Unlocked) return null;
                    if (!ShovelStowed) return ShovelHeld ? "Сначала лопату в багажник" : "Сначала возьмите лопату";
                    if (liftgate != null && liftgate.IsOpen) return "Сначала закройте багажник";
                    return "Сесть за руль";
            }
            return null;
        }

        public bool CanUse(Spot s)
        {
            var p = PromptFor(s);
            if (p == null) return false;
            switch (s)
            {
                case Spot.Shovel: return p == "Взять лопату";
                case Spot.Seat: return p == "Сесть за руль";
                case Spot.Coat: return p == CoatLabel;
                default: return true;
            }
        }

        static string HeldName(KitchenSnack.Held h)
        {
            switch (h)
            {
                case KitchenSnack.Held.Mug: return "кружку";
                case KitchenSnack.Held.Plate: return "тарелку";
                default: return "сэндвич";
            }
        }

        public void Use(Spot s)
        {
            if (!CanUse(s)) return;
            switch (s)
            {
                case Spot.Shovel: StartCoroutine(TakeShovel()); break;
                case Spot.Cargo: StartCoroutine(StowShovel()); break;
                case Spot.Seat: SitIn(); break;
                case Spot.Coat: PutOnCoat(); break;
            }
        }

        // ---------- coat ----------
        void PutOnCoat()
        {
            CoatOn = true;
            if (coat) coat.gameObject.SetActive(false);
            Play(handSrc, clRustle);
            Toast("Пальто надето", 2.5f);
            Fire("coat");
        }

        // ---------- shovel ----------
        IEnumerator TakeShovel()
        {
            busy = true; ShovelHeld = true;
            foreach (var c in shovel.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            SetShovelShadows(false);
            Play(handSrc, clShovel);
            shovel.SetParent(player.cam.transform, true);
            HeldItemView.Hold(player.cam, shovel.gameObject, true);      // drawn over the world: no clipping into walls or the car
            Vector3 lp0 = shovel.localPosition; Quaternion lr0 = shovel.localRotation;
            Vector3 blade = holdBlade.normalized;
            Quaternion lr1 = Quaternion.FromToRotation(shovelLongLocal, -blade);    // the handle end points back up to the hand
            Vector3 lp1 = holdTop + blade * topFromPivot;
            for (float a = 0f; a < 1f; a += Time.deltaTime / 0.45f)
            {
                float e = Mathf.SmoothStep(0f, 1f, a);
                shovel.localPosition = Vector3.Lerp(lp0, lp1, e);
                shovel.localRotation = Quaternion.Slerp(lr0, lr1, e);
                yield return null;
            }
            shovel.localPosition = lp1; shovel.localRotation = lr1;
            busy = false;
            Toast(Unlocked ? "Лопату — в багажник машины" : "Лопату — в багажник · машину откройте брелоком", 4f);
            Fire("shovel");
        }

        IEnumerator StowShovel()
        {
            busy = true;
            shovel.gameObject.SetActive(true);
            shovel.SetParent(car, true);
            Vector3 fromP = shovel.position; Quaternion fromR = shovel.rotation;
            // lying across the cargo floor, blade face down, tilted so the handle end rests on the deck too
            Quaternion toR = car.rotation * stowLocalRot;
            Vector3 toP = car.TransformPoint(stowLocalPos);
            // carried in over the bumper, then lowered straight down onto the deck: it never hangs in the air or
            // shows through the bodywork (back into the world layer early, before it reaches the car)
            Vector3 aboveP = toP + Vector3.up * 0.32f;
            for (float a = 0f; a < 1f; a += Time.deltaTime / 0.4f)
            {
                float e = Mathf.SmoothStep(0f, 1f, a);
                shovel.SetPositionAndRotation(Vector3.Lerp(fromP, aboveP, e), Quaternion.Slerp(fromR, toR, e));
                if (a >= 0.3f) HeldItemView.Hold(player.cam, shovel.gameObject, false);
                yield return null;
            }
            HeldItemView.Hold(player.cam, shovel.gameObject, false);
            for (float a = 0f; a < 1f; a += Time.deltaTime / 0.28f)
            {
                shovel.SetPositionAndRotation(Vector3.Lerp(aboveP, toP, a * a), toR);
                yield return null;
            }
            shovel.SetPositionAndRotation(toP, toR);
            HeldItemView.Hold(player.cam, shovel.gameObject, false);
            SetShovelShadows(true);
            ShovelHeld = false; ShovelStowed = true;
            Play(carSrc, clStow);
            busy = false;
            Toast("Лопата в багажнике · закройте его и садитесь за руль", 4f);
            Fire("stowed");
        }

        void SetShovelShadows(bool on)
        {
            foreach (var r in shovel.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        // ---------- key fob ----------
        void UseFob()
        {
            if (busy || Unlocked || (player && player.Busy)) return;
            StartCoroutine(Fob());
        }

        IEnumerator Fob()
        {
            busy = true;
            // the keys come out of the pocket for a moment
            var keys = HouseGearUp.I != null ? HouseGearUp.I.keys : null;
            Transform kParent = null; Vector3 kPos = Vector3.zero, kScale = Vector3.one; Quaternion kRot = Quaternion.identity;
            if (keys && player && player.cam)
            {
                kParent = keys.parent; kPos = keys.localPosition; kRot = keys.localRotation; kScale = keys.localScale;
                keys.SetParent(player.cam.transform, false);
                keys.localPosition = new Vector3(-0.15f, -0.14f, 0.34f);
                keys.localRotation = Quaternion.Euler(-20f, 160f, 10f);
                keys.gameObject.SetActive(true);
            }
            yield return new WaitForSeconds(0.3f);
            Unlocked = true;
            foreach (var h in carLocks) if (h) h.locked = false;
            Play(carSrc, clChirp);
            Fire("unlocked");
            yield return Blink(2);
            if (keys)
            {
                keys.gameObject.SetActive(false);
                keys.SetParent(kParent, false);
                keys.localPosition = kPos; keys.localRotation = kRot; keys.localScale = kScale;
            }
            busy = false;
            Toast(ShovelHeld ? "Машина открыта · багажник сзади" : "Машина открыта", 3f);
        }

        IEnumerator Blink(int n)
        {
            for (int i = 0; i < n; i++)
            {
                SetSignals(true); yield return new WaitForSeconds(0.32f);
                SetSignals(false); yield return new WaitForSeconds(0.24f);
            }
        }

        public bool SignalsOn { get; private set; }

        void SetSignals(bool on)
        {
            SignalsOn = on;
            for (int i = 0; i < signals.Length; i++) if (signals[i]) signals[i].sharedMaterial = on ? signalOn : signalOff[i];
            foreach (var l in signalLights) if (l) l.enabled = on;
        }

        void MakeSignals()
        {
            signalOff = new Material[signals.Length];
            for (int i = 0; i < signals.Length; i++) signalOff[i] = signals[i].sharedMaterial;
            if (signals.Length == 0 || !signalOff[0]) return;
            var amber = new Color(1f, 0.55f, 0.08f);
            signalOn = new Material(signalOff[0]) { name = "Wagon amber signal (lit)" };
            if (signalOn.HasProperty("_BaseColor")) signalOn.SetColor("_BaseColor", amber);
            if (signalOn.HasProperty("_Color")) signalOn.SetColor("_Color", amber);
            signalOn.EnableKeyword("_EMISSION");
            signalOn.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (signalOn.HasProperty("_EmissionColor")) signalOn.SetColor("_EmissionColor", amber * 6f);
            signalLights = new Light[signals.Length];
            for (int i = 0; i < signals.Length; i++)
            {
                var go = new GameObject(signals[i].name + "_Light");
                go.transform.SetParent(car, true);
                go.transform.position = signals[i].bounds.center;
                var l = go.AddComponent<Light>();
                l.type = LightType.Point; l.color = amber; l.range = 1.6f; l.intensity = 2.5f;
                l.shadows = LightShadows.None; l.enabled = false;
                signalLights[i] = l;
            }
        }

        // ---------- driver's seat and engine ----------
        void SitIn()
        {
            Seated = true;
            Vector3 fwd = driverSeat.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 eye = driverSeat.position + Vector3.up * seatEyeHeight - fwd * seatEyeBack;
            float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            player.EnterCarSeat(eye, yaw, seatPitch, 1.3f);
            StartCoroutine(CloseDriverDoor());
            Fire("seated");
        }

        IEnumerator CloseDriverDoor()
        {
            yield return new WaitForSeconds(1.0f);
            if (driverDoor && driverDoor.IsOpen) { driverDoor.SetOpen(false); yield return new WaitForSeconds(0.55f); }
            Play(carSrc, clDoor);
        }

        public void TryStart()
        {
            if (cranking || EngineRunning || Done || !Seated || GameState.I == null || GameState.I.Mode != PlayMode.InCar) return;
            StartCoroutine(Crank());
        }

        IEnumerator Crank()
        {
            cranking = true; StartAttempts++;
            bool catches = StartAttempts > failedStarts;
            var clip = catches ? clCrankCatch : clCrankFail;
            Play(engineSrc, clip);
            Fire("attempt");
            yield return new WaitForSeconds(clip ? clip.length : 1.5f);
            if (!catches)
            {
                cranking = false;
                Toast(StartAttempts == 1 ? "Не завелась · мороз, попробуйте ещё раз" : "Опять нет… ещё разок", 3f);
                yield break;
            }
            EngineRunning = true;
            if (engineSrc) { engineSrc.clip = clIdle; engineSrc.loop = true; engineSrc.Play(); }
            Fire("started");
            cranking = false;
            Toast("Завелась · можно ехать", 3f);
        }

        // "Поехать": the engine revs up, the speedometer climbs, then the fade and the card.
        public void Drive()
        {
            if (!EngineRunning || Driving || Done || cranking || GameState.I == null || GameState.I.Mode != PlayMode.InCar) return;
            StartCoroutine(DriveOff());
        }

        float driveU;

        // Pulling away: the head tips back with the first pull, then the road rumbles harder as speed builds.
        // Applied after PlayerController.Update has set the seat pose this frame, so nothing accumulates.
        void Rumble()
        {
            if (!player.cam || GameState.I.Mode != PlayMode.InCar) return;
            float t = Time.time, amp = 0.6f + 1.2f * driveU;   // degrees
            float pull = -1.2f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, driveU * 2.5f));
            var c = player.cam.transform;
            c.rotation = c.rotation * Quaternion.Euler(
                pull + amp * (Mathf.PerlinNoise(t * 9f, 0.1f) - 0.5f),
                amp * (Mathf.PerlinNoise(0.3f, t * 7f) - 0.5f),
                0.6f * amp * (Mathf.PerlinNoise(t * 6f, 0.9f) - 0.5f));
        }

        IEnumerator DriveOff()
        {
            Driving = true;
            if (MobileControls.I) MobileControls.I.SetAction(null, null);
            Fire("drive");
            float p0 = engineSrc ? engineSrc.pitch : 1f, v0 = engineSrc ? engineSrc.volume : 1f;
            float len = Mathf.Max(0.5f, driveBeforeFade);
            for (float t = 0f; t < len; t += Time.deltaTime)
            {
                // first gear: revs climb, ease off at the shift, then pull again
                float u = t / len; driveU = u;
                float rev = u < 0.55f ? Mathf.SmoothStep(0f, 1f, u / 0.55f) : Mathf.Lerp(0.55f, 0.9f, Mathf.SmoothStep(0f, 1f, (u - 0.55f) / 0.45f));
                if (engineSrc) { engineSrc.pitch = p0 * (1f + 0.75f * rev); engineSrc.volume = v0 * (1f + 0.25f * rev); }
                yield return null;
            }
            Done = true;
            if (Endings.I != null) Endings.I.ShowCard(cardTitle);
            Fire("card");
        }
    }

    // Synthesized sounds of step 6 (22 kHz mono, generated once at load).
    static class DepartureSfx
    {
        const int Rate = 22050;
        const float TAU = Mathf.PI * 2f;
        static readonly System.Random rng = new System.Random(23);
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

        static float Thud(float t, float hz, float decay) { return t < 0f ? 0f : Mathf.Sin(TAU * hz * t) * Mathf.Exp(-t * decay); }
        static float Ring(float t, float hz, float decay) { return t < 0f ? 0f : (Mathf.Sin(TAU * hz * t) + 0.35f * Mathf.Sin(TAU * hz * 2.76f * t)) * Mathf.Exp(-t * decay); }

        // Coat taken off the peg and pulled on: a few soft fabric swishes.
        public static AudioClip Rustle()
        {
            float lp = 0f;
            return Make("rustle", 1.1f, t =>
            {
                float n = N(); lp += (n - lp) * 0.35f;
                float env = Mathf.Exp(-Mathf.Pow((t - 0.15f) / 0.08f, 2f)) + 0.8f * Mathf.Exp(-Mathf.Pow((t - 0.45f) / 0.12f, 2f))
                          + 0.6f * Mathf.Exp(-Mathf.Pow((t - 0.8f) / 0.1f, 2f));
                return 0.4f * env * (0.6f * lp + 0.4f * (n - lp));
            });
        }

        // Shovel lifted off the porch boards: a short scrape and the blade ringing.
        public static AudioClip Shovel()
        {
            float lp = 0f;
            return Make("shovel", 0.7f, t =>
            {
                lp += (N() - lp) * 0.25f;
                float scrape = lp * 1.6f * Mathf.Exp(-t * 9f) * Mathf.Min(1f, t * 60f);
                return scrape + 0.25f * Ring(t - 0.12f, 820f, 7f) + 0.12f * Ring(t - 0.12f, 1370f, 9f);
            });
        }

        // Shovel laid on the cargo floor: a dull thud and a metallic clank.
        public static AudioClip Stow()
        {
            float lp = 0f;
            return Make("stow", 0.8f, t =>
            {
                lp += (N() - lp) * 0.2f;
                return 0.7f * Thud(t, 75f, 18f) + lp * 0.6f * Mathf.Exp(-t * 30f) + 0.22f * Ring(t - 0.03f, 640f, 8f) + 0.1f * Ring(t - 0.05f, 1520f, 11f);
            });
        }

        // Key fob: lock actuators clunk, then two short chirps.
        public static AudioClip Chirp()
        {
            return Make("chirp", 0.55f, t =>
            {
                float s = 0.55f * Thud(t, 95f, 35f) + 0.25f * Thud(t - 0.02f, 160f, 50f);
                for (int i = 0; i < 2; i++)
                {
                    float b = t - 0.08f - i * 0.17f;
                    if (b < 0f || b > 0.09f) continue;
                    float env = Mathf.Min(1f, b * 300f) * Mathf.Min(1f, (0.09f - b) * 300f);
                    float tone = Mathf.Sin(TAU * 2750f * b);
                    s += 0.35f * env * (tone + 0.3f * Mathf.Sign(tone));
                }
                return s;
            });
        }

        // Car door shut from inside.
        public static AudioClip Door()
        {
            float lp = 0f;
            return Make("cardoor", 0.5f, t =>
            {
                lp += (N() - lp) * 0.12f;
                return 0.9f * Thud(t, 62f, 14f) + lp * 1.2f * Mathf.Exp(-t * 25f) + 0.1f * Ring(t, 410f, 20f);
            });
        }

        // Starter motor turning a cold engine: a whine pulsing with every compression stroke.
        // catches: after 'crank' seconds the engine fires, revs up and settles near idle.
        public static AudioClip Crank(float crank, bool catches)
        {
            float dur = catches ? crank + 1.2f : crank + 0.25f;
            float ph = 0f, lp = 0f;
            return Make(catches ? "crank_catch" : "crank_fail", dur, t =>
            {
                lp += (N() - lp) * 0.3f;
                float s = 0f;
                if (t < crank + 0.2f)
                {
                    float slow = t > crank ? 1f - (t - crank) / 0.2f : 1f;           // the starter lets go
                    float comp = Mathf.Pow(Mathf.Abs(Mathf.Sin(Mathf.PI * 4.6f * t)), 0.6f);
                    float whine = Mathf.Sin(TAU * 150f * t) + 0.45f * Mathf.Sin(TAU * 300f * t) + 0.2f * Mathf.Sin(TAU * 610f * t);
                    s += slow * (0.28f * whine * (0.45f + 0.55f * comp) + 0.35f * lp * comp + 0.3f * Mathf.Sin(TAU * 55f * t) * comp);
                }
                if (catches && t > crank)
                {
                    float e = t - crank;
                    float rev = e < 0.45f ? Mathf.Lerp(9f, 22f, e / 0.45f) : Mathf.Lerp(22f, 13f, Mathf.Clamp01((e - 0.45f) / 0.6f));
                    ph += TAU * rev / Rate;
                    float amp = Mathf.Min(1f, e * 6f) * (e < 0.45f ? 1f : Mathf.Lerp(1f, 0.75f, Mathf.Clamp01((e - 0.45f) / 0.6f)));
                    s += amp * Engine(ph, lp);
                }
                return s;
            });
        }

        // One second of idle (13 Hz crank, 26 Hz firing); seamless loop.
        public static AudioClip Idle()
        {
            int n = Rate, k = Rate / 20;
            var noise = new float[n + k];
            float lp = 0f;
            for (int i = 0; i < noise.Length; i++) { lp += (N() - lp) * 0.3f; noise[i] = lp; }
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float w = i < k ? noise[i] * (i / (float)k) + noise[n + i] * (1f - i / (float)k) : noise[i];
                d[i] = Mathf.Clamp(0.75f * Engine(TAU * 13f * i / Rate, w), -1f, 1f);
            }
            var c = AudioClip.Create("idle", n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        // Engine tone for crank phase 'ph' (radians): firing pulses (2nd order) with harmonics and breath.
        static float Engine(float ph, float noise)
        {
            float s = 0f;
            for (int h = 1; h <= 24; h++)
            {
                float a = (h % 2 == 0 ? 1f : 0.35f) / Mathf.Pow(h, 0.75f);
                s += a * Mathf.Sin(h * ph + h * 1.7f);
            }
            float pulse = 0.5f + 0.5f * Mathf.Sin(2f * ph);
            return 0.16f * s + 0.35f * noise * pulse;
        }
    }
}
