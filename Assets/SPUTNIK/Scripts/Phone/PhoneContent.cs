using System.Collections.Generic;
using UnityEngine;

namespace Sputnik
{
    public enum CallOutcome { NoAnswer, Busy, Voicemail, Recording, Invalid }

    public class PhoneContact
    {
        public string name, note, number, chatId, avatar, reply;
        public Color color;
        public CallOutcome outcome;
    }

    public class FeedPost
    {
        public string name, handle, time, text, image, avatar;
        public Color color;
        public int replies, reposts, likes;
        public bool liked;
    }

    public class NewsItem { public string category, title, source, time, image, body; public Color tint; }
    public class PhotoItem { public string file, caption, date; public int section; }
    public class CallEntry { public string name, number, time; public int kind; }   // kind: 0 outgoing, 1 incoming, 2 missed

    // All texts of the phone. Pictures are optional files in Assets/SPUTNIK/Resources/Phone/<folder>/<image>.png|jpg
    // (see _ЧИТАЙ.txt there). Story rules: no Miller Road outside the archive post; the pump station is "last autumn".
    public static class PhoneContent
    {
        public const string DateLine = "Пятница, 5 декабря";
        public const string HomeAddress = "Оук-стрит, 14";
        public static readonly string[] PhotoSections = { "Недавние", "Прошлая осень · насосная" };

        static Color C(float r, float g, float b) => new Color(r, g, b);

        static PhoneContact Ct(string name, string note, string number, string chat, string avatar, Color c, CallOutcome o, string reply) =>
            new PhoneContact { name = name, note = note, number = number, chatId = chat, avatar = avatar, color = c, outcome = o, reply = reply };

        public static List<PhoneContact> CreateContacts() => new List<PhoneContact>
        {
            Ct("Автосервис «Ридж»", "универсал, зимняя резина", "555-0177", "service", null, C(0.85f, 0.5f, 0.2f), CallOutcome.Recording,
               "«Автосервис «Ридж». Мы работаем с 8:00 до 18:00, кроме воскресенья. Пожалуйста, перезвоните в рабочее время.»"),
            Ct("Бабушка", "семья", "555-0101", null, "grandma", C(0.7f, 0.45f, 0.6f), CallOutcome.NoAnswer, "Не отвечает. Наверное, давно спит."),
            Ct("Доктор Хейз", "семейный врач", "555-0135", null, null, C(0.3f, 0.6f, 0.62f), CallOutcome.Recording,
               "«Клиника доктора Хейза закрыта. Часы приёма: с 9:00 до 17:00. В экстренном случае звоните 911.»"),
            Ct("Мама", "семья", "555-0142", "mom", "mom", C(0.85f, 0.45f, 0.55f), CallOutcome.NoAnswer, "Не отвечает. Уже поздно — наверное, спит."),
            Ct("Марк", "коллега", "555-0163", null, "mark", C(0.35f, 0.5f, 0.8f), CallOutcome.Voicemail,
               "«Привет, это Марк. Не могу ответить — оставьте сообщение после сигнала.»"),
            Ct("Папа", "семья", "555-0187", null, "dad", C(0.4f, 0.55f, 0.4f), CallOutcome.NoAnswer, "Не отвечает."),
            Ct("Пиццерия «Тони»", "доставка", "555-0150", null, null, C(0.85f, 0.3f, 0.25f), CallOutcome.Recording,
               "«Пиццерия «Тони» закрыта. Ждём вас завтра с 11:00!»"),
            Ct("Сэм", "друг", "555-0119", "sam", "sam", C(0.3f, 0.65f, 0.45f), CallOutcome.Busy, "Линия занята"),
        };

        public static List<CallEntry> CreateRecents() => new List<CallEntry>
        {
            new CallEntry { name = "Мама", number = "555-0142", kind = 2, time = "19:40" },
            new CallEntry { name = "Сэм", number = "555-0119", kind = 0, time = "18:05" },
            new CallEntry { name = "Автосервис «Ридж»", number = "555-0177", kind = 1, time = "вчера" },
            new CallEntry { name = "Марк", number = "555-0163", kind = 1, time = "вчера" },
            new CallEntry { name = "Бабушка", number = "555-0101", kind = 0, time = "вс" },
            new CallEntry { name = "Папа", number = "555-0187", kind = 1, time = "сб" },
        };

