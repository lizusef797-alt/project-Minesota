using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Sputnik
{
    // GTA-style smartphone. The button next to the pause button (or Up / P on a keyboard) slides it up from the
    // bottom-right corner over the touch HUD; the left stick keeps working while it is open, the context buttons hide.
    // Apps: Phone (recents / contacts / keypad), Messages (the same ChatService as the PC), X, Maps, News, Photos,
    // Contacts. Pictures are optional files in Assets/SPUTNIK/Resources/Phone/...; a missing picture shows a
    // labelled placeholder with the expected file name.
    public class PhoneUI : MonoBehaviour
    {
        public static PhoneUI I { get; private set; }
        public static bool IsOpen => I != null && I.open;

        const float PW = 480f, PH = 920f, Bezel = 14f, Margin = 56f;
        const float SW = PW - 2 * Bezel, SH = PH - 2 * Bezel;
        const float StatusH = 40f, NavH = 64f, AppH = SH - StatusH - NavH, HeadH = 72f;
        const float OpenY = 24f, PeekY = -PH + 200f, ClosedY = -PH - 60f;
        const float MapSize = 1024f;

        static readonly Color Ink = new Color(0.94f, 0.95f, 0.97f);
        static readonly Color Dim = new Color(0.62f, 0.66f, 0.72f);
        static readonly Color Accent = new Color(0.33f, 0.62f, 1f);
        static readonly Color PageBg = new Color(0.06f, 0.07f, 0.09f);
        static readonly Color HeadBg = new Color(0.09f, 0.1f, 0.12f);
        static readonly Color CardBg = new Color(0.13f, 0.14f, 0.17f);
        static readonly Color Sep = new Color(1f, 1f, 1f, 0.07f);
        static readonly Color Green = new Color(0.2f, 0.72f, 0.36f);
        static readonly Color Red = new Color(0.9f, 0.27f, 0.25f);
        static readonly Color MapInk = new Color(0.2f, 0.21f, 0.24f);

        class Page { public string id; public RectTransform rt; public Action refresh, onBack; public Chat chat; }

        static Font font;
        Sprite rounded, roundedSmall, roundedBig, circle;
        RectTransform root, screen, apps, banner, hudBtn, hudBadge, msgBadge, phoneBadge, homePulse;
        Image homePulseImg;
        Text statusClock, homeClock, hudBadgeText, msgBadgeText, phoneBadgeText, bannerTitle, bannerBody;
        readonly List<Page> stack = new List<Page>();
        bool open, built;
        float curY = ClosedY, velY, peekUntil, bannerUntil;
        Chat bannerChat;

        AudioSource sfx, tone;
        AudioClip sClick, sDing, sRing, sBusy, sBeep, sSit, sHang, sSlide;

        readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        List<PhoneContact> contacts;
        List<FeedPost> feed;
        List<NewsItem> news;
        List<PhotoItem> photos;
        readonly List<CallEntry> recents = new List<CallEntry>();
        FeedPost archivePost;
        int missedUnseen, phoneTab, postTab;
        string dialed = "";

        // call state
        bool inCall;
        PhoneContact callWith;
        CallOutcome outcome;
        float callT, ringFor, stageAt;
        int callStage;
        Text callStatus;

        // map state
        ScrollRect mapScroll;
        RectTransform mapContent;
        float mapZoom = 1f;

        // ---------- read-only state (tests, other systems) ----------
        public string TopPage => stack.Count > 0 ? Top.id : null;
        public bool InCall => inCall;
        public string CallStatusText => callStatus ? callStatus.text : null;
        public float SlideY => curY;
        public RectTransform Root => root;
        public RectTransform HudButton => hudBtn;
        public bool BannerVisible => banner && banner.gameObject.activeSelf;
        public int MissedCalls => missedUnseen;
        public int RecentCount => recents.Count;
        public float MapZoom => mapZoom;
        public Vector2 MapCenter
        {
            get
            {
                if (mapScroll == null) return Vector2.zero;
                var vp = mapScroll.viewport.rect; var pos = mapContent.anchoredPosition;
                return new Vector2((-pos.x + vp.width / 2f) / mapZoom, (pos.y + vp.height / 2f) / mapZoom);
            }
        }

        Page Top => stack[stack.Count - 1];
        string Now => GameClock.I != null ? GameClock.I.HouseTime : "23:40";
        bool Allowed
        {
            get
            {
                if (GameState.I == null) return false;
                var m = GameState.I.Mode;
                return m == PlayMode.Walking || m == PlayMode.Seated || m == PlayMode.Desktop;
            }
        }

        // ================= lifecycle =================
        void Awake() { I = this; }

        void Start()
        {
            if (MobileControls.I == null || GameState.I == null) { enabled = false; return; }
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rounded = PhoneArt.Rounded(18); roundedSmall = PhoneArt.Rounded(10); roundedBig = PhoneArt.Rounded(46); circle = PhoneArt.Circle();
            contacts = PhoneContent.CreateContacts();
            feed = PhoneContent.CreateFeed();
            news = PhoneContent.CreateNews();
            photos = PhoneContent.CreatePhotos();
            recents.AddRange(PhoneContent.CreateRecents());
            foreach (var r in recents) if (r.kind == 2) missedUnseen++;
            archivePost = new FeedPost
            {
                name = ChatService.PostAuthor, handle = ChatService.PostHandle, time = ChatService.PostTime, text = ChatService.PostText,
                image = "x_post_photo", color = new Color(0.42f, 0.44f, 0.5f), replies = 46, reposts = 112, likes = 389
            };
            BuildAudio();
            BuildHudButton();
            BuildPhone();
            built = true;
            if (ChatService.I != null) { ChatService.I.Changed += OnChatChanged; ChatService.I.Incoming += OnIncoming; }
            GameState.I.ModeChanged += OnModeChanged;
            OnModeChanged(GameState.I.Mode, GameState.I.Mode);
            UpdateBadges();
        }

        void OnDestroy()
        {
            if (I == this) I = null;
            if (ChatService.I != null) { ChatService.I.Changed -= OnChatChanged; ChatService.I.Incoming -= OnIncoming; }
            if (GameState.I != null) GameState.I.ModeChanged -= OnModeChanged;
        }

        void Update()
        {
            if (!built) return;
            var kb = Keyboard.current;
            bool typing = PcDesktop.I != null && PcDesktop.I.TerminalFocused && GameState.I.Mode == PlayMode.Desktop;
            if (kb != null && !typing && !GameState.I.Paused)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame) Toggle();
                else if (open && kb.backspaceKey.wasPressedThisFrame) Back();
            }

            float target = open ? OpenY : (Time.unscaledTime < peekUntil ? PeekY : ClosedY);
            curY = Mathf.SmoothDamp(curY, target, ref velY, 0.11f, Mathf.Infinity, Time.unscaledDeltaTime);
            if (Mathf.Abs(curY - target) < 0.5f) { curY = target; velY = 0f; }
            root.anchoredPosition = new Vector2(-Margin, curY);
            bool visible = curY > ClosedY + 0.5f;
            if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);

            if (banner.gameObject.activeSelf && Time.unscaledTime > bannerUntil) banner.gameObject.SetActive(false);
            string now = Now;
            if (statusClock.text != now) { statusClock.text = now; homeClock.text = now; }
            if (homePulse != null && homePulse.gameObject.activeInHierarchy)
            {
                float k = Mathf.Repeat(Time.unscaledTime, 1.6f) / 1.6f;
                homePulse.sizeDelta = Vector2.one * Mathf.Lerp(26f, 84f, k);
                homePulseImg.color = new Color(0.25f, 0.55f, 1f, 0.5f * (1f - k));
            }
            UpdateCall();
        }

        // ================= open / close / navigation =================
        public void Toggle() { if (open) Close(); else Open(); }

        public void Open()
        {
            if (!built || open || !Allowed) return;
            open = true;
            peekUntil = 0f;
            root.gameObject.SetActive(true);
            MobileControls.I.SuppressContext(true);
            hudBtn.gameObject.SetActive(false);
            sfx.PlayOneShot(sSlide, 0.5f);
            if (GameClock.I != null) GameClock.I.NotifyInput();
            Top.refresh?.Invoke();
        }

        public void Close()
        {
            if (!open) return;
            if (inCall) EndCall(true, true);
            open = false;
            MobileControls.I.SuppressContext(false);
            hudBtn.gameObject.SetActive(Allowed);
            sfx.PlayOneShot(sSlide, 0.35f);
        }

        public void Back()
        {
            if (!open) return;
            if (Top.onBack != null) { Top.onBack(); return; }
            if (stack.Count > 1) Pop(); else Close();
        }

        public void GoHome()
        {
            if (inCall) EndCall(true, true);
            while (stack.Count > 1) { var t = Top; stack.RemoveAt(stack.Count - 1); t.rt.gameObject.SetActive(false); Destroy(t.rt.gameObject); }
            Top.rt.gameObject.SetActive(true);
            Top.refresh?.Invoke();
        }

        public void OpenApp(string id)
        {
            if (!built) return;
            if (!open) Open();
            if (!open) return;
            GoHome();
            switch (id)
            {
                case "phone": OpenPhoneApp(0); break;
                case "contacts": OpenPhoneApp(1); break;
                case "messages": OpenMessages(); break;
                case "x": OpenX(); break;
                case "maps": OpenMaps(); break;
                case "news": OpenNews(); break;
                case "photos": OpenPhotos(); break;
            }
        }

        Page NewPage(string id, bool opaque)
        {
            var rt = Stretch("Page_" + id, apps);
            if (opaque) Fill(rt, PageBg, null, true);
            return new Page { id = id, rt = rt };
        }

        void Push(Page p)
        {
            if (stack.Count > 0) Top.rt.gameObject.SetActive(false);
            stack.Add(p);
        }

        void Pop()
        {
            if (stack.Count <= 1) return;
            var t = Top;
            stack.RemoveAt(stack.Count - 1);
            t.rt.gameObject.SetActive(false);
            Destroy(t.rt.gameObject);
            Top.rt.gameObject.SetActive(true);
            Top.refresh?.Invoke();
        }

        void OnModeChanged(PlayMode old, PlayMode m)
        {
            if (!Allowed) { if (open) Close(); peekUntil = 0f; }
            hudBtn.gameObject.SetActive(Allowed && !open);
        }

        // ================= notifications =================
        void OnChatChanged(Chat c)
        {
            UpdateBadges();
            if (!built || stack.Count == 0) return;
            var t = Top;
            if (t.refresh == null) return;
            if (t.id == "home" || t.id == "messages" || t.id == "x" || (t.id == "chat" && t.chat == c)) t.refresh();
        }

        void OnIncoming(Chat c)
        {
            UpdateBadges();
            if (!built) return;
            if (open && Top.id == "chat" && Top.chat == c) { ChatService.I.MarkRead(c); return; }
            var last = c.Last;
            string body = last == null ? "" : (last.attachment != null && c.messages.Count > 1 ? c.messages[c.messages.Count - 2].text : last.text);
            bannerChat = c;
            bannerTitle.text = c.name;
            bannerBody.text = Fit(bannerBody, body);
            banner.gameObject.SetActive(true);
            banner.SetAsLastSibling();
            bannerUntil = Time.unscaledTime + 4.5f;
            sfx.PlayOneShot(sDing, 0.8f);
            var m = GameState.I.Mode;
            if (!open && (m == PlayMode.Walking || m == PlayMode.Seated)) peekUntil = Time.unscaledTime + 4.5f;
        }

        void OnBannerTap()
        {
            banner.gameObject.SetActive(false);
            var c = bannerChat;
            if (c == null) return;
            if (!open) Open();
            if (!open) return;
            GoHome();
            OpenMessages();
            OpenChatPage(c);
        }

        void UpdateBadges()
        {
            int msgs = ChatService.I != null ? ChatService.I.TotalUnread : 0;
            SetBadge(msgBadge, msgBadgeText, msgs);
            SetBadge(phoneBadge, phoneBadgeText, missedUnseen);
            SetBadge(hudBadge, hudBadgeText, msgs + missedUnseen);
        }

        static void SetBadge(RectTransform b, Text t, int n)
        {
            if (b == null) return;
            b.gameObject.SetActive(n > 0);
            t.text = n > 9 ? "9+" : n.ToString();
        }

        // ================= construction =================
        void BuildAudio()
        {
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false; sfx.spatialBlend = 0f; sfx.volume = 0.6f;
            tone = gameObject.AddComponent<AudioSource>();
            tone.playOnAwake = false; tone.spatialBlend = 0f; tone.volume = 0.4f; tone.loop = true;
            sClick = PhoneArt.Click(); sDing = PhoneArt.Ding(); sRing = PhoneArt.Ringback(); sBusy = PhoneArt.Busy();
            sBeep = PhoneArt.Beep(); sSit = PhoneArt.Sit(); sHang = PhoneArt.Hangup(); sSlide = PhoneArt.Slide();
        }

        void BuildHudButton()
        {
            hudBtn = Node("PhoneButton", null);
            MobileControls.I.AddToSafeArea(hudBtn);
            hudBtn.anchorMin = hudBtn.anchorMax = new Vector2(1f, 1f);
            hudBtn.anchoredPosition = new Vector2(-220f, -80f);
            hudBtn.sizeDelta = new Vector2(110f, 110f);
            var bg = Fill(hudBtn, new Color(0.08f, 0.09f, 0.11f, 0.62f), rounded, true);
            var ic = Node("Icon", hudBtn);
            ic.sizeDelta = new Vector2(64f, 64f);
            var ii = ic.gameObject.AddComponent<Image>(); ii.sprite = PhoneArt.Icon("device"); ii.raycastTarget = false;
            Tap(hudBtn, bg, Toggle, false, new Color(0.7f, 0.85f, 1f));
            hudBadge = Node("Badge", hudBtn);
            hudBadge.anchorMin = hudBadge.anchorMax = new Vector2(1f, 1f);
            hudBadge.sizeDelta = new Vector2(42f, 42f);
            hudBadge.anchoredPosition = new Vector2(-8f, -8f);
            Fill(hudBadge, Red, circle);
            hudBadgeText = Txt(Stretch("T", hudBadge), "", 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            hudBadge.gameObject.SetActive(false);
        }

        void BuildPhone()
        {
            root = Node("Phone", null);
            MobileControls.I.AddOverlay(root);
            root.anchorMin = root.anchorMax = new Vector2(1f, 0f);
            root.pivot = new Vector2(1f, 0f);
            root.sizeDelta = new Vector2(PW, PH);
            root.anchoredPosition = new Vector2(-Margin, ClosedY);
            Fill(root, new Color(0.03f, 0.03f, 0.04f), roundedBig, true);
            var rim = Stretch("Rim", root, 3, 3, 3, 3); Fill(rim, new Color(0.11f, 0.11f, 0.13f), roundedBig);

            screen = Stretch("Screen", root, Bezel, Bezel, Bezel, Bezel);
            Fill(screen, Color.black, rounded, true);
            screen.gameObject.AddComponent<RectMask2D>();
            var wp = Stretch("Wallpaper", screen);
            var raw = wp.gameObject.AddComponent<RawImage>(); raw.raycastTarget = false;
            var wt = Tex("wallpaper");
            if (wt) { raw.texture = wt; Cover(raw, wt, SW, SH); } else raw.texture = PhoneArt.Wallpaper();

            apps = Stretch("Apps", screen, 0, StatusH, 0, NavH);
            BuildStatus();
            BuildNav();
            BuildBanner();
            stack.Add(BuildHome());
            root.gameObject.SetActive(false);
        }

        void BuildStatus()
        {
            var sb = At("Status", screen, 0, 0, SW, StatusH);
            Fill(sb, new Color(0f, 0f, 0f, 0.35f));
            statusClock = Label(sb, Now, 24, 0, 120, StatusH, 20, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Label(sb, "LTE   64%", SW - 184, 0, 160, StatusH, 18, Ink, TextAnchor.MiddleRight, FontStyle.Bold);
        }

        void BuildNav()
        {
            var nav = At("Nav", screen, 0, SH - NavH, SW, NavH);
            Fill(nav, new Color(0f, 0f, 0f, 0.6f), null, true);
            string[] glyph = { "◄", "●", "▼" };
            string[] names = { "Back", "Home", "Hide" };
            Action[] acts = { Back, GoHome, Close };
            float w = SW / 3f;
            for (int i = 0; i < 3; i++)
            {
                var b = At(names[i], nav, i * w, 0, w, NavH);
                var img = Fill(b, Color.white, null, true);
                Txt(Stretch("G", b), glyph[i], 26, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter);
                Tap(b, img, acts[i], true);
            }
        }

        void BuildBanner()
        {
            banner = At("Banner", screen, 10, StatusH + 6, SW - 20, 104);
            var img = Fill(banner, new Color(0.17f, 0.18f, 0.22f, 0.98f), rounded, true);
            var ic = At("Icon", banner, 14, 22, 60, 60);
            Fill(ic, new Color(0.25f, 0.6f, 1f), roundedSmall);
            var g = Stretch("G", ic, 11, 11, 11, 11);
            var gi = g.gameObject.AddComponent<Image>(); gi.sprite = PhoneArt.Icon("messages"); gi.raycastTarget = false;
            bannerTitle = Label(banner, "", 88, 10, SW - 120, 32, 21, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            bannerBody = Label(banner, "", 88, 44, SW - 120, 54, 18, Dim, TextAnchor.UpperLeft);
            Tap(banner, img, OnBannerTap);
            banner.gameObject.SetActive(false);
        }

        Page BuildHome()
        {
            var p = NewPage("home", false);
            homeClock = Label(p.rt, Now, 0, 36, SW, 100, 84, Color.white, TextAnchor.MiddleCenter);
            Label(p.rt, PhoneContent.DateLine, 0, 134, SW, 34, 22, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter);
            string[] ids = { "phone", "messages", "x", "maps", "news", "photos", "contacts" };
            string[] names = { "Телефон", "Сообщения", "X", "Карты", "Новости", "Фото", "Контакты" };
            Color[] cols =
            {
                Green, new Color(0.25f, 0.6f, 1f), new Color(0.14f, 0.14f, 0.16f), new Color(0.95f, 0.47f, 0.3f),
                new Color(0.85f, 0.22f, 0.27f), new Color(0.96f, 0.7f, 0.2f), new Color(0.5f, 0.52f, 0.6f)
            };
            float cw = SW / 4f;
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                var cell = At("App_" + id, p.rt, (i % 4) * cw, 222 + (i / 4) * 142, cw, 130);
                var hit = Fill(cell, Color.white, null, true);
                var ic = At("Icon", cell, (cw - 84f) / 2f, 0, 84, 84);
                Fill(ic, cols[i], rounded);
                var g = Stretch("G", ic, 17, 17, 17, 17);
                var gi = g.gameObject.AddComponent<Image>(); gi.sprite = PhoneArt.Icon(id); gi.raycastTarget = false;
                Label(cell, names[i], 0, 90, cw, 30, 17, Color.white, TextAnchor.MiddleCenter);
                Tap(cell, hit, () => OpenApp(id), true);
                if (id == "messages") msgBadge = Badge(ic, out msgBadgeText);
                if (id == "phone") phoneBadge = Badge(ic, out phoneBadgeText);
            }
            p.refresh = UpdateBadges;
            return p;
        }

        RectTransform Badge(RectTransform icon, out Text t)
        {
            var b = Node("Badge", icon);
            b.anchorMin = b.anchorMax = new Vector2(1f, 1f);
            b.sizeDelta = new Vector2(34f, 34f);
            b.anchoredPosition = new Vector2(-4f, -4f);
            Fill(b, Red, circle);
            t = Txt(Stretch("T", b), "", 18, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            b.gameObject.SetActive(false);
            return b;
        }

        RectTransform Header(RectTransform page, string title, string sub)
        {
            var h = At("Header", page, 0, 0, SW, HeadH);
            Fill(h, HeadBg, null, true);
            if (sub == null) Label(h, title, 22, 0, SW - 44, HeadH, 28, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            else
            {
                Label(h, title, 22, 6, SW - 44, 36, 26, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                Label(h, sub, 22, 40, SW - 44, 26, 16, Dim);
            }
            Fill(At("Line", h, 0, HeadH - 1, SW, 1), Sep);
            return h;
        }

        RectTransform Body(Page p, float top, out ScrollRect sr)
        {
            var area = At("Body", p.rt, 0, top, SW, AppH - top);
            return MakeScroll(area, out sr, false);
        }

        // ================= Messages =================
        void OpenMessages()
        {
            var p = NewPage("messages", true);
            Header(p.rt, "Сообщения", null);
            var content = Body(p, HeadH, out _);
            p.refresh = () => FillChatList(content);
            Push(p);
            p.refresh();
        }

        void FillChatList(RectTransform content)
        {
            Clear(content);
            float y = 0;
            if (ChatService.I != null)
                foreach (var c in ChatService.I.chats)
                {
                    var chat = c;
                    var row = At("Row_" + c.id, content, 0, y, SW, 96);
                    var bg = Fill(row, Color.white, null, true);
                    Avatar(row, 16, 18, 60, c.name, c.avatar, ChatAvatar(c.id));
                    Label(row, c.name, 92, 14, SW - 92 - 96, 32, 22, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                    var last = c.Last;
                    string preview = c.typing ? "печатает…" : last == null ? "" : (last.mine ? "Вы: " : "") + last.text;
                    var pv = Label(row, "", 92, 50, SW - 92 - 70, 30, 18, Dim);
                pv.text = Fit(pv, preview);
                    if (last != null) Label(row, last.time, SW - 96, 14, 80, 32, 16, Dim, TextAnchor.MiddleRight);
                    if (c.unread > 0)
                    {
                        var b = At("Unread", row, SW - 56, 52, 40, 28);
                        Fill(b, Accent, rounded);
                        Txt(Stretch("T", b), c.unread.ToString(), 17, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                    }
                    Fill(At("Line", row, 92, 95, SW - 92, 1), Sep);
                    Tap(row, bg, () => OpenChatPage(chat), true);
                    y += 96;
                }
            content.sizeDelta = new Vector2(0, y);
        }

        static string ChatAvatar(string id) => id == "sam" ? "sam" : id == "mom" ? "mom" : null;

        void OpenChatPage(Chat c)
        {
            if (c == null) return;
            var p = NewPage("chat", true);
            p.chat = c;
            Header(p.rt, c.name, null);
            var area = At("Body", p.rt, 0, HeadH, SW, AppH - HeadH);
            ScrollRect sr;
            var content = MakeScroll(area, out sr, false);
            RectTransform replies = null;
            p.refresh = () =>
            {
                if (open && stack.Count > 0 && Top == p && c.unread > 0) { ChatService.I.MarkRead(c); return; }   // raises Changed -> refresh
                if (replies != null) { replies.gameObject.SetActive(false); Destroy(replies.gameObject); }
                float rh = c.replies != null ? c.replies.Length * 62 + 14 : 70;
                replies = At("Replies", p.rt, 0, AppH - rh, SW, rh);
                Fill(replies, HeadBg, null, true);
                area.sizeDelta = new Vector2(SW, AppH - HeadH - rh);
                FillMessages(content, c);
                if (c.replies != null)
                    for (int i = 0; i < c.replies.Length; i++)
                    {
                        int idx = i;
                        Btn(replies, "Reply" + i, c.replies[i], 12, 8 + i * 62, SW - 24, 54, new Color(0.2f, 0.33f, 0.52f), 18, () => ChatService.I.Reply(c, idx));
                    }
                else
                {
                    var bar = At("Input", replies, 12, 12, SW - 24, 46);
                    Fill(bar, new Color(0.17f, 0.18f, 0.22f), rounded);
                    Label(bar, "Сообщение…", 18, 0, SW - 60, 46, 18, new Color(1f, 1f, 1f, 0.35f));
                }
                Canvas.ForceUpdateCanvases();
                sr.verticalNormalizedPosition = 0f;
            };
            Push(p);
            p.refresh();
        }

        void FillMessages(RectTransform content, Chat c)
        {
            Clear(content);
            const float maxW = 318f;
            float y = 14;
            foreach (var m in c.messages)
            {
                bool link = m.attachment != null;
                var bubble = At(link ? "Attachment" : "Msg", content, 0, 0, 10, 10);
                var col = m.mine ? new Color(0.22f, 0.45f, 0.82f) : link ? new Color(0.14f, 0.24f, 0.36f) : new Color(0.2f, 0.22f, 0.27f);
                var img = Fill(bubble, col, rounded, link);
                var tr = At("Text", bubble, 14, 10, maxW, 10);
                var t = Txt(tr, link ? m.text + "  ›" : m.text, 19, link ? new Color(0.62f, 0.83f, 1f) : Color.white, TextAnchor.UpperLeft, link ? FontStyle.Bold : FontStyle.Normal);
                float tw = Mathf.Min(maxW, Mathf.Ceil(t.preferredWidth) + 2f);
                float th = Mathf.Ceil(Measure(t, tw));
                tr.sizeDelta = new Vector2(tw, th);
                float bw = Mathf.Max(tw + 28f, 96f), bh = th + 38f;
                Label(bubble, m.time ?? "", bw - 78, bh - 24, 66, 20, 13, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleRight);
                bubble.sizeDelta = new Vector2(bw, bh);
                bubble.anchoredPosition = new Vector2(m.mine ? SW - 14 - bw : 14, -y);
                if (link) Tap(bubble, img, OpenPostDetail);
                y += bh + 10;
            }
            if (c.typing)
            {
                var tb = At("Typing", content, 14, y, 150, 42);
                Fill(tb, new Color(0.2f, 0.22f, 0.27f), rounded);
                Txt(Stretch("T", tb), "печатает…", 17, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleCenter, FontStyle.Italic);
                y += 52;
            }
            content.sizeDelta = new Vector2(0, y + 8);
        }

        // ================= X =================
        bool PostShared
        {
            get
            {
                if (ChatService.I == null) return false;
                foreach (var c in ChatService.I.chats)
                    foreach (var m in c.messages)
                        if (m.attachment == ChatService.PostAttachment) return true;
                return false;
            }
        }

        void OpenX()
        {
            var p = NewPage("x", true);
            Header(p.rt, "X", "Для вас");
            var content = Body(p, HeadH, out _);
            p.refresh = () => FillFeed(content);
            Push(p);
            p.refresh();
        }

        void FillFeed(RectTransform content)
        {
            Clear(content);
            float y = 0;
            if (PostShared) y = PostCard(content, y, archivePost, true);   // the archive post appears once Sam has shared it
            foreach (var fp in feed) y = PostCard(content, y, fp, false);
            content.sizeDelta = new Vector2(0, y + 20);
        }

        float PostCard(RectTransform content, float y, FeedPost fp, bool special)
        {
            const float tx = 80f;
            float tw = SW - tx - 16f;
            var card = At(special ? "Post_Archive" : "Post", content, 0, y, SW, 10);
            var bg = Fill(card, special ? Color.white : new Color(0f, 0f, 0f, 0f), null, special);
            float top = 12;
            if (special) { Label(card, "Сэм прислал вам эту публикацию", tx, 8, tw, 24, 15, Accent); top = 36; }
            Avatar(card, 16, top + 2, 52, fp.name, fp.color, fp.avatar);
            Label(card, fp.name, tx, top, tw, 28, 20, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Label(card, fp.handle + " · " + fp.time, tx, top + 28, tw, 24, 16, Dim);
            var tr = At("Text", card, tx, top + 58, tw, 10);
            var t = Txt(tr, special ? Clip(fp.text, 150) : fp.text, 19, Ink);
            float th = Mathf.Ceil(Measure(t, tw));
            tr.sizeDelta = new Vector2(tw, th);
            float cy = top + 58 + th + 10;
            if (!string.IsNullOrEmpty(fp.image))
            {
                float ih = Mathf.Round(tw * 9f / 16f);
                Picture(card, "X/" + fp.image, tx, cy, tw, ih);
                cy += ih + 10;
            }
            Label(card, "Ответы " + fp.replies, tx, cy, 120, 34, 16, Dim);
            Label(card, "Репосты " + fp.reposts, tx + 120, cy, 130, 34, 16, Dim);
            var like = At("Like", card, tx + 252, cy, tw - 252, 34);
            var likeBg = Fill(like, Color.white, null, true);
            var lt = Txt(Stretch("L", like), "", 17, Dim, TextAnchor.MiddleLeft, FontStyle.Bold);
            Action paint = () => { lt.text = "♥ " + fp.likes; lt.color = fp.liked ? new Color(0.98f, 0.3f, 0.45f) : Dim; };
            paint();
            Tap(like, likeBg, () => { fp.liked = !fp.liked; fp.likes += fp.liked ? 1 : -1; paint(); }, true);
            cy += 44;
            Fill(At("Line", card, 0, cy - 1, SW, 1), Sep);
            card.sizeDelta = new Vector2(SW, cy);
            if (special) Tap(card, bg, OpenPostDetail, true);
            return y + cy;
        }

        // The archive post with its attachments. The tabs "Скан" and "Карта" are reserved for the stage-3 brief.
        public void OpenPostDetail()
        {
            if (!built) return;
            if (!open) Open();
            if (!open || Top.id == "post") return;
            var p = NewPage("post", true);
            Header(p.rt, "Публикация", null);
            var content = Body(p, HeadH, out _);
            var fp = archivePost;
            float tw = SW - 32f;
            Avatar(content, 16, 16, 60, fp.name, fp.color, fp.avatar);
            Label(content, fp.name, 90, 16, SW - 106, 30, 21, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Label(content, fp.handle + " · Сегодня, " + fp.time, 90, 46, SW - 106, 26, 16, Dim);
            var tr = At("Text", content, 16, 92, tw, 10);
            var t = Txt(tr, fp.text, 20, Ink);
            float th = Mathf.Ceil(Measure(t, tw));
            tr.sizeDelta = new Vector2(tw, th);
            float y = 92 + th + 16;

            string[] tabs = { "Фото", "Скан", "Карта" };
            string[] files = { "x_post_photo", "x_post_scan", "x_post_map" };
            string[] caps = { "Фото из публикации", "Скан заметки из подшивки 1978 года", "Карта сегодня" };
            float tbw = tw / 3f, ih = Mathf.Round(tw * 3f / 4f);
            var slot = At("Slot", content, 16, y + 56, tw, ih);
            var slotHit = Fill(slot, Color.white, null, true);
            var cap = Label(content, "", 16, y + 56 + ih + 8, tw, 28, 16, Dim);
            var tabImgs = new Image[3];
            var tabTexts = new Text[3];
            Action<int> select = i =>
            {
                postTab = i;
                Clear(slot);
                Picture(slot, "X/" + files[i], 0, 0, tw, ih);
                cap.text = caps[i];
                for (int k = 0; k < 3; k++) { tabImgs[k].color = k == i ? Accent : CardBg; tabTexts[k].color = k == i ? Color.white : Dim; }
            };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var b = At("Tab_" + files[i], content, 16 + i * tbw, y, tbw - 6, 46);
                tabImgs[i] = Fill(b, CardBg, rounded, true);
                tabTexts[i] = Txt(Stretch("L", b), tabs[i], 18, Dim, TextAnchor.MiddleCenter, FontStyle.Bold);
                Tap(b, tabImgs[i], () => select(idx));
            }
            select(0);
            Tap(slot, slotHit, () => OpenViewer("X/" + files[postTab], caps[postTab], fp.name + " · " + fp.time), true);
            y += 56 + ih + 44;
            Label(content, "Ответы " + fp.replies + "  ·  Репосты " + fp.reposts + "  ·  ♥ " + fp.likes, 16, y, tw, 28, 16, Dim);
            content.sizeDelta = new Vector2(0, y + 44);
            Push(p);
        }

        // ================= News =================
        void OpenNews()
        {
            var p = NewPage("news", true);
            Header(p.rt, "Новости", "Ридж-Вэлли и округ");
            var content = Body(p, HeadH, out _);
            float y = 12, tw = SW - 28f, iw = tw - 32f;
            foreach (var n in news)
            {
                var item = n;
                var card = At("News_" + n.image, content, 14, y, tw, 10);
                var bg = Fill(card, CardBg, rounded, true);
                float ih = Mathf.Round(tw * 9f / 16f);
                Picture(card, "News/" + n.image, 0, 0, tw, ih);
                Label(card, n.category, 16, ih + 10, iw, 22, 14, n.tint, TextAnchor.MiddleLeft, FontStyle.Bold);
                var tr = At("Title", card, 16, ih + 34, iw, 10);
                var t = Txt(tr, n.title, 21, Ink, TextAnchor.UpperLeft, FontStyle.Bold);
                float th = Mathf.Ceil(Measure(t, iw));
                tr.sizeDelta = new Vector2(iw, th);
                Label(card, n.source + " · " + n.time, 16, ih + 40 + th, iw, 24, 15, Dim);
                float ch = ih + 40 + th + 36;
                card.sizeDelta = new Vector2(tw, ch);
                Tap(card, bg, () => OpenArticle(item));
                y += ch + 14;
            }
            content.sizeDelta = new Vector2(0, y);
            Push(p);
        }

        void OpenArticle(NewsItem n)
        {
            var p = NewPage("article", true);
            Header(p.rt, "Новости", null);
            var content = Body(p, HeadH, out _);
            float tw = SW - 32f, ih = Mathf.Round(SW * 9f / 16f);
            Picture(content, "News/" + n.image, 0, 0, SW, ih);
            float y = ih + 14;
            Label(content, n.category, 16, y, tw, 22, 14, n.tint, TextAnchor.MiddleLeft, FontStyle.Bold);
            y += 26;
            var tr = At("Title", content, 16, y, tw, 10);
            var t = Txt(tr, n.title, 25, Ink, TextAnchor.UpperLeft, FontStyle.Bold);
            float th = Mathf.Ceil(Measure(t, tw));
            tr.sizeDelta = new Vector2(tw, th);
            y += th + 6;
            Label(content, n.source + " · " + n.time, 16, y, tw, 24, 15, Dim);
            y += 36;
            var br = At("Text", content, 16, y, tw, 10);
            var bt = Txt(br, n.body, 19, new Color(0.86f, 0.88f, 0.92f));
            bt.lineSpacing = 1.1f;
            float bh = Mathf.Ceil(Measure(bt, tw));
            br.sizeDelta = new Vector2(tw, bh);
            y += bh + 30;
            content.sizeDelta = new Vector2(0, y);
            Push(p);
        }

        // ================= Photos =================
        void OpenPhotos()
        {
            var p = NewPage("photos", true);
            Header(p.rt, "Фото", photos.Count + " фото");
            var content = Body(p, HeadH, out _);
            const float gap = 6f;
            float cell = Mathf.Floor((SW - gap * 4f) / 3f), y = 10;
            for (int s = 0; s < PhoneContent.PhotoSections.Length; s++)
            {
                Label(content, PhoneContent.PhotoSections[s], 14, y, SW - 28, 34, 19, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                y += 40;
                int col = 0;
                foreach (var ph in photos)
                {
                    if (ph.section != s) continue;
                    var item = ph;
                    var c = At("Thumb_" + ph.file, content, gap + col * (cell + gap), y, cell, cell);
                    var hit = Fill(c, new Color(0f, 0f, 0f, 0f), null, true);
                    Picture(c, "Photos/" + ph.file, 0, 0, cell, cell);
                    Tap(c, hit, () => OpenViewer("Photos/" + item.file, item.caption, item.date), true);
                    if (++col == 3) { col = 0; y += cell + gap; }
                }
                if (col != 0) y += cell + gap;
                y += 12;
            }
            content.sizeDelta = new Vector2(0, y);
            Push(p);
        }

        void OpenViewer(string path, string caption, string date)
        {
            var p = NewPage("viewer", false);
            Fill(p.rt, Color.black, null, true);
            float ah = AppH - 110f;
            Picture(p.rt, path, 0, 10, SW, ah - 10, true);
            Label(p.rt, caption, 18, ah + 10, SW - 36, 34, 21, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            Label(p.rt, date, 18, ah + 46, SW - 36, 28, 16, Dim);
            Push(p);
        }

        // ================= Phone: recents / contacts / keypad =================
        void OpenPhoneApp(int tab)
        {
            phoneTab = tab;
            var p = NewPage("phone", true);
            var body = At("TabBody", p.rt, 0, 0, SW, AppH - 70);
            var bar = At("TabBar", p.rt, 0, AppH - 70, SW, 70);
            Fill(bar, HeadBg, null, true);
            string[] names = { "Недавние", "Контакты", "Клавиатура" };
            var tabTexts = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var b = At("Tab" + i, bar, i * SW / 3f, 0, SW / 3f, 70);
                var img = Fill(b, Color.white, null, true);
                tabTexts[i] = Txt(Stretch("L", b), names[i], 17, Dim, TextAnchor.MiddleCenter, FontStyle.Bold);
                Tap(b, img, () => { phoneTab = idx; p.refresh(); }, true);
            }
            p.refresh = () =>
            {
                for (int k = 0; k < 3; k++) tabTexts[k].color = k == phoneTab ? Accent : Dim;
                Clear(body);
                if (phoneTab == 0) BuildRecents(body);
                else if (phoneTab == 1) BuildContacts(body);
                else BuildKeypad(body);
            };
            Push(p);
            p.refresh();
        }

        void BuildRecents(RectTransform body)
        {
            if (missedUnseen > 0) { missedUnseen = 0; UpdateBadges(); }
            Header(body, "Недавние", null);
            var area = At("List", body, 0, HeadH, SW, AppH - 70 - HeadH);
            var content = MakeScroll(area, out _, false);
            float y = 0;
            foreach (var r in recents)
            {
                var e = r;
                var ct = FindContact(e.number);
                var row = At("Call", content, 0, y, SW, 84);
                var bg = Fill(row, Color.white, null, true);
                Avatar(row, 16, 14, 56, e.name, ct != null ? ct.color : new Color(0.4f, 0.42f, 0.48f), ct != null ? ct.avatar : null);
                Label(row, e.name, 88, 12, SW - 88 - 100, 32, 21, e.kind == 2 ? Red : Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                Label(row, e.kind == 0 ? "Исходящий" : e.kind == 1 ? "Входящий" : "Пропущенный", 88, 44, 220, 26, 16, Dim);
                Label(row, e.time, SW - 100, 12, 84, 32, 16, Dim, TextAnchor.MiddleRight);
                Fill(At("Line", row, 88, 83, SW - 88, 1), Sep);
                Tap(row, bg, () => StartCall(ct, e.number), true);
                y += 84;
            }
            content.sizeDelta = new Vector2(0, y);
        }

        void BuildContacts(RectTransform body)
        {
            Header(body, "Контакты", contacts.Count + " контактов");
            var area = At("List", body, 0, HeadH, SW, AppH - 70 - HeadH);
            var content = MakeScroll(area, out _, false);
            float y = 0;
            foreach (var c in contacts)
            {
                var ct = c;
                var row = At("Contact", content, 0, y, SW, 80);
                var bg = Fill(row, Color.white, null, true);
                Avatar(row, 16, 12, 56, c.name, c.color, c.avatar);
                Label(row, c.name, 88, 10, SW - 104, 32, 21, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                Label(row, c.note, 88, 42, SW - 104, 26, 16, Dim);
                Fill(At("Line", row, 88, 79, SW - 88, 1), Sep);
                Tap(row, bg, () => OpenContact(ct), true);
                y += 80;
            }
            content.sizeDelta = new Vector2(0, y);
        }

        void OpenContact(PhoneContact c)
        {
            var p = NewPage("contact", true);
            Header(p.rt, "Контакт", null);
            Avatar(p.rt, (SW - 140f) / 2f, HeadH + 30, 140, c.name, c.color, c.avatar);
            Label(p.rt, c.name, 10, HeadH + 186, SW - 20, 40, 28, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            Label(p.rt, c.note, 10, HeadH + 228, SW - 20, 28, 17, Dim, TextAnchor.MiddleCenter);
            Label(p.rt, c.number, 10, HeadH + 262, SW - 20, 30, 22, Ink, TextAnchor.MiddleCenter);
            Btn(p.rt, "Call", "Позвонить", 30, HeadH + 320, SW - 60, 64, Green, 21, () => StartCall(c, c.number));
            var chat = c.chatId != null && ChatService.I != null ? ChatService.I.Get(c.chatId) : null;
            if (chat != null) Btn(p.rt, "Write", "Написать", 30, HeadH + 398, SW - 60, 64, new Color(0.25f, 0.5f, 0.9f), 21, () => OpenChatPage(chat));
            Push(p);
        }

        void BuildKeypad(RectTransform body)
        {
            var dialText = Label(body, dialed, 20, 30, SW - 40, 70, 38, Ink, TextAnchor.MiddleCenter);
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "*", "0", "#" };
            const float kw = 112f, kh = 84f;
            float gx = (SW - kw * 3f) / 4f;
            for (int i = 0; i < keys.Length; i++)
            {
                string k = keys[i];
                var b = At("Key" + k, body, gx + (i % 3) * (kw + gx), 120 + (i / 3) * (kh + 12), kw, kh);
                var img = Fill(b, CardBg, rounded, true);
                Txt(Stretch("L", b), k, 32, Ink, TextAnchor.MiddleCenter);
                Tap(b, img, () => { if (dialed.Length < 14) dialed += k; dialText.text = dialed; });
            }
            float by = 120 + 4 * (kh + 12) + 6;
            Btn(body, "Dial", "Вызов", gx, by, kw * 2 + gx, 70, Green, 21, () => { if (dialed.Length > 0) StartCall(FindContact(dialed), dialed); });
            Btn(body, "Del", "←", gx * 3 + kw * 2, by, kw, 70, CardBg, 26, () => { if (dialed.Length > 0) dialed = dialed.Substring(0, dialed.Length - 1); dialText.text = dialed; });
        }

        PhoneContact FindContact(string number)
        {
            string d = Digits(number);
            if (d.Length == 0) return null;
            foreach (var c in contacts) if (Digits(c.number) == d) return c;
            return null;
        }

        static string Digits(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var ch in s ?? "") if (char.IsDigit(ch)) sb.Append(ch);
            return sb.ToString();
        }

        // ================= calls =================
        public void StartCall(PhoneContact c, string number)
        {
            if (inCall || !open) return;
            var p = NewPage("call", false);
            Fill(p.rt, new Color(0.07f, 0.09f, 0.13f), null, true);
            string name = c != null ? c.name : number;
            Avatar(p.rt, (SW - 150f) / 2f, 70, 150, name, c != null ? c.color : new Color(0.4f, 0.42f, 0.48f), c != null ? c.avatar : null);
            Label(p.rt, name, 10, 240, SW - 20, 44, 30, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            Label(p.rt, number, 10, 286, SW - 20, 30, 19, Dim, TextAnchor.MiddleCenter);
            callStatus = Label(p.rt, "Вызов…", 30, 334, SW - 60, 150, 20, Ink, TextAnchor.UpperCenter);
            var end = At("End", p.rt, (SW - 110f) / 2f, AppH - 190, 110, 110);
            var ei = Fill(end, Red, circle, true);
            Txt(Stretch("L", end), "×", 64, Color.white, TextAnchor.MiddleCenter);
            Label(p.rt, "Завершить", 0, AppH - 72, SW, 30, 17, Dim, TextAnchor.MiddleCenter);
            Tap(end, ei, () => EndCall(true, false));
            p.onBack = () => EndCall(true, false);
            Push(p);

            inCall = true; callWith = c; callT = 0f; callStage = 0;
            outcome = c != null ? c.outcome : CallOutcome.Invalid;
            switch (outcome)
            {
                case CallOutcome.NoAnswer: ringFor = 10.8f; break;
                case CallOutcome.Voicemail: ringFor = 7.2f; break;
                case CallOutcome.Recording: ringFor = 3.6f; break;
                case CallOutcome.Busy: ringFor = 1.2f; break;
                default: ringFor = 0.8f; break;
            }
            if (outcome != CallOutcome.Invalid && outcome != CallOutcome.Busy) { tone.clip = sRing; tone.loop = true; tone.Play(); }
            recents.Insert(0, new CallEntry { name = name, number = number, kind = 0, time = Now });
        }

        void UpdateCall()
        {
            if (!inCall) return;
            callT += Time.deltaTime;   // freezes with the pause menu
            switch (callStage)
            {
                case 0:   // ringing
                    if (callT < ringFor) break;
                    tone.Stop();
                    stageAt = callT;
                    switch (outcome)
                    {
                        case CallOutcome.NoAnswer:
                            callStatus.text = callWith.reply; sfx.PlayOneShot(sHang, 0.6f); stageAt += 2.6f; callStage = 8; break;
                        case CallOutcome.Busy:
                            callStatus.text = callWith.reply; tone.clip = sBusy; tone.Play(); stageAt += 3.2f; callStage = 8; break;
                        case CallOutcome.Voicemail:
                            callStatus.text = callWith.reply; stageAt += 3.6f; callStage = 2; break;
                        case CallOutcome.Recording:
                            callStatus.text = callWith.reply; stageAt += 4.8f; callStage = 8; break;
                        default:
                            callStatus.text = "Набранный номер не обслуживается"; sfx.PlayOneShot(sSit, 0.7f); stageAt += 3f; callStage = 8; break;
                    }
                    break;
                case 2:   // voicemail: beep, then silence
                    if (callT < stageAt) break;
                    sfx.PlayOneShot(sBeep, 0.7f);
                    callStatus.text = "Идёт запись… вы так и не решились что-то сказать.";
                    stageAt = callT + 2.6f; callStage = 8;
                    break;
                case 8:   // outcome shown -> hang up
                    if (callT < stageAt) break;
                    EndCall(outcome != CallOutcome.NoAnswer, false);
                    break;
                case 9:   // "call ended" shown -> close the call screen
                    if (callT < stageAt) break;
                    FinishCall();
                    break;
            }
        }

        void EndCall(bool hangSound, bool immediate)
        {
            if (!inCall) return;
            tone.Stop();
            if (immediate) { FinishCall(); return; }
            if (callStage == 9) return;
            if (hangSound) sfx.PlayOneShot(sHang, 0.6f);
            callStatus.text = "Вызов завершён";
            callStage = 9;
            stageAt = callT + 0.9f;
        }

        void FinishCall()
        {
            inCall = false;
            tone.Stop();
            callStage = 0;
            for (int i = stack.Count - 1; i > 0; i--)
                if (stack[i].id == "call") { var pg = stack[i]; stack.RemoveAt(i); pg.rt.gameObject.SetActive(false); Destroy(pg.rt.gameObject); }
            Top.rt.gameObject.SetActive(true);
            Top.refresh?.Invoke();
        }

        // ================= Maps =================
        void OpenMaps()
        {
            var p = NewPage("maps", true);
            var area = At("Map", p.rt, 0, 0, SW, AppH);
            var content = MakeScroll(area, out mapScroll, true);
            mapContent = content;
            content.sizeDelta = Vector2.one * MapSize * mapZoom;
            var img = Stretch("Img", content).gameObject.AddComponent<RawImage>();
            img.texture = PhoneArt.Map();
            img.raycastTarget = false;
            foreach (var l in PhoneArt.Labels) MapText(content, l.text, l.p, l.angle, l.kind);
            foreach (var poi in PhoneArt.Pois) MapPin(content, poi.name, poi.p, poi.color);
            homePulse = MapNode(content, PhoneArt.Home, 64);
            homePulseImg = Fill(homePulse, new Color(0.25f, 0.55f, 1f, 0.3f), circle);
            var dot = MapNode(content, PhoneArt.Home, 26);
            Fill(dot, Color.white, circle);
            Fill(Stretch("In", dot, 4, 4, 4, 4), new Color(0.2f, 0.5f, 1f), circle);

            var search = At("Search", p.rt, 12, 12, SW - 24, 54);
            Fill(search, Color.white, rounded, true);
            Label(search, "Поиск на карте", 20, 0, SW - 64, 54, 18, new Color(0.45f, 0.47f, 0.5f));
            MapButton(p.rt, "ZoomIn", "+", SW - 72, AppH - 330, 58, 58, 34, () => ZoomMap(1.35f));
            MapButton(p.rt, "ZoomOut", "–", SW - 72, AppH - 264, 58, 58, 34, () => ZoomMap(1f / 1.35f));
            MapButton(p.rt, "Locate", "Я", SW - 72, AppH - 190, 58, 58, 22, () => CenterMap(PhoneArt.Home));
            var card = At("Place", p.rt, 12, AppH - 112, SW - 100, 100);
            Fill(card, Color.white, rounded, true);
            Label(card, "Дом", 18, 12, SW - 136, 34, 23, MapInk, TextAnchor.MiddleLeft, FontStyle.Bold);
            Label(card, PhoneContent.HomeAddress + " · вы здесь", 18, 50, SW - 136, 30, 17, new Color(0.4f, 0.42f, 0.46f));
            Push(p);
            Canvas.ForceUpdateCanvases();
            CenterMap(PhoneArt.Home);
        }

        RectTransform MapNode(RectTransform content, Vector2 pos, float size)
        {
            var rt = Node("N", content);
            rt.anchorMin = rt.anchorMax = new Vector2(pos.x / MapSize, 1f - pos.y / MapSize);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        void MapText(RectTransform content, string s, Vector2 pos, float angle, int kind)
        {
            var rt = MapNode(content, pos, 10);
            rt.name = "Label_" + s;
            rt.sizeDelta = new Vector2(260f, 30f);
            rt.localEulerAngles = new Vector3(0f, 0f, angle);
            Color c; FontStyle st = FontStyle.Normal; int size = 14;
            switch (kind)
            {
                case 1: c = new Color(0.55f, 0.36f, 0.1f); st = FontStyle.Bold; size = 15; break;
                case 2: c = new Color(0.22f, 0.42f, 0.68f); st = FontStyle.Italic; size = 15; break;
                case 3: c = new Color(0.25f, 0.48f, 0.25f); st = FontStyle.Italic; break;
                case 4: c = new Color(0.5f, 0.47f, 0.28f); st = FontStyle.Italic; break;
                default: c = new Color(0.33f, 0.35f, 0.38f); break;
            }
            Txt(rt, s, size, c, TextAnchor.MiddleCenter, st);
            var o = rt.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(1f, 1f, 1f, 0.85f);
            o.effectDistance = new Vector2(1.2f, -1.2f);
        }

        void MapPin(RectTransform content, string name, Vector2 pos, Color c)
        {
            var pin = MapNode(content, pos, 22);
            pin.name = "Pin_" + name;
            Fill(pin, Color.white, circle);
            Fill(Stretch("C", pin, 3, 3, 3, 3), c, circle);
            var lab = Node("L", pin);
            lab.anchorMin = lab.anchorMax = new Vector2(1f, 0.5f);
            lab.pivot = new Vector2(0f, 0.5f);
            lab.anchoredPosition = new Vector2(5f, 0f);
            lab.sizeDelta = new Vector2(200f, 26f);
            Txt(lab, name, 14, MapInk, TextAnchor.MiddleLeft, FontStyle.Bold);
            var o = lab.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(1f, 1f, 1f, 0.85f);
            o.effectDistance = new Vector2(1.2f, -1.2f);
        }

        void MapButton(RectTransform parent, string name, string label, float x, float y, float w, float h, int size, Action a)
        {
            var rt = At(name, parent, x, y, w, h);
            var img = Fill(rt, Color.white, rounded, true);
            Txt(Stretch("L", rt), label, size, MapInk, TextAnchor.MiddleCenter, FontStyle.Bold);
            Tap(rt, img, a);
        }

        public void ZoomMap(float k)
        {
            if (mapScroll == null) return;
            var center = MapCenter;
            var vp = mapScroll.viewport.rect;
            float min = Mathf.Max(0.8f, Mathf.Max(vp.width, vp.height) / MapSize);
            mapZoom = Mathf.Clamp(mapZoom * k, min, 2.2f);
            mapContent.sizeDelta = Vector2.one * MapSize * mapZoom;
            CenterMap(center);
        }

        public void CenterMap(Vector2 m)
        {
            if (mapScroll == null) return;
            var vp = mapScroll.viewport.rect;
            float size = MapSize * mapZoom;
            float x = Mathf.Clamp(m.x * mapZoom - vp.width / 2f, 0f, Mathf.Max(0f, size - vp.width));
            float y = Mathf.Clamp(m.y * mapZoom - vp.height / 2f, 0f, Mathf.Max(0f, size - vp.height));
            mapScroll.StopMovement();
            mapContent.anchoredPosition = new Vector2(-x, y);
        }

        // ================= UI helpers =================
        static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            if (parent != null) rt.SetParent(parent, false);
            return rt;
        }

        static RectTransform At(string name, Transform parent, float x, float y, float w, float h)
        {
            var rt = Node(name, parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static RectTransform Stretch(string name, Transform parent, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            var rt = Node(name, parent);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        Image Fill(RectTransform rt, Color c, Sprite s = null, bool raycast = false)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = s;
            img.color = c;
            if (s != null && s != circle) img.type = Image.Type.Sliced;
            img.raycastTarget = raycast;
            return img;
        }

        static Text Txt(RectTransform rt, string s, int size, Color c, TextAnchor a = TextAnchor.UpperLeft, FontStyle st = FontStyle.Normal)
        {
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = s;
            t.fontSize = size;
            t.color = c;
            t.alignment = a;
            t.fontStyle = st;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = false;
            t.raycastTarget = false;
            return t;
        }

        static Text Label(Transform parent, string s, float x, float y, float w, float h, int size, Color c, TextAnchor a = TextAnchor.MiddleLeft, FontStyle st = FontStyle.Normal)
        {
            return Txt(At("Label", parent, x, y, w, h), s, size, c, a, st);
        }

        static float Measure(Text t, float width)
        {
            var s = t.GetGenerationSettings(new Vector2(width, 0f));
            return t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, s) / t.pixelsPerUnit;
        }

        Button Tap(RectTransform rt, Graphic g, Action a, bool ghost = false, Color? pressed = null)
        {
            g.raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = g;
            var cb = ColorBlock.defaultColorBlock;
            if (ghost)
            {
                cb.normalColor = cb.highlightedColor = cb.selectedColor = new Color(1f, 1f, 1f, 0f);
                cb.pressedColor = new Color(1f, 1f, 1f, 0.1f);
            }
            else
            {
                cb.normalColor = cb.highlightedColor = cb.selectedColor = Color.white;
                cb.pressedColor = pressed ?? new Color(0.75f, 0.8f, 0.88f);
            }
            cb.fadeDuration = 0.06f;
            b.colors = cb;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => { if (sfx) sfx.PlayOneShot(sClick, 0.5f); a?.Invoke(); });
            return b;
        }

        void Btn(Transform parent, string name, string label, float x, float y, float w, float h, Color c, int size, Action a)
        {
            var rt = At(name, parent, x, y, w, h);
            var img = Fill(rt, c, rounded, true);
            Txt(Stretch("L", rt, 8, 2, 8, 2), label, size, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            Tap(rt, img, a);
        }

        RectTransform MakeScroll(RectTransform area, out ScrollRect sr, bool both)
        {
            var vp = Stretch("Viewport", area);
            Fill(vp, new Color(0f, 0f, 0f, 0f), null, true);
            vp.gameObject.AddComponent<RectMask2D>();
            var content = Node("Content", vp);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = both ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            sr = area.gameObject.AddComponent<ScrollRect>();
            sr.viewport = vp;
            sr.content = content;
            sr.horizontal = both;
            sr.vertical = true;
            sr.movementType = both ? ScrollRect.MovementType.Clamped : ScrollRect.MovementType.Elastic;
            sr.elasticity = 0.08f;
            sr.inertia = true;
            sr.decelerationRate = 0.12f;
            sr.scrollSensitivity = 40f;
            return content;
        }

        static void Clear(RectTransform r)
        {
            for (int i = r.childCount - 1; i >= 0; i--)
            {
                var g = r.GetChild(i).gameObject;
                g.SetActive(false);
                Destroy(g);
            }
        }

        void Avatar(Transform parent, float x, float y, float size, string name, Color c, string file)
        {
            var rt = At("Avatar", parent, x, y, size, size);
            var tex = string.IsNullOrEmpty(file) ? null : Tex("Avatars/" + file);
            Fill(rt, c, circle);
            if (tex)
            {
                rt.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                var raw = Stretch("Img", rt).gameObject.AddComponent<RawImage>();
                raw.texture = tex;
                raw.raycastTarget = false;
                Cover(raw, tex, size, size);
            }
            else Txt(Stretch("I", rt), Initial(name), Mathf.RoundToInt(size * 0.42f), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
        }

        static string Initial(string s)
        {
            foreach (var ch in s ?? "") if (char.IsLetterOrDigit(ch)) return char.ToUpperInvariant(ch).ToString();
            return "?";
        }

        RectTransform Picture(Transform parent, string path, float x, float y, float w, float h, bool contain = false)
        {
            var rt = At("Pic", parent, x, y, w, h);
            var tex = Tex(path);
            if (tex)
            {
                var raw = rt.gameObject.AddComponent<RawImage>();
                raw.texture = tex;
                raw.raycastTarget = false;
                if (contain)
                {
                    float ta = tex.width / (float)tex.height, ra = w / h;
                    rt.sizeDelta = ta > ra ? new Vector2(w, w / ta) : new Vector2(h * ta, h);
                    rt.anchoredPosition = new Vector2(x + (w - rt.sizeDelta.x) / 2f, -(y + (h - rt.sizeDelta.y) / 2f));
                }
                else Cover(raw, tex, w, h);
            }
            else
            {
                rt.name = "Placeholder";
                Fill(rt, new Color(0.18f, 0.2f, 0.25f), roundedSmall);
                int slash = path.LastIndexOf('/');
                string file = (slash >= 0 ? path.Substring(slash + 1) : path) + ".png";
                int size = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(w, h) * 0.11f), 13, 22);
                Txt(Stretch("Ph", rt, 6, 6, 6, 6), "ФОТО\n" + file, size, new Color(0.62f, 0.67f, 0.75f), TextAnchor.MiddleCenter, FontStyle.Bold);
            }
            return rt;
        }

        static void Cover(RawImage raw, Texture tex, float w, float h)
        {
            float ta = tex.width / (float)tex.height, ra = w / h;
            if (ta > ra) { float k = ra / ta; raw.uvRect = new Rect((1f - k) / 2f, 0f, k, 1f); }
            else { float k = ta / ra; raw.uvRect = new Rect(0f, (1f - k) / 2f, 1f, k); }
        }

        Texture2D Tex(string path)
        {
            if (texCache.TryGetValue(path, out var t)) return t;
            t = Resources.Load<Texture2D>("Phone/" + path);
            texCache[path] = t;
            return t;
        }

        // Trims s with an ellipsis until it fits the label's rect (no vertical overflow).
        static string Fit(Text t, string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var r = t.rectTransform.rect;
            var gs = t.GetGenerationSettings(new Vector2(r.width, 0f));
            var gen = t.cachedTextGeneratorForLayout;
            float max = r.height + 1f;
            if (gen.GetPreferredHeight(s, gs) / t.pixelsPerUnit <= max) return s;
            int lo = 0, hi = s.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (gen.GetPreferredHeight(s.Substring(0, mid).TrimEnd() + "…", gs) / t.pixelsPerUnit <= max) lo = mid; else hi = mid - 1;
            }
            return s.Substring(0, lo).TrimEnd() + "…";
        }

        static string Clip(string s, int n) => string.IsNullOrEmpty(s) || s.Length <= n ? s : s.Substring(0, n - 1) + "…";
    }
}
