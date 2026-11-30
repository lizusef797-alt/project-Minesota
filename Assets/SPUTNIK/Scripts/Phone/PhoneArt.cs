using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sputnik
{
    // Procedural art of the phone: UI sprites, app icons, fallback wallpaper, the town map and sounds.
    // Nothing here needs imported assets, so the phone works before any picture is added.
    public static class PhoneArt
    {
        // ================= sprites =================
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        public static Sprite Rounded(int radius)
        {
            string key = "r" + radius;
            if (sprites.TryGetValue(key, out var s) && s) return s;
            s = MakeSprite(radius * 2 + 8, radius, true);
            sprites[key] = s;
            return s;
        }

        public static Sprite Circle()
        {
            if (sprites.TryGetValue("circle", out var s) && s) return s;
            s = MakeSprite(128, 63f, false);
            sprites["circle"] = s;
            return s;
        }

        static Sprite MakeSprite(int size, float radius, bool sliced)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "phone_sprite" };
            var px = new Color32[size * size];
            float c = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d;
                    if (sliced)
                    {
                        float dx = Mathf.Max(Mathf.Abs(x - c) - (c - radius), 0f), dy = Mathf.Max(Mathf.Abs(y - c) - (c - radius), 0f);
                        d = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    }
                    else d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) - radius;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - d) * 255f));
                }
            t.SetPixels32(px);
            t.Apply();
            var border = sliced ? new Vector4(radius + 1, radius + 1, radius + 1, radius + 1) : Vector4.zero;
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        // ================= app icons (white glyphs, signed distance fields) =================
        public static Sprite Icon(string id)
        {
            string key = "icon_" + id;
            if (sprites.TryGetValue(key, out var s) && s) return s;
            Func<Vector2, float> f;
            switch (id)
            {
                case "phone":
                    f = p => U(U(Seg(p, -0.36f, 0.36f, 0.36f, -0.36f, 0.12f), Seg(p, -0.62f, 0.2f, -0.2f, 0.62f, 0.17f)), Seg(p, 0.2f, -0.62f, 0.62f, -0.2f, 0.17f));
                    break;
                case "messages":
                    f = p => U(Box(p, 0f, 0.12f, 0.66f, 0.46f, 0.32f), Tri(p, new Vector2(-0.42f, -0.2f), new Vector2(-0.56f, -0.68f), new Vector2(-0.02f, -0.28f)));
                    break;
                case "x":
                    f = p => U(Seg(p, -0.5f, 0.56f, 0.5f, -0.56f, 0.13f), Seg(p, 0.5f, 0.56f, -0.5f, -0.56f, 0.05f));
                    break;
                case "maps":
                    f = p => Sub(U(Circ(p, 0f, 0.2f, 0.46f), Tri(p, new Vector2(-0.4f, 0.02f), new Vector2(0.4f, 0.02f), new Vector2(0f, -0.74f))), Circ(p, 0f, 0.2f, 0.18f));
                    break;
                case "news":
                    f = p => Sub(Box(p, 0f, 0f, 0.56f, 0.7f, 0.1f),
                        U(U(Box(p, 0f, 0.36f, 0.38f, 0.14f, 0.03f), Box(p, 0f, 0.02f, 0.38f, 0.05f, 0.03f)),
                          U(Box(p, 0f, -0.2f, 0.38f, 0.05f, 0.03f), Box(p, 0f, -0.42f, 0.38f, 0.05f, 0.03f))));
                    break;
                case "photos":
                    f = p => U(Sub(Box(p, 0f, 0f, 0.72f, 0.56f, 0.14f), Box(p, 0f, 0f, 0.58f, 0.42f, 0.06f)),
                        U(U(Tri(p, new Vector2(-0.52f, -0.36f), new Vector2(-0.12f, 0.16f), new Vector2(0.28f, -0.36f)),
                            Tri(p, new Vector2(0.02f, -0.36f), new Vector2(0.3f, -0.02f), new Vector2(0.54f, -0.36f))), Circ(p, 0.3f, 0.2f, 0.1f)));
                    break;
                case "contacts":
                    f = p => U(Circ(p, 0f, 0.3f, 0.28f), Mathf.Max(Circ(p, 0f, -0.72f, 0.62f), -(p.y + 0.6f)));
                    break;
                default: // "device": a smartphone outline for the HUD button
                    f = p => Sub(Sub(Box(p, 0f, 0f, 0.42f, 0.74f, 0.14f), Box(p, 0f, 0.05f, 0.32f, 0.52f, 0.04f)), Circ(p, 0f, -0.63f, 0.055f));
                    break;
            }
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = key };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f);
                    float a = Mathf.Clamp01(0.5f - f(p) * n * 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply();
            s = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            sprites[key] = s;
            return s;
        }

        static float U(float a, float b) => Mathf.Min(a, b);
        static float Sub(float a, float b) => Mathf.Max(a, -b);
        static float Circ(Vector2 p, float cx, float cy, float r) => (p - new Vector2(cx, cy)).magnitude - r;

        static float Box(Vector2 p, float cx, float cy, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(p.x - cx) - hx + r, qy = Mathf.Abs(p.y - cy) - hy + r;
            return new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static float Seg(Vector2 p, float ax, float ay, float bx, float by, float r)
        {
            var a = new Vector2(ax, ay);
            var ba = new Vector2(bx, by) - a;
            var pa = p - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        }

        static float Tri(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
            Vector2 q0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 q1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 q2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d = Vector2.Min(Vector2.Min(
                new Vector2(q0.sqrMagnitude, s * (v0.x * e0.y - v0.y * e0.x)),
                new Vector2(q1.sqrMagnitude, s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(q2.sqrMagnitude, s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }

        // ================= fallback wallpaper =================
        static Texture2D wall;
        public static Texture2D Wallpaper()
        {
            if (wall) return wall;
            const int w = 90, h = 190;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1), v = y / (float)(h - 1);
                    var c = Color.Lerp(new Color(0.03f, 0.05f, 0.09f), new Color(0.1f, 0.17f, 0.3f), v);
                    float dx = u - 0.75f, dy = v - 0.78f;
                    c += new Color(0.1f, 0.42f, 0.5f) * Mathf.Exp(-(dx * dx * 6f + dy * dy * 10f)) * 0.4f;
                    float ex = u - 0.2f, ey = v - 0.25f;
                    c += new Color(0.35f, 0.15f, 0.45f) * Mathf.Exp(-(ex * ex * 8f + ey * ey * 12f)) * 0.3f;
                    px[y * w + x] = c;
                }
            wall = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "phone_wallpaper" };
            wall.SetPixels32(px);
            wall.Apply();
            return wall;
        }

        // ================= town map (1024 x 1024, y grows downwards) =================
        public struct MapRoad
        {
            public string name; public Vector2 a, b; public float w; public int kind;   // kind: 0 street, 1 highway, 2 dead-end lane
            public MapRoad(string n, float ax, float ay, float bx, float by, float w, int k) { name = n; a = new Vector2(ax, ay); b = new Vector2(bx, by); this.w = w; kind = k; }
        }

        public struct MapLabel
        {
            public string text; public Vector2 p; public float angle; public int kind;   // kind: 0 street, 1 highway, 2 water, 3 green, 4 fields
            public MapLabel(string t, float x, float y, float ang, int k) { text = t; p = new Vector2(x, y); angle = ang; kind = k; }
        }

        public struct MapPoi
        {
            public string name; public Vector2 p; public Color color;
            public MapPoi(string n, float x, float y, Color c) { name = n; p = new Vector2(x, y); color = c; }
        }

        public static readonly Vector2 Home = new Vector2(403, 488);

        public static readonly MapRoad[] Roads =
        {
            new MapRoad("Мейн-стрит", 110, 430, 1010, 430, 13, 0),
            new MapRoad("Лейк-авеню", 250, 262, 900, 262, 11, 0),
            new MapRoad("Скул-стрит", 300, 612, 840, 612, 11, 0),
            new MapRoad("Оук-стрит", 380, 175, 380, 900, 11, 0),
            new MapRoad("Элм-стрит", 560, 205, 560, 880, 11, 0),
            new MapRoad("Мейпл-авеню", 740, 160, 740, 860, 11, 0),
            new MapRoad("Ридж-роуд", 860, 430, 1010, 200, 11, 0),
            new MapRoad("Бёрч-лейн", 380, 530, 480, 530, 9, 2),
            new MapRoad("", 560, 340, 660, 340, 9, 2),
            new MapRoad("", 740, 520, 830, 520, 9, 2),
            new MapRoad("", 380, 700, 290, 700, 9, 2),
            new MapRoad("", 560, 770, 650, 770, 9, 2),
            new MapRoad("", 740, 330, 830, 330, 9, 2),
            new MapRoad("Шоссе 9", 0, 800, 1024, 640, 18, 1),
        };

        public static readonly MapLabel[] Labels =
        {
            new MapLabel("Мейн-стрит", 640, 430, 0, 0),
            new MapLabel("Лейк-авеню", 470, 262, 0, 0),
            new MapLabel("Скул-стрит", 650, 612, 0, 0),
            new MapLabel("Оук-стрит", 380, 340, 90, 0),
            new MapLabel("Элм-стрит", 560, 520, 90, 0),
            new MapLabel("Мейпл-авеню", 740, 560, 90, 0),
            new MapLabel("Ридж-роуд", 950, 292, 56.9f, 0),
            new MapLabel("Бёрч-лейн", 440, 548, 0, 0),
            new MapLabel("Шоссе 9", 600, 706, 8.9f, 1),
            new MapLabel("Озеро Пайн", 165, 165, 0, 2),
            new MapLabel("ручей Каменный", 168, 500, 82, 2),
            new MapLabel("Парк Вашингтона", 655, 520, 0, 3),
            new MapLabel("Лес", 950, 860, 0, 3),
            new MapLabel("Поля", 95, 690, 0, 4),
        };

        public static readonly MapPoi[] Pois =
        {
            new MapPoi("Автосервис «Ридж»", 835, 397, new Color(0.95f, 0.55f, 0.15f)),
            new MapPoi("Пекарня «Мейпл»", 705, 407, new Color(0.7f, 0.45f, 0.25f)),
            new MapPoi("Пиццерия «Тони»", 470, 407, new Color(0.9f, 0.3f, 0.25f)),
            new MapPoi("Библиотека", 301, 407, new Color(0.55f, 0.4f, 0.8f)),
            new MapPoi("Магазин «Фуд-Март»", 605, 237, new Color(0.3f, 0.7f, 0.35f)),
            new MapPoi("Школа Ридж-Вэлли", 425, 655, new Color(0.25f, 0.5f, 0.9f)),
            new MapPoi("Ледовая арена", 635, 658, new Color(0.2f, 0.7f, 0.85f)),
            new MapPoi("Заправка", 790, 646, new Color(0.9f, 0.75f, 0.1f)),
        };

        static readonly Vector3[] Lake = { new Vector3(150, 170, 120), new Vector3(245, 105, 80), new Vector3(95, 255, 65) };
        static readonly Vector3[] Forest = { new Vector3(930, 800, 120), new Vector3(1010, 700, 100), new Vector3(860, 960, 110), new Vector3(990, 960, 120) };
        static readonly Vector2[] Creek = { new Vector2(205, 280), new Vector2(200, 350), new Vector2(220, 430), new Vector2(195, 560), new Vector2(235, 700), new Vector2(215, 830), new Vector2(245, 1030) };
        static readonly Vector4[] Buildings =
        {
            new Vector4(395, 630, 455, 680), new Vector4(590, 632, 680, 684), new Vector4(820, 385, 850, 410), new Vector4(690, 396, 720, 418),
            new Vector4(455, 396, 485, 418), new Vector4(285, 396, 318, 418), new Vector4(585, 226, 625, 248), new Vector4(770, 636, 810, 656),
        };
        static readonly Vector4[] Greens = { new Vector4(590, 450, 720, 590), new Vector4(470, 628, 548, 690) };
        static readonly Vector4[] Fields = { new Vector4(20, 600, 170, 760), new Vector4(20, 830, 185, 1000) };
        static readonly Vector4 HomeLot = new Vector4(392, 478, 414, 498);

        static Texture2D map;
        public static Texture2D Map()
        {
            if (map) return map;
            const int N = 1024;
            var px = new Color32[N * N];
            var land = new Color32(236, 232, 222, 255);
            for (int i = 0; i < px.Length; i++) px[i] = land;
            var g = new Painter(px, N);
            Color field = new Color(0.88f, 0.88f, 0.74f), dirt = new Color(0.8f, 0.72f, 0.6f), forest = new Color(0.62f, 0.76f, 0.57f);
            Color park = new Color(0.74f, 0.86f, 0.66f), water = new Color(0.62f, 0.78f, 0.93f), building = new Color(0.8f, 0.79f, 0.85f);

            foreach (var f in Fields) g.Box(f.x, f.y, f.z, f.w, 6, field);
            g.Seg(185, 700, 15, 640, 6, dirt);
            g.Seg(185, 900, 20, 930, 6, dirt);
            foreach (var f in Forest) g.Circle(f.x, f.y, f.z, forest);
            foreach (var p in Greens) g.Box(p.x, p.y, p.z, p.w, 10, park);
            g.Seg(600, 470, 710, 575, 3, new Color(0.92f, 0.9f, 0.82f));
            g.Seg(600, 575, 710, 470, 3, new Color(0.92f, 0.9f, 0.82f));
            foreach (var l in Lake) g.Circle(l.x, l.y, l.z, water);
            for (int i = 0; i + 1 < Creek.Length; i++) g.Seg(Creek[i].x, Creek[i].y, Creek[i + 1].x, Creek[i + 1].y, 7, water);
            foreach (var b in Buildings) g.Box(b.x, b.y, b.z, b.w, 3, building);
            g.Box(HomeLot.x, HomeLot.y, HomeLot.z, HomeLot.w, 3, new Color(0.68f, 0.78f, 0.97f));
            PlaceHouses(g);

            for (int pass = 0; pass < 2; pass++)          // streets first, the highway on top
                foreach (var r in Roads)
                {
                    if ((r.kind == 1) != (pass == 1)) continue;
                    var casing = r.kind == 1 ? new Color(0.86f, 0.68f, 0.38f) : new Color(0.79f, 0.77f, 0.73f);
                    g.Seg(r.a.x, r.a.y, r.b.x, r.b.y, r.w + 4, casing);
                    if (r.kind == 2) g.Circle(r.b.x, r.b.y, r.w + 2, casing);
                }
            for (int pass = 0; pass < 2; pass++)
                foreach (var r in Roads)
                {
                    if ((r.kind == 1) != (pass == 1)) continue;
                    var fill = r.kind == 1 ? new Color(1f, 0.86f, 0.56f) : Color.white;
                    g.Seg(r.a.x, r.a.y, r.b.x, r.b.y, r.w, fill);
                    if (r.kind == 2) g.Circle(r.b.x, r.b.y, r.w, fill);
                }

            map = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "phone_map" };
            map.SetPixels32(px);
            map.Apply(true, true);
            return map;
        }

        static void PlaceHouses(Painter g)
        {
            var rnd = new System.Random(1987);
            var placed = new List<Vector2>();
            foreach (var r in Roads)
            {
                if (r.kind == 1) continue;
                var dir = r.b - r.a;
                float len = dir.magnitude;
                dir /= len;
                var nrm = new Vector2(-dir.y, dir.x);
                float ang = Mathf.Atan2(dir.y, dir.x);
                for (float s = 22f; s < len - 14f; s += 28f + (float)rnd.NextDouble() * 8f)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (rnd.NextDouble() < 0.16) continue;
                        var c = r.a + dir * s + nrm * side * (r.w / 2f + 17f);
                        if (!Free(c, 12f, placed)) continue;
                        placed.Add(c);
                        float t = (float)rnd.NextDouble();
                        g.OBox(c.x, c.y, 9f + t * 2f, 7f + t, ang, new Color(0.85f - t * 0.05f, 0.81f - t * 0.04f, 0.77f));
                    }
            }
        }

        static bool Free(Vector2 c, float r, List<Vector2> placed)
        {
            if (c.x < r || c.y < r || c.x > 1024 - r || c.y > 1024 - r) return false;
            foreach (var p in placed) if ((p - c).sqrMagnitude < 22f * 22f) return false;
            foreach (var rd in Roads) if (SegDist(c, rd.a, rd.b) < rd.w / 2f + r - 1f) return false;
            foreach (var l in Lake) if ((new Vector2(l.x, l.y) - c).magnitude < l.z + r) return false;
            foreach (var f in Forest) if ((new Vector2(f.x, f.y) - c).magnitude < f.z + r) return false;
            for (int i = 0; i + 1 < Creek.Length; i++) if (SegDist(c, Creek[i], Creek[i + 1]) < 4f + r) return false;
            foreach (var b in Buildings) if (InBox(c, r, b)) return false;
            foreach (var b in Greens) if (InBox(c, r, b)) return false;
            foreach (var b in Fields) if (InBox(c, r, b)) return false;
            return !InBox(c, r, HomeLot);
        }

        static bool InBox(Vector2 c, float r, Vector4 b) => c.x > b.x - r && c.x < b.z + r && c.y > b.y - r && c.y < b.w + r;

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ba = b - a; var pa = p - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude;
        }

        // Anti-aliased shape rasteriser over a Color32 buffer (y grows downwards).
        class Painter
        {
            readonly Color32[] px; readonly int n;
            public Painter(Color32[] px, int n) { this.px = px; this.n = n; }

            void Blend(int x, int y, Color c, float a)
            {
                if (a <= 0f || x < 0 || y < 0 || x >= n || y >= n) return;
                int i = (n - 1 - y) * n + x;
                var d = px[i];
                px[i] = new Color32((byte)(d.r + (c.r * 255f - d.r) * a), (byte)(d.g + (c.g * 255f - d.g) * a), (byte)(d.b + (c.b * 255f - d.b) * a), 255);
            }

            public void Circle(float cx, float cy, float r, Color c)
            {
                int x0 = Mathf.FloorToInt(cx - r - 1), x1 = Mathf.CeilToInt(cx + r + 1), y0 = Mathf.FloorToInt(cy - r - 1), y1 = Mathf.CeilToInt(cy + r + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                        Blend(x, y, c, Mathf.Clamp01(r + 0.5f - Mathf.Sqrt(dx * dx + dy * dy)));
                    }
            }

            public void Box(float ax, float ay, float bx, float by, float rad, Color c)
            {
                float cx = (ax + bx) / 2f, cy = (ay + by) / 2f, hx = (bx - ax) / 2f, hy = (by - ay) / 2f;
                for (int y = Mathf.FloorToInt(ay) - 1; y <= Mathf.CeilToInt(by) + 1; y++)
                    for (int x = Mathf.FloorToInt(ax) - 1; x <= Mathf.CeilToInt(bx) + 1; x++)
                    {
                        float qx = Mathf.Abs(x + 0.5f - cx) - hx + rad, qy = Mathf.Abs(y + 0.5f - cy) - hy + rad;
                        float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad;
                        Blend(x, y, c, Mathf.Clamp01(0.5f - d));
                    }
            }

            public void OBox(float cx, float cy, float hx, float hy, float ang, Color c)
            {
                float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                float ex = Mathf.Abs(hx * cs) + Mathf.Abs(hy * sn) + 2f, ey = Mathf.Abs(hx * sn) + Mathf.Abs(hy * cs) + 2f;
                const float rad = 1.5f;
                for (int y = Mathf.FloorToInt(cy - ey); y <= Mathf.CeilToInt(cy + ey); y++)
                    for (int x = Mathf.FloorToInt(cx - ex); x <= Mathf.CeilToInt(cx + ex); x++)
                    {
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                        float u = dx * cs + dy * sn, v = -dx * sn + dy * cs;
                        float qx = Mathf.Abs(u) - hx + rad, qy = Mathf.Abs(v) - hy + rad;
                        float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad;
                        Blend(x, y, c, Mathf.Clamp01(0.5f - d));
                    }
            }

            public void Seg(float ax, float ay, float bx, float by, float w, Color c)
            {
                float r = w / 2f;
                var ba = new Vector2(bx - ax, by - ay);
                float bb = Vector2.Dot(ba, ba);
                int x0 = Mathf.FloorToInt(Mathf.Min(ax, bx) - r - 1), x1 = Mathf.CeilToInt(Mathf.Max(ax, bx) + r + 1);
                int y0 = Mathf.FloorToInt(Mathf.Min(ay, by) - r - 1), y1 = Mathf.CeilToInt(Mathf.Max(ay, by) + r + 1);
                x0 = Mathf.Max(x0, 0); y0 = Mathf.Max(y0, 0); x1 = Mathf.Min(x1, n - 1); y1 = Mathf.Min(y1, n - 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var pa = new Vector2(x + 0.5f - ax, y + 0.5f - ay);
                        float h = bb > 0f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / bb) : 0f;
                        Blend(x, y, c, Mathf.Clamp01(r + 0.5f - (pa - ba * h).magnitude));
                    }
            }
        }

        // ================= sounds =================
        const int Rate = 22050;

        static AudioClip Make(string name, float len, Func<float, float> f)
        {
            int n = Mathf.CeilToInt(Rate * len);
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        static float S(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);
        static float Edge(float t, float len, float k) => Mathf.Min(1f, t * k) * Mathf.Min(1f, (len - t) * k);

        public static AudioClip Click()
        {
            var r = new System.Random(5);
            return Make("phone_click", 0.035f, t => ((float)r.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 160f) * 0.4f + S(2400f, t) * Mathf.Exp(-t * 200f) * 0.3f);
        }

        public static AudioClip Ding() => Make("phone_ding", 0.8f, t => t < 0.13f
            ? S(1046.5f, t) * Mathf.Exp(-t * 9f) * 0.5f
            : S(1568f, t) * Mathf.Exp(-(t - 0.13f) * 5f) * 0.5f);

        public static AudioClip Ringback() => Make("phone_ringback", 3.6f, t => t < 1.2f ? (S(440f, t) + S(480f, t)) * 0.22f * Edge(t, 1.2f, 40f) : 0f);
        public static AudioClip Busy() => Make("phone_busy", 0.7f, t => t < 0.35f ? (S(480f, t) + S(620f, t)) * 0.2f * Edge(t, 0.35f, 60f) : 0f);
        public static AudioClip Beep() => Make("phone_beep", 0.5f, t => S(1000f, t) * 0.35f * Edge(t, 0.5f, 60f));

        public static AudioClip Sit() => Make("phone_sit", 1.0f, t =>
        {
            float hz = t < 0.33f ? 950f : t < 0.66f ? 1400f : 1800f;
            float lt = t % 0.333f;
            return S(hz, t) * 0.3f * Edge(lt, 0.333f, 80f);
        });

        public static AudioClip Hangup() => Make("phone_hangup", 0.2f, t =>
            (S(320f, t) * Mathf.Exp(-t * 30f) + (t > 0.08f ? S(240f, t) * Mathf.Exp(-(t - 0.08f) * 30f) : 0f)) * 0.4f);

        public static AudioClip Slide()
        {
            var r = new System.Random(9);
            float lp = 0f;
            return Make("phone_slide", 0.22f, t =>
            {
                float nz = (float)r.NextDouble() * 2f - 1f;
                lp += (nz - lp) * 0.08f;
                return lp * Mathf.Sin(Mathf.PI * t / 0.22f) * 0.7f;
            });
        }
    }
}
