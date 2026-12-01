using System.Collections.Generic;
using UnityEngine;

namespace Sputnik
{
    // SHIFT END: tiny original 90s-style pixel shooter rendered on the desk monitor.
    // Four short levels. TRAINING: one harmless drone in a corridor. Then LOADING BAY, PIPEWORKS and CORE: drones
    // patrol and shoot slow, dodgeable bolts when they see you. Down every drone to move on; lose all HP and the
    // level restarts. After CORE the shift is over and it loops back to TRAINING. Nothing is saved.
    // Software raycaster into a 192x108 texture (cheap on Android).
    public class ShiftEndGame : MonoBehaviour
    {
        public Renderer screen;
        public Material screenMaterial;
        public AudioSource gameAudio;
        public AudioSource keyboardAudio;
        public float turnScale = 1.6f;

        const int W = 192, H = 108;
        const int MaxHp = 5;
        const float BoltSpeed = 3.0f, ShootRange = 8f;

        class DroneDef { public Vector2 a, b; public float speed; public int hp; public bool shoots; public float size; public float fireEvery; }
        class LevelDef { public string name; public string[] map; public Vector2 start; public float startAng; public Color wall; public DroneDef[] drones; }

        static DroneDef D(float ax, float ay, float bx, float by, float speed, int hp, bool shoots, float fireEvery = 2.4f, float size = 1f)
        {
            return new DroneDef { a = new Vector2(ax, ay), b = new Vector2(bx, by), speed = speed, hp = hp, shoots = shoots, fireEvery = fireEvery, size = size };
        }

        // '.' floor, '#' panel wall, 'P' pipe wall, 'E' hazard stripes, 'C' crate, 'G' reactor core. Angles: 0 = east, -90 = north.
        static readonly LevelDef[] Levels =
        {
            new LevelDef
            {
                name = "TRAINING", start = new Vector2(6.5f, 9.3f), startAng = -90f, wall = new Color(0.36f, 0.42f, 0.48f),
                map = new[]
                {
                    "################",
                    "################",
                    "##########....E#",
                    "######........E#",
                    "######.#####..##",
                    "######.#########",
                    "#####P.P########",
                    "######.#########",
                    "#####...########",
                    "#####...########",
                    "################",
                },
                drones = new[] { D(8.2f, 3.5f, 13.4f, 3.5f, 1.1f, 3, false) },
            },
            new LevelDef
            {
                name = "LOADING BAY", start = new Vector2(2.5f, 9.5f), startAng = -90f, wall = new Color(0.44f, 0.41f, 0.34f),
                map = new[]
                {
                    "################",
                    "#......#.......#",
                    "#.CC...#..CC...#",
                    "#.CC...........#",
                    "#......#..CC...#",
                    "###.####.......#",
                    "#.......####.###",
                    "#..CC..........#",
                    "#..CC...#..EE..#",
                    "#.......#......#",
                    "#.......#......#",
                    "################",
                },
                drones = new[]
                {
                    D(1.5f, 1.5f, 6.4f, 1.5f, 1.0f, 2, true, 2.8f),
                    D(9.5f, 3.5f, 14.4f, 3.5f, 1.2f, 2, true, 2.8f),
                    D(9.5f, 9.5f, 14.4f, 9.5f, 0.9f, 2, true, 2.8f),
                },
            },
            new LevelDef
            {
                name = "PIPEWORKS", start = new Vector2(1.5f, 11.5f), startAng = -90f, wall = new Color(0.30f, 0.40f, 0.36f),
                map = new[]
                {
                    "##################",
                    "#.......P........#",
                    "#.#####.P.######.#",
                    "#.#...#...#....#.#",
                    "#.#.P.#.#.#.PP.#.#",
                    "#...P...#......#.#",
                    "#####.#####.####.#",
                    "#.....#...#......#",
                    "#.PP..#.E.#..PP..#",
                    "#.....#...#......#",
                    "#.....P...P......#",
                    "#................#",
                    "##################",
                },
                drones = new[]
                {
                    D(3.5f, 3.5f, 5.4f, 3.5f, 0.8f, 3, true, 2.4f),
                    D(11.5f, 3.5f, 14.4f, 3.5f, 1.0f, 3, true, 2.4f),
                    D(7.5f, 7.5f, 9.5f, 7.5f, 0.8f, 3, true, 2.4f),
                    D(12.5f, 11.5f, 16.4f, 11.5f, 1.1f, 3, true, 2.4f),
                    D(16.5f, 1.5f, 16.5f, 5.5f, 1.0f, 3, true, 2.4f),
                },
            },
            new LevelDef
            {
                name = "CORE", start = new Vector2(1.5f, 10.5f), startAng = 0f, wall = new Color(0.38f, 0.34f, 0.44f),
                map = new[]
                {
                    "##################",
                    "#................#",
                    "#.##..........##.#",
                    "#.#............#.#",
                    "#......GGGGG.....#",
                    "#......GGGGG.....#",
                    "#...E..GGGGG..E..#",
                    "#......GGGGG.....#",
                    "#.#............#.#",
                    "#.##..........##.#",
                    "#................#",
                    "##################",
                },
                drones = new[]
                {
                    D(3.5f, 1.5f, 14.5f, 1.5f, 1.3f, 3, true, 2.2f),
                    D(3.5f, 3.5f, 3.5f, 8.5f, 1.0f, 3, true, 2.2f),
                    D(13.5f, 3.5f, 13.5f, 8.5f, 1.0f, 3, true, 2.2f),
                    D(6.5f, 3.0f, 11.5f, 3.0f, 0.9f, 3, true, 2.2f),
                    D(6.5f, 8.5f, 11.5f, 8.5f, 0.6f, 7, true, 1.7f, 1.4f),   // heavy drone guarding the core
                },
            },
        };

