using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sputnik
{
    public class ChatMessage
    {
        public bool mine;
        public string text, time, attachment;
    }

    public class Chat
    {
        public string id, name;
        public Color avatar;
        public readonly List<ChatMessage> messages = new List<ChatMessage>();
        public int unread;
        public string[] replies;     // quick replies currently offered
        public bool typing;
        public ChatMessage Last => messages.Count > 0 ? messages[messages.Count - 1] : null;
    }

    // One chat model shared by the PC messenger and (stage 3) the phone, so both show
    // the same history, unread state and Sam's reply branch.
    public class ChatService : MonoBehaviour
    {
        public static ChatService I { get; private set; }
        public const string PostAttachment = "x_post";
        // The archive post Sam shares (shown on the PC and in the phone's X app).
        public const string PostAuthor = "Окружной архив", PostHandle = "@countyfiles", PostTime = "21:37";
        public const string PostText = "В подшивке за 1978-й нашёл заметку о закрытии подъезда к старой геодезической станции. Под фото подписано «южный конец Миллер-роуд». На нынешней карте улица заканчивается в жилом квартале. В комментариях пишут, что рядом мог быть подземный объект. Кто-нибудь узнаёт бетонное здание?";

        public readonly List<Chat> chats = new List<Chat>();
        public event Action<Chat> Changed;      // any change (redraw)
        public event Action<Chat> Incoming;     // new incoming message (notify)
        public bool ReplySent { get; private set; }
        public int ReplyIndex { get; private set; } = -1;

        static readonly string[] SamReplies =
        {
            "Зачем ты мне это скинул?",
            "Там бы можно было хорошо затусить.",
            "Окей, сейчас гляну.",
        };
        static readonly string[] SamAnswers =
        {
            "Ты же прошлой осенью искал старую насосную. Подумал, эта история тебе зайдёт.",
            "С твоим везением там одна бетонная плита. Сначала глянь, где это.",
            "Глянь подпись под фоткой. На современной карте эта дорога совсем по-другому идёт.",
        };

        struct Pending { public Chat chat; public float at; public ChatMessage msg; }
        readonly List<Pending> pending = new List<Pending>();
        float t;

        void Awake()
        {
            I = this;
            var sam = Add("sam", "Сэм", new Color(0.93f, 0.55f, 0.25f));
            Msg(sam, false, "Ну что, прошёл уровень с дроном?", "21:12");
            Msg(sam, true, "Почти. Он всё время уходит за угол.", "21:14");
            Msg(sam, false, "Стреляй, когда он разворачивается. Проверено.", "21:15");
            var mom = Add("mom", "Мама", new Color(0.52f, 0.74f, 0.46f));
            Msg(mom, false, "Ты поел нормально? Не сиди до ночи за компьютером.", "19:48");
            Msg(mom, true, "Поем, мам. Честно.", "19:52");
            var svc = Add("service", "Автосервис «Ридж»", new Color(0.45f, 0.6f, 0.92f));
            Msg(svc, false, "Ваш универсал готов: масло и фильтр заменены, давление в шинах выставили. Хорошей дороги!", "вчера");
        }

        void OnDestroy() { if (I == this) I = null; }
        void Start() { if (GameClock.I != null) GameClock.I.SamMessage += OnSamMessage; }

        Chat Add(string id, string name, Color c) { var ch = new Chat { id = id, name = name, avatar = c }; chats.Add(ch); return ch; }
        static void Msg(Chat c, bool mine, string text, string time) => c.messages.Add(new ChatMessage { mine = mine, text = text, time = time });
        string Now => GameClock.I != null ? GameClock.I.HouseTime : "23:40";

        public Chat Get(string id) => chats.Find(c => c.id == id);
        public int TotalUnread { get { int n = 0; foreach (var c in chats) n += c.unread; return n; } }

        void OnSamMessage()
        {
            var sam = Get("sam");
            sam.messages.Add(new ChatMessage { text = "Ты же любишь такие места. Глянь, что мне попалось про какой-то старый бункер недалеко от нас.", time = Now });
            sam.messages.Add(new ChatMessage { text = "Открыть публикацию в X", time = Now, attachment = PostAttachment });
            sam.unread = 1;
            sam.replies = SamReplies;
            Changed?.Invoke(sam);
            Incoming?.Invoke(sam);
        }

        // One reply only; Sam answers after a short typing pause.
        public void Reply(Chat c, int i)
        {
            if (c == null || c.replies == null || ReplySent || i < 0 || i >= c.replies.Length) return;
            ReplySent = true; ReplyIndex = i;
            c.messages.Add(new ChatMessage { mine = true, text = c.replies[i], time = Now });
            c.replies = null;
            c.typing = true;
            pending.Add(new Pending { chat = c, at = t + 2.4f, msg = new ChatMessage { text = SamAnswers[i] } });
            Changed?.Invoke(c);
        }

        public void MarkRead(Chat c)
        {
            if (c == null || c.unread == 0) return;
            c.unread = 0;
            Changed?.Invoke(c);
        }

        void Update()
        {
            t += Time.deltaTime;   // stops while paused (timeScale 0)
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (t < pending[i].at) continue;
                var p = pending[i];
                pending.RemoveAt(i);
                p.msg.time = Now;
                p.chat.messages.Add(p.msg);
                p.chat.typing = false;
                p.chat.unread++;
                Changed?.Invoke(p.chat);
                Incoming?.Invoke(p.chat);
            }
        }
    }
}