        static FeedPost P(string name, string handle, string time, string text, string image, Color c, int rep, int rt, int likes) =>
            new FeedPost { name = name, handle = handle, time = time, text = text, image = image, color = c, replies = rep, reposts = rt, likes = likes };

        // Ordinary people of the town — background activity. The archive post itself lives in ChatService.
        public static List<FeedPost> CreateFeed() => new List<FeedPost>
        {
            P("Погода округа", "@county_weather", "14 мин", "Ночью до −8 °C. После полуночи морось превратится в гололёд, особенно на просёлках и мостах. Без необходимости не выезжайте.", null, C(0.3f, 0.55f, 0.85f), 12, 48, 96),
            P("Кейт", "@katie_nightshift", "27 мин", "Третья ночная смена подряд. Кофе из автомата на вкус как батарейка, но работает.", null, C(0.75f, 0.4f, 0.6f), 8, 2, 61),
            P("Бен Картер", "@bencarter_games", "41 мин", "Кто-нибудь прошёл в SHIFT END уровень с дроном без урона? Сижу на нём уже час.", null, C(0.45f, 0.4f, 0.8f), 23, 3, 44),
            P("Грейс Ли", "@gracefully_lee", "1 ч", "Первый настоящий снег на крыльце. Какао, плед и сериал — план на вечер готов.", "x_01", C(0.9f, 0.6f, 0.4f), 5, 4, 132),
            P("Том Ричи", "@tomrich_77", "1 ч", "Кто знает, заправка на шоссе 9 ночью работает? Бак почти пустой, а до города ещё 20 км.", null, C(0.5f, 0.55f, 0.6f), 9, 0, 7),
            P("Хоккей Ридж-Вэлли", "@rvhs_owls", "2 ч", "ФИНАЛ ОКРУГА! «Совы» обыграли «Медведей» 4:2. Финал в субботу в 18:00 на ледовой арене. Приходите поддержать!", "x_02", C(0.2f, 0.35f, 0.7f), 31, 57, 248),
            P("Майк Доусон", "@dawson_fix", "2 ч", "Продаю комплект зимней резины R16, почти новая. Самовывоз с Элм-стрит, пишите в личку.", null, C(0.6f, 0.45f, 0.3f), 4, 1, 9),
            P("Пекарня «Мейпл»", "@maple_bakery", "3 ч", "Нам 40 лет! До воскресенья — кофе бесплатно к любой выпечке. Спасибо, что вы с нами.", "x_03", C(0.8f, 0.55f, 0.3f), 18, 22, 310),
            P("Сара Пирс", "@sarah_p", "4 ч", "Кто потерял рыжего кота в районе Оук-стрит? Сидит у меня на крыльце и требует ужин.", null, C(0.95f, 0.55f, 0.25f), 14, 19, 87),
            P("Дэйв", "@dave_outdoors", "5 ч", "Видел сегодня у озера трёх оленей. Сфотографировать не успел — они быстрее меня.", null, C(0.35f, 0.6f, 0.4f), 6, 1, 53),
            P("Джо Ковальски", "@joe_plows", "6 ч", "Снегоуборщики выходят в 4 утра. Если машина ночует на улице — загоните во двор, пожалуйста.", null, C(0.85f, 0.7f, 0.2f), 11, 34, 120),
            P("Линда Морган", "@linda_bakes", "7 ч", "Испекла 48 имбирных печений для школьной ярмарки. Съедено до ярмарки: 11. Виновник известен и виляет хвостом.", "x_04", C(0.7f, 0.45f, 0.45f), 9, 6, 204),
            P("Эмили Харт", "@emhart", "8 ч", "Только начало декабря, а по радио уже третий раз за час играет одна и та же рождественская песня.", null, C(0.55f, 0.5f, 0.75f), 27, 15, 176),
            P("Ник", "@nick_on_wheels", "9 ч", "Мост через ручей Каменный опять перекрыли наполовину. Светофор работает через раз, будьте внимательны.", null, C(0.4f, 0.5f, 0.55f), 7, 12, 38),
        };

        static NewsItem N(string cat, Color tint, string title, string time, string image, string body) =>
            new NewsItem { category = cat, tint = tint, title = title, source = "Вестник Ридж-Вэлли", time = time, image = image, body = body };