        class Drone { public DroneDef def; public Vector2 pos; public float t = 0.5f, dir = 1f, hit, deathT, cd; public int hp; public bool dead; }
        class Bolt { public Vector2 pos, vel; public float life; }
        enum State { Playing, Cleared, Lost, Complete }

        Texture2D tex;
        public Texture2D Texture => tex;
        Color32[] buf = new Color32[W * H];
        float[] zbuf = new float[W];
        Material matInstance;

        // level
        int level; string[] map; Color wallColor;
        readonly List<Drone> drones = new List<Drone>();
        readonly List<Bolt> bolts = new List<Bolt>();
        State state; float stateT, introT;
        // player
        Vector2 pos; float ang; int hp;
        float fireCd, flash, bob, hurt;
        bool session;          // hero is playing right now
        float clickT;

        public int Level => level;                   // 0-based, for tests
        public int LevelCount => Levels.Length;
        public int DronesLeft { get { int n = 0; foreach (var d in drones) if (!d.dead) n++; return n; } }

        AudioClip sShot, sHit, sBoom, sClick, sStep, sZap, sHurt;

        void Start()
        {
            tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "ShiftEnd" };
            if (screen)
            {
                matInstance = new Material(screenMaterial);
                matInstance.SetTexture("_BaseMap", tex);
                matInstance.mainTexture = tex;
                screen.sharedMaterial = matInstance;
            }
            sShot = Synth("shot", 0.16f, (t, i) => (Noise(i) * 0.7f + Square(t, 180 - 500 * t) * 0.4f) * Mathf.Exp(-t * 22));
            sHit = Synth("hit", 0.09f, (t, i) => Square(t, 900 - 3000 * t) * 0.5f * (1 - t / 0.09f));
            sBoom = Synth("boom", 0.6f, (t, i) => Noise(i / 3) * Mathf.Exp(-t * 6) * 0.9f);
            sClick = Synth("click", 0.025f, (t, i) => Noise(i) * Mathf.Exp(-t * 300) * 0.8f);
            sStep = Synth("step", 0.05f, (t, i) => Square(t, 70) * Mathf.Exp(-t * 60) * 0.3f);
            sZap = Synth("zap", 0.14f, (t, i) => Square(t, 700 - 2400 * t) * Mathf.Exp(-t * 16) * 0.35f);
            sHurt = Synth("hurt", 0.25f, (t, i) => (Square(t, 110 - 50 * t) * 0.6f + Noise(i / 2) * 0.3f) * Mathf.Exp(-t * 9));
            LoadLevel(0);
            Render();
        }

