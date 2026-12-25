using System.Collections.Generic;
using UnityEngine;

namespace NinthCloud
{
    enum F { Body, Bold, Head }

    static class Pal
    {
        public static readonly Color Bg = new Color(0.03f, 0.05f, 0.11f);
        public static readonly Color PanelA = new Color(0.05f, 0.08f, 0.16f, 0.84f);
        public static readonly Color Gold = new Color(1f, 0.79f, 0.36f);
        public static readonly Color Steel = new Color(0.66f, 0.74f, 0.88f);
        public static readonly Color Red = new Color(1f, 0.38f, 0.36f);
        public static readonly Color Dim = new Color(1f, 1f, 1f, 0.62f);
        public static readonly Color Faint = new Color(1f, 1f, 1f, 0.38f);
        public static readonly Color Ink = new Color(0.04f, 0.06f, 0.12f);
        public static readonly Color Line = new Color(1f, 1f, 1f, 0.09f);
    }

    /// Drawing layer on a virtual 1920x1080 canvas (letterboxed): fonts, rounded shapes, text, buttons, screens.
    public partial class Game
    {
        Font _fBody, _fBold, _fHead;
        bool _fontsTried;
        readonly Dictionary<int, GUIStyle> _styles = new Dictionary<int, GUIStyle>();
        float _stylesScale = -1, _scale = 1;
        Vector2 _offset;
        float _alpha = 1;
        Texture2D _disc, _soft, _fade;
        readonly List<Rect> _labelRects = new List<Rect>();

        void LoadFonts()
        {
            if (_fontsTried) return;
            _fontsTried = true;
            var have = new HashSet<string>(Font.GetOSInstalledFontNames());
            Font Pick(params string[] names)
            {
                foreach (var n in names) if (have.Contains(n)) return Font.CreateDynamicFontFromOSFont(n, 64);
                return null;
            }
            // Bahnschrift ships with Windows 10/11 and is read from the system at runtime; nothing is bundled.
            _fHead = Pick("Bahnschrift SemiBold Condensed", "Bahnschrift", "Segoe UI");
            _fBold = Pick("Bahnschrift SemiBold", "Bahnschrift", "Segoe UI Semibold", "Segoe UI");
            _fBody = Pick("Bahnschrift", "Segoe UI");
            _disc = MakeDisc(128);
            _soft = MakeSoft(128);
            _fade = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++) _fade.SetPixel(0, y, new Color(1, 1, 1, Mathf.SmoothStep(0f, 1f, y / 63f)));
            _fade.Apply();
        }

        /// Dark band fading out downwards (texture row 0 is the bottom), so HUD text stays readable over clouds.
        void TopShade(float h, float a) => Tex(_fade, new Rect(0, 0, 1920, h), new Color(0.02f, 0.03f, 0.08f, a));

        /// Big centred line on a dark rounded backing.
        void Banner(float y, string s, float px, Color c, float a)
        {
            float w = Measure(s, px, F.Head) + 70;
            Round(new Rect(960 - w / 2, y, w, px * 1.35f), new Color(0.03f, 0.05f, 0.11f, 0.62f * a), px * 0.4f);
            Label(new Rect(960 - w / 2, y, w, px * 1.35f), s, px, WithA(c, a), F.Head);
        }

