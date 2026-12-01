using System.Collections;
using UnityEngine;

namespace Sputnik
{
    // First-person hero: at the PC (mini-game / desktop), seated fallback, walking with head bob and footsteps.
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public Camera cam;
        [Header("Anchors (baked from Blender)")]
        public Vector3 seatedEye; public float seatedYaw, seatedPitch;
        public Vector3 monitorEye; public float monitorYaw, monitorPitch;   // fallback when no ScreenSurface
        public Vector3 standFeet; public float standYaw;
        [Header("Monitor framing")]
        public ScreenSurface monitorSurface;
        [Range(0.5f, 1f)] public float monitorFill = 0.86f;
        [Header("Walking")]
        public float walkSpeed = 1.55f;
        public float backwardFactor = 0.7f;
        public float acceleration = 7f, deceleration = 9f;   // in walkSpeed units per second
        public float eyeHeight = 1.62f;
        public float gravity = -9.81f;
        [Header("Head bob")]
        public bool headBob = true;
        public float strideLength = 0.72f;                    // metres per step
        public float bobVertical = 0.026f, bobLateral = 0.016f, bobRoll = 0.45f, bobNod = 0.35f;
        public AudioSource footAudio;
        [Header("Running")]
        public float runSpeed = 3.3f;                         // indoor jog, m/s (forward only)
        public float runStride = 1.05f;                       // metres per step while running
        public float runBobScale = 1.7f;                      // head bob amplitude multiplier at full run
        public float runFovKick = 6f;                         // extra degrees of FOV at full run
        public float runStepVolume = 1.4f;
        [Header("Crouching")]
        public float crouchEyeHeight = 1.0f;
        public float crouchHeight = 1.15f;                    // CharacterController height while crouched (standing 1.8)
        public float crouchSpeed = 0.75f;                     // m/s, sneaking
        public float crouchStride = 0.5f;
        public float crouchBobScale = 0.6f;
        public float crouchStepVolume = 0.3f;                 // quieter steps
        public float crouchTime = 0.28f;                      // seconds to go down / up
        [Header("Seated look limits")]
        public float seatedYawLimit = 75f, seatedPitchUp = 40f, seatedPitchDown = 55f;
        [Header("Car seat look limits")]
        public float carYawLimit = 70f, carPitchUp = 25f, carPitchDown = 40f;

        CharacterController cc;
        float yaw, pitch, vy;
        float seatYawOff, seatPitchOff;
        Vector3 carEye; float carYaw, carPitch;
        Vector3 planarVel;
        float stepPhase, bobWeight; int lastStep;
        AudioClip[] steps;
        bool busy;
        float baseFov = -1f, runBlend; bool runHintShown;
        bool crouched; float crouchBlend, blockedHintT = -10f;
        const float StandHeight = 1.8f;

        public bool Crouched => crouched;
        public float CrouchBlend => crouchBlend;
        public float ColliderHeight => cc ? cc.height : StandHeight;