        public void SetActiveSession(bool on) { session = on; Render(); }

        public void LoadLevel(int i)
        {
            level = ((i % Levels.Length) + Levels.Length) % Levels.Length;
            var L = Levels[level];
            map = L.map; wallColor = L.wall;
            pos = L.start; ang = L.startAng * Mathf.Deg2Rad;
            hp = MaxHp; hurt = 0f; fireCd = 0f; flash = 0f;
            bolts.Clear(); drones.Clear();
            foreach (var def in L.drones)
            {
                var d = new Drone { def = def, hp = def.hp, cd = Random.Range(1.4f, 2.6f) };
                d.pos = Vector2.Lerp(def.a, def.b, d.t);
                drones.Add(d);
            }
            state = State.Playing; stateT = 0f; introT = 2.2f;
        }

        void Update()
        {
            if (GameState.I != null && GameState.I.Paused) return;
            float dt = Time.deltaTime;
            if (session) Tick(dt);
            Render();
        }

        void Tick(float dt)
        {
            var mc = MobileControls.I;
            introT -= dt; hurt -= dt;
            if (state != State.Lost)
            {
                Vector2 mv = mc ? mc.Move : Vector2.zero;
                Vector2 look = mc ? mc.LookDelta : Vector2.zero;
                ang += look.x * Mathf.Deg2Rad * turnScale;

                var f = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var r = new Vector2(-f.y, f.x);
                var step = (f * mv.y + r * mv.x) * 2.2f * dt;
                TryMove(step);
                if (mv.sqrMagnitude > 0.05f)
                {
                    bob += dt * 9f;
                    clickT -= dt;
                    if (clickT <= 0) { clickT = 0.11f + Random.value * 0.05f; Play(keyboardAudio, sClick, 0.5f + Random.value * 0.3f); }
                }
                fireCd -= dt; flash -= dt;
                if (mc && (mc.FirePressed || (mc.FireHeld && fireCd <= -0.1f)) && fireCd <= 0) Fire();
            }

            foreach (var d in drones) TickDrone(d, dt);
            TickBolts(dt);

            if (state == State.Playing && DronesLeft == 0 && AllDeathsDone())
            {
                state = level == Levels.Length - 1 ? State.Complete : State.Cleared;
                stateT = 0f; bolts.Clear();
            }
            else if (state != State.Playing)
            {
                stateT += dt;
                if (state == State.Cleared && stateT > 3f) LoadLevel(level + 1);
                else if (state == State.Lost && stateT > 3f) LoadLevel(level);
                else if (state == State.Complete && stateT > 6f) LoadLevel(0);
            }
        }

        bool AllDeathsDone() { foreach (var d in drones) if (d.dead && d.deathT < 0.6f) return false; return true; }

        void TickDrone(Drone d, float dt)
        {
            d.hit -= dt;
            if (d.dead) { d.deathT += dt; return; }
            float len = (d.def.b - d.def.a).magnitude;
            if (len > 0.01f)
            {
                d.t += d.dir * d.def.speed * dt / len;
                if (d.t > 1f) { d.t = 1f; d.dir = -1f; }
                if (d.t < 0f) { d.t = 0f; d.dir = 1f; }
                d.pos = Vector2.Lerp(d.def.a, d.def.b, d.t);
            }
            if (!d.def.shoots || state != State.Playing) return;
            var rel = pos - d.pos;
            bool sees = rel.magnitude < ShootRange && Los(d.pos, pos);
            if (sees) d.cd -= dt; else d.cd = Mathf.Max(d.cd, 0.6f);    // a short wind-up after spotting you
            if (sees && d.cd <= 0f)
            {
                d.cd = d.def.fireEvery * Random.Range(0.8f, 1.2f);
                var dir = rel.normalized;
                bolts.Add(new Bolt { pos = d.pos + dir * 0.3f, vel = dir * BoltSpeed, life = 6f });
                Play(gameAudio, sZap, 0.45f * Mathf.Clamp01(1.5f - rel.magnitude / ShootRange));
            }
        }