        static Texture2D MakeDisc(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = n / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(r - new Vector2(x + 0.5f - r, y + 0.5f - r).magnitude)));
            t.Apply();
            return t;
        }

        static Texture2D MakeSoft(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = n / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Clamp01(new Vector2(x + 0.5f - r, y + 0.5f - r).magnitude / r);
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(1f, 0f, d)));
                }
            t.Apply();
            return t;
        }

        GUIStyle St(float px, F f, TextAnchor a)
        {
            if (_stylesScale != _scale) { _styles.Clear(); _stylesScale = _scale; }
            int size = Mathf.Max(8, Mathf.RoundToInt(px * _scale));
            int key = (size * 4 + (int)f) * 16 + (int)a;
            if (_styles.TryGetValue(key, out var st)) return st;
            var font = f == F.Head ? _fHead : f == F.Bold ? _fBold : _fBody;
            st = new GUIStyle
            {
                font = font, fontSize = size, alignment = a, wordWrap = false, clipping = TextClipping.Overflow, richText = false,
                // one-weight OS fonts (Bahnschrift is a variable font Unity sees as Regular): ask for bold
                fontStyle = f != F.Body && (font == null || _fBody == null || font.name == _fBody.name) ? FontStyle.Bold : FontStyle.Normal,
            };
            _styles[key] = st;
            return st;
        }

        Rect V(Rect r) => new Rect(_offset.x + r.x * _scale, _offset.y + r.y * _scale, r.width * _scale, r.height * _scale);
        Color A(Color c) => new Color(c.r, c.g, c.b, c.a * _alpha);
        static Color WithA(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);

        void Round(Rect r, Color c, float radius)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(V(r), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, A(c), 0, radius * _scale);
        }

        void Stroke(Rect r, Color c, float width, float radius)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(V(r), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, A(c), Mathf.Max(1f, width * _scale), radius * _scale);
        }

        void Card(Rect r, float radius = 26f)
        {
            Round(r, Pal.PanelA, radius);
            Stroke(r, Pal.Line, 2f, radius);
        }

        void Tex(Texture t, Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color; GUI.color = A(c);
            GUI.DrawTexture(V(r), t);
            GUI.color = old;
        }

        void Disc(Vector2 c, float r, Color col) => Tex(_disc, new Rect(c.x - r, c.y - r, r * 2, r * 2), col);
        void Glow(Vector2 c, float r, Color col) => Tex(_soft, new Rect(c.x - r, c.y - r, r * 2, r * 2), col);

        void Label(Rect r, string s, float px, Color c, F f = F.Body, TextAnchor a = TextAnchor.MiddleCenter, bool shadow = false)
        {
            var st = St(px, f, a);
            var vr = V(r);
            if (shadow)
            {
                st.normal.textColor = A(new Color(0, 0, 0, 0.45f * c.a));
                float o = Mathf.Max(1f, px * 0.035f * _scale);
                GUI.Label(new Rect(vr.x, vr.y + o, vr.width, vr.height), s, st);
            }
            st.normal.textColor = A(c);
            GUI.Label(vr, s, st);
        }

        float Measure(string s, float px, F f) => St(px, f, TextAnchor.MiddleLeft).CalcSize(new GUIContent(s)).x / _scale;

        /// Largest size <= px at which s fits in maxW.
        float Fit(string s, float px, F f, float maxW)
        {
            for (int i = 0; i < 12 && Measure(s, px, f) > maxW; i++) px *= 0.92f;
            return px;
        }

        Rect Pill(float cx, float y, string s, float px, Color fill, Color ink, F f = F.Bold, float padX = 26f, float h = 0)
        {
            if (h <= 0) h = px * 1.7f;
            float w = Measure(s, px, f) + padX * 2;
            var r = new Rect(cx - w / 2, y, w, h);
            Round(r, fill, h / 2);
            Label(r, s, px, ink, f);
            return r;
        }

        bool Btn(Rect r, string label, float px, Color fill, Color ink, float radius = 16f)
        {
            var vr = V(r);
            bool live = Phase != Phase.End || (_phaseTime >= EndInputDelay && _endMouseReleased);
            bool hover = live && vr.Contains(Event.current.mousePosition);
            if (hover) _overButton = true;
            Round(r, hover ? Color.Lerp(fill, Color.white, 0.18f) : fill, radius);
            Label(r, label, px, ink, F.Bold);
            return live && GUI.Button(vr, GUIContent.none, GUIStyle.none);
        }

        /// World position -> virtual canvas position. Returns false when behind the camera.
        bool ToCanvas(Vector3 world, out Vector2 p)
        {
            var s = _cam.WorldToScreenPoint(world);
            p = new Vector2((s.x - _offset.x) / _scale, (Screen.height - s.y - _offset.y) / _scale);
            return s.z > 0;
        }

        // ---------------------------------------------------------------- frame

        void OnGUI()
        {
            bool cap = Event.current.type == EventType.Repaint && _capName != null && _capArmed;
            if (cap) RenderTexture.active = _capRt;
            LoadFonts();
            _scale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            _offset = new Vector2((Screen.width - 1920f * _scale) / 2f, (Screen.height - 1080f * _scale) / 2f);
            _overButton = false;
            _alpha = Mathf.Clamp01(_phaseTime / 0.25f);
            switch (Phase)
            {
                case Phase.Title: DrawTitle(); break;
                case Phase.Playing: _alpha = 1; DrawPlay(); break;
                case Phase.End: DrawEnd(); break;
            }
            _alpha = 1;
            if (_whiteout > 0 && Event.current.type == EventType.Repaint)
            {
                var old = GUI.color; GUI.color = new Color(1, 1, 1, _whiteout * 0.55f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = old;
            }
            if (cap) CaptureEnd();
        }

        // ---------------------------------------------------------------- title: today's skyline

        void DrawTitle()
        {
            TopShade(340, 0.75f);
            // logo
            float px = 132;
            float wa = Measure("NINTH ", px, F.Head);
            Glow(new Vector2(330, 120), 380, new Color(0.02f, 0.03f, 0.08f, 0.55f));
            Label(new Rect(90, 36, wa, 160), "NINTH ", px, Pal.Gold, F.Head, TextAnchor.MiddleLeft, true);
            Label(new Rect(90 + wa, 36, 600, 160), "CLOUD", px, Color.white, F.Head, TextAnchor.MiddleLeft, true);
            Label(new Rect(96, 182, 900, 44), "One button. 60 seconds. Build a skyscraper above the ninth cloud.", 32, new Color(1, 1, 1, 0.9f), F.Bold, TextAnchor.MiddleLeft, true);

            int n = _titleCount, sum = _titleSummits;
            string stat = n == 0 ? "TODAY'S SKYLINE IS EMPTY. BUILD THE FIRST TOWER!" : $"TODAY'S SKYLINE  ·  {n} tower{(n == 1 ? "" : "s")}  ·  ninth cloud reached {sum}×";
            var sr = new Rect(96, 240, Measure(stat, 26, F.Bold) + 48, 46);
            Round(sr, WithA(Pal.Gold, 0.18f), 23);
            Label(sr, stat, 26, Pal.Gold, F.Bold);

            // labels over the skyline towers
            _labelRects.Clear();
            Rect head = new Rect(90, 36, 1100, 250), board = new Rect(1430, 40, 440, 496); // logo block and top-10 card
            for (int pass = 0; pass < 2; pass++)
                foreach (var t in _skyline) // the newest tower claims its space first; others skip overlaps
                {
                    bool just = _justBuilt != null && t.Entry == _justBuilt;
                    if (just != (pass == 0)) continue;
                    if (!ToCanvas(t.Top + Vector3.up * 1.2f, out var p)) continue;
                    var box = new Rect(p.x - 62, p.y - (just ? 100 : 62), 124, just ? 104 : 66);
                    var hit = box.Overlaps(head) ? head : board;
                    if (box.Overlaps(hit)) { float down = hit.yMax + 4 - box.y; p.y += down; box.y += down; } // slide the label out from behind the panel
                    if (_labelRects.Exists(o => o.Overlaps(box)))
                    {
                        if (t.Entry != _skyline[0].Entry) continue;
                        float down = _labelRects[0].yMax + 4 - box.y; p.y += down; box.y += down; // the day's best keeps its label, below the newest tower's
                    }
                    _labelRects.Add(box);
                    if (just) Pill(p.x, p.y - 96, "JUST BUILT", 20, Pal.Gold, Pal.Ink, F.Bold, 14, 32);
                    Pill(p.x, p.y - 58, t.Entry.name, 26, just ? Pal.Gold : new Color(0.05f, 0.08f, 0.16f, 0.85f), just ? Pal.Ink : Color.white, F.Head, 16, 40);
                    Pill(p.x, p.y - 16, $"{t.Entry.floors * MetersPerFloor} m", 18, new Color(0.03f, 0.05f, 0.11f, 0.7f), just ? Pal.Gold : Color.white, F.Bold, 10, 26);
                }

            // top 10
            var top = _titleTop;
            var R = new Rect(1430, 40, 440, 96 + 10 * 40);
            Card(R);
            Label(new Rect(R.x + 30, R.y + 18, 300, 44), "TODAY'S TOP 10", 28, Pal.Gold, F.Bold, TextAnchor.MiddleLeft);
            for (int i = 0; i < 10; i++)
            {
                float y = R.y + 74 + i * 40;
                if (i % 2 == 0) Round(new Rect(R.x + 16, y, R.width - 32, 38), new Color(1, 1, 1, 0.035f), 10);
                Label(new Rect(R.x + 24, y, 40, 38), (i + 1).ToString(), 24, i == 0 && i < top.Count ? Pal.Gold : Pal.Faint, F.Bold, TextAnchor.MiddleRight);
                if (i >= top.Count) { Label(new Rect(R.x + 84, y, 100, 38), "- - -", 24, Pal.Faint, F.Bold, TextAnchor.MiddleLeft); continue; }
                var e = top[i];
                bool just = _justBuilt != null && e.time == _justBuilt.time && e.day == _justBuilt.day;
                var c = just ? Pal.Gold : Color.white;
                Label(new Rect(R.x + 84, y, 90, 38), e.name, 26, c, F.Bold, TextAnchor.MiddleLeft);
                Label(new Rect(R.x + 170, y, 110, 38), $"{e.floors * MetersPerFloor} m", 24, e.summit ? Pal.Gold : Pal.Steel, F.Bold, TextAnchor.MiddleRight);
                Label(new Rect(R.x + 290, y, 120, 38), $"{e.score} pts", 24, WithA(c, 0.8f), F.Body, TextAnchor.MiddleRight);
            }

            // how to play + call to action
            var H = new Rect(96, 954, 770, 84);
            Card(H, 20);
            Label(new Rect(H.x + 26, H.y + 8, 620, 36), "CLICK or SPACE drops the floor.  The overhang is cut off.", 24, Color.white, F.Bold, TextAnchor.MiddleLeft);
            Label(new Rect(H.x + 26, H.y + 42, 620, 34), "Three perfect drops in a row grow it back.  Every cloud adds a gold band.", 22, Pal.Dim, F.Body, TextAnchor.MiddleLeft);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3.2f);
            Glow(new Vector2(1640, 996), 300 + 24 * pulse, WithA(Pal.Gold, 0.12f + 0.12f * pulse));
            Pill(1640, 958, "CLICK TO BUILD", 40, Pal.Gold, Pal.Ink, F.Head, 52, 76);
            if (_skylineHasBots) Label(new Rect(0, 1046, 1920, 28), "This skyline includes simulated bot towers.", 20, Pal.Faint);
        }

        // ---------------------------------------------------------------- play HUD

        void DrawPlay()
        {
            TopShade(300, 0.7f);
            Label(new Rect(70, 26, 700, 130), $"{_floors * MetersPerFloor} m", 112, Color.white, F.Head, TextAnchor.MiddleLeft, true);
            int toNext = _cloudsPassed >= Layers ? 0 : _every - _floors % _every;
            string sub = _cloudsPassed >= Layers ? "above the ninth cloud" : $"floor {_floors}  ·  next cloud in {toNext}";
            Label(new Rect(76, 150, 700, 40), sub, 30, new Color(1, 1, 1, 0.9f), F.Bold, TextAnchor.MiddleLeft, true);

            bool hurry = _timeLeft < 8f;
            var tr = Pill(960, 34, _timeLeft.ToString("0.0"), 54, hurry ? WithA(Pal.Red, 0.9f) : new Color(0.04f, 0.06f, 0.14f, 0.7f), Color.white, F.Head, 36, 84);
            if (hurry) Stroke(tr, Color.white, 2, 42);

            // altitude gauge: nine plain markers, the last one gold
            float x = 1838, y0 = 930, y1 = 150;
            Round(new Rect(x - 3, y1, 6, y0 - y1), new Color(1, 1, 1, 0.16f), 3);
            float prog = Mathf.Clamp01(_floors / (float)SummitFloor);
            Round(new Rect(x - 3, y0 - (y0 - y1) * prog, 6, (y0 - y1) * prog), Pal.Gold, 3);
            for (int i = 1; i <= Layers; i++)
            {
                float y = y0 - (y0 - y1) * i / Layers;
                bool passed = _cloudsPassed >= i, next = _cloudsPassed + 1 == i;
                float r = i == Layers ? 20 : 12;
                if (passed) Disc(new Vector2(x, y), r, Pal.Gold);
                else
                {
                    float p = next ? 0.6f + 0.4f * Mathf.Sin(Time.time * 6f) : 0.35f;
                    Disc(new Vector2(x, y), r, new Color(1, 1, 1, p));
                    Disc(new Vector2(x, y), r - 4, i == Layers ? new Color(0.35f, 0.26f, 0.08f) : new Color(0.06f, 0.09f, 0.17f));
                }
            }
            float yy = y0 - (y0 - y1) * prog;
            Pill(x - 74, yy - 18, "YOU", 20, Color.white, Pal.Ink, F.Bold, 12, 34);

            if (_banner != null && _bannerT > 0)
            {
                float a = Mathf.Clamp01(_bannerT / 0.3f);
                float pop = 1f + 0.15f * Mathf.Clamp01((_bannerT - 0.9f) / 0.2f);
                Banner(250, _banner, 70 * pop, _bannerC, a);
                if (_bannerSub != null) Pill(960, 360, _bannerSub, 30, new Color(0.03f, 0.05f, 0.11f, 0.62f * a), WithA(Color.white, a), F.Bold, 26, 52);
            }
            if (_phaseTime < 3.5f)
            {
                float a = Mathf.Clamp01((3.5f - _phaseTime) / 0.5f);
                _alpha = a;
                Pill(960, 940, "CLICK or SPACE to drop the floor", 34, new Color(0.04f, 0.06f, 0.14f, 0.8f), Color.white, F.Bold, 34, 66);
                _alpha = 1;
            }
        }

        // ---------------------------------------------------------------- end: the building card

        static readonly string[] Reasons = { "TIME'S UP", "THE FLOOR SLIPPED OFF", "ABOVE THE NINTH CLOUD" };

        void DrawEnd()
        {
            float k = Mathf.Clamp01((_phaseTime - 0.6f) / 0.4f);
            _alpha = k;
            var L = new Rect(70, 80, 640, 640);
            Card(L);
            var rc = _endReason == 2 ? Pal.Gold : _endReason == 1 ? Pal.Red : Pal.Steel;
            Label(new Rect(L.x + 40, L.y + 26, 560, 40), Reasons[_endReason], 28, rc, F.Bold, TextAnchor.MiddleLeft);
            Label(new Rect(L.x + 40, L.y + 74, 560, 34), "YOU BUILT", 24, Pal.Dim, F.Bold, TextAnchor.MiddleLeft);
            float np = Fit(_title, 62, F.Head, 560);
            Label(new Rect(L.x + 38, L.y + 102, 580, 84), _title, np, Color.white, F.Head, TextAnchor.MiddleLeft, true);
            Label(new Rect(L.x + 36, L.y + 190, 580, 170), $"{_floors * MetersPerFloor} m", 150, Pal.Gold, F.Head, TextAnchor.MiddleLeft, true);
            string cl = _summit ? "all nine clouds" : $"cloud {_cloudsPassed} of {Layers}";
            string stats = $"{cl}  ·  {_floors} floors  ·  {_perfects} perfect";
            Label(new Rect(L.x + 40, L.y + 372, 560, 40), stats, Fit(stats, 30, F.Bold, 560), Color.white, F.Bold, TextAnchor.MiddleLeft);
            Round(new Rect(L.x + 40, L.y + 430, 560, 2), Pal.Line, 1);
            Label(new Rect(L.x + 40, L.y + 446, 560, 60), $"{_score} pts", 52, Color.white, F.Head, TextAnchor.MiddleLeft);
            if (_lastRank > 0) Label(new Rect(L.x + 40, L.y + 446, 560, 60), $"#{_lastRank} today", 36, _lastRank == 1 ? Pal.Gold : Pal.Steel, F.Head, TextAnchor.MiddleRight);
            if (_summit) Label(new Rect(L.x + 40, L.y + 514, 560, 36), $"includes +{_bonus} time bonus", 26, Pal.Gold, F.Bold, TextAnchor.MiddleLeft);
            if (_summit) Label(new Rect(L.x + 40, L.y + 566, 560, 40), "you're on cloud nine.", 32, Color.white, F.Body, TextAnchor.MiddleLeft);
            else Label(new Rect(L.x + 40, L.y + 566, 560, 40), _cloudsPassed >= 6 ? "So close to the ninth cloud." : "Every cloud you pass adds a gold band.", 26, Pal.Dim, F.Body, TextAnchor.MiddleLeft);

            var R = new Rect(1210, 80, 640, 640);
            Card(R);
            if (!_named)
            {
                Label(new Rect(R.x, R.y + 36, R.width, 50), "SIGN YOUR TOWER", 36, Color.white, F.Head);
                Label(new Rect(R.x, R.y + 84, R.width, 34), "type 3 letters + Enter, or use + / -", 24, Pal.Dim);
                for (int i = 0; i < 3; i++)
                {
                    float x = R.center.x - 190 + i * 140;
                    bool cur = i == Mathf.Min(_initialSlot, 2);
                    if (Btn(new Rect(x, R.y + 150, 100, 62), "+", 42, new Color(1, 1, 1, 0.1f), Color.white)) { _initials[i] = Next(_initials[i], 1); _initialSlot = i + 1; _touched = true; _lastInputAt = _phaseTime; }
                    var box = new Rect(x, R.y + 224, 100, 124);
                    Round(box, cur ? WithA(Pal.Gold, 0.15f) : new Color(0, 0, 0, 0.28f), 16);
                    Stroke(box, cur ? Pal.Gold : Pal.Line, cur ? 3 : 2, 16);
                    Label(box, _initials[i].ToString(), 92, cur ? Pal.Gold : Color.white, F.Head);
                    if (Btn(new Rect(x, R.y + 360, 100, 62), "-", 42, new Color(1, 1, 1, 0.1f), Color.white)) { _initials[i] = Next(_initials[i], -1); _initialSlot = i + 1; _touched = true; _lastInputAt = _phaseTime; }
                }
                if (Btn(new Rect(R.center.x - 180, R.y + 470, 360, 80), "ADD TO SKYLINE", 34, Pal.Gold, Pal.Ink, 40)) Sign(new string(_initials));
                Label(new Rect(R.x, R.y + 566, R.width, 30), "Your tower is already saved. Initials are optional.", 22, Pal.Faint);
                int left = Mathf.CeilToInt(Mathf.Max(0f, EndIdle - (_phaseTime - Mathf.Max(_lastInputAt, 2f))));
                Label(new Rect(R.x, R.y + 596, R.width, 30), $"SPACE or click outside to skip  ·  {left}", 22, Pal.Faint);
            }
            else if (_last == null)
            {
                Label(new Rect(R.x, R.y + 230, R.width, 60), "NOTHING BUILT", 56, Pal.Steel, F.Head, TextAnchor.MiddleCenter, true);
                Label(new Rect(R.x, R.y + 300, R.width, 44), "drop at least one floor to join the skyline", 28, Color.white, F.Bold);
                Label(new Rect(R.x, R.y + 560, R.width, 34), "click to continue", 22, Pal.Faint);
            }
            else
            {
                Label(new Rect(R.x, R.y + 210, R.width, 70), $"{_last.name} TOWER", 64, Pal.Gold, F.Head, TextAnchor.MiddleCenter, true);
                Label(new Rect(R.x, R.y + 290, R.width, 44), "joins today's skyline", 34, Color.white, F.Bold);
                Label(new Rect(R.x, R.y + 560, R.width, 34), "click to continue", 22, Pal.Faint);
            }
            _alpha = 1;
        }
    }
}
