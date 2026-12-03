using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace NinthCloud
{
    /// One placed floor: centre and size on the ground plane, and whether the drop was perfect.
    struct FloorRec
    {
        public float cx, cz, sx, sz;
        public bool perfect;
    }

    /// Compact text form of a tower, stored in the leaderboard so the skyline can be rebuilt.
    static class TowerCode
    {
        public static string Encode(List<FloorRec> floors)
        {
            var sb = new StringBuilder();
            foreach (var f in floors)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(I(f.cx)).Append(',').Append(I(f.cz)).Append(',').Append(I(f.sx)).Append(',').Append(I(f.sz)).Append(',').Append(f.perfect ? '1' : '0');
            }
            return sb.ToString();
        }

        static string I(float v) => Mathf.RoundToInt(v * 100f).ToString(CultureInfo.InvariantCulture);

        public static List<FloorRec> Decode(string s)
        {
            var list = new List<FloorRec>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (var part in s.Split(';'))
            {
                var p = part.Split(',');
                if (p.Length < 5) continue;
                if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cx)) continue;
                if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cz)) continue;
                if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int sx)) continue;
                if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int sz)) continue;
                list.Add(new FloorRec { cx = cx / 100f, cz = cz / 100f, sx = Mathf.Max(0.05f, sx / 100f), sz = Mathf.Max(0.05f, sz / 100f), perfect = p[4] == "1" });
            }
            return list;
        }
    }

    /// Procedural art kit: facade textures, materials and box meshes for the skyscraper,
    /// the low-rise city, clouds and the sky. Nothing is loaded from image files.
    class Kit
    {
        public const float FloorH = 0.5f;   // world units per floor
        public const float Bay = 2f;        // world units per facade texture repeat (4 window bays)
        public const float PodiumH = 4f;    // ground is at y = -PodiumH

        public Material Stone, Glass, Bronze, Lobby, Roof, Trim, Cloud, CloudGold, Ground, Sky;
        public Texture2D SkyTex;
        public const int SkyW = 512, SkyH = 1152;
        public const float SkyWindow = 0.25f; // fraction of the sky texture visible at once
        Mesh _sphere;
        readonly List<Mesh> _meshes = new List<Mesh>();
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();

        public static readonly Color GoldC = new Color(1f, 0.79f, 0.36f);

        public Kit(Material lit, Material skyMat)
        {
            var shader = lit != null ? lit.shader : Shader.Find("Standard");
            Material M(Texture2D tex, Color c, float gloss)
            {
                var m = lit != null ? new Material(lit) : new Material(shader);
                m.mainTexture = tex;
                m.color = c;
                m.SetFloat("_Glossiness", gloss);
                m.enableInstancing = false;
                return m;
            }
            Stone = M(Facade(FacadeKind.Stone, 11), Color.white, 0.1f);
            Glass = M(Facade(FacadeKind.Glass, 23), Color.white, 0.55f);
            Bronze = M(Facade(FacadeKind.Bronze, 37), Color.white, 0.5f);
            Lobby = M(Facade(FacadeKind.Lobby, 41), Color.white, 0.4f);
            Roof = M(null, new Color(0.30f, 0.31f, 0.35f), 0.1f);
            Trim = M(null, GoldC, 0.55f);
            Cloud = M(null, new Color(0.97f, 0.98f, 1f), 0f);
            CloudGold = M(null, new Color(1f, 0.86f, 0.58f), 0f);
            Ground = M(null, new Color(0.035f, 0.042f, 0.065f), 0.0f);
            SkyTex = MakeSky();
            Sky = skyMat != null ? new Material(skyMat) : new Material(Shader.Find("Unlit/Texture"));
            Sky.mainTexture = SkyTex;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
        }

        public Material FacadeFor(int floor, int every)
        {
            int layer = (floor - 1) / Mathf.Max(1, every);
            return layer < 3 ? Stone : layer < 6 ? Glass : Bronze;
        }

        // ---------------------------------------------------------------- textures

        enum FacadeKind { Stone, Glass, Bronze, Lobby }

        /// One floor tall, four window bays wide. Lit windows are random per texture;
        /// each floor shifts the texture sideways so the pattern does not repeat visibly.
        static Texture2D Facade(FacadeKind kind, int seed)
        {
            const int W = 256, H = 64, bays = 8; // 8 bays across two repeats of Bay => window ~0.25 u wide... drawn at 2x for crisp mips
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var r = new System.Random(seed);
            var px = new Color[W * H];
            int bw = W / bays;
            Color frame, glassLo, glassHi, lit, sill;
            int wx0, wx1, wy0, wy1;
            float litChance;
            switch (kind)
            {
                case FacadeKind.Stone:
                    frame = new Color(0.84f, 0.78f, 0.67f); sill = new Color(0.66f, 0.60f, 0.51f);
                    glassLo = new Color(0.13f, 0.17f, 0.25f); glassHi = new Color(0.22f, 0.29f, 0.40f); lit = new Color(1f, 0.84f, 0.52f);
                    wx0 = 7; wx1 = bw - 7; wy0 = 14; wy1 = H - 10; litChance = 0.35f; break;
                case FacadeKind.Glass:
                    frame = new Color(0.58f, 0.64f, 0.72f); sill = new Color(0.10f, 0.13f, 0.19f);
                    glassLo = new Color(0.09f, 0.17f, 0.28f); glassHi = new Color(0.24f, 0.38f, 0.52f); lit = new Color(0.96f, 0.90f, 0.72f);
                    wx0 = 2; wx1 = bw - 2; wy0 = 8; wy1 = H - 2; litChance = 0.22f; break;
                case FacadeKind.Bronze:
                    frame = new Color(0.86f, 0.67f, 0.30f); sill = new Color(0.30f, 0.22f, 0.10f);
                    glassLo = new Color(0.16f, 0.12f, 0.08f); glassHi = new Color(0.36f, 0.27f, 0.15f); lit = new Color(1f, 0.86f, 0.50f);
                    wx0 = 3; wx1 = bw - 3; wy0 = 9; wy1 = H - 3; litChance = 0.28f; break;
                default: // Lobby: tall, mostly lit glass
                    frame = new Color(0.30f, 0.23f, 0.13f); sill = new Color(0.22f, 0.17f, 0.10f);
                    glassLo = new Color(0.95f, 0.78f, 0.48f); glassHi = new Color(1f, 0.90f, 0.66f); lit = new Color(1f, 0.93f, 0.75f);
                    wx0 = 3; wx1 = bw - 3; wy0 = 4; wy1 = H - 4; litChance = 0.5f; break;
            }
            for (int b = 0; b < bays; b++)
            {
                bool on = r.NextDouble() < litChance;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < bw; x++)
                    {
                        Color c;
                        if (x >= wx0 && x < wx1 && y >= wy0 && y < wy1)
                        {
                            float k = (y - wy0) / (float)(wy1 - wy0);
                            c = on ? Color.Lerp(lit, lit * 0.85f, k) : Color.Lerp(glassLo, glassHi, k * 0.8f + 0.2f * (x - wx0) / (float)(wx1 - wx0));
                            if (kind == FacadeKind.Glass || kind == FacadeKind.Bronze)
                                if ((x - wx0) == (wx1 - wx0) / 2) c = Color.Lerp(c, frame, 0.6f); // mullion
                        }
                        else if (y < 4) c = sill;
                        else c = frame;
                        c.a = 1f;
                        px[y * W + b * bw + x] = c;
                    }
            }
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }

        /// Altitude sky: day at the bottom, golden hour, dusk, then night with stars at the top.
        static Texture2D MakeSky()
        {
            var t = new Texture2D(SkyW, SkyH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var keys = new[]
            {
                (0.00f, new Color(0.74f, 0.86f, 0.98f)),
                (0.20f, new Color(0.40f, 0.62f, 0.94f)),
                (0.36f, new Color(0.96f, 0.72f, 0.50f)),
                (0.46f, new Color(0.60f, 0.40f, 0.58f)),
                (0.60f, new Color(0.20f, 0.16f, 0.38f)),
                (0.76f, new Color(0.06f, 0.07f, 0.19f)),
                (1.00f, new Color(0.01f, 0.01f, 0.04f)),
            };
            var px = new Color[SkyW * SkyH];
            for (int y = 0; y < SkyH; y++)
            {
                float k = y / (SkyH - 1f);
                Color c = keys[keys.Length - 1].Item2;
                for (int i = 0; i < keys.Length - 1; i++)
                    if (k <= keys[i + 1].Item1) { c = Color.Lerp(keys[i].Item2, keys[i + 1].Item2, Mathf.SmoothStep(0, 1, (k - keys[i].Item1) / (keys[i + 1].Item1 - keys[i].Item1))); break; }
                for (int x = 0; x < SkyW; x++) px[y * SkyW + x] = c;
            }
            var r = new System.Random(5);
            for (int i = 0; i < 1400; i++)
            {
                float k = (float)System.Math.Sqrt(r.NextDouble());
                if (k < 0.5f) continue;
                int y = (int)(k * (SkyH - 2)), x = r.Next(SkyW);
                float a = Mathf.Clamp01((k - 0.5f) * 2.4f) * (0.4f + 0.6f * (float)r.NextDouble());
                px[y * SkyW + x] = Color.Lerp(px[y * SkyW + x], new Color(0.95f, 0.97f, 1f), a);
            }
            t.SetPixels(px);
            t.Apply(false);
            return t;
        }

        // ---------------------------------------------------------------- meshes

        static readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
        static readonly List<Vector2> UV = new List<Vector2>();
        static readonly List<int> T0 = new List<int>(), T1 = new List<int>();

        static void Quad(List<int> tris, Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, Vector3 n, float u0, float u1, float v0, float v1)
        {
            int i = V.Count;
            V.Add(bl); V.Add(br); V.Add(tr); V.Add(tl);
            N.Add(n); N.Add(n); N.Add(n); N.Add(n);
            UV.Add(new Vector2(u0, v0)); UV.Add(new Vector2(u1, v0)); UV.Add(new Vector2(u1, v1)); UV.Add(new Vector2(u0, v1));
            tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
        }

        /// Box around the local origin. Side UVs are anchored to the box's position `c`
        /// (in its parent's space), so cut floors keep their windows lined up with the floor below.
        public Mesh BoxMesh(Vector3 c, Vector3 s, float uOff)
        {
            V.Clear(); N.Clear(); UV.Clear(); T0.Clear(); T1.Clear();
            float hx = s.x / 2, hy = s.y / 2, hz = s.z / 2;
            float vb = (c.y - hy) / FloorH, vt = (c.y + hy) / FloorH;
            Quad(T0, new Vector3(-hx, -hy, -hz), new Vector3(hx, -hy, -hz), new Vector3(hx, hy, -hz), new Vector3(-hx, hy, -hz), Vector3.back, (c.x - hx) / Bay + uOff, (c.x + hx) / Bay + uOff, vb, vt);
            Quad(T0, new Vector3(hx, -hy, -hz), new Vector3(hx, -hy, hz), new Vector3(hx, hy, hz), new Vector3(hx, hy, -hz), Vector3.right, (c.z - hz) / Bay + uOff, (c.z + hz) / Bay + uOff, vb, vt);
            Quad(T0, new Vector3(hx, -hy, hz), new Vector3(-hx, -hy, hz), new Vector3(-hx, hy, hz), new Vector3(hx, hy, hz), Vector3.forward, (-c.x - hx) / Bay + uOff, (-c.x + hx) / Bay + uOff, vb, vt);
            Quad(T0, new Vector3(-hx, -hy, hz), new Vector3(-hx, -hy, -hz), new Vector3(-hx, hy, -hz), new Vector3(-hx, hy, hz), Vector3.left, (-c.z - hz) / Bay + uOff, (-c.z + hz) / Bay + uOff, vb, vt);
            Quad(T1, new Vector3(-hx, hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz), Vector3.up, 0, 0.01f, 0, 0.01f);
            Quad(T1, new Vector3(hx, -hy, -hz), new Vector3(-hx, -hy, -hz), new Vector3(-hx, -hy, hz), new Vector3(hx, -hy, hz), Vector3.down, 0, 0.01f, 0, 0.01f);
            var m = new Mesh { name = "box" };
            m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV);
            m.subMeshCount = 2;
            m.SetTriangles(T0, 0); m.SetTriangles(T1, 1);
            m.RecalculateBounds();
            _meshes.Add(m);
            return m;
        }

        /// A box object under `parent` at local position `c`. Returns the renderer; the mesh is tracked for cleanup.
        public MeshRenderer Box(Transform parent, Vector3 c, Vector3 s, Material side, Material top, float uOff = 0f, string name = "box")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = c;
            go.AddComponent<MeshFilter>().sharedMesh = BoxMesh(c, s, uOff);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { side, top ?? side };
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mr;
        }

        public void Rebox(MeshRenderer mr, Vector3 c, Vector3 s, float uOff)
        {
            var mf = mr.GetComponent<MeshFilter>();
            FreeMesh(mf.sharedMesh);
            mf.sharedMesh = BoxMesh(c, s, uOff);
            mr.transform.localPosition = c;
        }

        public void Tint(Renderer r, Color c)
        {
            _mpb.Clear();
            _mpb.SetColor("_Color", c);
            r.SetPropertyBlock(_mpb);
        }

        public void FreeMesh(Mesh m)
        {
            if (m == null || m == _sphere) return;
            _meshes.Remove(m);
            Object.Destroy(m);
        }

        /// Destroys every generated mesh (call after destroying the objects that used them).
        public void FreeAll()
        {
            foreach (var m in _meshes) if (m != null) Object.Destroy(m);
            _meshes.Clear();
        }

        public int MeshCount => _meshes.Count;

        public MeshRenderer Puff(Transform parent, Vector3 p, Vector3 s, Material mat)
        {
            var go = new GameObject("puff");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = p;
            go.transform.localScale = s;
            go.AddComponent<MeshFilter>().sharedMesh = _sphere;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        /// One cloud: a few overlapping flattened spheres.
        public void CloudAt(Transform parent, Vector3 p, float s, Material mat, System.Random r)
        {
            int n = 3 + r.Next(3);
            for (int i = 0; i < n; i++)
            {
                float ox = (i - (n - 1) / 2f) * s * 0.55f + (float)(r.NextDouble() - 0.5) * s * 0.2f;
                float oz = (float)(r.NextDouble() - 0.5) * s * 0.5f;
                float k = 1f - Mathf.Abs(i - (n - 1) / 2f) / n;
                float sz = s * (0.55f + 0.45f * k);
                Puff(parent, p + new Vector3(ox, (k - 0.5f) * s * 0.18f, oz), new Vector3(sz * 1.25f, sz * 0.48f, sz), mat);
            }
        }

        // ---------------------------------------------------------------- building parts

        /// Three-step podium with a lit lobby, gold bands and a front canopy; top surface at y = 0.
        public void Podium(Transform parent, Vector3 at, float topSize)
        {
            float g = -PodiumH;
            Box(parent, at + new Vector3(0, g + 0.8f, 0), new Vector3(topSize + 2.4f, 1.6f, topSize + 2.4f), Lobby, Roof, 0.37f, "lobby");
            Box(parent, at + new Vector3(0, g + 1.63f, 0), new Vector3(topSize + 2.55f, 0.06f, topSize + 2.55f), Trim, Trim, 0, "band");
            Box(parent, at + new Vector3(0, g + 2.25f, 0), new Vector3(topSize + 1.3f, 1.3f, topSize + 1.3f), Stone, Roof, 0.11f, "podium2");
            Box(parent, at + new Vector3(0, g + 2.93f, 0), new Vector3(topSize + 1.42f, 0.06f, topSize + 1.42f), Trim, Trim, 0, "band");
            Box(parent, at + new Vector3(0, g + 3.48f, 0), new Vector3(topSize, 1.04f, topSize), Stone, Roof, 0.53f, "podium3");
            // canopy over the entrance, on the side facing the camera
            Box(parent, at + new Vector3(0.6f, g + 1.1f, -(topSize + 2.4f) / 2f - 0.35f), new Vector3(1.6f, 0.07f, 0.7f), Trim, Trim, 0, "canopy");
        }

        /// A thin gold band (cornice) on top of a floor.
        public void Cornice(Transform parent, FloorRec f, float topY)
        {
            Box(parent, new Vector3(f.cx, topY + 0.035f, f.cz), new Vector3(f.sx + 0.16f, 0.07f, f.sz + 0.16f), Trim, Trim, 0, "cornice");
        }

        /// Crown for a finished tower. Higher towers get a stepped crown, then a spire; the summit gets a beacon.
        /// Returns the crown root (local origin = top surface centre) and its height.
        public Transform Crown(Transform parent, Vector3 top, Vector2 size, int clouds, bool summit, out float height)
        {
            var root = new GameObject("crown").transform;
            root.SetParent(parent, false);
            root.localPosition = top;
            float s = Mathf.Max(0.2f, Mathf.Min(size.x, size.y));
            float y = 0;
            Box(root, new Vector3(0, 0.04f, 0), new Vector3(size.x + 0.1f, 0.08f, size.y + 0.1f), Trim, Trim, 0, "cap");
            y = 0.08f;
            if (clouds < 3)
            {
                Box(root, new Vector3(0, y + 0.18f, 0), new Vector3(s * 0.45f, 0.36f, s * 0.45f), Roof, Roof, 0, "plant");
                y += 0.36f;
            }
            else
            {
                int steps = clouds >= 6 ? 3 : 2;
                var mat = clouds >= 6 ? Bronze : Glass;
                for (int i = 0; i < steps; i++)
                {
                    float w = s * (0.78f - i * 0.2f), h = 0.55f;
                    Box(root, new Vector3(0, y + h / 2f, 0), new Vector3(w, h, w), mat, Roof, 0.2f * i, "step");
                    y += h;
                    Box(root, new Vector3(0, y + 0.03f, 0), new Vector3(w + 0.1f, 0.06f, w + 0.1f), Trim, Trim, 0, "band");
                    y += 0.06f;
                }
            }
            if (clouds >= 6 || summit)
            {
                float len = summit ? 4.5f : 2.2f;
                Box(root, new Vector3(0, y + len / 2f, 0), new Vector3(0.1f, len, 0.1f), Trim, Trim, 0, "spire");
                y += len;
                if (summit) { Puff(root, new Vector3(0, y, 0), Vector3.one * 0.38f, Trim); y += 0.2f; }
            }
            height = y;
            return root;
        }

        /// Rebuilds a stored tower (podium, floors, cornices, crown) under `parent` at `at`. Returns its total height above y = 0.
        public float BuildTower(Transform parent, Vector3 at, List<FloorRec> floors, int every, int clouds, bool summit)
        {
            Podium(parent, at, 3f);
            for (int i = 0; i < floors.Count; i++)
            {
                var f = floors[i];
                float cy = i * FloorH + FloorH / 2f;
                var mr = Box(parent, at + new Vector3(f.cx, cy, f.cz), new Vector3(f.sx, FloorH, f.sz), FacadeFor(i + 1, every), Roof, i * 0.37f, "floor");
                if (!f.perfect) Tint(mr, new Color(0.8f, 0.8f, 0.84f));
                if ((i + 1) % every == 0) Cornice(parent, new FloorRec { cx = at.x + f.cx, cz = at.z + f.cz, sx = f.sx, sz = f.sz }, (i + 1) * FloorH);
            }
            var last = floors.Count > 0 ? floors[floors.Count - 1] : new FloorRec { sx = 3f, sz = 3f };
            Crown(parent, at + new Vector3(last.cx, floors.Count * FloorH, last.cz), new Vector2(last.sx, last.sz), clouds, summit, out float h);
            return floors.Count * FloorH + h;
        }
    }
}