        void TickBolts(float dt)
        {
            for (int i = bolts.Count - 1; i >= 0; i--)
            {
                var b = bolts[i];
                b.pos += b.vel * dt; b.life -= dt;
                if (b.life <= 0f || Solid(b.pos.x, b.pos.y)) { bolts.RemoveAt(i); continue; }
                if (state == State.Playing && (b.pos - pos).sqrMagnitude < 0.3f * 0.3f)
                {
                    bolts.RemoveAt(i);
                    hp--; hurt = 0.35f;
                    Play(gameAudio, sHurt, 0.9f);
                    if (hp <= 0) { hp = 0; state = State.Lost; stateT = 0f; bolts.Clear(); Play(gameAudio, sBoom, 0.8f); return; }
                }
            }
        }

        bool Los(Vector2 a, Vector2 b)
        {
            var d = b - a;
            int n = Mathf.CeilToInt(d.magnitude / 0.1f);
            for (int i = 1; i < n; i++) { var p = a + d * (i / (float)n); if (Solid(p.x, p.y)) return false; }
            return true;
        }

        void TryMove(Vector2 d)
        {
            const float rad = 0.22f;
            var nx = new Vector2(pos.x + d.x, pos.y);
            if (!Solid(nx.x + Mathf.Sign(d.x) * rad, nx.y)) pos.x = nx.x;
            var ny = new Vector2(pos.x, pos.y + d.y);
            if (!Solid(ny.x, ny.y + Mathf.Sign(d.y) * rad)) pos.y = ny.y;
        }