        public bool Busy => busy;
        public Vector3 EyePosition => cam.transform.position;
        public float BobWeight => bobWeight;
        public float Speed => planarVel.magnitude;
        public int StepCount => lastStep;
        public float RunBlend => runBlend;
        public bool Running => runBlend > 0.5f;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (cam) baseFov = cam.fieldOfView;
            cc.height = 1.8f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.9f, 0);
            cc.stepOffset = 0.3f; cc.slopeLimit = 50f; cc.skinWidth = 0.02f;
            if (!footAudio)
            {
                footAudio = gameObject.AddComponent<AudioSource>();
                footAudio.playOnAwake = false; footAudio.spatialBlend = 0f; footAudio.volume = 0.35f;
            }
            steps = new[] { StepClip(1), StepClip(2), StepClip(3), StepClip(4) };
        }

        void Start()
        {
            var m = GameState.I.Mode;
            cc.enabled = false;
            if (m == PlayMode.MiniGame || m == PlayMode.Desktop) { var p = MonitorPose(); PlaceCam(p.position, p.rotation); }
            else if (m == PlayMode.Seated) PlaceCam(seatedEye, Quaternion.Euler(seatedPitch, seatedYaw, 0));
            else { transform.position = standFeet; yaw = standYaw; pitch = 0; cc.enabled = true; }
        }

        // Camera pose that frames the monitor display on any phone aspect ratio.
        public Pose MonitorPose()
        {
            if (monitorSurface) return monitorSurface.FramingPose(cam, seatedEye, monitorFill);
            return new Pose(monitorEye, Quaternion.Euler(monitorPitch, monitorYaw, 0));
        }

        void PlaceCam(Vector3 p, Quaternion r)
        {
            cam.transform.SetPositionAndRotation(p, r);
            SetYawPitch(r);
        }

        void SetYawPitch(Quaternion r)
        {
            var d = r * Vector3.forward;
            yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        void Update()
        {
            if (GameState.I.Paused || busy) return;
            var mc = MobileControls.I;
            var look = mc ? mc.LookDelta : Vector2.zero;
            switch (GameState.I.Mode)
            {
                case PlayMode.Seated:
                    seatYawOff = Mathf.Clamp(seatYawOff + look.x, -seatedYawLimit, seatedYawLimit);
                    seatPitchOff = Mathf.Clamp(seatPitchOff - look.y, -seatedPitchUp, seatedPitchDown);
                    cam.transform.SetPositionAndRotation(seatedEye, Quaternion.Euler(seatedPitch + seatPitchOff, seatedYaw + seatYawOff, 0));
                    break;
                case PlayMode.InCar:
                    seatYawOff = Mathf.Clamp(seatYawOff + look.x, -carYawLimit, carYawLimit);
                    seatPitchOff = Mathf.Clamp(seatPitchOff - look.y, -carPitchUp, carPitchDown);
                    cam.transform.SetPositionAndRotation(carEye, Quaternion.Euler(carPitch + seatPitchOff, carYaw + seatYawOff, 0));
                    break;
                case PlayMode.Walking:
                    Walk(mc, look);
                    break;
            }
        }

        void Walk(MobileControls mc, Vector2 look)
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, -80f, 80f);

            var mv = mc ? mc.Move : Vector2.zero;
            if (mv.sqrMagnitude > 1f) mv.Normalize();

            // crouch: toggled by the button; with no head room the player stays down (button keeps saying "Встать")
            bool wantCrouch = mc && mc.CrouchWanted;
            if (!wantCrouch && crouched && !CanStand())
            {
                wantCrouch = true;
                if (mc) { mc.SetCrouchWanted(true); if (Time.time - blockedHintT > 4f) { blockedHintT = Time.time; mc.Toast("Здесь не выпрямиться", 2f); } }
            }
            crouched = wantCrouch;
            crouchBlend = Mathf.MoveTowards(crouchBlend, crouched ? 1f : 0f, dt / Mathf.Max(0.05f, crouchTime));
            float ch = Mathf.SmoothStep(0f, 1f, crouchBlend);
            float h = Mathf.Lerp(StandHeight, crouchHeight, ch);
            if (Mathf.Abs(cc.height - h) > 1e-4f) { cc.height = h; cc.center = new Vector3(0f, h * 0.5f, 0f); }

            // run only forward-ish; strafing and backing up stay at walking pace; no running while crouched
            bool wantRun = mc && mc.Run && mv.y > 0.3f && !crouched;
            float speed = wantRun ? runSpeed : walkSpeed * (mv.y < -0.2f ? backwardFactor : 1f);
            if (crouched) speed = crouchSpeed * (mv.y < -0.2f ? backwardFactor : 1f);
            if (!runHintShown && mc && mv.sqrMagnitude > 0.04f)
            {
                runHintShown = true;
                mc.Toast(Application.isMobilePlatform ? "Бег · отведите стик до упора вперёд" : "Бег · удерживайте Shift", 3f);
            }
            var target = Quaternion.Euler(0, yaw, 0) * new Vector3(mv.x, 0, mv.y) * speed;
            float rate = (target.sqrMagnitude >= planarVel.sqrMagnitude ? acceleration : deceleration) * walkSpeed;
            planarVel = Vector3.MoveTowards(planarVel, target, rate * dt);

            vy = cc.isGrounded ? -1f : vy + gravity * dt;
            var before = transform.position;
            cc.Move((planarVel + Vector3.up * vy) * dt);
            var moved = transform.position - before; moved.y = 0;
            float actual = moved.magnitude / dt;
            // pushing into a wall: don't keep building speed against it
            if (planarVel.magnitude > 0.2f && actual < planarVel.magnitude * 0.5f) planarVel = moved / dt;

            // head bob: vertical dip at every foot strike, lateral sway once per stride
            float k = Mathf.Clamp01(actual / walkSpeed);
            bobWeight = Mathf.MoveTowards(bobWeight, cc.isGrounded ? k : 0f, dt * 3f);
            float rk = runSpeed > walkSpeed ? Mathf.Clamp01((actual - walkSpeed) / (runSpeed - walkSpeed)) : 0f;
            runBlend = Mathf.MoveTowards(runBlend, cc.isGrounded ? rk : 0f, dt * 4f);
            float stride = Mathf.Lerp(Mathf.Lerp(strideLength, runStride, runBlend), crouchStride, ch);
            if (actual > 0.05f) stepPhase += actual * dt / stride * Mathf.PI;
            int step = Mathf.FloorToInt(stepPhase / Mathf.PI);
            if (step != lastStep) { lastStep = step; if (bobWeight > 0.3f) Footstep(); }

            var eye = transform.position + Vector3.up * Mathf.Lerp(eyeHeight, crouchEyeHeight, ch);
            float roll = 0f, nod = 0f;
            if (headBob && bobWeight > 0.001f)
            {
                float w = bobWeight * Mathf.Lerp(1f, runBobScale, runBlend) * Mathf.Lerp(1f, crouchBobScale, ch);
                float vert = -Mathf.Cos(2f * stepPhase) * bobVertical * w;
                float lat = Mathf.Sin(stepPhase) * bobLateral * w;
                eye += Vector3.up * vert + Quaternion.Euler(0, yaw, 0) * Vector3.right * lat;
                roll = -Mathf.Sin(stepPhase) * bobRoll * w;
                nod = -Mathf.Cos(2f * stepPhase) * bobNod * w;
            }
            if (baseFov > 0f) cam.fieldOfView = baseFov + runFovKick * runBlend;
            cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch + nod, yaw, roll));
        }

        void Footstep()
        {
            if (!footAudio || steps == null) return;
            footAudio.pitch = Random.Range(0.88f, 1.08f) + 0.1f * runBlend;
            footAudio.PlayOneShot(steps[Random.Range(0, steps.Length)], Random.Range(0.75f, 1f) * Mathf.Lerp(1f, runStepVolume, runBlend) * Mathf.Lerp(1f, crouchStepVolume, crouchBlend));
        }

        // Room for the standing capsule above the current position (own collider and held things ignored).
        public bool CanStand()
        {
            float r = cc.radius - 0.03f;
            Vector3 p = transform.position;
            var hits = Physics.OverlapCapsule(p + Vector3.up * (r + 0.12f), p + Vector3.up * (StandHeight - r), r, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h == cc || h.transform.IsChildOf(transform) || (cam && h.transform.IsChildOf(cam.transform))) continue;
                return false;
            }
            return true;
        }

        void ResetCrouch()
        {
            crouched = false; crouchBlend = 0f;
            cc.height = StandHeight; cc.center = new Vector3(0f, StandHeight * 0.5f, 0f);
            if (MobileControls.I) MobileControls.I.ResetCrouch();
        }

        // Soft muffled step on a wooden / carpeted floor.
        static AudioClip StepClip(int seed)
        {
            int rate = 22050, n = (int)(rate * 0.16f);
            var d = new float[n];
            var r = new System.Random(seed * 7919);
            float lp = 0f, lp2 = 0f;
            float thumpHz = 62f + seed * 6f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(r.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.12f;
                lp2 += (lp - lp2) * 0.3f;
                float env = Mathf.Exp(-t * 38f) * Mathf.Min(1f, t * 400f);
                float thump = Mathf.Sin(2f * Mathf.PI * thumpHz * t) * Mathf.Exp(-t * 45f) * 0.5f;
                d[i] = Mathf.Clamp((lp2 * 2.4f + thump) * env, -1f, 1f);
            }
            var c = AudioClip.Create("step" + seed, n, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        // ---------- transitions ----------
        public void EnterMiniGame() { if (busy) return; var p = MonitorPose(); StartCoroutine(Blend(p.position, p.rotation, 0.45f, PlayMode.MiniGame, false)); }
        public void EnterDesktop() { if (busy) return; var p = MonitorPose(); StartCoroutine(Blend(p.position, p.rotation, 0.45f, PlayMode.Desktop, false)); }
        // Desktop <-> SHIFT END fullscreen: same camera pose, only the screen content changes.
        public void EnterGameFromDesktop() { if (!busy) GameState.I.SetMode(PlayMode.MiniGame); }
        public void ExitGameToDesktop() { if (!busy) GameState.I.SetMode(PlayMode.Desktop); }
        public void LeaveMiniGame() { ExitGameToDesktop(); }

        public void StandUp()
        {
            if (busy) return;
            var eye = standFeet + Vector3.up * eyeHeight;
            StartCoroutine(Blend(eye, Quaternion.Euler(5f, standYaw, 0), 1.1f, PlayMode.Walking, true));
        }

        public void SitDown()
        {
            if (busy) return;
            seatYawOff = seatPitchOff = 0;
            cc.enabled = false;
            planarVel = Vector3.zero; bobWeight = 0;
            ResetRun();   // monitor framing depends on the camera FOV
            ResetCrouch();
            var p = MonitorPose();
            StartCoroutine(Blend(p.position, p.rotation, 1.1f, PlayMode.Desktop, false));
        }

        // Driver's seat (scene 01, step 6): the camera moves in, the body stays parked outside.
        public void EnterCarSeat(Vector3 eye, float yawDeg, float pitchDeg, float dur)
        {
            if (busy) return;
            seatYawOff = seatPitchOff = 0;
            carEye = eye; carYaw = yawDeg; carPitch = pitchDeg;
            cc.enabled = false;
            planarVel = Vector3.zero; bobWeight = 0;
            ResetCrouch();
            StartCoroutine(Blend(eye, Quaternion.Euler(pitchDeg, yawDeg, 0), dur, PlayMode.InCar, false));
        }

        void ResetRun()
        {
            runBlend = 0f;
            if (baseFov > 0f) cam.fieldOfView = baseFov;
        }

        IEnumerator Blend(Vector3 toPos, Quaternion toRot, float dur, PlayMode after, bool walkAfter)
        {
            busy = true;
            ResetRun();
            GameState.I.SetMode(PlayMode.Interface);
            var fromPos = cam.transform.position;
            var fromRot = cam.transform.rotation;
            float lift = Mathf.Abs(toPos.y - fromPos.y) > 0.3f ? 0.06f : 0f;
            for (float t = 0; t < 1f; t += Time.deltaTime / dur)
            {
                float s = Mathf.SmoothStep(0, 1, t);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, toPos, s) + Vector3.up * Mathf.Sin(s * Mathf.PI) * lift,
                    Quaternion.Slerp(fromRot, toRot, s));
                yield return null;
            }
            cam.transform.SetPositionAndRotation(toPos, toRot);
            SetYawPitch(toRot);
            if (walkAfter)
            {
                cc.enabled = false;
                transform.position = standFeet;
                cc.enabled = true;
                planarVel = Vector3.zero; bobWeight = 0; vy = 0;
            }
            busy = false;
            GameState.I.SetMode(after);
        }
    }
}
