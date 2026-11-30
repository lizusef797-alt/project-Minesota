using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Sputnik
{
    // Tappable element of the desktop.
    public class DeskClick : MonoBehaviour
    {
        public Action onTap;
        public Graphic tint;
        public Color normal, pressed;
        public void SetPressed(bool p) { if (tint) tint.color = p ? pressed : normal; }
    }

    // Vertical drag-scroll area of the desktop.
    public class DeskScroll : MonoBehaviour
    {
        public RectTransform viewport, content;
        public void Scroll(float dy)
        {
            float max = Mathf.Max(0, content.rect.height - viewport.rect.height);
            var p = content.anchoredPosition;
            p.y = Mathf.Clamp(p.y + dy, 0, max);
            content.anchoredPosition = p;
        }
        public void ToBottom() => Scroll(1e6f);
    }

    // "Орбита 98" desktop on the desk PC: SHIFT END, messenger, terminal.
    // A uGUI canvas is rendered by its own camera into a RenderTexture shown on the monitor.
    // Phone touches are projected onto the display quad (ScreenSurface) and hit-tested here.
    public class PcDesktop : MonoBehaviour
    {
        public static PcDesktop I { get; private set; }
        public ScreenSurface surface;
        public Renderer display;
        public Material screenMaterial;
        public ShiftEndGame shiftEnd;
        public PlayerController player;
        public AudioSource sfx;

        public const int Layer = 30;
        const int W = 1280, H = 720, TaskbarH = 48;
        const float ChatW = 694f;
        const string PromptStr = "~$ ";
        static readonly Color TermText = new Color(0.72f, 0.92f, 0.74f), TermBright = new Color(0.9f, 1f, 0.9f);
        const string PostText = "В подшивке за 1978-й нашёл заметку о закрытии подъезда к старой геодезической станции. Под фото подписано «южный конец Миллер-роуд». На нынешней карте улица заканчивается в жилом квартале. В комментариях пишут, что рядом мог быть подземный объект. Кто-нибудь узнаёт бетонное здание?";

        RenderTexture rt; Camera dcam; Canvas canvas;
        RectTransform root, desk, winLayer, gameLayer, overLayer;
        Font ui, mono; Sprite rounded, circle;
        AudioClip sClick, sKey, sNotify;
        float nextRender; bool dirty = true, scrollToBottom;

        class Window { public string title; public RectTransform rect, body; public GameObject taskBtn; public bool Open => rect.gameObject.activeSelf; }
        readonly List<Window> windows = new List<Window>();
        Window chatWin, termWin, postWin, focused;
        RawImage gameImage; bool gameLaunched; GameObject gameTaskBtn;
        RectTransform taskStrip, startMenu, notifyRt; Text notifyTitle, notifyBody; float notifyUntil; Chat notifyChat;
        Text clockText, trayText;
        // messenger
        RectTransform chatList, msgContent, msgViewport, replyArea; Text chatHeader; DeskScroll msgScroll; Chat openChat;
        // terminal
        Text termOut, termLine;
        readonly List<string> termLines = new List<string>(), termHistory = new List<string>();
        string termInput = ""; TouchScreenKeyboard kb;
        readonly Queue<char> autoType = new Queue<char>(); float autoTypeAt;
        // pointer
        int activeId = int.MinValue; DeskClick pressTarget; DeskScroll scrollTarget; Vector2 pressPos, lastPos; bool dragged;

        public bool TerminalFocused => termWin != null && termWin.Open && focused == termWin;
        public bool MessengerOpen => chatWin != null && chatWin.Open;
        public RenderTexture Texture => rt;

        void Awake() { I = this; }

        void OnDestroy()
        {
            if (I == this) I = null;
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnText;
            if (MobileControls.I != null) MobileControls.I.ScreenPointer -= OnPointer;
            if (rt) rt.Release();
        }

        void Start()
        {
            ui = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mono = Font.CreateDynamicFontFromOSFont(new[] { "Droid Sans Mono", "Noto Sans Mono", "Roboto Mono", "DejaVu Sans Mono", "Consolas", "Courier New" }, 20);
            if (mono == null) mono = ui;
            rounded = MakeSprite(48, 10f, true); circle = MakeSprite(96, 47f, false);
            sClick = Synth("pc_click", 0.03f, (t, i) => Noise(i) * Mathf.Exp(-t * 260f) * 0.5f);
            sKey = Synth("pc_key", 0.045f, (t, i) => (Noise(i) * 0.55f + Mathf.Sin(t * 6.2832f * 1900f) * 0.25f) * Mathf.Exp(-t * 170f));
            sNotify = Synth("pc_notify", 0.55f, (t, i) => Mathf.Sin(t * 6.2832f * (t < 0.13f ? 880f : 1320f)) * 0.32f * Mathf.Exp(-(t < 0.13f ? t : t - 0.13f) * 8f));

            rt = new RenderTexture(W, H, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "PC_Desktop", useMipMap = false, antiAliasing = 1, filterMode = FilterMode.Bilinear };
            rt.Create();
            var camGo = new GameObject("PC_DesktopCamera");
            camGo.transform.SetParent(transform, false);
            camGo.transform.SetPositionAndRotation(new Vector3(0, -500f, 0), Quaternion.identity);
            dcam = camGo.AddComponent<Camera>();
            dcam.orthographic = true; dcam.orthographicSize = H / 2f;
            dcam.cullingMask = 1 << Layer;
            dcam.clearFlags = CameraClearFlags.SolidColor; dcam.backgroundColor = Color.black;
            dcam.targetTexture = rt; dcam.nearClipPlane = 0.1f; dcam.farClipPlane = 20f; dcam.depth = -20;
            dcam.allowHDR = false; dcam.allowMSAA = false; dcam.useOcclusionCulling = false;
            var ad = dcam.GetUniversalAdditionalCameraData();
            ad.renderPostProcessing = false; ad.renderShadows = false; ad.antialiasing = AntialiasingMode.None;
            ad.requiresColorOption = CameraOverrideOption.Off; ad.requiresDepthOption = CameraOverrideOption.Off;
            if (player && player.cam) player.cam.cullingMask &= ~(1 << Layer);

            var mat = new Material(screenMaterial) { name = "PC_Desktop_Screen" };
            mat.SetTexture("_BaseMap", rt); mat.mainTexture = rt;
            mat.SetColor("_BaseColor", new Color(0.9f, 0.9f, 0.9f, 1f));
            display.sharedMaterial = mat;

            BuildUI();
            GameState.I.ModeChanged += OnModeChanged;
            ChatService.I.Changed += OnChatChanged;
            ChatService.I.Incoming += OnIncoming;
            if (MobileControls.I) MobileControls.I.ScreenPointer += OnPointer;
            if (Keyboard.current != null) Keyboard.current.onTextInput += OnText;
            TermPrint("Орбита 98 · терминал. Наберите help — список команд.");
            RefreshChats();
            OnModeChanged(GameState.I.Mode, GameState.I.Mode);
        }

        // ================= UI construction =================
        void BuildUI()
        {
            var cgo = new GameObject("PC_DesktopCanvas", typeof(RectTransform));
            cgo.layer = Layer;
            cgo.transform.SetParent(transform, false);
            canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = dcam; canvas.planeDistance = 1f;
            var sc = cgo.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; sc.scaleFactor = 1f;
            root = (RectTransform)cgo.transform;

            desk = Box("Wallpaper", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var wp = desk.gameObject.AddComponent<RawImage>(); wp.texture = MakeWallpaper();
            Label(desk, "Brand", "ОРБИТА 98", W - 440, H - TaskbarH - 76, 420, 56, 38, new Color(1, 1, 1, 0.13f), TextAnchor.MiddleRight, FontStyle.Bold);
            Icon("SHIFT END", "SE", new Color(0.78f, 0.22f, 0.2f), 26, 22, LaunchGame);
            Icon("Сообщения", "@", new Color(0.25f, 0.5f, 0.9f), 26, 146, () => OpenChat(null));
            Icon("Терминал", ">_", new Color(0.16f, 0.19f, 0.2f), 26, 270, () => OpenWindow(termWin));
            Icon("Корзина", "[ ]", new Color(0.45f, 0.47f, 0.5f), 26, 394, () => Notify(null, "Корзина", "Пусто. Удивительно.", 3f));

            winLayer = Box("Windows", root, Vector2.zero, Vector2.one, new Vector2(0, TaskbarH), Vector2.zero);
            BuildTaskbar();
            chatWin = BuildMessenger();
            termWin = BuildTerminal();
            postWin = BuildPost();

            gameLayer = Box("GameFull", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Fill(gameLayer, Color.black);
            gameImage = Box("Game", gameLayer, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
            gameImage.raycastTarget = false;
            gameLayer.gameObject.SetActive(false);

            overLayer = Box("Overlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            BuildStartMenu();
            BuildNotify();
        }

        void Icon(string name, string glyph, Color c, float x, float y, Action open)
        {
            var r = At("Icon_" + name, desk, x, y, 112, 116);
            var hit = Fill(r, new Color(1, 1, 1, 0));
            var tile = At("Tile", r, 16, 4, 80, 80);
            Fill(tile, c, rounded, false);
            Txt(Box("G", tile, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), glyph, 30, Color.white, TextAnchor.MiddleCenter, null, FontStyle.Bold);
            Label(r, "Name", name, 0, 88, 112, 26, 18, Color.white, TextAnchor.MiddleCenter);
            Clickable(r, open, hit, new Color(1, 1, 1, 0.16f));
        }

        void BuildTaskbar()
        {
            var bar = Box("Taskbar", root, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, TaskbarH));
            Fill(bar, new Color(0.07f, 0.08f, 0.11f, 0.95f));
            Btn(bar, "Start", "Пуск", 6, 6, 96, 36, new Color(0.2f, 0.42f, 0.32f), 20, () => { startMenu.gameObject.SetActive(!startMenu.gameObject.activeSelf); dirty = true; });
            taskStrip = At("Strip", bar, 112, 0, 820, TaskbarH);
            var hl = taskStrip.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 6; hl.padding = new RectOffset(0, 0, 6, 6);
            hl.childControlWidth = false; hl.childControlHeight = true; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            hl.childAlignment = TextAnchor.MiddleLeft;
            gameTaskBtn = TaskButton("SHIFT END", LaunchGame);
            gameTaskBtn.SetActive(false);
            clockText = Txt(Box("Clock", bar, new Vector2(1, 0), Vector2.one, new Vector2(-100, 0), new Vector2(-12, 0)), "23:40", 22, Color.white, TextAnchor.MiddleRight);
            var tray = Box("Tray", bar, new Vector2(1, 0), Vector2.one, new Vector2(-300, 6), new Vector2(-110, -6));
            var trayImg = Fill(tray, new Color(0.25f, 0.5f, 0.9f), rounded);
            trayText = Txt(Box("T", tray, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), "", 18, Color.white, TextAnchor.MiddleCenter);
            Clickable(tray, () => OpenChat(null), trayImg);
            tray.gameObject.SetActive(false);
        }

        GameObject TaskButton(string label, Action tap)
        {
            var r = Node("Task_" + label, taskStrip);
            r.sizeDelta = new Vector2(176, 36);
            var img = Fill(r, new Color(0.18f, 0.2f, 0.26f), rounded);
            Txt(Box("L", r, Vector2.zero, Vector2.one, new Vector2(10, 0), new Vector2(-10, 0)), label, 18, Color.white, TextAnchor.MiddleCenter);
            Clickable(r, tap, img);
            return r.gameObject;
        }

        Window MakeWindow(string title, float w, float h, float x, float y, Color bodyColor)
        {
            var win = new Window { title = title };
            var r = At("Win_" + title, winLayer, x, y, w, h);
            Fill(r, new Color(0.1f, 0.11f, 0.14f, 0.99f), rounded);
            var bar = At("TitleBar", r, 0, 0, w, 42);
            Fill(bar, new Color(0.19f, 0.21f, 0.27f, 1f), rounded, false);
            Label(bar, "Title", title, 16, 0, w - 80, 42, 20, new Color(0.92f, 0.94f, 1f));
            Btn(r, "Close", "×", w - 52, 4, 46, 34, new Color(0.55f, 0.2f, 0.2f), 26, () => Close(win));
            win.body = Box("Body", r, Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -42));
            Fill(win.body, bodyColor);
            win.rect = r;
            win.taskBtn = TaskButton(title, () => OpenWindow(win));
            r.gameObject.SetActive(false);
            win.taskBtn.SetActive(false);
            windows.Add(win);
            return win;
        }

        Window BuildMessenger()
        {
            var w = MakeWindow("Сообщения", 1000, 600, 140, 14, new Color(0.13f, 0.14f, 0.18f));
            var b = w.body;
            chatList = Box("List", b, Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(300, 0));
            Fill(chatList, new Color(0.09f, 0.1f, 0.13f));
            var right = Box("Chat", b, Vector2.zero, Vector2.one, new Vector2(302, 0), Vector2.zero);
            var head = Box("Head", right, new Vector2(0, 1), Vector2.one, new Vector2(0, -56), Vector2.zero);
            Fill(head, new Color(0.16f, 0.18f, 0.23f), null, false);
            chatHeader = Txt(Box("Name", head, Vector2.zero, Vector2.one, new Vector2(20, 0), new Vector2(-20, 0)), "", 24, Color.white, TextAnchor.MiddleLeft, null, FontStyle.Bold);
            replyArea = Box("Replies", right, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 60));
            Fill(replyArea, new Color(0.11f, 0.12f, 0.15f), null, false);
            msgViewport = Box("Viewport", right, Vector2.zero, Vector2.one, new Vector2(0, 60), new Vector2(0, -56));
            msgViewport.gameObject.AddComponent<RectMask2D>();
            Fill(msgViewport, new Color(0, 0, 0, 0));
            msgContent = Node("Content", msgViewport);
            msgContent.anchorMin = new Vector2(0, 1); msgContent.anchorMax = Vector2.one; msgContent.pivot = new Vector2(0.5f, 1);
            msgContent.sizeDelta = new Vector2(0, 100); msgContent.anchoredPosition = Vector2.zero;
            msgScroll = msgViewport.gameObject.AddComponent<DeskScroll>();
            msgScroll.viewport = msgViewport; msgScroll.content = msgContent;
            return w;
        }

        Window BuildTerminal()
        {
            var w = MakeWindow("Терминал", 900, 540, 300, 40, new Color(0.03f, 0.04f, 0.04f));
            var b = w.body;
            var outArea = Box("Out", b, Vector2.zero, Vector2.one, new Vector2(16, 104), new Vector2(-16, -10));
            outArea.gameObject.AddComponent<RectMask2D>();
            Clickable(outArea, OpenKeyboard, Fill(outArea, new Color(0, 0, 0, 0)), new Color(1, 1, 1, 0.03f));
            termOut = Txt(Box("Text", outArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), "", 19, TermText, TextAnchor.LowerLeft, mono);
            var line = Box("Line", b, Vector2.zero, new Vector2(1, 0), new Vector2(16, 60), new Vector2(-16, 98));
            Clickable(line, OpenKeyboard, Fill(line, new Color(1, 1, 1, 0.04f)), new Color(1, 1, 1, 0.1f));
            termLine = Txt(Box("T", line, Vector2.zero, Vector2.one, new Vector2(8, 0), Vector2.zero), PromptStr, 19, TermBright, TextAnchor.MiddleLeft, mono);
            termLine.horizontalOverflow = HorizontalWrapMode.Overflow;
            string[] chips = { "help", "ls", "cat заметки.txt", "date", "clear" };
            float x = 16;
            foreach (var c in chips)
            {
                var cmd = c; float cw = 34 + c.Length * 11;
                Btn(b, "Chip_" + c, c, x, 446, cw, 40, new Color(0.14f, 0.2f, 0.17f), 18, () => AutoType(cmd));
                x += cw + 8;
            }
            Btn(b, "Kbd", "Клавиатура", 896 - 16 - 170, 446, 170, 40, new Color(0.2f, 0.36f, 0.3f), 18, OpenKeyboard);
            return w;
        }

        Window BuildPost()
        {
            var w = MakeWindow("Публикация · X", 860, 500, 210, 70, new Color(0.05f, 0.06f, 0.08f));
            var b = w.body;
            var av = At("Avatar", b, 24, 20, 60, 60);
            Fill(av, new Color(0.42f, 0.44f, 0.5f), circle, false);
            Txt(Box("I", av, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), "ОА", 22, Color.white, TextAnchor.MiddleCenter, null, FontStyle.Bold);
            Label(b, "Name", "Окружной архив", 100, 20, 600, 32, 24, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            Label(b, "Handle", "@countyfiles · Сегодня, 21:37", 100, 52, 600, 26, 18, new Color(0.62f, 0.66f, 0.72f));
            Label(b, "Text", PostText, 24, 104, 808, 320, 24, new Color(0.93f, 0.94f, 0.96f), TextAnchor.UpperLeft);
            return w;
        }

        void BuildStartMenu()
        {
            startMenu = At("StartMenu", overLayer, 6, H - TaskbarH - 6 - 300, 320, 300);
            Fill(startMenu, new Color(0.1f, 0.11f, 0.14f, 0.98f), rounded);
            Label(startMenu, "Head", "Орбита 98", 18, 8, 280, 40, 22, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            string[] names = { "SHIFT END", "Сообщения", "Терминал", "Встать из-за стола" };
            Action[] acts = { LaunchGame, () => OpenChat(null), () => OpenWindow(termWin), () => { if (player) player.StandUp(); } };
            for (int i = 0; i < names.Length; i++)
            {
                var a = acts[i];
                Btn(startMenu, "Item" + i, names[i], 10, 54 + i * 60, 300, 52, new Color(0.17f, 0.19f, 0.24f), 20, () => { startMenu.gameObject.SetActive(false); a(); });
            }
            startMenu.gameObject.SetActive(false);
        }

        void BuildNotify()
        {
            notifyRt = At("Notify", overLayer, W - 16 - 440, H - TaskbarH - 12 - 100, 440, 100);
            var img = Fill(notifyRt, new Color(0.12f, 0.14f, 0.19f, 0.97f), rounded);
            var av = At("Icon", notifyRt, 14, 20, 60, 60);
            Fill(av, new Color(0.25f, 0.5f, 0.9f), circle, false);
            Txt(Box("G", av, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), "@", 28, Color.white, TextAnchor.MiddleCenter, null, FontStyle.Bold);
            notifyTitle = Label(notifyRt, "Title", "", 88, 12, 340, 30, 21, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            notifyBody = Label(notifyRt, "Body", "", 88, 44, 340, 50, 17, new Color(0.75f, 0.79f, 0.86f), TextAnchor.UpperLeft);
            Clickable(notifyRt, () => { notifyRt.gameObject.SetActive(false); if (notifyChat != null) OpenChat(notifyChat); }, img);
            notifyRt.gameObject.SetActive(false);
        }

        // ================= windows =================
        void OpenWindow(Window w)
        {
            w.rect.gameObject.SetActive(true);
            w.taskBtn.SetActive(true);
            Focus(w);
            Play(sClick, 0.5f);
        }

        void Close(Window w)
        {
            w.rect.gameObject.SetActive(false);
            w.taskBtn.SetActive(false);
            if (w == termWin) CloseKeyboard();
            if (focused == w)
            {
                focused = null;
                int best = -1;
                foreach (var o in windows) if (o.Open && o.rect.GetSiblingIndex() > best) { best = o.rect.GetSiblingIndex(); focused = o; }
            }
            UpdateTaskTints();
            dirty = true;
        }

        void Focus(Window w)
        {
            focused = w;
            w.rect.SetAsLastSibling();
            UpdateTaskTints();
            if (w == chatWin && openChat != null) ChatService.I.MarkRead(openChat);
            dirty = true;
        }

        void UpdateTaskTints()
        {
            foreach (var w in windows) SetTint(w.taskBtn.GetComponent<DeskClick>(), w == focused ? new Color(0.3f, 0.42f, 0.62f) : new Color(0.18f, 0.2f, 0.26f));
        }

        static void SetTint(DeskClick c, Color col)
        {
            if (!c || !c.tint) return;
            c.normal = col; c.pressed = Color.Lerp(col, Color.white, 0.25f); c.tint.color = col;
        }

        void LaunchGame()
        {
            if (startMenu) startMenu.gameObject.SetActive(false);
            gameLaunched = true;
            if (player) player.EnterGameFromDesktop();
        }

        void OnModeChanged(PlayMode old, PlayMode m)
        {
            bool game = m == PlayMode.MiniGame;
            gameLayer.gameObject.SetActive(game);
            if (game) gameLaunched = true;
            gameTaskBtn.SetActive(gameLaunched);
            if (m != PlayMode.Desktop) { CloseKeyboard(); ReleasePointer(); startMenu.gameObject.SetActive(false); }
            dirty = true;
        }

        // ================= messenger =================
        public void OpenChat(Chat c)
        {
            OpenWindow(chatWin);
            if (c == null) c = openChat;
            if (c == null) foreach (var x in ChatService.I.chats) if (x.unread > 0) { c = x; break; }
            if (c == null) c = ChatService.I.chats[0];
            SelectChat(c);
        }

        void SelectChat(Chat c)
        {
            openChat = c;
            if (c.unread > 0) ChatService.I.MarkRead(c);   // raises Changed -> refresh
            else RefreshChats();
            scrollToBottom = true;
        }

        void OnChatChanged(Chat c)
        {
            if (c == openChat && MessengerOpen && focused == chatWin && c.unread > 0) { ChatService.I.MarkRead(c); return; }
            RefreshChats();
            if (c == openChat) scrollToBottom = true;
        }

        void OnIncoming(Chat c)
        {
            bool reading = GameState.I.Mode == PlayMode.Desktop && MessengerOpen && focused == chatWin && openChat == c;
            if (reading) return;
            string n = c.unread == 1 ? "1 новое сообщение" : c.unread + " новых сообщения";
            var last = c.Last;
            string body = last == null ? "" : last.attachment != null && c.messages.Count > 1 ? c.messages[c.messages.Count - 2].text : last.text;
            Notify(c, c.name + " · " + n, body, 6f);
            Play(sNotify, 0.7f);
        }

        void Notify(Chat c, string title, string body, float secs)
        {
            notifyChat = c;
            notifyTitle.text = title;
            notifyBody.text = Clip(body, 90);
            notifyRt.gameObject.SetActive(true);
            notifyUntil = Time.time + secs;
            dirty = true;
        }

        static void Clear(RectTransform r)
        {
            for (int i = r.childCount - 1; i >= 0; i--) { var g = r.GetChild(i).gameObject; g.SetActive(false); Destroy(g); }
        }

        void RefreshChats()
        {
            if (chatList == null || ChatService.I == null) return;
            Clear(chatList);
            float y = 0;
            foreach (var c in ChatService.I.chats)
            {
                var chat = c;
                var row = At("Row_" + c.id, chatList, 0, y, 300, 80);
                var bg = Fill(row, c == openChat ? new Color(0.2f, 0.26f, 0.36f) : new Color(1, 1, 1, 0));
                var av = At("Avatar", row, 14, 14, 52, 52);
                Fill(av, c.avatar, circle, false);
                Txt(Box("I", av, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), c.name.Substring(0, 1), 24, Color.white, TextAnchor.MiddleCenter, null, FontStyle.Bold);
                Label(row, "Name", c.name, 78, 10, 160, 28, 20, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                var last = c.Last;
                string prev = c.typing ? "печатает…" : last == null ? "" : (last.mine ? "Вы: " : "") + last.text;
                Label(row, "Preview", Clip(prev, 24), 78, 42, 176, 26, 17, new Color(0.7f, 0.74f, 0.8f));
                if (last != null) Label(row, "Time", last.time, 226, 10, 64, 28, 15, new Color(0.6f, 0.64f, 0.7f), TextAnchor.MiddleRight);
                if (c.unread > 0)
                {
                    var bd = At("Badge", row, 258, 44, 30, 24);
                    Fill(bd, new Color(0.3f, 0.6f, 1f), rounded, false);
                    Txt(Box("N", bd, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), c.unread.ToString(), 16, Color.white, TextAnchor.MiddleCenter, null, FontStyle.Bold);
                }
                Clickable(row, () => SelectChat(chat), bg, new Color(0.25f, 0.3f, 0.4f));
                y += 82;
            }
            int n = ChatService.I.TotalUnread;
            trayText.text = n > 0 ? "Сообщения · " + n : "";
            trayText.transform.parent.gameObject.SetActive(n > 0);
            RefreshChat();
            dirty = true;
        }

        void RefreshChat()
        {
            Clear(msgContent);
            Clear(replyArea);
            var c = openChat;
            chatHeader.text = c != null ? c.name : "Выберите чат";
            if (c == null) { SetReplyHeight(60); return; }
            const float maxText = 430f;
            float y = 14;
            foreach (var m in c.messages)
            {
                bool link = m.attachment != null;
                var bubble = At("Msg", msgContent, 0, 0, 10, 10);
                var img = Fill(bubble, m.mine ? new Color(0.22f, 0.42f, 0.75f) : link ? new Color(0.15f, 0.21f, 0.3f) : new Color(0.22f, 0.24f, 0.29f), rounded, link);
                var tr = At("Text", bubble, 14, 10, maxText, 10);
                var t = Txt(tr, link ? m.text + "  ›" : m.text, 21, link ? new Color(0.58f, 0.8f, 1f) : Color.white, TextAnchor.UpperLeft, null, link ? FontStyle.Bold : FontStyle.Normal);
                float tw = Mathf.Min(maxText, Mathf.Ceil(t.preferredWidth) + 2);
                tr.sizeDelta = new Vector2(tw, 10);
                float th = Mathf.Ceil(t.preferredHeight);
                tr.sizeDelta = new Vector2(tw, th);
                float bw = Mathf.Max(tw + 28, 96), bh = th + 20 + 16;
                Label(bubble, "Time", m.time, bw - 74, bh - 24, 62, 18, 14, new Color(1, 1, 1, 0.55f), TextAnchor.MiddleRight);
                bubble.sizeDelta = new Vector2(bw, bh);
                bubble.anchoredPosition = new Vector2(m.mine ? ChatW - 16 - bw : 16, -y);
                if (link) Clickable(bubble, OpenPost, img, new Color(0.22f, 0.3f, 0.42f));
                y += bh + 10;
            }
            if (c.typing)
            {
                var tb = At("Typing", msgContent, 16, y, 140, 40);
                Fill(tb, new Color(0.22f, 0.24f, 0.29f), rounded, false);
                Txt(Box("T", tb, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), "печатает…", 18, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter, null, FontStyle.Italic);
                y += 50;
            }
            msgContent.sizeDelta = new Vector2(0, y + 6);
            if (c.replies != null)
            {
                SetReplyHeight(c.replies.Length * 50 + 14);
                for (int i = 0; i < c.replies.Length; i++)
                {
                    int idx = i; var chat = c;
                    Btn(replyArea, "Reply" + i, c.replies[i], 14, 8 + i * 50, ChatW - 28, 44, new Color(0.2f, 0.31f, 0.47f), 19, () => { ChatService.I.Reply(chat, idx); Play(sKey, 0.8f); });
                }
            }
            else
            {
                SetReplyHeight(60);
                var bar = At("Input", replyArea, 14, 10, ChatW - 28, 40);
                Fill(bar, new Color(0.18f, 0.19f, 0.23f), rounded, false);
                Label(bar, "P", "Сообщение…", 14, 0, 400, 40, 18, new Color(1, 1, 1, 0.35f));
            }
            scrollToBottom = true;
        }

        void SetReplyHeight(float h)
        {
            replyArea.offsetMax = new Vector2(0, h);
            msgViewport.offsetMin = new Vector2(0, h);
        }

        void OpenPost() => OpenWindow(postWin);

        // ================= terminal =================
        void TermPrint(string s)
        {
            foreach (var l in s.Split('\n')) termLines.Add(l);
            if (termLines.Count > 200) termLines.RemoveRange(0, termLines.Count - 200);
            RedrawTerm();
        }

        void RedrawTerm()
        {
            int from = Mathf.Max(0, termLines.Count - 40);
            termOut.text = string.Join("\n", termLines.GetRange(from, termLines.Count - from));
            dirty = true;
        }

        void AutoType(string cmd)
        {
            if (autoType.Count > 0) return;
            Focus(termWin);
            termInput = "";
            foreach (var ch in cmd) autoType.Enqueue(ch);
            autoType.Enqueue('\n');
            autoTypeAt = Time.time;
        }

        void Submit() { var s = termInput; termInput = ""; Exec(s); }

        void Exec(string line)
        {
            line = line.Trim();
            TermPrint(PromptStr + line);
            if (line.Length == 0) return;
            termHistory.Add(line);
            var parts = line.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            string cmd = parts[0].ToLowerInvariant(), arg = parts.Length > 1 ? parts[1].Trim() : "";
            switch (cmd)
            {
                case "help": case "помощь":
                    TermPrint("Команды: help, ls, cat <файл>, date, whoami, uname, uptime,\n  echo <текст>, ping <адрес>, weather, history, clear,\n  shiftend — игра, msg — сообщения, exit — закрыть");
                    break;
                case "ls": case "dir":
                    TermPrint(arg.TrimEnd('/') == "фото" ? "насосная_01.jpg  насосная_02.jpg  насосная_03.jpg  крыша.jpg" : "заметки.txt  дела.txt  shiftend.cfg  фото/");
                    break;
                case "cat": TermPrint(Cat(arg)); break;
                case "date": TermPrint("Сейчас " + (GameClock.I ? GameClock.I.HouseTime : "23:40") + ", ночь. Местное время."); break;
                case "whoami": TermPrint("ты. кто же ещё"); break;
                case "uname": TermPrint("Орбита 98 · сборка 4.10 · домашний ПК"); break;
                case "uptime": TermPrint("в работе 3 ч 12 мин · без перезагрузок с прошлой недели"); break;
                case "echo": TermPrint(arg); break;
                case "ping":
                    {
                        string host = arg.Length > 0 ? arg : "localhost";
                        TermPrint($"{host}: ответ 24 мс\n{host}: ответ 23 мс\n{host}: ответ 27 мс\n3 пакета отправлено, 3 получено");
                        break;
                    }
                case "weather": case "погода": TermPrint("Ночь, -3 °C, ясно. Ветер слабый. На просёлках местами гололёд."); break;
                case "history": for (int i = 0; i < termHistory.Count; i++) TermPrint($"{i + 1,3}  {termHistory[i]}"); break;
                case "clear": case "cls": termLines.Clear(); RedrawTerm(); break;
                case "shiftend": case "play": LaunchGame(); break;
                case "msg": case "messages": OpenChat(null); break;
                case "exit": Close(termWin); break;
                case "sudo": TermPrint("Хорошая попытка."); break;
                case "rm": TermPrint("rm: не сегодня."); break;
                default: TermPrint(cmd + ": команда не найдена. Наберите help"); break;
            }
        }

        static string Cat(string f)
        {
            switch (f.ToLowerInvariant())
            {
                case "": return "cat: укажите файл, например: cat заметки.txt";
                case "заметки.txt": return "- Насосная (прошлая осень): вход заварен, крыша провалилась.\n  Фото в папке фото/. Внутри ничего, кроме голубей.\n- Купить батарейки для фонаря.\n- Позвонить маме в воскресенье.";
                case "дела.txt": return "[x] заменить масло в универсале\n[ ] поесть по-человечески\n[ ] разобрать фото с насосной\n[ ] пройти уровень с дроном";
                case "shiftend.cfg": return "sensitivity=1.6\nfov=66\nsound=on\ncheats=0   # даже не думай";
                case "фото": case "фото/": return "cat: фото: это каталог";
                default: return "cat: " + f + ": нет такого файла";
            }
        }

        void OpenKeyboard()
        {
            if (!termWin.Open) return;
            Focus(termWin);
            if (TouchScreenKeyboard.isSupported && (kb == null || !kb.active))
                kb = TouchScreenKeyboard.Open(termInput, TouchScreenKeyboardType.Default, false, false, false, false, "команда");
        }

        void CloseKeyboard()
        {
            if (kb != null) { kb.active = false; kb = null; }
        }

        void PollKeyboard()
        {
            if (kb == null) return;
            switch (kb.status)
            {
                case TouchScreenKeyboard.Status.Visible:
                    if (kb.text != termInput) { termInput = kb.text ?? ""; Play(sKey, 0.6f); dirty = true; }
                    break;
                case TouchScreenKeyboard.Status.Done:
                    termInput = kb.text ?? ""; kb = null; Submit();
                    break;
                default:
                    kb = null;
                    break;
            }
        }

        // Hardware / editor keyboard while the terminal has focus.
        void OnText(char ch)
        {
            if (GameState.I == null || GameState.I.Mode != PlayMode.Desktop || GameState.I.Paused || !TerminalFocused || kb != null) return;
            if (ch == '\r' || ch == '\n') Submit();
            else if (ch == '\b') { if (termInput.Length > 0) termInput = termInput.Substring(0, termInput.Length - 1); }
            else if (!char.IsControl(ch)) termInput += ch;
            Play(sKey, 0.6f);
            dirty = true;
        }

        // ================= touch input =================
        void OnPointer(int phase, int id, Vector2 screenPos)
        {
            if (GameState.I.Mode != PlayMode.Desktop || GameState.I.Paused || player == null) return;
            bool hitPlane = surface.ScreenToUV(player.cam, screenPos, out var uv);
            var p = new Vector2(uv.x * W, uv.y * H);
            if (phase == 0)
            {
                if (activeId != int.MinValue || !hitPlane || uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1) return;
                activeId = id; pressPos = lastPos = p; dragged = false;
                var g = HitTest(p);
                pressTarget = g ? g.GetComponentInParent<DeskClick>() : null;
                scrollTarget = g ? g.GetComponentInParent<DeskScroll>() : null;
                if (g != null)
                {
                    foreach (var w in windows) if (w.Open && g.transform.IsChildOf(w.rect)) { if (focused != w) Focus(w); break; }
                    if (startMenu.gameObject.activeSelf && !g.transform.IsChildOf(startMenu) && (pressTarget == null || pressTarget.name != "Start"))
                        startMenu.gameObject.SetActive(false);
                }
                if (pressTarget) pressTarget.SetPressed(true);
                Play(sClick, 0.45f);
                if (GameClock.I) GameClock.I.NotifyInput();
                dirty = true;
            }
            else if (id == activeId && phase == 1)
            {
                if (!hitPlane) return;
                var d = p - lastPos; lastPos = p;
                if (!dragged && (p - pressPos).magnitude > 14f) { dragged = true; if (pressTarget) pressTarget.SetPressed(false); }
                if (dragged && scrollTarget) scrollTarget.Scroll(d.y);
                dirty = true;
            }
            else if (id == activeId && phase == 2)
            {
                var t = pressTarget;
                bool tap = !dragged;
                ReleasePointer();
                if (t && tap) t.onTap?.Invoke();
                dirty = true;
            }
        }

        void ReleasePointer()
        {
            if (pressTarget) pressTarget.SetPressed(false);
            activeId = int.MinValue; pressTarget = null; scrollTarget = null;
        }

        // Simulated tap in desktop pixels (tests / tutorials).
        public void TapAt(Vector2 desktopPx)
        {
            var g = HitTest(desktopPx);
            var c = g ? g.GetComponentInParent<DeskClick>() : null;
            if (c) c.onTap?.Invoke();
            dirty = true;
        }

        Graphic HitTest(Vector2 p)
        {
            Graphic best = null;
            var list = GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas);
            for (int i = 0; i < list.Count; i++)
            {
                var g = list[i];
                if (g == null || !g.raycastTarget || !g.isActiveAndEnabled || g.canvasRenderer.cull) continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint(g.rectTransform, p, dcam)) continue;
                if (!g.Raycast(p, dcam)) continue;
                if (best == null || IsAbove(g.transform, best.transform)) best = g;
            }
            return best;
        }

        static readonly List<int> pa = new List<int>(), pb = new List<int>();
        static bool IsAbove(Transform a, Transform b)
        {
            if (a.IsChildOf(b)) return true;
            if (b.IsChildOf(a)) return false;
            SiblingPath(a, pa); SiblingPath(b, pb);
            int n = Mathf.Min(pa.Count, pb.Count);
            for (int i = 0; i < n; i++) if (pa[i] != pb[i]) return pa[i] > pb[i];
            return pa.Count > pb.Count;
        }
        static void SiblingPath(Transform t, List<int> l) { l.Clear(); for (; t != null; t = t.parent) l.Insert(0, t.GetSiblingIndex()); }

        // ================= per frame =================
        void Update()
        {
            PollKeyboard();
            if (autoType.Count > 0 && Time.time >= autoTypeAt)
            {
                var ch = autoType.Dequeue();
                if (ch == '\n') Submit(); else termInput += ch;
                Play(sKey, 0.6f);
                autoTypeAt = Time.time + UnityEngine.Random.Range(0.035f, 0.08f);
                dirty = true;
            }
            if (termWin.Open)
            {
                bool caret = TerminalFocused && Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f;
                string s = PromptStr + termInput + (caret ? "_" : "");
                if (s != termLine.text) { termLine.text = s; dirty = true; }
            }
            var ck = GameClock.I ? GameClock.I.HouseTime : "23:40";
            if (ck != clockText.text) { clockText.text = ck; dirty = true; }
            if (notifyRt.gameObject.activeSelf && Time.time > notifyUntil) { notifyRt.gameObject.SetActive(false); dirty = true; }
        }

        void LateUpdate()
        {
            if (gameImage.texture == null && shiftEnd != null && shiftEnd.Texture != null) gameImage.texture = shiftEnd.Texture;
            if (scrollToBottom && root.rect.height > 300) { msgScroll.ToBottom(); scrollToBottom = false; dirty = true; }
            var m = GameState.I.Mode;
            float interval = m == PlayMode.MiniGame ? 0f : m == PlayMode.Desktop ? 1f / 30f : NearPc() ? 0.2f : 1f;
            bool render = dirty || Time.unscaledTime >= nextRender;
            dcam.enabled = render;
            if (render) { dirty = false; nextRender = Time.unscaledTime + interval; }
        }

        bool NearPc() => player && (player.cam.transform.position - display.transform.position).sqrMagnitude < 36f;

        void Play(AudioClip c, float vol)
        {
            if (sfx && c) { sfx.pitch = UnityEngine.Random.Range(0.94f, 1.06f); sfx.PlayOneShot(c, vol); }
        }

        // ================= small UI helpers =================
        static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = Layer };
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            return r;
        }

        static RectTransform Box(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
        {
            var r = Node(name, parent);
            r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = offMin; r.offsetMax = offMax;
            return r;
        }

        // Top-left anchored rect: x from the left edge, y down from the top edge.
        static RectTransform At(string name, Transform parent, float x, float y, float w, float h)
        {
            var r = Node(name, parent);
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            return r;
        }

        static Image Fill(RectTransform r, Color c, Sprite s = null, bool raycast = true)
        {
            var i = r.gameObject.AddComponent<Image>();
            i.color = c; i.raycastTarget = raycast;
            if (s) { i.sprite = s; i.type = s.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple; }
            return i;
        }

        Text Txt(RectTransform r, string s, int size, Color c, TextAnchor a = TextAnchor.MiddleLeft, Font f = null, FontStyle st = FontStyle.Normal)
        {
            var t = r.gameObject.AddComponent<Text>();
            t.font = f ? f : ui; t.fontSize = size; t.color = c; t.alignment = a; t.fontStyle = st;
            t.raycastTarget = false; t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.text = s;
            return t;
        }

        Text Label(Transform parent, string name, string s, float x, float y, float w, float h, int size, Color c, TextAnchor a = TextAnchor.MiddleLeft, FontStyle st = FontStyle.Normal)
            => Txt(At(name, parent, x, y, w, h), s, size, c, a, null, st);

        static DeskClick Clickable(RectTransform r, Action tap, Graphic tint = null, Color? pressed = null)
        {
            var c = r.gameObject.AddComponent<DeskClick>();
            c.onTap = tap; c.tint = tint;
            if (tint) { c.normal = tint.color; c.pressed = pressed ?? Color.Lerp(tint.color, Color.white, 0.25f); }
            return c;
        }

        DeskClick Btn(Transform parent, string name, string label, float x, float y, float w, float h, Color bg, int size, Action tap)
        {
            var r = At(name, parent, x, y, w, h);
            var img = Fill(r, bg, rounded);
            Txt(Box("L", r, Vector2.zero, Vector2.one, new Vector2(8, 0), new Vector2(-8, 0)), label, size, Color.white, TextAnchor.MiddleCenter);
            return Clickable(r, tap, img);
        }

        static string Clip(string s, int n) => string.IsNullOrEmpty(s) || s.Length <= n ? s : s.Substring(0, n - 1) + "…";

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
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - d) * 255));
                }
            t.SetPixels32(px); t.Apply();
            var border = sliced ? new Vector4(radius, radius, radius, radius) : Vector4.zero;
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }

        static Texture2D MakeWallpaper()
        {
            const int w = 320, h = 180;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Orbita_Wallpaper" };
            var px = new Color[w * h];
            Color top = new Color(0.07f, 0.17f, 0.25f), bot = new Color(0.02f, 0.04f, 0.08f);
            float cx = 0.66f * w, cy = 0.55f * h, rx = 0.27f * w, ry = 0.09f * h, ang = -12f * Mathf.Deg2Rad, pr = 0.075f * w;
            float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = Color.Lerp(bot, top, y / (float)h);
                    float dx = x - cx, dy = y - cy;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r < pr + 1.5f)
                    {
                        float k = Mathf.Clamp01(pr + 0.5f - r);
                        var planet = Color.Lerp(new Color(0.08f, 0.2f, 0.3f), new Color(0.3f, 0.55f, 0.65f), Mathf.Clamp01((dx + dy) / (2f * pr) + 0.5f));
                        c = Color.Lerp(c, planet, k);
                    }
                    float ex = dx * cs - dy * sn, ey = dx * sn + dy * cs;
                    float e = Mathf.Abs(Mathf.Sqrt((ex / rx) * (ex / rx) + (ey / ry) * (ey / ry)) - 1f) * ry;
                    bool behind = ey > 0 && r < pr;
                    if (e < 1.3f && !behind) c = Color.Lerp(c, new Color(0.5f, 0.8f, 0.95f), (1.3f - e) / 1.3f * 0.55f);
                    px[y * w + x] = c;
                }
            var rnd = new System.Random(7);
            for (int i = 0; i < 150; i++)
            {
                int x = rnd.Next(w), y = rnd.Next(h / 4, h);
                float b = (float)rnd.NextDouble() * 0.5f + 0.2f;
                px[y * w + x] = Color.Lerp(px[y * w + x], Color.white, b);
            }
            float sa = 38f * Mathf.Deg2Rad;
            float sxl = Mathf.Cos(sa) * rx, syl = Mathf.Sin(sa) * ry;
            int sx = Mathf.RoundToInt(cx + sxl * cs + syl * sn), sy = Mathf.RoundToInt(cy - sxl * sn + syl * cs);
            for (int k = -3; k <= 3; k++)
            {
                if (sx + k >= 0 && sx + k < w && sy >= 0 && sy < h) px[sy * w + sx + k] = Color.Lerp(px[sy * w + sx + k], Color.white, 1f - Mathf.Abs(k) / 4f);
                if (sy + k >= 0 && sy + k < h && sx >= 0 && sx < w) px[(sy + k) * w + sx] = Color.Lerp(px[(sy + k) * w + sx], Color.white, 1f - Mathf.Abs(k) / 4f);
            }
            t.SetPixels(px); t.Apply(false, true);
            return t;
        }

        static AudioClip Synth(string name, float len, Func<float, int, float> f)
        {
            int rate = 22050, n = Mathf.CeilToInt(len * rate);
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)rate, i), -1f, 1f);
            var c = AudioClip.Create(name, n, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        static float Noise(int i)
        {
            uint x = (uint)i * 747796405u + 2891336453u;
            x = ((x >> (int)((x >> 28) + 4)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return x / 4294967295f * 2f - 1f;
        }
    }
}
