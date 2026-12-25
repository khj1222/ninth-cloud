using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace NinthCloud
{
    static class Boot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            var go = new GameObject("NinthCloud");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Game>();
        }
    }

    static class Args
    {
        static readonly string[] A = Environment.GetCommandLineArgs();
        public static bool Has(string k) => Array.IndexOf(A, k) >= 0;
        public static string Get(string k, string def)
        {
            int i = Array.IndexOf(A, k);
            return i >= 0 && i + 1 < A.Length ? A[i + 1] : def;
        }
        // malformed values fall back to the default instead of throwing in Awake
        public static float F(string k, float def) => float.TryParse(Get(k, null), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;
        public static int I(string k, int def) => int.TryParse(Get(k, null), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;
        public static string BoardPath => Get("-board", System.IO.Path.Combine(Application.persistentDataPath, "leaderboard.json"));
    }

    class Block
    {
        public MeshRenderer R;
        public Transform Tr => R.transform;
        public Vector3 Vel, Spin;
        public float Life;
    }

    struct SkyTower { public ScoreEntry Entry; public Vector3 Top; }

    public enum Phase { Title, Playing, End }

    /// Ninth Cloud: one-button skyscraper. Drop the sliding floor onto the tower; the overhang is cut off.
    /// Pass nine cloud layers before the clock runs out. Every finished tower joins today's skyline.
    public partial class Game : MonoBehaviour
    {
        const float FloorH = Kit.FloorH;
        const float MetersPerFloor = 4f;
        const float StartSize = 3f;
        const float Swing = 4.2f;          // how far the floor slides out
        const float PerfectTol = 0.09f;
        const float StartTime = 60f;
        const int Layers = 9;              // the ninth cloud is the summit
        const int CloudBonus = 50;
        const int GrowEvery = 3;           // perfect streak needed to regrow
        const int SkylineMax = 12;

        int _every = 6;                    // floors between cloud layers (tuned with bot sweeps; -every overrides)
        int SummitFloor => _every * Layers;

        public Phase Phase { get; private set; } = Phase.Title;

        float _timeLeft, _phaseTime, _phaseTimeTotal, _slide, _speed, _shake, _camY, _camDist, _whiteout;
        int _floors, _perfects, _streak, _score, _bonus, _round, _cloudsPassed, _endReason;
        bool _axisX, _summit, _named;
        Vector2 _topCenter, _topSize;
        string _banner, _bannerSub; float _bannerT; Color _bannerC;
        string _title = "";

        Camera _cam;
        Transform _root, _skyQuad;
        Kit _kit;
        readonly List<FloorRec> _recs = new List<FloorRec>();
        readonly List<Block> _debris = new List<Block>();
        readonly List<SkyTower> _skyline = new List<SkyTower>();
        bool _skylineHasBots;
        string _skylineDay;
        List<ScoreEntry> _titleTop = new List<ScoreEntry>();
        int _titleCount, _titleSummits;
        Block _moving;
        Transform _crown; float _crownH, _crownT;
        System.Random _rng = new System.Random();
        float _skyT, _skyTarget;
        Vector3 _titleLook; float _titleDist, _titleSpan;

        Leaderboard _board;
        ScoreEntry _last, _justBuilt;
        int _lastRank;
        readonly char[] _initials = { 'A', 'A', 'A' };
        int _initialSlot;
        bool _overButton;

        bool _auto;
        float _botSigma = 0.15f, _botErr, _prevDiff;
        int _autoRounds, _autoSpeed = 1;
        float _dt, _quitHold;

        void Awake()
        {
            Application.targetFrameRate = 120;
            _board = new Leaderboard(Args.BoardPath);
            _every = Mathf.Clamp(Args.I("-every", _every), 2, 20);
            _auto = Args.Has("-autoplay");
            if (_auto)
            {
                _autoRounds = Args.I("-autoplay", 3);
                _botSigma = Args.F("-sigma", 0.15f);
                _autoSpeed = Mathf.Max(1, Args.I("-speed", 1));
                _shotsDir = Args.Get("-shots", null);
                if (_shotsDir != null) { System.IO.Directory.CreateDirectory(_shotsDir); _autoSpeed = 1; }
                _rng = new System.Random(Args.I("-seed", 1));
                Debug.Log($"[AUTO] rounds={_autoRounds} sigma={_botSigma} every={_every} speed={_autoSpeed}");
            }
            Sfx.Init(gameObject, !_auto);
            _kit = new Kit(Resources.Load<Material>("NinthLit"), Resources.Load<Material>("NinthSky"));

            _cam = new GameObject("Camera").AddComponent<Camera>();
            _cam.gameObject.AddComponent<AudioListener>(); // without a listener Unity plays no sound
            _cam.transform.SetParent(transform, false);
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Pal.Bg;
            _cam.fieldOfView = 40f;
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 400f;
            // sky: a camera-facing quad at the far plane showing a slice of the altitude gradient
            var sky = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(sky.GetComponent<Collider>());
            sky.name = "Sky";
            _skyQuad = sky.transform;
            _skyQuad.SetParent(_cam.transform, false);
            var smr = sky.GetComponent<MeshRenderer>();
            smr.sharedMaterial = _kit.Sky;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(transform, false);
            sun.type = LightType.Directional;
            sun.intensity = 1.0f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.transform.rotation = Quaternion.Euler(42, -35, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.46f, 0.48f, 0.56f);
            ToTitle();
        }

        // ------------------------------------------------------------ world

        void NewRoot()
        {
            if (_root != null) Destroy(_root.gameObject);
            _kit.FreeAll();
            _root = new GameObject("World").transform;
            _root.SetParent(transform, false);
            _debris.Clear(); _moving = null; _crown = null; _skyline.Clear();
        }

        void Ground(float size)
        {
            // large enough that its edge is beyond the far plane from every camera position
            _kit.Box(_root, new Vector3(0, -Kit.PodiumH - 0.05f, 0), new Vector3(size, 0.1f, size), _kit.Ground, _kit.Ground, 0, "ground");
        }

        /// Low-rise city blocks around the plaza, keeping the camera's line of sight clear.
        void City(System.Random r)
        {
            for (int i = 0; i < 46; i++)
            {
                float a = (float)(r.NextDouble() * Math.PI * 2), d = 7.5f + (float)r.NextDouble() * 18f;
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, -45f)) < 40f && d < 16f) continue;
                float w = 1.6f + (float)r.NextDouble() * 2.2f, h = 1.5f + (float)(r.NextDouble() * r.NextDouble()) * 9f;
                var mat = r.NextDouble() < 0.5 ? _kit.Stone : _kit.Glass;
                var mr = _kit.Box(_root, new Vector3(Mathf.Cos(a) * d, -Kit.PodiumH + h / 2f, Mathf.Sin(a) * d), new Vector3(w, h, w * (0.8f + 0.4f * (float)r.NextDouble())), mat, _kit.Roof, (float)r.NextDouble() * 3f, "city");
                _kit.Tint(mr, new Color(0.62f, 0.64f, 0.72f));
            }
        }

        /// Nine cloud layers around the tower; the camera's side stays clear so clouds never hide the tower.
        void PlayClouds(System.Random r)
        {
            for (int layer = 1; layer <= Layers; layer++)
            {
                float y = layer * _every * FloorH - FloorH * 0.5f;
                var mat = layer == Layers ? _kit.CloudGold : _kit.Cloud;
                for (int i = 0; i < 10; i++)
                {
                    float a = i / 10f * Mathf.PI * 2f + layer * 0.7f;
                    if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, -45f)) < 100f) continue;
                    float d = 6.5f + (float)r.NextDouble() * 6f;
                    _kit.CloudAt(_root, new Vector3(Mathf.Cos(a) * d, y - 0.3f + (float)r.NextDouble() * 0.4f, Mathf.Sin(a) * d), 1.4f + (float)r.NextDouble() * 1.1f, mat, r);
                }
            }
        }

        // ------------------------------------------------------------ phases

        void ToTitle()
        {
            NewRoot();
            Phase = Phase.Title;
            _phaseTime = 0;
            BuildSkyline();
        }

        /// Today's best towers side by side (the newest one always included), tallest in the middle.
        void BuildSkyline()
        {
            _skylineDay = Leaderboard.Today;
            if (_justBuilt != null && _justBuilt.day != _skylineDay) _justBuilt = null;
            _board.Reload();
            _titleTop = _board.Top(_skylineDay, 10);
            _titleCount = _board.CountToday();
            _titleSummits = _board.SummitsToday();
            var top = _board.Top(_skylineDay, SkylineMax);
            if (_justBuilt != null && top.Find(e => e.time == _justBuilt.time && e.day == _justBuilt.day) == null)
            {
                if (top.Count >= SkylineMax) top.RemoveAt(top.Count - 1);
                top.Add(_justBuilt);
            }
            _skylineHasBots = top.Exists(e => e.name == "BOT");
            var r = new System.Random(9);
            float spacing = 7.6f, hmax = 8f;
            int n = top.Count;
            var order = new List<int>();
            for (int i = 0; i < n; i++) order.Add(i);
            // rank 0 in the centre, then alternate right/left
            var slots = new int[n];
            for (int i = 0; i < n; i++) slots[i] = i == 0 ? 0 : (i % 2 == 1 ? (i + 1) / 2 : -(i / 2));
            for (int i = 0; i < n; i++)
            {
                var e = top[i];
                var at = new Vector3(slots[i] * spacing, 0, (i % 3) * 1.2f);
                var floors = TowerCode.Decode(e.tower);
                float h = _kit.BuildTower(_root, at, floors, e.every > 0 ? e.every : _every, e.clouds, e.summit);
                var last = floors.Count > 0 ? floors[floors.Count - 1] : new FloorRec();
                if (e == _justBuilt || (_justBuilt != null && e.time == _justBuilt.time && e.day == _justBuilt.day)) _justBuilt = e;
                _skyline.Add(new SkyTower { Entry = e, Top = at + new Vector3(last.cx, h, last.cz) });
                hmax = Mathf.Max(hmax, h);
            }
            if (n == 0) _kit.Podium(_root, Vector3.zero, StartSize);
            int minS = 0, maxS = 0;
            foreach (var s in slots) { minS = Mathf.Min(minS, s); maxS = Mathf.Max(maxS, s); }
            float width = (maxS - minS) * spacing + 8f;
            Ground(700f);
            // cloud bands across the whole skyline, behind and a few in front
            for (int layer = 1; layer <= Layers; layer++)
            {
                float y = layer * _every * FloorH - FloorH * 0.5f;
                var mat = layer == Layers ? _kit.CloudGold : _kit.Cloud;
                for (float x = minS * spacing - 22f; x < maxS * spacing + 22f; x += 7f + (float)r.NextDouble() * 5f)
                    _kit.CloudAt(_root, new Vector3(x, y + (float)r.NextDouble() * 0.5f, 7f + (float)r.NextDouble() * 10f), 1.8f + (float)r.NextDouble() * 1.4f, mat, r);
            }
            _titleLook = new Vector3((minS + maxS) * spacing / 2f + width * 0.06f, hmax * 0.66f, 0);
            _titleSpan = (maxS - minS) * spacing * 0.06f;
            _titleDist = Mathf.Max(hmax * 2.0f + 10f, width * 1.05f + 8f, 26f);
            _skyTarget = 0.5f;
        }

        void StartRound()
        {
            NewRoot();
            Phase = Phase.Playing;
            _phaseTime = 0; _phaseTimeTotal = 0;
            _round++;
            _timeLeft = StartTime;
            _floors = 0; _perfects = 0; _streak = 0; _score = 0; _bonus = 0; _cloudsPassed = 0; _summit = false; _endReason = 0;
            _topCenter = Vector2.zero; _topSize = new Vector2(StartSize, StartSize);
            _axisX = false;
            _named = false; _initialSlot = 0; _initials[0] = _initials[1] = _initials[2] = 'A';
            _banner = null; _whiteout = 0; _recs.Clear(); _justBuilt = null;
            var r = new System.Random(_round * 31 + 7);
            Ground(700f);
            City(r);
            _kit.Podium(_root, Vector3.zero, StartSize);
            PlayClouds(r);
            _camY = 1.2f; _camDist = 12f; _skyT = 0;
            NextMover();
        }

        void EndRound(int reason)
        {
            _endReason = reason;
            if (_moving != null) { Fling(_moving, Vector3.zero); _moving = null; }
            Phase = Phase.End;
            _phaseTime = 0;
            _score = _floors * 10 + _perfects * 5 + _cloudsPassed * CloudBonus + _bonus;
            _title = BuildingName();
            // the crown grows upwards from the roof (scaled from flat, so nothing slides through the facade)
            _crown = _kit.Crown(_root, new Vector3(_topCenter.x, TopY, _topCenter.y), _topSize, _cloudsPassed, _summit, out _crownH);
            _crown.localScale = new Vector3(1f, 0.001f, 1f);
            _crownT = 0;
            _endMouseReleased = false; _touched = false; _lastInputAt = 0;
            GUIUtility.hotControl = 0; // a mouse-down left over from play must not complete an end-screen button
            if (_floors == 0)
            {
                // nothing was built: don't put an empty lot on the skyline
                _last = null; _named = true; _signedAt = 0; _lastRank = 0;
            }
            else
            {
                // save right away so a walk-away still adds the tower to the skyline; initials only rename it
                _last = new ScoreEntry
                {
                    name = "???", score = _score, floors = _floors, clouds = _cloudsPassed, summit = _summit, title = _title, every = _every,
                    tower = TowerCode.Encode(_recs), day = Leaderboard.Today, time = DateTime.Now.ToString("HH:mm:ss.fff"),
                };
                _lastRank = _board.Add(_last);
                _justBuilt = _last;
            }
            Sfx.Play(reason == 2 ? Sfx.Win : Sfx.Lose, 0.8f);
            if (_auto)
                Debug.Log($"[ROUND] {_round} sigma={_botSigma} every={_every} reason={reason} summit={_summit} floors={_floors} perfects={_perfects} clouds={_cloudsPassed} " +
                          $"t={_phaseTimeTotal:F1} score={_score} name=\"{_title}\" meshes={_kit.MeshCount} objs={FindObjectsByType<Transform>().Length} mem={GC.GetTotalMemory(false) / 1024}KB");
        }

        void Sign(string name)
        {
            if (_named) return;
            _named = true;
            if (_last != null) _board.Rename(_last, Clean(name));
            _phaseTime = Mathf.Max(_phaseTime, 1.2f);
            _signedAt = _phaseTime;
        }
        float _signedAt, _lastInputAt;
        bool _endMouseReleased, _touched;

        /// Three letters shown on a public screen all day: block the obvious offensive ones.
        static readonly HashSet<string> Blocked = new HashSet<string>
        {
            "ASS", "CUM", "COK", "DIK", "DIC", "FAG", "FCK", "FUC", "FUK", "FUQ", "JIZ", "KKK", "KYS",
            "NIG", "NGR", "SEX", "SHT", "TIT", "VAG", "WTF", "XXX", "PUS", "POO", "PEE", "GAY", "HOE",
        };
        static string Clean(string s) => Blocked.Contains(s) ? "???" : s;

        /// Leave the result screen. Initials the player started entering are kept; otherwise the tower stays "???".
        void FinishEnd()
        {
            if (!_named && _touched) Sign(new string(_initials));
            ToTitle();
        }
        /// A name for the finished building, from its shape and how it was built.
        string BuildingName()
        {
            if (_floors == 0) return "THE EMPTY LOT";
            float lean = 0, minSide = 0;
            foreach (var f in _recs) { lean = Mathf.Max(lean, new Vector2(f.cx, f.cz).magnitude); minSide += Mathf.Min(f.sx, f.sz); }
            minSide /= _recs.Count;
            float perfectShare = _perfects / (float)_floors;
            if (_summit && perfectShare > 0.6f) return "THE GOLDEN SPIRE";
            if (_summit) return "THE CLOUDBREAKER";
            if (_floors < 8) return _endReason == 1 ? "THE SHORT STORY" : "THE BUNGALOW";
            if (lean > 1.6f && minSide < 1.4f) return "THE LEANING NEEDLE";
            if (lean > 1.6f) return "THE WANDERER";
            if (minSide < 1.0f) return "THE PENCIL TOWER";
            if (perfectShare > 0.7f) return "THE STRAIGHT ARROW";
            if (_cloudsPassed >= 6) return "THE STRATOSCRAPER";
            if (_cloudsPassed >= 3) // most players finish here, so the name depends on how they built
            {
                if (perfectShare >= 0.3f) return "THE PLUMB LINE";
                if (lean > 0.8f) return "THE TIPSY TOWER";
                return minSide < 1.35f ? "THE HAIRPIN" : "THE SKY LANCE";
            }
            if (minSide > 2.4f) return "THE BIG BLOCK";
            return "THE MIDTOWN";
        }

        // ------------------------------------------------------------ stacking

        float TopY => _floors * FloorH;

        void NextMover()
        {
            _axisX = !_axisX;
            _slide = -1f;
            _speed = Mathf.Min(0.9f + _floors * 0.025f, 1.8f);
            _botErr = (float)(NormalSample() * _botSigma);
            _prevDiff = float.NaN;
            var mat = _kit.FacadeFor(_floors + 1, _every);
            var c = MoverPos();
            var s = new Vector3(_topSize.x, FloorH, _topSize.y);
            if (_moving == null) _moving = new Block { R = _kit.Box(_root, c, s, mat, _kit.Roof, _floors * 0.37f, "moving") };
            else
            {
                _kit.Rebox(_moving.R, c, s, _floors * 0.37f);
                _moving.R.sharedMaterials = new[] { mat, _kit.Roof };
            }
            _kit.Tint(_moving.R, Color.white);
        }

        double NormalSample()
        {
            double u1 = 1.0 - _rng.NextDouble(), u2 = _rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        }

        float MoverOffset => Mathf.Sin(_slide * Mathf.PI * 0.5f) * Swing;

        Vector3 MoverPos()
        {
            float off = MoverOffset;
            var c = _topCenter;
            return _axisX ? new Vector3(c.x + off, TopY + FloorH * 0.5f, c.y) : new Vector3(c.x, TopY + FloorH * 0.5f, c.y + off);
        }

        void Drop()
        {
            float off = MoverOffset;
            float size = _axisX ? _topSize.x : _topSize.y;
            float overlap = size - Mathf.Abs(off);
            if (overlap <= 0.02f)
            {
                var miss = _moving; _moving = null;
                Fling(miss, new Vector3(_axisX ? Mathf.Sign(off) * 2f : 0, 0, _axisX ? 0 : Mathf.Sign(off) * 2f));
                _shake = 0.35f;
                EndRound(1);
                return;
            }

            bool perfect = Mathf.Abs(off) < PerfectTol;
            var placed = _moving; _moving = null;
            Vector2 c = _topCenter, s = _topSize;
            if (perfect)
            {
                _perfects++; _streak++;
                if (_streak % GrowEvery == 0)
                {
                    s = new Vector2(Mathf.Min(StartSize, s.x + 0.35f), Mathf.Min(StartSize, s.y + 0.35f));
                    Banner("PERFECT ×" + _streak, Pal.Gold, "the floor grows back");
                }
                else Banner(_streak > 1 ? "PERFECT ×" + _streak : "PERFECT", Color.white, null);
                Sfx.Play(Sfx.Fix, 0.8f);
            }
            else
            {
                _streak = 0;
                float sign = Mathf.Sign(off), cut = Mathf.Abs(off);
                Vector3 pc, ps;
                if (_axisX)
                {
                    c.x += off * 0.5f; s.x = overlap;
                    ps = new Vector3(cut, FloorH, s.y);
                    pc = new Vector3(c.x + sign * (overlap + cut) * 0.5f, TopY + FloorH * 0.5f, c.y);
                }
                else
                {
                    c.y += off * 0.5f; s.y = overlap;
                    ps = new Vector3(s.x, FloorH, cut);
                    pc = new Vector3(c.x, TopY + FloorH * 0.5f, c.y + sign * (overlap + cut) * 0.5f);
                }
                var piece = new Block { R = _kit.Box(_root, pc, ps, _kit.FacadeFor(_floors + 1, _every), _kit.Roof, _floors * 0.37f, "cut") };
                Fling(piece, _axisX ? new Vector3(sign * 1.5f, 0, 0) : new Vector3(0, 0, sign * 1.5f));
                Sfx.Play(Sfx.Hit, 0.7f);
            }

            _topCenter = c; _topSize = s;
            _kit.Rebox(placed.R, new Vector3(c.x, TopY + FloorH * 0.5f, c.y), new Vector3(s.x, FloorH, s.y), _floors * 0.37f);
            placed.R.gameObject.name = "floor" + (_floors + 1);
            if (!perfect) _kit.Tint(placed.R, new Color(0.8f, 0.8f, 0.84f));
            _recs.Add(new FloorRec { cx = c.x, cz = c.y, sx = s.x, sz = s.y, perfect = perfect });
            _floors++;

            if (_floors % _every == 0 && _cloudsPassed < Layers)
            {
                _cloudsPassed++;
                _kit.Cornice(_root, _recs[_recs.Count - 1], TopY);
                _whiteout = 1f;
                if (_cloudsPassed >= Layers)
                {
                    _summit = true;
                    _bonus = Mathf.CeilToInt(_timeLeft) * 10;
                    Banner("ABOVE THE NINTH CLOUD", Pal.Gold, $"+{_bonus} time bonus");
                    EndRound(2);
                    return;
                }
                Banner($"CLOUD {_cloudsPassed}", new Color(0.85f, 0.93f, 1f), $"+{CloudBonus}  ·  gold band added");
                Sfx.Play(Sfx.Win, 0.7f);
            }
            NextMover();
        }

        void Banner(string text, Color c, string sub) { _banner = text; _bannerSub = sub; _bannerT = 1.1f; _bannerC = c; }

        void Fling(Block b, Vector3 vel)
        {
            if (b == null) return;
            b.Vel = vel + Vector3.up * 1.5f;
            b.Spin = new Vector3((float)_rng.NextDouble() * 200 - 100, 0, (float)_rng.NextDouble() * 200 - 100);
            b.Life = 2.5f;
            _debris.Add(b);
        }

        void StepDebris(float dt)
        {
            for (int i = _debris.Count - 1; i >= 0; i--)
            {
                var d = _debris[i];
                d.Vel += Vector3.down * 18f * dt;
                d.Tr.localPosition += d.Vel * dt;
                d.Tr.Rotate(d.Spin * dt, Space.World);
                d.Life -= dt;
                if (d.Life <= 0)
                {
                    _kit.FreeMesh(d.R.GetComponent<MeshFilter>().sharedMesh);
                    Destroy(d.R.gameObject);
                    _debris.RemoveAt(i);
                }
            }
        }

        // ------------------------------------------------------------ loop

        void Update()
        {
            if (Input.GetKey(KeyCode.Escape)) { _quitHold += Time.unscaledDeltaTime; if (_quitHold > 1.5f) Application.Quit(); }
            else _quitHold = 0;

            int steps = _auto ? _autoSpeed : 1;
            for (int s = 0; s < steps; s++)
            {
                _dt = _auto ? 1f / 60f : Mathf.Min(Time.deltaTime, 0.05f);
                Step();
            }
            CameraAndSky(_auto ? _dt * steps : Time.deltaTime);
            ShotsCheck();
        }

        bool Pressed() => Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space);

        void Step()
        {
            _phaseTime += _dt;
            StepDebris(_dt);
            if (_whiteout > 0) _whiteout = Mathf.Max(0, _whiteout - _dt * 3.5f);
            if (_bannerT > 0) _bannerT -= _dt;
            switch (Phase)
            {
                case Phase.Title:
                    if (Leaderboard.Today != _skylineDay) { ToTitle(); break; } // a new day starts with a new skyline
                    if (_auto ? _phaseTime > (_shotsDir != null ? 2.5f : 0.3f) : _phaseTime > 0.4f && Pressed()) StartRound();
                    break;
                case Phase.Playing:
                    _phaseTimeTotal += _dt;
                    StepPlaying();
                    break;
                case Phase.End:
                    StepEnd();
                    break;
            }
        }

        void StepPlaying()
        {
            _timeLeft -= _dt;
            if (_timeLeft <= 0) { _timeLeft = 0; EndRound(0); return; }
            if (!_auto && _floors == 0 && _phaseTime > 10f) { ToTitle(); return; } // started by a stray press, nobody playing

            _slide += _dt * _speed;
            if (_slide > 1f) { _slide = 1f; _speed = -_speed; }
            if (_slide < -1f) { _slide = -1f; _speed = -_speed; }
            _moving.Tr.localPosition = MoverPos();

            bool drop;
            if (_auto)
            {
                // drop when the floor crosses (target + this floor's aiming error)
                float diff = MoverOffset - _botErr;
                drop = !float.IsNaN(_prevDiff) && Mathf.Sign(diff) != Mathf.Sign(_prevDiff) && _phaseTime > 0.3f;
                _prevDiff = diff;
            }
            else drop = Pressed() && _phaseTime > 0.15f;
            if (drop) Drop();
        }

        const float EndInputDelay = 1.0f, EndIdle = 15f;

        void StepEnd()
        {
            if (_crown != null && _crownT < 1f)
            {
                _crownT = Mathf.Min(1f, _crownT + _dt / 1.1f);
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01((_crownT - 0.25f) / 0.75f), 3f);
                _crown.localScale = new Vector3(1f, Mathf.Max(0.001f, k), 1f);
            }
            if (_auto)
            {
                bool shots = _shotsDir != null;
                if (!_named && _phaseTime > (shots ? 3.5f : 0.3f)) Sign("BOT");
                if (_named && _phaseTime - _signedAt > (shots ? 1.5f : 0f))
                {
                    if (_round >= _autoRounds) { Debug.Log("[AUTO] done"); Application.Quit(); return; }
                    ToTitle();
                }
                return;
            }
            if (!Input.GetMouseButton(0)) _endMouseReleased = true;
            if (!_named)
            {
                foreach (char ch in Input.inputString)
                {
                    char c = char.ToUpperInvariant(ch);
                    if (c >= 'A' && c <= 'Z' && _initialSlot < 3) { _initials[_initialSlot++] = c; _touched = true; _lastInputAt = _phaseTime; }
                    else if (ch == '\b' && _initialSlot > 0) { _initialSlot--; _lastInputAt = _phaseTime; }
                    else if ((ch == '\n' || ch == '\r') && _phaseTime > EndInputDelay) Sign(new string(_initials));
                }
                bool skip = _phaseTime > 1.5f && (Input.GetKeyDown(KeyCode.Space) || (_endMouseReleased && Input.GetMouseButtonDown(0) && !_overButton));
                if (skip || _phaseTime - Mathf.Max(_lastInputAt, 2f) > EndIdle) FinishEnd();
            }
            else if (_phaseTime - _signedAt > 4f || (_phaseTime - _signedAt > 0.8f && (Input.GetKeyDown(KeyCode.Space) || (Input.GetMouseButtonDown(0) && !_overButton)))) ToTitle();
        }

        // ------------------------------------------------------------ camera and sky

        void CameraAndSky(float dt)
        {
            Vector3 look, pos;
            var dir = new Vector3(1f, 0.62f, -1f).normalized;
            if (Phase == Phase.Title)
            {
                float t = Time.time * 0.07f;
                look = _titleLook + new Vector3(Mathf.Sin(t) * _titleSpan, 0, 0);
                var tdir = new Vector3(0.28f, 0.22f, -1f).normalized;
                pos = look + tdir * _titleDist;
                _skyTarget = 0.5f;
            }
            else
            {
                float targetY, dist;
                if (Phase == Phase.End && _phaseTime > 0.5f)
                {
                    float h = TopY + _crownH + Kit.PodiumH;
                    targetY = h * 0.5f - Kit.PodiumH;
                    dist = Mathf.Max(14f, h * 1.35f + 4f);
                }
                else { targetY = TopY + 1.2f; dist = 12f; }
                _camY = Mathf.Lerp(_camY, targetY, 1f - Mathf.Exp(-dt * 4f));
                _camDist = Mathf.Lerp(_camDist, dist, 1f - Mathf.Exp(-dt * 2.5f));
                look = new Vector3(0, _camY, 0);
                pos = look + dir * _camDist;
                _skyTarget = Mathf.Clamp01(TopY / (SummitFloor * FloorH)) * 0.95f;
                if (Phase == Phase.End) _skyTarget = Mathf.Min(_skyTarget, 0.6f);
            }
            _shake -= dt;
            if (_shake > 0) pos += UnityEngine.Random.insideUnitSphere * 0.2f;
            _cam.transform.position = pos;
            _cam.transform.LookAt(look);

            _skyT = Mathf.Lerp(_skyT, _skyTarget, 1f - Mathf.Exp(-dt * 2f));
            float d = _cam.farClipPlane * 0.9f;
            float hgt = 2f * d * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _skyQuad.localPosition = new Vector3(0, 0, d);
            _skyQuad.localRotation = Quaternion.identity;
            _skyQuad.localScale = new Vector3(hgt * _cam.aspect * 1.05f, hgt * 1.05f, 1f);
            _kit.Sky.mainTextureScale = new Vector2(1f, Kit.SkyWindow);
            _kit.Sky.mainTextureOffset = new Vector2(0f, _skyT * (1f - Kit.SkyWindow));
        }

        static char Next(char c, int d) => (char)('A' + (c - 'A' + d + 26) % 26);

        // ------------------------------------------------------------ windowless screenshots (-shots <dir>)

        string _shotsDir, _capName; RenderTexture _capRt; bool _capArmed;
        readonly HashSet<string> _shotsTaken = new HashSet<string>();

        /// Picks a moment to capture; the camera renders into an off-screen texture and OnGUI draws on top of it.
        void ShotsCheck()
        {
            if (_shotsDir == null) return;
            if (_capName != null) return;
            string want = null;
            switch (Phase)
            {
                case Phase.Title: if (_phaseTime > 2.0f) want = "title" + _round; break;
                case Phase.Playing:
                    if (_phaseTime > 2.0f && _phaseTime < 3f) want = "play-start";
                    else if (_cloudsPassed == 1 && _whiteout > 0.55f) want = "play-cloud1";
                    else if (_cloudsPassed == 4 && _bannerT > 0.6f) want = "play-cloud4";
                    else if (_cloudsPassed >= 7 && _bannerT < 0.2f && _bannerT > -1f) want = "play-high";
                    break;
                case Phase.End:
                    if (!_named && _phaseTime > 2.8f) want = "end";
                    else if (_named && _phaseTime - _signedAt > 0.8f) want = "signed";
                    break;
            }
            if (want == null || !_shotsTaken.Add(want + "-r" + _round)) return;
            if (_capRt == null || _capRt.width != Screen.width || _capRt.height != Screen.height)
                _capRt = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            _capName = $"r{_round}-{want}";
            _cam.targetTexture = _capRt;
            _capArmed = true;
        }

        void CaptureEnd()
        {
            var tex = new Texture2D(_capRt.width, _capRt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, _capRt.width, _capRt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            _cam.targetTexture = null;
            var path = System.IO.Path.Combine(_shotsDir, _capName + ".png");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log("[SHOTS] " + path);
            _capName = null; _capArmed = false;
        }
    }
}
