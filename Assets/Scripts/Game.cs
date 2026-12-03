using System;
using System.Collections.Generic;
using UnityEngine;

namespace Skyline
{
    static class Boot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            var go = new GameObject("Skyline");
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
        public static string BoardPath =>
            Get("-board", System.IO.Path.Combine(Application.persistentDataPath, "leaderboard.json"));
    }

    class Block
    {
        public GameObject Go;
        public Transform Tr;
        public Renderer R;
        public Vector3 Vel, Spin;
        public float Life;
    }

    public enum Phase { Title, Playing, End }

    /// One-button tower stacking: drop the sliding floor onto the tower, the overhang is cut off.
    /// Climb through cloud layers (each one adds time) before the clock runs out or you miss.
    public class Game : MonoBehaviour
    {
        const float FloorH = 0.5f;
        const float MetersPerFloor = 4f;
        const float StartSize = 3f;
        const float Swing = 4.2f;          // how far the floor slides out
        const float PerfectTol = 0.09f;
        const float StartTime = 60f;
        const int CloudEvery = 10;          // floors between cloud layers
        const int CloudBonus = 50;      // points per cloud layer
        const int GrowEvery = 3;            // perfect streak needed to regrow

        public Phase Phase { get; private set; } = Phase.Title;

        float _timeLeft, _phaseTime, _slide, _speed, _shake, _camY, _camDist;
        int _floors, _perfects, _streak, _score, _round, _cloudsPassed;
        bool _axisX, _missed;
        Vector2 _topCenter, _topSize;      // x/z of the current top floor
        string _banner; float _bannerT; Color _bannerC;

        Camera _cam;
        Transform _root;
        readonly List<Block> _tower = new List<Block>();
        readonly List<Block> _debris = new List<Block>();
        readonly List<GameObject> _clouds = new List<GameObject>();
        Block _moving;
        Material _mat;
        MaterialPropertyBlock _mpb;
        System.Random _rng = new System.Random();

        Leaderboard _board;
        ScoreEntry _last;
        int _lastRank;
        readonly char[] _initials = { 'A', 'A', 'A' };
        int _initialSlot;
        bool _saved, _overButton;

        bool _auto;
        float _botSigma = 0.15f, _botErr;
        float _prevDiff;
        int _autoRounds, _autoSpeed = 1;
        string _shotPath; float _shotAt = -1; bool _shotDone;
        float _dt, _quitHold;

        GUIStyle _huge, _big, _mid, _small, _center;

        void Awake()
        {
            Application.targetFrameRate = 120;
            _board = new Leaderboard(Args.BoardPath);
            _auto = Args.Has("-autoplay");
            if (_auto)
            {
                _autoRounds = int.Parse(Args.Get("-autoplay", "3"));
                _botSigma = float.Parse(Args.Get("-sigma", "0.15"), System.Globalization.CultureInfo.InvariantCulture);
                _autoSpeed = Mathf.Max(1, int.Parse(Args.Get("-speed", "1")));
                _shotPath = Args.Get("-shot", null);
                _shotAt = float.Parse(Args.Get("-shotat", "20"), System.Globalization.CultureInfo.InvariantCulture);
                if (_shotPath != null) _autoSpeed = 1;
                _rng = new System.Random(int.Parse(Args.Get("-seed", "1")));
                Debug.Log($"[AUTO] rounds={_autoRounds} sigma={_botSigma} speed={_autoSpeed}");
            }
            Sfx.Init(gameObject, !_auto);
            _mat = Resources.Load<Material>("SkylineLit");
            _mpb = new MaterialPropertyBlock();

            _root = new GameObject("World").transform;
            _root.SetParent(transform, false);
            _cam = new GameObject("Camera").AddComponent<Camera>();
            _cam.transform.SetParent(transform, false);
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.fieldOfView = 40f;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(transform, false);
            sun.type = LightType.Directional;
            sun.intensity = 1.05f;
            sun.transform.rotation = Quaternion.Euler(50, -30, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.52f, 0.6f);
            ToTitle();
        }

        // ------------------------------------------------------------ objects

        Block MakeBlock(string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_root, false);
            var r = go.GetComponent<Renderer>();
            if (_mat != null) r.sharedMaterial = _mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new Block { Go = go, Tr = go.transform, R = r };
        }

        void Paint(Renderer r, Color c)
        {
            _mpb.SetColor("_Color", c);
            r.SetPropertyBlock(_mpb);
        }

        static Color FloorColor(int i) => Color.HSVToRGB(Mathf.Repeat(0.55f + i * 0.023f, 1f), 0.45f, 0.95f);

        static Color SkyColor(float floors)
        {
            // day sky -> high blue -> dusk violet -> space
            float k = floors / CloudEvery;
            Color a = new Color(0.55f, 0.78f, 0.98f), b = new Color(0.25f, 0.45f, 0.85f),
                  c = new Color(0.25f, 0.18f, 0.45f), d = new Color(0.03f, 0.03f, 0.09f);
            if (k < 2) return Color.Lerp(a, b, k / 2f);
            if (k < 4) return Color.Lerp(b, c, (k - 2) / 2f);
            return Color.Lerp(c, d, Mathf.Clamp01((k - 4) / 2f));
        }

        void Clear()
        {
            foreach (var b in _tower) Destroy(b.Go);
            foreach (var b in _debris) Destroy(b.Go);
            foreach (var c in _clouds) Destroy(c);
            if (_moving != null) Destroy(_moving.Go);
            _tower.Clear(); _debris.Clear(); _clouds.Clear(); _moving = null;
        }

        void BuildBase()
        {
            var b = MakeBlock("Base");
            b.Tr.localScale = new Vector3(StartSize, FloorH * 8, StartSize);
            b.Tr.localPosition = new Vector3(0, -FloorH * 4, 0);
            Paint(b.R, new Color(0.3f, 0.36f, 0.45f));
            _tower.Add(b);
            for (int layer = 1; layer <= 8; layer++) BuildCloudLayer(layer);
        }

        void BuildCloudLayer(int layer)
        {
            float y = layer * CloudEvery * FloorH - FloorH * 0.5f;
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.PI * 2f + layer * 0.7f;
                // keep the camera's side clear so clouds never hide the tower
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, -45f)) < 75f) continue;
                float r = 6f + (float)_rng.NextDouble() * 4f;
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(_root, false);
                go.transform.localPosition = new Vector3(Mathf.Cos(a) * r, y + (float)_rng.NextDouble() * 0.4f, Mathf.Sin(a) * r);
                float s = 1.8f + (float)_rng.NextDouble() * 1.6f;
                go.transform.localScale = new Vector3(s * 1.6f, s * 0.35f, s);
                var rr = go.GetComponent<Renderer>();
                if (_mat != null) rr.sharedMaterial = _mat;
                rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Paint(rr, layer >= 5 ? new Color(0.75f, 0.75f, 0.9f) : Color.white);
                _clouds.Add(go);
            }
        }

        float TopY => _floors * FloorH;

        void NextMover()
        {
            _axisX = !_axisX;
            _moving ??= MakeBlock("Moving");
            _moving.Tr.localScale = new Vector3(_topSize.x, FloorH, _topSize.y);
            Paint(_moving.R, FloorColor(_floors + 1));
            _slide = -1f; // start from the far side
            _speed = Mathf.Min(0.9f + _floors * 0.025f, 1.8f); // swings per second grow with height
            _botErr = (float)(NormalSample() * _botSigma);
            _prevDiff = float.NaN;
            PlaceMover();
        }

        double NormalSample()
        {
            double u1 = 1.0 - _rng.NextDouble(), u2 = _rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        }

        float MoverOffset => Mathf.Sin(_slide * Mathf.PI * 0.5f) * Swing; // eases at the ends

        void PlaceMover()
        {
            var c = _topCenter;
            float off = MoverOffset;
            var p = _axisX ? new Vector3(c.x + off, TopY + FloorH * 0.5f, c.y) : new Vector3(c.x, TopY + FloorH * 0.5f, c.y + off);
            _moving.Tr.localPosition = p;
        }

        // ------------------------------------------------------------ phases

        void ToTitle()
        {
            Clear();
            Phase = Phase.Title;
            _phaseTime = 0;
            _floors = 0; _topCenter = Vector2.zero; _topSize = new Vector2(StartSize, StartSize);
            BuildBase();
            _camY = 3f; _camDist = 11f;
        }

        void StartRound()
        {
            Clear();
            Phase = Phase.Playing;
            _phaseTime = 0;
            _round++;
            _timeLeft = StartTime;
            _floors = 0; _perfects = 0; _streak = 0; _score = 0; _cloudsPassed = 0; _missed = false;
            _topCenter = Vector2.zero; _topSize = new Vector2(StartSize, StartSize);
            _axisX = false;
            _saved = false; _initialSlot = 0; _initials[0] = _initials[1] = _initials[2] = 'A';
            _banner = null;
            BuildBase();
            NextMover();
        }

        void EndRound(bool missed)
        {
            _missed = missed;
            Phase = Phase.End;
            _phaseTime = 0;
            _score = _floors * 10 + _perfects * 5 + _cloudsPassed * CloudBonus;
            _lastRank = _board.RankFor(_score);
            Sfx.Play(Sfx.Lose, 0.8f);
            if (_auto)
                Debug.Log($"[ROUND] {_round} sigma={_botSigma} missed={missed} floors={_floors} perfects={_perfects} clouds={_cloudsPassed} " +
                          $"t={_phaseTimeTotal:F1} score={_score} objs={FindObjectsByType<Transform>(FindObjectsSortMode.None).Length} mem={GC.GetTotalMemory(false) / 1024}KB");
        }

        float _phaseTimeTotal;

        void SaveScore(string name)
        {
            if (_saved) return;
            _saved = true;
            _last = new ScoreEntry { name = name, score = _score, kills = _floors, held = _cloudsPassed > 0, day = Leaderboard.Today, time = DateTime.Now.ToString("HH:mm:ss") };
            _lastRank = _board.Add(_last);
            _phaseTime = 0;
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
            CameraAndSky();

            if (_shotPath != null && !_shotDone &&
                (_shotAt >= 0 ? Phase == Phase.Playing && _phaseTimeTotal >= _shotAt : Phase == Phase.End && _phaseTime > 0.8f))
            {
                _shotDone = true;
                ScreenCapture.CaptureScreenshot(_shotPath);
                Debug.Log("[SHOT] " + _shotPath);
            }
        }

        bool Pressed() => Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space);

        void Step()
        {
            _phaseTime += _dt;
            StepDebris(_dt);
            switch (Phase)
            {
                case Phase.Title:
                    if (_auto ? _phaseTime > 0.5f : _phaseTime > 0.4f && Pressed()) { _phaseTimeTotal = 0; StartRound(); }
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
            if (_bannerT > 0) _bannerT -= _dt;
            if (_timeLeft <= 0) { _timeLeft = 0; EndRound(false); return; }

            _slide += _dt * _speed;
            if (_slide > 1f) { _slide = 1f; _speed = -_speed; }
            if (_slide < -1f) { _slide = -1f; _speed = -_speed; }
            PlaceMover();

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

        void Drop()
        {
            float off = MoverOffset;
            float size = _axisX ? _topSize.x : _topSize.y;
            float overlap = size - Mathf.Abs(off);
            if (overlap <= 0.02f)
            {
                // complete miss: the floor tumbles away
                var miss = _moving; _moving = null;
                Fling(miss, new Vector3(_axisX ? Mathf.Sign(off) * 2f : 0, 0, _axisX ? 0 : Mathf.Sign(off) * 2f));
                _shake = 0.35f;
                EndRound(true);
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
                    Banner("PERFECT x" + _streak + "  - floor grows!", new Color(1f, 0.85f, 0.3f));
                }
                else Banner(_streak > 1 ? "PERFECT x" + _streak : "PERFECT", Color.white);
                Sfx.Play(Sfx.Fix, 0.8f);
            }
            else
            {
                _streak = 0;
                // keep the overlapping part, cut the overhang into a falling piece
                float sign = Mathf.Sign(off);
                float cut = Mathf.Abs(off);
                var piece = MakeBlock("Cut");
                Paint(piece.R, FloorColor(_floors + 1));
                if (_axisX)
                {
                    c.x += off * 0.5f; s.x = overlap;
                    piece.Tr.localScale = new Vector3(cut, FloorH, s.y);
                    piece.Tr.localPosition = new Vector3(c.x + sign * (overlap + cut) * 0.5f, TopY + FloorH * 0.5f, c.y);
                }
                else
                {
                    c.y += off * 0.5f; s.y = overlap;
                    piece.Tr.localScale = new Vector3(s.x, FloorH, cut);
                    piece.Tr.localPosition = new Vector3(c.x, TopY + FloorH * 0.5f, c.y + sign * (overlap + cut) * 0.5f);
                }
                Fling(piece, _axisX ? new Vector3(sign * 1.5f, 0, 0) : new Vector3(0, 0, sign * 1.5f));
                Sfx.Play(Sfx.Hit, 0.7f);
            }

            _topCenter = c; _topSize = s;
            placed.Tr.localScale = new Vector3(s.x, FloorH, s.y);
            placed.Tr.localPosition = new Vector3(c.x, TopY + FloorH * 0.5f, c.y);
            placed.Go.name = "Floor" + (_floors + 1);
            _tower.Add(placed);
            _floors++;

            if (_floors % CloudEvery == 0)
            {
                _cloudsPassed++;
                Banner($"CLOUD LAYER {_cloudsPassed}!  +{CloudBonus}", new Color(0.6f, 0.95f, 1f));
                Sfx.Play(Sfx.Win, 0.7f);
            }
            NextMover();
        }

        void Banner(string text, Color c) { _banner = text; _bannerT = 1.1f; _bannerC = c; }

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
                if (d.Life <= 0) { Destroy(d.Go); _debris.RemoveAt(i); }
            }
        }

        void StepEnd()
        {
            if (_auto)
            {
                if (_phaseTime > (_shotPath != null ? 2f : 0.5f))
                {
                    if (!_saved) SaveScore("BOT");
                    if (_round >= _autoRounds) { Debug.Log("[AUTO] done"); Application.Quit(); return; }
                    ToTitle();
                }
                return;
            }
            if (!_saved)
            {
                foreach (char ch in Input.inputString)
                {
                    char c = char.ToUpperInvariant(ch);
                    if (c >= 'A' && c <= 'Z' && _initialSlot < 3) _initials[_initialSlot++] = c;
                    else if (ch == '\b' && _initialSlot > 0) _initialSlot--;
                    else if (ch == '\n' || ch == '\r') SaveScore(new string(_initials));
                }
                if (_phaseTime > 30f) SaveScore(new string(_initials));
            }
            else if (_phaseTime > 7f || (_phaseTime > 1.5f && Input.GetMouseButtonDown(0) && !_overButton)) ToTitle();
        }

        // ------------------------------------------------------------ camera

        void CameraAndSky()
        {
            float dt = Time.deltaTime;
            float targetY, dist;
            if (Phase == Phase.End && _phaseTime > 0.6f)
            {
                // pull back to show the whole tower
                targetY = TopY * 0.5f + 1f;
                dist = Mathf.Max(11f, TopY * 1.25f + 6f);
            }
            else { targetY = TopY + 1.2f; dist = 11f; }
            _camY = Mathf.Lerp(_camY, targetY, 1f - Mathf.Exp(-dt * 4f));
            _camDist = Mathf.Lerp(_camDist, dist, 1f - Mathf.Exp(-dt * 2.5f));
            var dir = new Vector3(1f, 0.75f, -1f).normalized;
            var look = new Vector3(0, _camY, 0);
            var pos = look + dir * _camDist;
            _shake -= dt;
            if (_shake > 0) pos += UnityEngine.Random.insideUnitSphere * 0.2f;
            _cam.transform.position = pos;
            _cam.transform.LookAt(look);
            _cam.backgroundColor = SkyColor(_floors);
        }

        // ------------------------------------------------------------ UI

        void Styles()
        {
            int h = Screen.height;
            if (_big != null && _big.fontSize == Mathf.RoundToInt(h * 0.06f)) return;
            _huge = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.11f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.06f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _mid = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.035f), alignment = TextAnchor.MiddleCenter };
            _small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.026f), alignment = TextAnchor.MiddleLeft };
            _center = new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter };
        }

        void Shadow(Rect r, string text, GUIStyle st, Color c)
        {
            st.normal.textColor = new Color(0, 0, 0, 0.55f);
            GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), text, st);
            st.normal.textColor = c;
            GUI.Label(r, text, st);
        }

        void Dim(float a)
        {
            var old = GUI.color;
            GUI.color = new Color(0, 0, 0, a);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        static string Zone(int floors)
        {
            int k = floors / CloudEvery;
            string[] z = { "Rooftops", "Low clouds", "High clouds", "Jet stream", "Stratosphere", "Edge of space", "Orbit", "Beyond", "Beyond" };
            return z[Mathf.Min(k, z.Length - 1)];
        }

        void OnGUI()
        {
            Styles();
            float W = Screen.width, H = Screen.height;
            _overButton = false;
            if (Phase == Phase.Title)
            {
                Dim(0.25f);
                Shadow(new Rect(0, H * 0.06f, W, H * 0.14f), "SKYLINE", _huge, Color.white);
                Shadow(new Rect(0, H * 0.19f, W, H * 0.06f), "60 seconds. How high can you build?", _mid, Color.white);
                float blink = Mathf.Repeat(Time.time, 1.1f) < 0.75f ? 1f : 0.25f;
                Shadow(new Rect(0, H * 0.27f, W, H * 0.08f), "CLICK TO START", _big, new Color(1, 1, 1, blink));
                float x = W * 0.08f, y = H * 0.42f, lh = H * 0.045f;
                Shadow(new Rect(x, y, W * 0.4f, lh), "HOW TO PLAY", _small, new Color(1f, 0.9f, 0.4f));
                string[] how = { "CLICK / SPACE - drop the floor", "Overhang is cut off", "Perfect drops keep the size", "3 perfect in a row: floor grows", "Break through clouds for bonus", "Miss completely and it is over" };
                for (int i = 0; i < how.Length; i++) Shadow(new Rect(x, y + lh * (i + 1), W * 0.42f, lh), how[i], _small, Color.white);
                float bx = W * 0.58f;
                Shadow(new Rect(bx, y, W * 0.4f, lh), "TODAY'S TOP 10", _small, new Color(1f, 0.9f, 0.4f));
                var top = _board.Top(Leaderboard.Today, 10);
                if (top.Count == 0) Shadow(new Rect(bx, y + lh, W * 0.4f, lh), "No towers yet - be the first!", _small, Color.white);
                for (int i = 0; i < top.Count; i++)
                    Shadow(new Rect(bx, y + lh * (i + 1), W * 0.4f, lh), $"{i + 1,2}.  {top[i].name}   {top[i].kills * (int)MetersPerFloor,4} m   {top[i].score,5}", _small, Color.white);
            }
            else if (Phase == Phase.Playing)
            {
                Shadow(new Rect(0, H * 0.01f, W, H * 0.08f), _timeLeft.ToString("0.0"), _big, _timeLeft < 8f ? new Color(1f, 0.4f, 0.4f) : Color.white);
                Shadow(new Rect(W * 0.03f, H * 0.02f, W * 0.4f, H * 0.06f), $"{_floors * MetersPerFloor:0} m", _big, Color.white);
                Shadow(new Rect(W * 0.03f, H * 0.09f, W * 0.4f, H * 0.04f), Zone(_floors), _small, Color.white);
                float toCloud = (CloudEvery - _floors % CloudEvery);
                Shadow(new Rect(W * 0.03f, H * 0.13f, W * 0.4f, H * 0.04f), $"next cloud layer in {toCloud:0} floors", _small, new Color(1, 1, 1, 0.75f));
                if (_banner != null && _bannerT > 0) Shadow(new Rect(0, H * 0.18f, W, H * 0.08f), _banner, _big, _bannerC);
                if (_phaseTime < 3f) Shadow(new Rect(0, H * 0.85f, W, H * 0.06f), "Click to drop the floor!", _mid, Color.white);
            }
            else EndGui(W, H);
        }

        void EndGui(float W, float H)
        {
            Dim(0.35f);
            Shadow(new Rect(0, H * 0.04f, W, H * 0.12f), $"{_floors * MetersPerFloor:0} m", _huge, Color.white);
            Shadow(new Rect(0, H * 0.16f, W, H * 0.05f), $"{Zone(_floors)}  -  {_floors} floors, {_perfects} perfect", _mid, Color.white);
            Shadow(new Rect(0, H * 0.22f, W, H * 0.05f), (_missed ? "The floor slipped off!" : "Time's up!") + $"   score {_score}   #{_lastRank} today", _mid, new Color(1f, 0.9f, 0.4f));
            if (!_saved)
            {
                float bw = H * 0.1f, gap = H * 0.03f, x0 = W / 2 - (bw * 3 + gap * 2) / 2, y = H * 0.36f;
                Shadow(new Rect(0, H * 0.29f, W, H * 0.05f), "ENTER YOUR INITIALS", _mid, Color.white);
                var btn = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(H * 0.05f), fontStyle = FontStyle.Bold };
                for (int i = 0; i < 3; i++)
                {
                    float x = x0 + i * (bw + gap);
                    if (Btn(new Rect(x, y, bw, bw * 0.6f), "+", btn)) { _initials[i] = Next(_initials[i], 1); _initialSlot = i + 1; }
                    Shadow(new Rect(x, y + bw * 0.6f, bw, bw), _initials[i].ToString(), _big, i == Mathf.Min(_initialSlot, 2) ? new Color(1f, 0.9f, 0.4f) : Color.white);
                    if (Btn(new Rect(x, y + bw * 1.6f, bw, bw * 0.6f), "-", btn)) { _initials[i] = Next(_initials[i], -1); _initialSlot = i + 1; }
                }
                if (Btn(new Rect(W / 2 - H * 0.15f, y + bw * 2.4f, H * 0.3f, H * 0.08f), "SAVE", btn)) SaveScore(new string(_initials));
                Shadow(new Rect(0, H * 0.94f, W, H * 0.05f), "(or type 3 letters + Enter)", _center, new Color(1, 1, 1, 0.7f));
            }
            else
            {
                Shadow(new Rect(0, H * 0.30f, W, H * 0.05f), "TODAY'S TOP 10", _mid, new Color(1f, 0.9f, 0.4f));
                var top = _board.Top(Leaderboard.Today, 10);
                float lh = H * 0.045f;
                for (int i = 0; i < top.Count; i++)
                {
                    bool me = top[i].time == _last.time && top[i].name == _last.name && top[i].score == _last.score;
                    Shadow(new Rect(0, H * 0.36f + lh * i, W, lh), $"{i + 1,2}.  {top[i].name}   {top[i].kills * (int)MetersPerFloor,4} m   {top[i].score,5}", _center, me ? new Color(1f, 0.9f, 0.4f) : Color.white);
                }
                Shadow(new Rect(0, H * 0.95f, W, H * 0.04f), "click to continue", _center, new Color(1, 1, 1, 0.7f));
            }
        }

        bool Btn(Rect r, string label, GUIStyle st)
        {
            if (r.Contains(Event.current.mousePosition)) _overButton = true;
            return GUI.Button(r, label, st);
        }

        static char Next(char c, int d) => (char)('A' + (c - 'A' + d + 26) % 26);
    }
}
