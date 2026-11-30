using System.Collections.Generic;
using UnityEngine;

namespace Sputnik
{
    // SHIFT END: tiny original 90s-style pixel shooter rendered on the desk monitor.
    // One technical corridor with a turn, one training drone, move / aim / shoot / hit.
    // Software raycaster into a 192x108 texture (cheap on Android).
    public class ShiftEndGame : MonoBehaviour
    {
        public Renderer screen;
        public Material screenMaterial;
        public AudioSource gameAudio;
        public AudioSource keyboardAudio;
        public float turnScale = 1.6f;

        const int W = 192, H = 108;
        static readonly string[] Map =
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
        };

        Texture2D tex;
        public Texture2D Texture => tex;
        Color32[] buf = new Color32[W * H];
        float[] zbuf = new float[W];
        Material matInstance;

        // player
        Vector2 pos; float ang;
        float fireCd, flash, bob, hurtShake;
        // drone
        Vector2 dronePos; float droneDir = 1f, droneHit; int droneHp; bool droneDead; float deathT;
        float stateT; bool won;
        bool session;          // hero is playing right now
        float clickT;

        AudioClip sShot, sHit, sBoom, sClick, sStep;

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
            ResetLevel();
            Render();
        }

        public void SetActiveSession(bool on) { session = on; Render(); }

        void ResetLevel()
        {
            pos = new Vector2(6.5f, 9.3f); ang = -90f * Mathf.Deg2Rad;   // facing north (-y)
            dronePos = new Vector2(11.5f, 3.5f); droneHp = 3; droneDead = false; droneHit = 0; deathT = 0;
            won = false; stateT = 0;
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

            fireCd -= dt; flash -= dt; droneHit -= dt;
            if (mc && (mc.FirePressed || (mc.FireHeld && fireCd <= -0.1f)) && fireCd <= 0) Fire();

            if (!droneDead)
            {
                dronePos.x += droneDir * 1.1f * dt;
                if (dronePos.x > 13.4f) droneDir = -1; if (dronePos.x < 8.2f) droneDir = 1;
            }
            else
            {
                deathT += dt;
                if (deathT > 0.6f) won = true;
                if (won) { stateT += dt; if (stateT > 4f) ResetLevel(); }
            }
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
            if (droneDead) return;
            // hitscan through the screen centre
            var rel = dronePos - pos;
            float dist = rel.magnitude;
            float a = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg);
            float halfWidthDeg = Mathf.Atan2(0.3f, dist) * Mathf.Rad2Deg;
            if (Mathf.Abs(a) < halfWidthDeg && dist < CastDist(ang) && dist < 12f)
            {
                droneHp--; droneHit = 0.12f;
                Play(gameAudio, sHit, 0.7f);
                if (droneHp <= 0) { droneDead = true; Play(gameAudio, sBoom, 1f); }
            }
        }

        // ---------------- rendering ----------------
        static char Cell(int x, int y) => (y < 0 || y >= Map.Length || x < 0 || x >= Map[0].Length) ? '#' : Map[y][x];
        static bool Solid(float x, float y) { char c = Cell(Mathf.FloorToInt(x), Mathf.FloorToInt(y)); return c != '.'; }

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

        void Render()
        {
            if (tex == null) return;
            float fov = 66f * Mathf.Deg2Rad;
            float horizon = H / 2 + Mathf.Sin(bob) * 1.2f;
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
            if (!droneDead || deathT < 0.6f) DrawDrone(fov, horizon);
            DrawGun();
            // HUD
            Text("SHIFT END", 3, H - 8, new Color32(255, 196, 64, 255));
            Text(droneDead ? "DRONE 0/1" : "DRONE 1/1", W - 40, H - 8, new Color32(120, 220, 255, 255));
            for (int i = 0; i < 3; i++) Put(W / 2 - 1 + i, H / 2, new Color32(255, 255, 255, 255));
            for (int i = 0; i < 3; i++) Put(W / 2, H / 2 - 1 + i, new Color32(255, 255, 255, 255));
            if (won) { Text("DRONE DOWN", W / 2 - 20, H / 2 + 14, new Color32(255, 80, 60, 255)); Text("TRAINING COMPLETE", W / 2 - 34, H / 2 + 6, Color.white); }
            if (!session) { Dim(); Text("PAUSED", W / 2 - 12, H / 2 + 2, new Color32(255, 196, 64, 255)); }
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
            else
            {
                c = new Color(0.36f, 0.42f, 0.48f);
                if (u < 0.04f || u > 0.96f || Mathf.Abs(u - 0.5f) < 0.02f) c *= 0.55f;        // panel seams
                if (Mathf.Abs(v - 0.3f) < 0.03f) c = new Color(0.55f, 0.5f, 0.2f);              // service stripe
                if (cell == 'P' && v > 0.15f && v < 0.25f) c = new Color(0.5f, 0.28f, 0.2f);   // pipe
                if (cell == 'P' && Mathf.Abs(u - 0.5f) < 0.08f && v > 0.55f && v < 0.62f) c = new Color(0.2f, 1f, 0.4f); // status light
            }
            c *= shade;
            return c;
        }

        void DrawDrone(float fov, float horizon)
        {
            var rel = dronePos - pos;
            float dist = rel.magnitude;
            float a = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            if (Mathf.Abs(a) > fov) return;
            float perp = dist * Mathf.Cos(a);
            if (perp < 0.2f) return;
            float sxc = (a / fov + 0.5f) * W;
            float size = H / perp * 0.55f;
            float bobY = Mathf.Sin(Time.time * 3f) * size * 0.08f;
            float cy = horizon + size * 0.15f + bobY;
            float dead = droneDead ? deathT / 0.6f : 0f;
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
                    if (rr < 0.36f) { c = new Color(0.22f, 0.24f, 0.27f) * (1.1f - ny * 0.4f); draw = true; }
                    if (rr < 0.04f) { c = (Mathf.Sin(Time.time * 6) > 0) ? new Color(1f, 0.15f, 0.1f) : new Color(0.6f, 0.05f, 0.05f); draw = true; }
                    if (ny > 0.62f && ny < 0.72f && Mathf.Abs(nx) < 0.95f) { c = new Color(0.5f, 0.5f, 0.55f); draw = true; }   // rotor bar
                    if (Mathf.Abs(ny - 0.85f) < 0.06f && Mathf.Abs(Mathf.Abs(nx) - 0.8f) < 0.25f && ((int)(Time.time * 30) & 1) == 0) { c = new Color(0.7f, 0.7f, 0.75f); draw = true; }
                    if (!draw) continue;
                    if (droneHit > 0) c = Color.white;
                    c *= Mathf.Clamp01(1.8f / (perp + 0.5f));
                    c.a = 1;
                    buf[y * W + x] = c;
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