        void Fire()
        {
            fireCd = 0.32f; flash = 0.07f;
            Play(gameAudio, sShot, 0.8f);
            Play(keyboardAudio, sClick, 1f);
            // hitscan through the screen centre: the nearest drone under the crosshair, if no wall is in the way
            float wall = CastDist(ang);
            Drone best = null; float bestDist = 14f;
            foreach (var d in drones)
            {
                if (d.dead) continue;
                var rel = d.pos - pos;
                float dist = rel.magnitude;
                float a = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg);
                float halfWidthDeg = Mathf.Atan2(0.3f * d.def.size, dist) * Mathf.Rad2Deg;
                if (Mathf.Abs(a) < halfWidthDeg && dist < wall && dist < bestDist) { best = d; bestDist = dist; }
            }
            if (best == null) return;
            best.hp--; best.hit = 0.12f;
            Play(gameAudio, sHit, 0.7f);
            if (best.hp <= 0) { best.dead = true; best.deathT = 0f; Play(gameAudio, sBoom, 1f); }
        }

        // ---------------- rendering ----------------
        char Cell(int x, int y) => (map == null || y < 0 || y >= map.Length || x < 0 || x >= map[0].Length) ? '#' : map[y][x];
        bool Solid(float x, float y) { char c = Cell(Mathf.FloorToInt(x), Mathf.FloorToInt(y)); return c != '.'; }

        float CastDist(float a)
        {
            Cast(a, out float d, out _, out _, out _);
            return d;
        }

        void Cast(float a, out float dist, out char cell, out float u, out bool side)
        {
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            int mx = Mathf.FloorToInt(pos.x), my = Mathf.FloorToInt(pos.y);
            float ddx = Mathf.Abs(1f / (dir.x == 0 ? 1e-6f : dir.x)), ddy = Mathf.Abs(1f / (dir.y == 0 ? 1e-6f : dir.y));
            int sx = dir.x < 0 ? -1 : 1, sy = dir.y < 0 ? -1 : 1;
            float tx = (dir.x < 0 ? pos.x - mx : mx + 1 - pos.x) * ddx;
            float ty = (dir.y < 0 ? pos.y - my : my + 1 - pos.y) * ddy;
            side = false; cell = '#';
            for (int i = 0; i < 64; i++)
            {
                if (tx < ty) { tx += ddx; mx += sx; side = false; } else { ty += ddy; my += sy; side = true; }
                cell = Cell(mx, my);
                if (cell != '.') break;
            }
            dist = side ? ty - ddy : tx - ddx;
            float hit = side ? pos.x + dist * dir.x : pos.y + dist * dir.y;
            u = hit - Mathf.Floor(hit);
        }

        readonly List<KeyValuePair<float, int>> sprites = new List<KeyValuePair<float, int>>();

        void Render()
        {
            if (tex == null) return;
            float fov = 66f * Mathf.Deg2Rad;
            float horizon = H / 2 + Mathf.Sin(bob) * 1.2f + (hurt > 0f ? (Random.value - 0.5f) * 3f : 0f);
            // floor & ceiling
            for (int y = 0; y < H; y++)
            {
                bool floor = y < horizon;
                float dy = Mathf.Abs(y - horizon) + 0.5f;
                float rowDist = (H * 0.5f) / dy;
                float fog = Mathf.Clamp01(1.4f / rowDist);
                for (int x = 0; x < W; x++)
                {
                    Color32 c;
                    if (floor)
                    {
                        float ra = ang + (x / (float)W - 0.5f) * fov;
                        float fx = pos.x + Mathf.Cos(ra) * rowDist, fy = pos.y + Mathf.Sin(ra) * rowDist;
                        bool grate = ((int)(fx * 4) + (int)(fy * 4) & 1) == 0;
                        byte b = (byte)((grate ? 58 : 44) * fog + 6);
                        c = new Color32(b, (byte)(b * 0.95f), (byte)(b * 0.8f), 255);
                    }
                    else
                    {
                        byte b = (byte)(30 * fog + 8);
                        c = new Color32((byte)(b * 0.8f), (byte)(b * 0.9f), b, 255);
                    }
                    buf[y * W + x] = c;
                }
            }
            // walls
            for (int x = 0; x < W; x++)
            {
                float ra = ang + (x / (float)W - 0.5f) * fov;
                Cast(ra, out float d, out char cell, out float u, out bool side);
                d *= Mathf.Cos(ra - ang);
                zbuf[x] = d;
                float hgt = H / Mathf.Max(d, 0.05f) * 0.9f;
                int y0 = Mathf.Max(0, (int)(horizon - hgt / 2)), y1 = Mathf.Min(H - 1, (int)(horizon + hgt / 2));
                float shade = Mathf.Clamp01(1.6f / (d + 0.6f)) * (side ? 0.78f : 1f);
                for (int y = y0; y <= y1; y++)
                {
                    float v = (y - (horizon - hgt / 2)) / hgt;
                    buf[y * W + x] = WallTex(cell, u, v, shade);
                }
            }
            // sprites, far to near: drones (alive or exploding) and enemy bolts
            sprites.Clear();
            for (int i = 0; i < drones.Count; i++)
                if (!drones[i].dead || drones[i].deathT < 0.6f) sprites.Add(new KeyValuePair<float, int>((drones[i].pos - pos).sqrMagnitude, i));
            for (int i = 0; i < bolts.Count; i++) sprites.Add(new KeyValuePair<float, int>((bolts[i].pos - pos).sqrMagnitude, -1 - i));
            sprites.Sort((p, q) => q.Key.CompareTo(p.Key));
            foreach (var s in sprites)
            {
                if (s.Value >= 0) DrawDrone(drones[s.Value], fov, horizon);
                else DrawBolt(bolts[-1 - s.Value], fov, horizon);
            }
            DrawGun();
            if (hurt > 0f) Tint(new Color32(200, 20, 10, 255), Mathf.Clamp01(hurt / 0.35f) * 0.45f);

            // HUD
            var amber = new Color32(255, 196, 64, 255);
            var cyan = new Color32(120, 220, 255, 255);
            var red = new Color32(255, 80, 60, 255);
            Text("SHIFT END", 3, H - 8, amber);
            Text("LVL " + (level + 1) + "/" + Levels.Length, W - 30, H - 8, cyan);
            Text("DRONE " + DronesLeft + "/" + drones.Count, W - 38, 3, cyan);
            Text("HP", 3, 3, red);
            for (int i = 0; i < MaxHp; i++)
                for (int py = 0; py < 4; py++) for (int px = 0; px < 3; px++)
                    Put(13 + i * 5 + px, 3 + py, i < hp ? red : new Color32(70, 30, 30, 255));
            for (int i = 0; i < 3; i++) Put(W / 2 - 1 + i, H / 2, new Color32(255, 255, 255, 255));
            for (int i = 0; i < 3; i++) Put(W / 2, H / 2 - 1 + i, new Color32(255, 255, 255, 255));

            if (state == State.Playing && introT > 0f)
            {
                TextC("LEVEL " + (level + 1), H / 2 + 22, amber);
                TextC(Levels[level].name, H / 2 + 14, Color.white);
            }
            else if (state == State.Cleared)
            {
                TextC("SECTOR CLEAR", H / 2 + 14, red);
                TextC("NEXT: " + Levels[(level + 1) % Levels.Length].name, H / 2 + 6, Color.white);
            }
            else if (state == State.Complete)
            {
                TextC("SHIFT COMPLETE", H / 2 + 14, amber);
                TextC("ALL DRONES DOWN", H / 2 + 6, Color.white);
            }
            else if (state == State.Lost)
            {
                Dim();
                TextC("SIGNAL LOST", H / 2 + 14, red);
                TextC("RETRY " + Levels[level].name, H / 2 + 6, Color.white);
            }
            if (!session) { Dim(); TextC("PAUSED", H / 2 + 2, amber); }
            tex.SetPixels32(buf);
            tex.Apply(false);
        }

        Color32 WallTex(char cell, float u, float v, float shade)
        {
            Color c;
            if (cell == 'E')
            {
                bool stripe = ((int)((u + v) * 8) & 1) == 0;
                c = stripe ? new Color(0.95f, 0.75f, 0.1f) : new Color(0.12f, 0.12f, 0.12f);
            }
            else if (cell == 'C')
            {
                c = new Color(0.46f, 0.33f, 0.18f);
                if (u < 0.07f || u > 0.93f || v < 0.07f || v > 0.93f) c = new Color(0.3f, 0.21f, 0.11f);       // frame
                else if (Mathf.Abs(u - v) < 0.06f || Mathf.Abs(u - (1f - v)) < 0.06f) c = new Color(0.34f, 0.24f, 0.13f);  // brace
            }
            else if (cell == 'G')
            {
                c = new Color(0.1f, 0.13f, 0.16f);
                if (((int)(v * 10f) & 1) == 0 && u > 0.08f && u < 0.92f)
                {
                    float pulse = 0.6f + 0.4f * Mathf.Sin(Time.time * 3f + v * 6f);
                    c = new Color(0.2f, 0.85f, 1f) * pulse;
                    return c * Mathf.Max(shade, 0.75f);                                                  // the core glows
                }
            }
            else
            {
                c = wallColor;
                if (u < 0.04f || u > 0.96f || Mathf.Abs(u - 0.5f) < 0.02f) c *= 0.55f;        // panel seams
                if (Mathf.Abs(v - 0.3f) < 0.03f) c = new Color(0.55f, 0.5f, 0.2f);              // service stripe
                if (cell == 'P' && v > 0.15f && v < 0.25f) c = new Color(0.5f, 0.28f, 0.2f);   // pipe
                if (cell == 'P' && Mathf.Abs(u - 0.5f) < 0.08f && v > 0.55f && v < 0.62f) c = new Color(0.2f, 1f, 0.4f); // status light
            }
            c *= shade;
            return c;
        }

        bool Project(Vector2 p, float fov, out float sxc, out float perp)
        {
            var rel = p - pos;
            float dist = rel.magnitude;
            float a = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            sxc = 0f; perp = 0f;
            if (Mathf.Abs(a) > fov) return false;
            perp = dist * Mathf.Cos(a);
            if (perp < 0.2f) return false;
            sxc = (a / fov + 0.5f) * W;
            return true;
        }

        void DrawDrone(Drone d, float fov, float horizon)
        {
            if (!Project(d.pos, fov, out float sxc, out float perp)) return;
            float size = H / perp * 0.55f * d.def.size;
            float bobY = Mathf.Sin(Time.time * 3f + d.def.a.x) * size * 0.08f;
            float cy = horizon + size * 0.15f + bobY;
            float dead = d.dead ? d.deathT / 0.6f : 0f;
            bool charging = d.def.shoots && !d.dead && d.cd < 0.35f && state == State.Playing;   // the eye burns before a shot
            bool heavy = d.def.size > 1.2f;
            for (int x = (int)(sxc - size / 2); x <= (int)(sxc + size / 2); x++)
            {
                if (x < 0 || x >= W || zbuf[x] < perp) continue;
                for (int y = (int)(cy - size / 2); y <= (int)(cy + size / 2); y++)
                {
                    if (y < 0 || y >= H) continue;
                    float nx = (x - sxc) / (size / 2), ny = (y - cy) / (size / 2);
                    Color c; bool draw = false;
                    float rr = nx * nx + ny * ny;
                    if (dead > 0)
                    {
                        float rad = 0.3f + dead * 0.9f;
                        if (rr < rad * rad && Random.value > dead * 0.6f) { c = Color.Lerp(new Color(1, 0.9f, 0.3f), new Color(0.8f, 0.2f, 0.05f), dead); buf[y * W + x] = c; }
                        continue;
                    }
                    c = default;
                    if (rr < 0.36f) { c = (heavy ? new Color(0.3f, 0.2f, 0.16f) : d.def.shoots ? new Color(0.27f, 0.22f, 0.24f) : new Color(0.22f, 0.24f, 0.27f)) * (1.1f - ny * 0.4f); draw = true; }
                    if (heavy && rr < 0.36f && Mathf.Abs(ny + 0.15f) < 0.05f) { c = new Color(0.9f, 0.6f, 0.1f); draw = true; }   // hazard band
                    if (rr < 0.04f) { c = charging ? new Color(1f, 0.9f, 0.5f) : (Mathf.Sin(Time.time * 6) > 0) ? new Color(1f, 0.15f, 0.1f) : new Color(0.6f, 0.05f, 0.05f); draw = true; }
                    if (ny > 0.62f && ny < 0.72f && Mathf.Abs(nx) < 0.95f) { c = new Color(0.5f, 0.5f, 0.55f); draw = true; }   // rotor bar
                    if (Mathf.Abs(ny - 0.85f) < 0.06f && Mathf.Abs(Mathf.Abs(nx) - 0.8f) < 0.25f && ((int)(Time.time * 30) & 1) == 0) { c = new Color(0.7f, 0.7f, 0.75f); draw = true; }
                    if (!draw) continue;
                    if (d.hit > 0) c = Color.white;
                    c *= Mathf.Clamp01(1.8f / (perp + 0.5f));
                    c.a = 1;
                    buf[y * W + x] = c;
                }
            }
        }

        void DrawBolt(Bolt b, float fov, float horizon)
        {
            if (!Project(b.pos, fov, out float sxc, out float perp)) return;
            float size = Mathf.Max(2f, H / perp * 0.12f);
            float cy = horizon + H / perp * 0.08f;
            for (int x = (int)(sxc - size); x <= (int)(sxc + size); x++)
            {
                if (x < 0 || x >= W || zbuf[x] < perp) continue;
                for (int y = (int)(cy - size); y <= (int)(cy + size); y++)
                {
                    if (y < 0 || y >= H) continue;
                    float nx = (x - sxc) / size, ny = (y - cy) / size, rr = nx * nx + ny * ny;
                    if (rr > 1f) continue;
                    buf[y * W + x] = rr < 0.35f ? new Color32(255, 240, 170, 255) : new Color32(255, 120, 30, 255);
                }
            }
        }

        void DrawGun()
        {
            int cx = W / 2 + 14, by = (int)(Mathf.Abs(Mathf.Sin(bob)) * 2);
            for (int y = 0; y < 22; y++)
                for (int x = -6; x <= 6; x++)
                {
                    float w = 6 - y * 0.12f;
                    if (Mathf.Abs(x) > w) continue;
                    var c = y > 16 ? new Color32(70, 74, 80, 255) : new Color32(48, 52, 58, 255);
                    if (x == -3 && y < 18) c = new Color32(95, 100, 108, 255);
                    Put(cx + x - y / 3, y - by + (fireCd > 0.2f ? -2 : 0), c);
                }
            if (flash > 0)
                for (int y = 20; y < 30; y++) for (int x = -4; x <= 4; x++)
                    if (x * x + (y - 25) * (y - 25) < 18) Put(cx + x - 7, y, new Color32(255, 220, 120, 255));
        }

        void Dim() { for (int i = 0; i < buf.Length; i++) { var c = buf[i]; buf[i] = new Color32((byte)(c.r / 3), (byte)(c.g / 3), (byte)(c.b / 3), 255); } }
        void Tint(Color32 t, float k)
        {
            for (int i = 0; i < buf.Length; i++)
            {
                var c = buf[i];
                buf[i] = new Color32((byte)(c.r + (t.r - c.r) * k), (byte)(c.g + (t.g - c.g) * k), (byte)(c.b + (t.b - c.b) * k), 255);
            }
        }
        void Put(int x, int y, Color32 c) { if (x >= 0 && x < W && y >= 0 && y < H) buf[y * W + x] = c; }

        // 3x5 pixel font, y grows up in the texture
        static readonly Dictionary<char, string> Font = new Dictionary<char, string>
        {
            {'A',"010101111101101"},{'B',"110101110101110"},{'C',"011100100100011"},{'D',"110101101101110"},{'E',"111100110100111"},
            {'F',"111100110100100"},{'G',"011100101101011"},{'H',"101101111101101"},{'I',"111010010010111"},{'J',"001001001101010"},
            {'K',"101101110101101"},{'L',"100100100100111"},{'M',"101111111101101"},{'N',"110101101101101"},{'O',"010101101101010"},
            {'P',"110101110100100"},{'Q',"010101101110011"},{'R',"110101110101101"},{'S',"011100010001110"},{'T',"111010010010010"},
            {'U',"101101101101111"},{'V',"101101101101010"},{'W',"101101111111101"},{'X',"101101010101101"},{'Y',"101101010010010"},
            {'Z',"111001010100111"},{'0',"111101101101111"},{'1',"010110010010111"},{'2',"110001010100111"},{'3',"110001010001110"},
            {'4',"101101111001001"},{'5',"111100110001110"},{'6',"011100111101111"},{'7',"111001010010010"},{'8',"111101111101111"},
            {'9',"111101111001110"},{'/',"001001010100100"},{':',"000010000010000"},{'-',"000000111000000"},{'!',"010010010000010"},{'.',"000000000000010"},
        };

        void Text(string s, int x, int y, Color32 c)
        {
            foreach (char ch in s)
            {
                if (Font.TryGetValue(ch, out var g))
                    for (int i = 0; i < 15; i++)
                        if (g[i] == '1') Put(x + i % 3, y + 4 - i / 3, c);
                x += 4;
            }
        }
        void TextC(string s, int y, Color32 c) { Text(s, W / 2 - s.Length * 2, y, c); }

        // ---------------- audio ----------------
        static float Noise(int i) { uint h = (uint)i * 2654435761u; h ^= h >> 13; h *= 1274126177u; return ((h & 0xFFFF) / 32768f) - 1f; }
        static float Square(float t, float f) => Mathf.Repeat(t * Mathf.Max(f, 20f), 1f) < 0.5f ? 1f : -1f;

        static AudioClip Synth(string name, float len, System.Func<float, int, float> fn)
        {
            int rate = 22050, n = (int)(len * rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(fn(i / (float)rate, i), -1f, 1f) * 0.6f;
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static void Play(AudioSource src, AudioClip clip, float vol) { if (src && clip) { src.pitch = 0.95f + Random.value * 0.1f; src.PlayOneShot(clip, vol); } }
    }
}