        public static List<NewsItem> CreateNews() => new List<NewsItem>
        {
            N("ПОГОДА", C(0.4f, 0.65f, 1f), "Ночью до −8 °C: на дорогах округа гололёд", "1 ч назад", "news_01",
              "Синоптики предупреждают: после полуночи морось сменится заморозками, и к утру температура опустится до −8 °C. Особенно скользко будет на просёлочных дорогах и на мосту через ручей Каменный.\n\nДорожная служба выводит солевые машины с четырёх утра. Водителей просят без необходимости не выезжать и держать дистанцию.\n\nК выходным потеплеет до нуля, но усилится ветер."),
            N("СПОРТ", C(0.35f, 0.8f, 0.5f), "«Совы» вышли в финал округа", "3 ч назад", "news_02",
              "Школьная хоккейная команда Ридж-Вэлли обыграла «Медведей» из Брукфилда со счётом 4:2. Две шайбы забросил десятиклассник Райан Коул.\n\nФинал пройдёт в субботу в 18:00 на ледовой арене на Скул-стрит. Вход свободный, родительский комитет обещает горячий шоколад.\n\nВ последний раз «Совы» становились чемпионами округа одиннадцать лет назад."),
            N("ГОРОД", C(1f, 0.7f, 0.35f), "Пекарне «Мейпл» на Мейн-стрит — 40 лет", "5 ч назад", "news_03",
              "Семейная пекарня открылась на Мейн-стрит сорок лет назад, и с тех пор рецепт кленовых булочек не менялся. Хозяйка Марта Бейли до сих пор сама встаёт в четыре утра, чтобы поставить тесто.\n\n«Половина города выросла на наших булочках, — смеётся она. — Теперь за ними приходят уже их дети».\n\nДо воскресенья к любой выпечке наливают кофе бесплатно."),
            N("ДОРОГИ", C(1f, 0.45f, 0.4f), "Ремонт моста через ручей Каменный затянется до весны", "вчера", "news_04",
              "Подрядчик не успел закончить работы до морозов: бетон нельзя заливать при минусовой температуре. До марта движение по мосту будет идти по одной полосе, по сигналу временного светофора.\n\nВ часы пик возможны заторы. Дорожная служба советует объезжать мост по шоссе 9."),
            N("СОБЫТИЯ", C(0.85f, 0.5f, 0.9f), "Рождественская ярмарка откроется в парке Вашингтона", "вчера", "news_05",
              "Главную ёлку города поставят 12 декабря. Рядом зальют каток, откроются палатки с горячим какао, выпечкой и подарками ручной работы.\n\nШкольный хор выступит в день открытия в 17:00. Волонтёров для украшения парка ждут в субботу утром у входа с Мейн-стрит."),
            N("КУЛЬТУРА", C(0.95f, 0.8f, 0.4f), "Окружной архив выкладывает старые подшивки газет в сеть", "2 дня назад", "news_06",
              "Волонтёры уже отсканировали больше двадцати лет выпусков «Вестника» — с 1961 по 1983 год. Сканы публикуют на сайте архива и в его соцсетях.\n\n«Люди узнают на фотографиях свои улицы, родителей, старые магазины. Пишут нам каждый день», — рассказывает архивариус Элен Прайс.\n\nАрхив просит приносить семейные фотографии: их отсканируют и вернут владельцам."),
        };

        public static List<PhotoItem> CreatePhotos() => new List<PhotoItem>
        {
            new PhotoItem { file = "photo_01", caption = "Универсал после сервиса", date = "Вчера", section = 0 },
            new PhotoItem { file = "photo_02", caption = "Первый снег на крыльце", date = "3 дня назад", section = 0 },
            new PhotoItem { file = "photo_03", caption = "Пицца с Сэмом", date = "На прошлой неделе", section = 0 },
            new PhotoItem { file = "photo_04", caption = "Закат над полями", date = "Ноябрь", section = 0 },
            new PhotoItem { file = "photo_05", caption = "Рекорд в SHIFT END", date = "Вчера", section = 0 },
            new PhotoItem { file = "pump_01", caption = "Насосная · вход заварен", date = "Прошлая осень", section = 1 },
            new PhotoItem { file = "pump_02", caption = "Насосная · внутри одни голуби", date = "Прошлая осень", section = 1 },
            new PhotoItem { file = "pump_03", caption = "Насосная · старые насосы", date = "Прошлая осень", section = 1 },
            new PhotoItem { file = "pump_roof", caption = "Насосная · провал крыши", date = "Прошлая осень", section = 1 },
        };
    }
}
