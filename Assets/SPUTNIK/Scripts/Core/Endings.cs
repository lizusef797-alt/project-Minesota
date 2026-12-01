using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Sputnik
{
    // Story endings of scene 01.
    // NeverWent: Sam's message stays unanswered for one hour of house time (GameClock: frozen on pause
    // and in background, 1 game second = 1 s) -> "you never went anywhere".
    public class Endings : MonoBehaviour
    {
        public enum Id { NeverWent }

        public static Endings I { get; private set; }

        [Tooltip("House-clock seconds after Sam's message without a reply before the NeverWent ending (3600 = 1 hour).")]
        public float samReplyDeadline = 3600f;
        public float fadeSeconds = 2.5f;

        public bool Shown { get; private set; }
        public Id Current { get; private set; }
        public event Action<Id> Triggered;

        double samAt = -1;               // GameClock.Elapsed when Sam's message arrived
        Canvas canvas;
        CanvasGroup rootGroup, headGroup, bodyGroup, buttonsGroup;
        Text timeText, titleText, bodyText;
        static Font font;

        public static string PrefKey(Id id) { return "sputnik.ending." + id; }
        public static bool Seen(Id id) { return PlayerPrefs.GetInt(PrefKey(id), 0) == 1; }

        // Game seconds left to answer Sam; -1 before the message or after the reply.
        public double SamReplyLeft
        {
            get
            {
                var clk = GameClock.I; var cs = ChatService.I;
                if (samAt < 0 || clk == null || (cs != null && cs.ReplySent)) return -1;
                return Math.Max(0, samReplyDeadline - (clk.Elapsed - samAt));
            }
        }

        void Awake() { I = this; }

        void Start()
        {
            if (GameClock.I != null) GameClock.I.SamMessage += OnSamMessage;
        }

        void OnDestroy()
        {
            if (GameClock.I != null) GameClock.I.SamMessage -= OnSamMessage;
            if (I == this) I = null;
            AudioListener.volume = 1f;       // the fade-out must not survive a restart
        }

        void OnSamMessage() { if (samAt < 0 && GameClock.I != null) samAt = GameClock.I.Elapsed; }

        void Update()
        {
            if (Shown) return;
            var clk = GameClock.I; var cs = ChatService.I;
            if (clk == null || cs == null) return;
            if (samAt < 0 && clk.SamMessageSent) samAt = clk.Elapsed;
            if (samAt >= 0 && !cs.ReplySent && clk.Elapsed - samAt >= samReplyDeadline) Trigger(Id.NeverWent);
        }

        // ---------- ending screen ----------
        public void Trigger(Id id)
        {
            if (Shown) return;
            Shown = true; Current = id;
            PlayerPrefs.SetInt(PrefKey(id), 1);
            PlayerPrefs.Save();

            string clock = GameClock.I != null ? GameClock.I.HouseTime : "";
            var gs = GameState.I;
            if (gs != null) { gs.SetPaused(false); gs.SetMode(PlayMode.Final); }
            if (PhoneUI.I != null) PhoneUI.I.Close();
            if (MobileControls.I != null) MobileControls.I.ShowHud(false);

            Build();
            Fill(id, clock);
            StartCoroutine(Play());
            if (Triggered != null) Triggered(id);
        }

        // Plain title card (not an ending, nothing is remembered): fade to black, title, restart / quit.
        public void ShowCard(string title, string line = "")
        {
            if (Shown) return;
            Shown = true; CardShown = true;
            var gs = GameState.I;
            if (gs != null) { gs.SetPaused(false); gs.SetMode(PlayMode.Final); }
            if (PhoneUI.I != null) PhoneUI.I.Close();
            if (MobileControls.I != null) MobileControls.I.ShowHud(false);

            Build();
            timeText.text = "";
            titleText.text = title;
            ((RectTransform)titleText.transform).anchoredPosition = new Vector2(0, 60);   // no time line above it
            bodyText.text = line;
            StartCoroutine(Play());
        }

        public bool CardShown { get; private set; }
        public string ScreenTitle => titleText ? titleText.text : null;
        public bool ButtonsReady => buttonsGroup && buttonsGroup.interactable;

        void Fill(Id id, string clock)
        {
            switch (id)
            {
                default:
                    timeText.text = clock + " · сообщение Сэма осталось без ответа";
                    titleText.text = "Никуда не поехал";
                    bodyText.text = "Ты так никуда и не поехал.\nИ так и не узнал, какие секреты таились в бункере из газеты.";
                    break;
            }
        }

        IEnumerator Play()
        {
            float v0 = AudioListener.volume;
            for (float a = 0f; a < 1f; a += Time.unscaledDeltaTime / Mathf.Max(0.1f, fadeSeconds))
            {
                rootGroup.alpha = a;
                AudioListener.volume = Mathf.Lerp(v0, 0f, a);
                yield return null;
            }
            rootGroup.alpha = 1f; AudioListener.volume = 0f;
            yield return Fade(headGroup, 1f);
            yield return Fade(bodyGroup, 1.4f);
            yield return Wait(0.6f);
            yield return Fade(buttonsGroup, 0.6f);
            buttonsGroup.interactable = true; buttonsGroup.blocksRaycasts = true;
        }

        static IEnumerator Fade(CanvasGroup g, float s)
        {
            for (float a = 0f; a < 1f; a += Time.unscaledDeltaTime / s) { g.alpha = a; yield return null; }
            g.alpha = 1f;
        }

        static IEnumerator Wait(float s)
        {
            float end = Time.unscaledTime + s;
            while (Time.unscaledTime < end) yield return null;
        }

        void Build()
        {
            if (canvas) return;
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var cgo = new GameObject("EndingScreen", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 300;                       // above the HUD (100) and its pause menu
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            rootGroup = cgo.GetComponent<CanvasGroup>();
            rootGroup.alpha = 0f;
            var root = (RectTransform)cgo.transform;

            var bg = Rect("Black", root, new Vector2(1920, 1080));
            bg.anchorMin = Vector2.zero; bg.anchorMax = Vector2.one; bg.sizeDelta = Vector2.zero;
            bg.gameObject.AddComponent<Image>().color = Color.black;   // also blocks every touch below

            var head = Group("Head", root, out headGroup);
            timeText = Label("Time", head, new Vector2(0, 230), new Vector2(1500, 50), 30, new Color(0.55f, 0.58f, 0.62f), FontStyle.Normal);
            titleText = Label("Title", head, new Vector2(0, 140), new Vector2(1500, 90), 64, Color.white, FontStyle.Bold);

            var body = Group("Body", root, out bodyGroup);
            bodyText = Label("Text", body, new Vector2(0, 0), new Vector2(1400, 150), 40, new Color(0.86f, 0.86f, 0.84f), FontStyle.Normal);
            bodyText.lineSpacing = 1.15f;

            var btns = Group("Buttons", root, out buttonsGroup);
            buttonsGroup.interactable = false; buttonsGroup.blocksRaycasts = false;
            MakeButton("Btn_Restart", btns, new Vector2(-230, -240), "Начать заново", () => { if (GameState.I != null) GameState.I.Restart(); });
            MakeButton("Btn_Quit", btns, new Vector2(230, -240), "Выйти", () => { if (GameState.I != null) GameState.I.Quit(); });
        }

        static RectTransform Rect(string name, Transform parent, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            return rt;
        }

        static RectTransform Group(string name, Transform parent, out CanvasGroup g)
        {
            var rt = Rect(name, parent, Vector2.zero);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            g = rt.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0f;
            return rt;
        }

        static Text Label(string name, Transform parent, Vector2 pos, Vector2 size, int fontSize, Color c, FontStyle style)
        {
            var rt = Rect(name, parent, size);
            rt.anchoredPosition = pos;
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = fontSize; t.fontStyle = style; t.color = c;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static void MakeButton(string name, Transform parent, Vector2 pos, string label, Action onClick)
        {
            var rt = Rect(name, parent, new Vector2(400, 110));
            rt.anchoredPosition = pos;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.12f);
            var b = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.targetGraphic = img;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => onClick());
            var t = Label("Label", rt, Vector2.zero, new Vector2(380, 100), 38, Color.white, FontStyle.Normal);
            t.text = label;
        }
    }
}
