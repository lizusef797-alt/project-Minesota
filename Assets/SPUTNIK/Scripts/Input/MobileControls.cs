using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Sputnik
{
    // Touch HUD for Android, built at runtime: dynamic stick (left), look pad (right),
    // context buttons, fire button, crosshair, pause menu, toasts.
    // Keyboard/mouse fallback for editor testing: WASD, Shift (run), C / Ctrl (crouch), E, Tab, Space, Esc.
    [DefaultExecutionOrder(-50)]
    public class MobileControls : MonoBehaviour
    {
        public static MobileControls I { get; private set; }

        [Range(0.2f, 3f)] public float lookSensitivity = 1f;

        public Vector2 Move { get; private set; }
        public Vector2 LookDelta { get; private set; }   // degrees this frame (yaw, pitch)
        public bool FireHeld { get; private set; }
        public bool FirePressed { get; private set; }
        public bool Run { get; private set; }             // sprint: stick pushed to the rim (touch) or Shift held
        public bool CrouchWanted { get; private set; }    // toggle: "Присесть" button or C / Ctrl
        public bool CrouchShown => crouchBtn != null && crouchBtn.gameObject.activeInHierarchy;
        Button crouchBtn; Text crouchLabel;

        Canvas canvas;
        RectTransform stickArea, stickBase, stickKnob, lookPad, screenTouch;
        // Raw touches on the free screen area (phase 0 down / 1 drag / 2 up, pointer id, screen position).
        public event Action<int, int, Vector2> ScreenPointer;
        Button actionBtn, secondaryBtn, fireBtn, pauseBtn;
        Text actionLabel, secondaryLabel, toastText, clockText;
        GameObject crosshair, pausePanel;
        RectTransform hudRoot, safeArea;
        bool ctxSuppressed, actOn, secOn;
        Action onAction, onSecondary;
        float toastUntil;
        Vector2 lookAccum;
        bool firePressedLatch, touchFire;
        int stickPointer = int.MinValue;
        bool stickRun;
        Vector2 stickOrigin;
        const float StickRadius = 120f;

        static Sprite circle, rounded;
        static Font font;

        void Awake()
        {
            I = this;
            EnsureEventSystem();
            Build();
        }

        void OnDestroy() { if (I == this) I = null; if (GameState.I != null) GameState.I.PauseChanged -= OnPauseChanged; }

        // The menu follows every pause source, including Android sending the app to background.
        void Start() { if (GameState.I != null) { GameState.I.PauseChanged += OnPauseChanged; OnPauseChanged(GameState.I.Paused); } }
        void OnPauseChanged(bool p) { if (pausePanel) pausePanel.SetActive(p); if (p) ResetStick(); }

        // ---------- public API used by gameplay ----------
        public void SetAction(string label, Action cb) { actOn = SetButton(actionBtn, actionLabel, label, cb, ref onAction); }
        public void SetSecondary(string label, Action cb) { secOn = SetButton(secondaryBtn, secondaryLabel, label, cb, ref onSecondary); }
        public string ActionShown => actOn ? actionLabel.text : null;
        public string SecondaryShown => secOn ? secondaryLabel.text : null;
        public void ShowStick(bool on) { stickArea.gameObject.SetActive(on); if (!on) ResetStick(); }
        public void ShowLook(bool on) { lookPad.gameObject.SetActive(on); }
        public void ShowFire(bool on) { fireBtn.gameObject.SetActive(on); if (!on) { FireHeld = false; touchFire = false; } }
        public void ShowCrosshair(bool on) { crosshair.SetActive(on); }
        public void ShowHud(bool on) { canvas.enabled = on; }
        public void ShowScreenTouch(bool on) { if (screenTouch) screenTouch.gameObject.SetActive(on); }
        public void ShowCrouch(bool on) { if (crouchBtn) crouchBtn.gameObject.SetActive(on); }
        public void ToggleCrouch() { Ping(); CrouchWanted = !CrouchWanted; RefreshCrouch(); }
        public void ResetCrouch() { CrouchWanted = false; RefreshCrouch(); }
        public void SetCrouchWanted(bool on) { if (CrouchWanted == on) return; CrouchWanted = on; RefreshCrouch(); }

        void RefreshCrouch()
        {
            if (!crouchBtn) return;
            crouchLabel.text = CrouchWanted ? "Встать" : "Присесть";
            crouchBtn.GetComponent<Image>().color = CrouchWanted ? new Color(1f, 0.78f, 0.42f, 0.55f) : new Color(0.08f, 0.09f, 0.11f, 0.62f);
        }

        public void Toast(string msg, float seconds = 3f)
        {
            toastText.text = msg;
            toastText.transform.parent.gameObject.SetActive(true);
            toastUntil = Time.unscaledTime + seconds;
        }

        bool SetButton(Button b, Text t, string label, Action cb, ref Action slot)
        {
            slot = cb;
            bool on = !string.IsNullOrEmpty(label) && cb != null;
            b.gameObject.SetActive(on && !ctxSuppressed);
            if (on) t.text = label;
            return on;
        }

        // The phone hides the context buttons while it is open; gameplay keeps updating them underneath.
        public void SuppressContext(bool s)
        {
            ctxSuppressed = s;
            actionBtn.gameObject.SetActive(actOn && !s);
            secondaryBtn.gameObject.SetActive(secOn && !s);
        }

        // Overlay above the touch HUD but below the pause menu (the phone).
        public void AddOverlay(RectTransform rt)
        {
            rt.SetParent(hudRoot, false);
            rt.SetSiblingIndex(pausePanel.transform.GetSiblingIndex());
        }

        public void AddToSafeArea(RectTransform rt) { rt.SetParent(safeArea, false); }

        // ---------- per-frame ----------
        void LateUpdate()
        {
            // Consumers read LookDelta/FirePressed during Update; reset after.
            LookDelta = Vector2.zero;
            FirePressed = false;
        }

        void Update()
        {
            bool paused = GameState.I != null && GameState.I.Paused;
            Vector2 kbMove = Vector2.zero;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) kbMove.y += 1; if (kb.sKey.isPressed) kbMove.y -= 1;
                if (kb.dKey.isPressed) kbMove.x += 1; if (kb.aKey.isPressed) kbMove.x -= 1;
                if (kb.escapeKey.wasPressedThisFrame) TogglePause();
                if (!paused)
                {
                    if (kb.eKey.wasPressedThisFrame && actionBtn.gameObject.activeInHierarchy) InvokeAction();
                    if (kb.tabKey.wasPressedThisFrame && secondaryBtn.gameObject.activeInHierarchy) InvokeSecondary();
                    if (kb.spaceKey.wasPressedThisFrame && fireBtn.gameObject.activeInHierarchy) { firePressedLatch = true; Ping(); }
                    if ((kb.cKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame) && CrouchShown) ToggleCrouch();
                }
                if (kbMove != Vector2.zero) Ping();
            }
            if (stickPointer == int.MinValue && kbMove != Vector2.zero) Move = kbMove.normalized;
            else if (stickPointer == int.MinValue) Move = Vector2.zero;
            bool kbRun = kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
            Run = !paused && (stickPointer != int.MinValue ? stickRun : kbRun && kbMove != Vector2.zero);

            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed && !paused)
            {
                var d = mouse.delta.ReadValue();
                lookAccum += d;
                if (d != Vector2.zero) Ping();
            }

            float k = 180f / Mathf.Max(1, Screen.width) * 1.4f * lookSensitivity;
            LookDelta = paused ? Vector2.zero : new Vector2(lookAccum.x * k, lookAccum.y * k);
            lookAccum = Vector2.zero;
            FirePressed = firePressedLatch && !paused;
            firePressedLatch = false;
            FireHeld = fireBtn.gameObject.activeInHierarchy && !paused && (touchFire || (kb != null && kb.spaceKey.isPressed));

            if (toastUntil > 0 && Time.unscaledTime > toastUntil) { toastUntil = 0; toastText.transform.parent.gameObject.SetActive(false); }
            if (GameClock.I != null && clockText != null)
                clockText.text = GameClock.I.HouseTime + (Debug.isDebugBuild ? $"   t={GameClock.I.Elapsed:0.0}s" : "");
        }

        void Ping() { if (GameClock.I != null) GameClock.I.NotifyInput(); }
        void InvokeAction() { Ping(); onAction?.Invoke(); }
        void InvokeSecondary() { Ping(); onSecondary?.Invoke(); }

        public void TogglePause()
        {
            if (GameState.I == null) return;
            bool p = !GameState.I.Paused;
            GameState.I.SetPaused(p);
        }

        // ---------- stick / look / fire handlers ----------
        void StickDown(PointerEventData e)
        {
            if (stickPointer != int.MinValue) return;
            stickPointer = e.pointerId;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stickArea, e.position, null, out stickOrigin);
            stickBase.anchoredPosition = stickOrigin;
            stickKnob.anchoredPosition = stickOrigin;
            stickBase.gameObject.SetActive(true);
            Ping();
        }

        void StickDrag(PointerEventData e)
        {
            if (e.pointerId != stickPointer) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stickArea, e.position, null, out var p);
            var off = Vector2.ClampMagnitude(p - stickOrigin, StickRadius);
            stickKnob.anchoredPosition = stickOrigin + off;
            var m = off / StickRadius;
            Move = m.magnitude < 0.12f ? Vector2.zero : m;
            // sprint with hysteresis: engages at the rim pointing forward, releases once pulled back
            float mag = m.magnitude;
            bool run = stickRun ? (mag >= 0.8f && m.y >= 0.5f * mag) : (mag >= 0.95f && m.y >= 0.7f * mag);
            if (run != stickRun) { stickRun = run; TintStick(); }
        }

        void StickUp(PointerEventData e) { if (e.pointerId == stickPointer) ResetStick(); }

        void ResetStick()
        {
            stickPointer = int.MinValue;
            Move = Vector2.zero;
            if (stickRun) { stickRun = false; TintStick(); }
            if (stickBase != null) { stickBase.anchoredPosition = new Vector2(260, 260); stickKnob.anchoredPosition = stickBase.anchoredPosition; }
        }

        void TintStick()
        {
            if (stickKnob == null || stickBase == null) return;
            stickKnob.GetComponent<Image>().color = stickRun ? new Color(1f, 0.78f, 0.42f, 0.75f) : new Color(1, 1, 1, 0.42f);
            stickBase.GetComponent<Image>().color = stickRun ? new Color(1f, 0.78f, 0.42f, 0.28f) : new Color(1, 1, 1, 0.16f);
        }

        void LookDrag(PointerEventData e) { lookAccum += e.delta; Ping(); }

        // ---------- construction ----------
        static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(es);
        }

        void Build()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (circle == null) circle = MakeSprite(128, 64f, false);
            if (rounded == null) rounded = MakeSprite(64, 18f, true);

            var cgo = new GameObject("MobileHUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            RectTransform root = hudRoot = (RectTransform)cgo.transform;

            // full-screen touch surface behind all buttons (used by the PC desktop)
            screenTouch = Rect("ScreenTouch", root, Vector2.zero, Vector2.one);
            var stImg = screenTouch.gameObject.AddComponent<Image>(); stImg.color = new Color(0, 0, 0, 0);
            var st = screenTouch.gameObject.AddComponent<PointerRelay>();
            st.down = e => ScreenPointer?.Invoke(0, e.pointerId, e.position);
            st.drag = e => ScreenPointer?.Invoke(1, e.pointerId, e.position);
            st.up = e => ScreenPointer?.Invoke(2, e.pointerId, e.position);
            screenTouch.gameObject.SetActive(false);

            // safe area container
            RectTransform safe = safeArea = Rect("SafeArea", root, Vector2.zero, Vector2.one);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            // look pad: right 58% of screen
            lookPad = Rect("LookPad", safe, new Vector2(0.42f, 0f), Vector2.one);
            var lpImg = lookPad.gameObject.AddComponent<Image>(); lpImg.color = new Color(0, 0, 0, 0);
            var lp = lookPad.gameObject.AddComponent<PointerRelay>();
            lp.drag = LookDrag;

            // stick area: left 42%
            stickArea = Rect("StickArea", safe, Vector2.zero, new Vector2(0.42f, 0.8f));
            var saImg = stickArea.gameObject.AddComponent<Image>(); saImg.color = new Color(0, 0, 0, 0);
            var sr = stickArea.gameObject.AddComponent<PointerRelay>();
            sr.down = StickDown; sr.drag = StickDrag; sr.up = StickUp;
            stickBase = Img("StickBase", stickArea, circle, new Color(1, 1, 1, 0.16f), new Vector2(StickRadius * 2, StickRadius * 2));
            stickBase.anchorMin = stickBase.anchorMax = Vector2.zero;
            stickKnob = Img("StickKnob", stickArea, circle, new Color(1, 1, 1, 0.42f), new Vector2(110, 110));
            stickKnob.anchorMin = stickKnob.anchorMax = Vector2.zero;
            foreach (var g in new[] { stickBase, stickKnob }) g.GetComponent<Image>().raycastTarget = false;
            ResetStick();

            // crosshair
            var ch = Img("Crosshair", safe, circle, new Color(1, 1, 1, 0.85f), new Vector2(12, 12));
            ch.GetComponent<Image>().raycastTarget = false;
            crosshair = ch.gameObject;

            // buttons (bottom-right cluster)
            actionBtn = MakeButton("Action", safe, new Vector2(1, 0), new Vector2(-250, 330), new Vector2(330, 120), out actionLabel, () => InvokeAction());
            secondaryBtn = MakeButton("Secondary", safe, new Vector2(1, 0), new Vector2(-250, 190), new Vector2(330, 100), out secondaryLabel, () => InvokeSecondary());
            fireBtn = MakeButton("Fire", safe, new Vector2(1, 0), new Vector2(-560, 230), new Vector2(200, 200), out var fireLabel, null);
            fireBtn.GetComponent<Image>().sprite = circle;
            fireLabel.text = "ОГОНЬ";
            var fr = fireBtn.gameObject.AddComponent<PointerRelay>();
            fr.down = e => { touchFire = true; firePressedLatch = true; Ping(); };
            fr.up = e => touchFire = false;

            // crouch toggle (walking only), left of the context buttons
            crouchBtn = MakeButton("Crouch", safe, new Vector2(1, 0), new Vector2(-545, 110), new Vector2(220, 100), out crouchLabel, ToggleCrouch);
            RefreshCrouch();
            crouchBtn.gameObject.SetActive(false);

            pauseBtn = MakeButton("Pause", safe, new Vector2(1, 1), new Vector2(-90, -80), new Vector2(110, 110), out var pl, TogglePause);
            pl.text = "II"; pl.fontSize = 44;

            // clock (top-left)
            clockText = Label("Clock", safe, new Vector2(0, 1), new Vector2(170, -60), new Vector2(520, 60), 34, TextAnchor.MiddleLeft);
            clockText.color = new Color(1, 1, 1, 0.55f);

            // toast (top-center)
            var toastBg = Img("Toast", safe, rounded, new Color(0, 0, 0, 0.62f), new Vector2(1100, 110));
            toastBg.anchorMin = toastBg.anchorMax = new Vector2(0.5f, 1);
            toastBg.anchoredPosition = new Vector2(0, -110);
            toastBg.GetComponent<Image>().type = Image.Type.Sliced;
            toastText = Label("Text", toastBg, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060, 100), 38, TextAnchor.MiddleCenter);
            toastBg.gameObject.SetActive(false);

            // pause panel
            var pp = Rect("PausePanel", root, Vector2.zero, Vector2.one);
            var ppImg = pp.gameObject.AddComponent<Image>(); ppImg.color = new Color(0, 0, 0, 0.72f);
            Label("Title", pp, new Vector2(0.5f, 0.5f), new Vector2(0, 260), new Vector2(900, 120), 72, TextAnchor.MiddleCenter).text = "ПАУЗА";
            MakeButton("Resume", pp, new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(560, 120), out var t1, TogglePause); t1.text = "Продолжить";
            MakeButton("Restart", pp, new Vector2(0.5f, 0.5f), new Vector2(0, -70), new Vector2(560, 120), out var t2, () => GameState.I?.Restart()); t2.text = "Начать сцену заново";
            MakeButton("Quit", pp, new Vector2(0.5f, 0.5f), new Vector2(0, -220), new Vector2(560, 120), out var t3, () => GameState.I?.Quit()); t3.text = "Остановить сеанс";
            pausePanel = pp.gameObject;
            pausePanel.SetActive(false);

            SetAction(null, null); SetSecondary(null, null); ShowFire(false);
        }

        static RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        static RectTransform Img(string name, Transform parent, Sprite s, Color c, Vector2 size)
        {
            var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            rt.sizeDelta = size;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = s; img.color = c;
            return rt;
        }

        static Text Label(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
        {
            var rt = Rect(name, parent, anchor, anchor);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = fontSize; t.alignment = align; t.color = Color.white;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        static Button MakeButton(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, out Text label, Action onClick)
        {
            var rt = Img(name, parent, rounded, new Color(0.08f, 0.09f, 0.11f, 0.62f), size);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = pos;
            var img = rt.GetComponent<Image>(); img.type = Image.Type.Sliced;
            var b = rt.gameObject.AddComponent<Button>();
            var cb = b.colors; cb.pressedColor = new Color(0.7f, 0.85f, 1f); cb.highlightedColor = Color.white; b.colors = cb;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            label = Label("Label", rt, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(20, 10), 40, TextAnchor.MiddleCenter);
            return b;
        }

        static Sprite MakeSprite(int size, float radius, bool sliced)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float c = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d;
                    if (sliced)
                    {
                        float dx = Mathf.Max(Mathf.Abs(x - c) - (c - radius), 0), dy = Mathf.Max(Mathf.Abs(y - c) - (c - radius), 0);
                        d = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    }
                    else d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) - radius;
                    byte a = (byte)(Mathf.Clamp01(0.5f - d) * 255);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            t.SetPixels32(px); t.Apply();
            var border = sliced ? new Vector4(radius, radius, radius, radius) : Vector4.zero;
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }
    }

    // Forwards pointer events from a UI element to delegates (multi-touch aware).
    public class PointerRelay : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Action<PointerEventData> down, drag, up;
        public void OnPointerDown(PointerEventData e) => down?.Invoke(e);
        public void OnDrag(PointerEventData e) => drag?.Invoke(e);
        public void OnPointerUp(PointerEventData e) => up?.Invoke(e);
    }

    // Keeps HUD inside the display cutout / rounded corners.
    public class SafeAreaFitter : MonoBehaviour
    {
        UnityEngine.Rect last;
        void Update()
        {
            var sa = Screen.safeArea;
            if (sa == last || Screen.width == 0) return;
            last = sa;
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(sa.xMin / Screen.width, sa.yMin / Screen.height);
            rt.anchorMax = new Vector2(sa.xMax / Screen.width, sa.yMax / Screen.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
