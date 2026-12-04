using System;
using System.Collections.Generic;
using DiceMania.ECS;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace DiceMania.Presentation
{
    // ------------------------------------------------------------------ the campus file (Resources/Campus/Campus.json)

    [Serializable] public class CampusFile
    {
        public string credit;
        public CampusPlot plot;
        public float[] ink;
        public float[] grass;
        public CampusGround[] ground;
        public CampusLine[] lines;
        public CampusBuilding[] buildings;
        public float[] trees;            // x, z, size triples
        public CampusLandmark[] landmarks;
        public float[] wall;             // arena wall pieces: x0, z0, x1, z1 (broken where a pond or building is)
        public CampusSdf sdf;
    }
    [Serializable] public class CampusPlot { public float lon, lat, metersPerUnit, arenaHalf, renderHalf; }
    [Serializable] public class CampusGround { public string layer; public float[] color; public int pattern; public float y; public float[] verts; public int[] idx; }
    [Serializable] public class CampusLine { public float w; public float[] p; }
    [Serializable] public class CampusRing { public float[] p; }
    [Serializable] public class CampusBuilding
    {
        public string name; public float h; public float levels; public float[] wall, roof; public CampusRing[] rings;
        public float[] verts; public int[] idx; public int stands;
    }
    [Serializable] public class CampusLandmark { public string kind, name; public float x, z; }
    [Serializable] public class CampusSdf { public float res, half, scale; public int n; public string walk, shot; }

    /// <summary>
    /// Builds the Rajshahi University central campus arena in the hand-drawn style from <c>Resources/Campus/Campus.json</c>
    /// (made from OpenStreetMap data by <c>Tools/Campus/build_campus.py</c>; map data (c) OpenStreetMap contributors, ODbL):
    /// painted ground, ink outlines, buildings with windows, trees, the landmarks and a low brick wall, plus the obstacle
    /// grids the <see cref="ObstacleSystem"/> uses.
    /// </summary>
    public static class CampusView
    {
        public const string Credit = "Map data © OpenStreetMap contributors (ODbL)";
        public static CampusFile Data { get; private set; }
        public static GameObject Root { get; private set; }
        static BlobAssetReference<ObstacleBlob> blob;
        static Entity obstacleEntity = Entity.Null;
        static readonly int PlayerPosId = Shader.PropertyToID("_PlayerPos");

        static readonly Color InkCol = new Color(0.17f, 0.13f, 0.11f);
        public static readonly Color Paper = new Color(0.93f, 0.89f, 0.8f);

        /// <summary>Loads and builds the campus. Returns false when there is no campus file (the old arena is used).</summary>
        public static bool Build(EntityManager em, float arenaHalf)
        {
            var ta = Resources.Load<TextAsset>("Campus/Campus");
            if (ta == null) return false;
            Data = JsonUtility.FromJson<CampusFile>(ta.text);
            if (Data == null || Data.ground == null) return false;

            if (Root != null) UnityEngine.Object.Destroy(Root);
            Root = new GameObject("Campus");
            UnityEngine.Object.DontDestroyOnLoad(Root);

            var paperShader = Resources.Load<Shader>("Shaders/DMPaper") ?? Shader.Find("DiceMania/Paper");
            var inkShader = Resources.Load<Shader>("Shaders/DMInstanced") ?? Shader.Find("DiceMania/Instanced");
            var paper = new Material(paperShader) { name = "DM_Paper" };
            var solid = new Material(inkShader) { name = "DM_Campus" };
            solid.SetColor("_Color", new Color(1, 1, 1, 0));
            solid.SetFloat("_Cutout", 1f);
            solid.SetFloat("_OutlineWidth", 0.06f);

            Add("Ground", BuildGround(), paper);
            Add("Ink", BuildLines(), paper);
            foreach (var m in BuildBuildings()) Add("Buildings", m, solid);
            foreach (var m in BuildTrees()) Add("Trees", m, solid);
            Add("Landmarks", BuildLandmarks(), solid);
            Add("Wall", BuildWall(arenaHalf), solid);
            BuildObstacles(em);
            SetHero(Vector3.zero, false);
            return true;
        }

        /// <summary>Tells the shaders where the hero is, so scenery in front of them turns see-through.</summary>
        public static void SetHero(Vector3 chest, bool on) => Shader.SetGlobalVector(PlayerPosId, new Vector4(chest.x, chest.y, chest.z, on ? 1f : 0f));

        public static void Dispose()
        {
            if (blob.IsCreated) { blob.Dispose(); blob = default; }
            obstacleEntity = Entity.Null;
            if (Root != null) UnityEngine.Object.Destroy(Root);
            Root = null;
        }

        static void Add(string name, Mesh mesh, Material mat)
        {
            if (mesh == null || mesh.vertexCount == 0) return;
            var go = new GameObject(name);
            go.transform.SetParent(Root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        static Color Col(float[] c, float a = 0f) => c != null && c.Length >= 3 ? new Color(c[0], c[1], c[2], a) : new Color(1, 0, 1, a);

        // ------------------------------------------------------------------ ground + ink

        static Mesh BuildGround()
        {
            var m = new InkMesh();
            var grass = Col(Data.grass);
            float big = 260f;
            int b = m.Count;
            foreach (var p in new[] { new Vector3(-big, -0.03f, -big), new Vector3(-big, -0.03f, big), new Vector3(big, -0.03f, big), new Vector3(big, -0.03f, -big) })
                m.Add(p, Vector3.up, grass, new Vector2(6, 0));
            m.Tri(b, b + 1, b + 2, Vector3.up); m.Tri(b, b + 2, b + 3, Vector3.up);
            foreach (var g in Data.ground)
            {
                var c = Col(g.color);
                int start = m.Count;
                for (int i = 0; i + 1 < g.verts.Length; i += 2)
                    m.Add(new Vector3(g.verts[i], g.y, g.verts[i + 1]), Vector3.up, c, new Vector2(g.pattern, 0));
                for (int i = 0; i + 2 < g.idx.Length; i += 3)
                    m.Tri(start + g.idx[i], start + g.idx[i + 1], start + g.idx[i + 2], Vector3.up);
            }
            return m.ToMesh("Campus_Ground");
        }

        /// <summary>Hand-inked outlines of roads, lawns and ponds: ribbons with a slightly uneven width.</summary>
        static Mesh BuildLines()
        {
            var m = new InkMesh();
            var ink = new Color(InkCol.r, InkCol.g, InkCol.b, 0f);
            var uv = new Vector2(5, 0);
            int seed = 0;
            foreach (var ln in Data.lines)
            {
                var p = ln.p;
                seed++;
                for (int i = 0; i + 3 < p.Length; i += 2)
                {
                    var a = new Vector2(p[i], p[i + 1]);
                    var bb = new Vector2(p[i + 2], p[i + 3]);
                    var d = bb - a;
                    float len = d.magnitude;
                    if (len < 1e-4f) continue;
                    d /= len;
                    var nrm = new Vector2(-d.y, d.x);
                    float wa = ln.w * (0.75f + 0.5f * Mathf.PerlinNoise(a.x * 0.7f + seed, a.y * 0.7f));
                    float wb = ln.w * (0.75f + 0.5f * Mathf.PerlinNoise(bb.x * 0.7f + seed, bb.y * 0.7f));
                    var a0 = a - d * wa * 0.5f; var b0 = bb + d * wb * 0.5f;   // overlap the joints
                    float y = 0.02f;
                    int i0 = m.Add(new Vector3(a0.x + nrm.x * wa * 0.5f, y, a0.y + nrm.y * wa * 0.5f), Vector3.up, ink, uv);
                    int i1 = m.Add(new Vector3(a0.x - nrm.x * wa * 0.5f, y, a0.y - nrm.y * wa * 0.5f), Vector3.up, ink, uv);
                    int i2 = m.Add(new Vector3(b0.x - nrm.x * wb * 0.5f, y, b0.y - nrm.y * wb * 0.5f), Vector3.up, ink, uv);
                    int i3 = m.Add(new Vector3(b0.x + nrm.x * wb * 0.5f, y, b0.y + nrm.y * wb * 0.5f), Vector3.up, ink, uv);
                    m.Tri(i0, i1, i2, Vector3.up); m.Tri(i0, i2, i3, Vector3.up);
                }
            }
            return m.ToMesh("Campus_Ink");
        }

        // ------------------------------------------------------------------ buildings

        static float SignedArea(float[] p)
        {
            float a = 0f;
            for (int i = 0; i + 3 < p.Length; i += 2) a += p[i] * p[i + 3] - p[i + 2] * p[i + 1];
            return a * 0.5f;
        }

        static List<Mesh> BuildBuildings()
        {
            var meshes = new List<Mesh>();
            var m = new InkMesh();
            foreach (var b in Data.buildings)
            {
                if (m.Count > 60000) { meshes.Add(m.ToMesh("Campus_Buildings")); m = new InkMesh(); }
                float h = Mathf.Max(0.3f, b.h);
                var wall = Col(b.wall);
                var roof = Col(b.roof);
                var facade = new Vector2(b.stands != 0 ? 0f : 1f, h);
                m.BeginPart();
                for (int r = 0; r < b.rings.Length; r++)
                {
                    var p = b.rings[r].p;
                    if (p == null || p.Length < 6) continue;
                    bool ccw = SignedArea(p) > 0f;
                    bool wantCcw = r == 0;          // exterior CCW, holes CW: then the outward side is always on the right
                    float u = 0f;
                    int n = p.Length / 2;
                    for (int k = 0; k < n - 1; k++)
                    {
                        int ia = ccw == wantCcw ? k : n - 1 - k;
                        int ib = ccw == wantCcw ? k + 1 : n - 2 - k;
                        var a = new Vector3(p[ia * 2], 0f, p[ia * 2 + 1]);
                        var c = new Vector3(p[ib * 2], 0f, p[ib * 2 + 1]);
                        var d = c - a;
                        float len = d.magnitude;
                        if (len < 1e-4f) continue;
                        var outward = new Vector3(d.z, 0f, -d.x) / len;
                        int i0 = m.Add(a, outward, wall, new Vector2(u, 0f), facade);
                        int i1 = m.Add(c, outward, wall, new Vector2(u + len, 0f), facade);
                        int i2 = m.Add(c + Vector3.up * h, outward, wall, new Vector2(u + len, h), facade);
                        int i3 = m.Add(a + Vector3.up * h, outward, wall, new Vector2(u, h), facade);
                        m.Tri(i0, i1, i2, outward); m.Tri(i0, i2, i3, outward);
                        u += len;
                    }
                }
                int rs = m.Count;
                for (int i = 0; i + 1 < b.verts.Length; i += 2)
                    m.Add(new Vector3(b.verts[i], h, b.verts[i + 1]), Vector3.up, roof);
                for (int i = 0; i + 2 < b.idx.Length; i += 3)
                    m.Tri(rs + b.idx[i], rs + b.idx[i + 1], rs + b.idx[i + 2], Vector3.up);
                m.EndPart();
            }
            if (m.Count > 0) meshes.Add(m.ToMesh("Campus_Buildings"));
            return meshes;
        }

        // ------------------------------------------------------------------ trees

        static List<Mesh> BuildTrees()
        {
            var meshes = new List<Mesh>();
            var t = Data.trees;
            if (t == null) return meshes;
            Color[] greens =
            {
                new Color(0.42f, 0.62f, 0.32f, 0), new Color(0.36f, 0.56f, 0.3f, 0), new Color(0.5f, 0.66f, 0.34f, 0),
                new Color(0.32f, 0.5f, 0.28f, 0), new Color(0.56f, 0.7f, 0.36f, 0),
            };
            var trunk = new Color(0.45f, 0.32f, 0.22f, 0);
            var rnd = new System.Random(11);
            var m = new InkMesh();
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                if (m.Count > 60000) { meshes.Add(m.ToMesh("Campus_Trees")); m = new InkMesh(); }
                float x = t[i], z = t[i + 1], s = t[i + 2];
                var g = greens[rnd.Next(greens.Length)];
                m.Cylinder(new Vector3(x, 0f, z), new Vector3(x, 0.8f * s, z), 0.1f * s, 0.07f * s, trunk, 6);
                m.Ellipsoid(new Vector3(x, 1.15f * s, z), new Vector3(0.62f, 0.5f, 0.62f) * s, g, 1, Quaternion.Euler(0, rnd.Next(360), 0), 0.07f, rnd.Next(100));
                if (rnd.NextDouble() < 0.45)
                {
                    float a = (float)rnd.NextDouble() * 6.28f;
                    var g2 = Color.Lerp(g, new Color(0.62f, 0.76f, 0.4f, 0), 0.35f);
                    m.Ellipsoid(new Vector3(x + Mathf.Cos(a) * 0.32f * s, 1.45f * s, z + Mathf.Sin(a) * 0.32f * s), new Vector3(0.36f, 0.3f, 0.36f) * s, g2, 1);
                }
            }
            if (m.Count > 0) meshes.Add(m.ToMesh("Campus_Trees"));
            return meshes;
        }

        // ------------------------------------------------------------------ landmarks

        static readonly Color Cement = new Color(0.93f, 0.91f, 0.85f, 0);
        static readonly Color Brick = new Color(0.72f, 0.38f, 0.28f, 0);
        static readonly Color Stone = new Color(0.82f, 0.8f, 0.75f, 0);

        static Mesh BuildLandmarks()
        {
            var m = new InkMesh();
            if (Data.landmarks == null) return null;
            foreach (var lm in Data.landmarks)
            {
                var c = new Vector3(lm.x, 0f, lm.z);
                switch (lm.kind)
                {
                    case "shabash": ShabashBangladesh(m, c); break;
                    case "minar": ShaheedMinar(m, c); break;
                    case "memorial": Memorial(m, c); break;
                }
            }
            return m.ToMesh("Campus_Landmarks");
        }

        /// <summary>A stylised figure (feet at <paramref name="at"/>), facing -z (toward the camera).</summary>
        static void Figure(InkMesh m, Vector3 at, float s, float armRaise, float lean, Color col)
        {
            var up = Quaternion.Euler(lean, 0, 0);
            Vector3 P(float x, float y, float z) => at + up * new Vector3(x, y, z) * s;
            m.Cylinder(P(-0.1f, 0f, 0f), P(-0.08f, 0.45f, 0f), 0.06f * s, 0.07f * s, col, 6);
            m.Cylinder(P(0.1f, 0f, 0.05f), P(0.08f, 0.45f, 0f), 0.06f * s, 0.07f * s, col, 6);
            m.Ellipsoid(P(0f, 0.65f, 0f), new Vector3(0.17f, 0.25f, 0.12f) * s, col, 1, up);
            m.Sphere(P(0f, 1.0f, 0f), 0.1f * s, col, 1);
            m.Cylinder(P(-0.17f, 0.82f, 0f), P(-0.3f, 0.82f + armRaise * 0.35f, -0.05f), 0.04f * s, 0.035f * s, col, 6);
            m.Cylinder(P(0.17f, 0.82f, 0f), P(0.25f, 0.55f, -0.1f), 0.04f * s, 0.035f * s, col, 6);
        }

        /// <summary>Shabash Bangladesh: two freedom fighters on a raised brick plinth (stylised).</summary>
        static void ShabashBangladesh(InkMesh m, Vector3 c)
        {
            m.Box(c + new Vector3(0, 0.12f, 0), new Vector3(2.3f, 0.24f, 2.3f), Stone);
            m.Box(c + new Vector3(0, 0.42f, 0), new Vector3(1.6f, 0.36f, 1.6f), Brick);
            m.Box(c + new Vector3(0, 0.66f, 0), new Vector3(1.1f, 0.12f, 1.1f), Stone);
            Figure(m, c + new Vector3(-0.2f, 0.72f, 0.05f), 1.3f, 1.6f, -6f, Cement);   // raising a rifle
            Figure(m, c + new Vector3(0.28f, 0.72f, -0.1f), 1.15f, 0.4f, 4f, Cement);
            m.Cylinder(c + new Vector3(-0.5f, 2.0f, 0.0f), c + new Vector3(-0.42f, 2.6f, -0.06f), 0.025f, 0.02f, Cement, 5);
        }

        /// <summary>The Central Shaheed Minar: five frames (the tall centre one bowing forward) before a red sun.</summary>
        static void ShaheedMinar(InkMesh m, Vector3 c)
        {
            m.Box(c + new Vector3(0, 0.08f, 0.1f), new Vector3(4.2f, 0.16f, 2.6f), Stone);
            m.Box(c + new Vector3(0, 0.22f, 0.25f), new Vector3(3.6f, 0.14f, 2.0f), Cement);
            var red = new Color(0.82f, 0.18f, 0.16f, 0);
            m.Cylinder(c + new Vector3(0, 1.75f, 0.55f), c + new Vector3(0, 1.75f, 0.62f), 0.85f, 0.85f, red, 24);
            void Frame(float x, float h, float w, float yaw)
            {
                var q = Quaternion.Euler(0, yaw, 0);
                Vector3 P(float px, float py, float pz) => c + new Vector3(x, 0, 0.25f) + q * new Vector3(px, py, pz);
                float t = 0.09f;
                m.Box(P(-w * 0.5f, 0.29f + h * 0.5f, 0), new Vector3(t, h, t), Cement, q);
                m.Box(P(w * 0.5f, 0.29f + h * 0.5f, 0), new Vector3(t, h, t), Cement, q);
                m.Box(P(0, 0.29f + h, 0), new Vector3(w + t, t, t), Cement, q);
                for (int k = 1; k < 4; k++) m.Box(P(0, 0.29f + h * k / 4f, 0), new Vector3(w, 0.03f, 0.03f), new Color(0.3f, 0.28f, 0.27f, 0), q);
            }
            Frame(0f, 2.3f, 0.9f, 0f);
            // The bowed head of the centre frame.
            var bow = Quaternion.Euler(-38f, 0, 0);
            Vector3 top = c + new Vector3(0, 2.59f, 0.25f);
            m.Box(top + bow * new Vector3(-0.45f, 0.3f, 0), new Vector3(0.09f, 0.62f, 0.09f), Cement, bow);
            m.Box(top + bow * new Vector3(0.45f, 0.3f, 0), new Vector3(0.09f, 0.62f, 0.09f), Cement, bow);
            m.Box(top + bow * new Vector3(0f, 0.6f, 0), new Vector3(0.99f, 0.09f, 0.09f), Cement, bow);
            Frame(-0.95f, 1.85f, 0.6f, 12f);
            Frame(0.95f, 1.85f, 0.6f, -12f);
            Frame(-1.6f, 1.45f, 0.5f, 22f);
            Frame(1.6f, 1.45f, 0.5f, -22f);
        }

        /// <summary>The Martyred Intellectual Memorial (stylised): a slender pillar on a stepped base.</summary>
        static void Memorial(InkMesh m, Vector3 c)
        {
            m.Box(c + new Vector3(0, 0.1f, 0), new Vector3(2.0f, 0.2f, 2.0f), Stone);
            m.Box(c + new Vector3(0, 0.3f, 0), new Vector3(1.3f, 0.2f, 1.3f), Brick);
            m.Cylinder(c + new Vector3(0, 0.4f, 0), c + new Vector3(0, 2.8f, 0), 0.32f, 0.08f, Cement, 4);
            m.Box(c + new Vector3(0, 0.55f, -0.66f), new Vector3(0.9f, 0.3f, 0.06f), new Color(0.3f, 0.28f, 0.27f, 0));
        }

        // ------------------------------------------------------------------ boundary

        /// <summary>
        /// A low campus brick wall along the arena edge with pillars every few metres. Campus.json gives the pieces (the
        /// edge minus ponds and buildings); old files without them get the whole square.
        /// </summary>
        static Mesh BuildWall(float half)
        {
            var segs = Data.wall;
            if (segs == null || segs.Length < 4)
                segs = new[] { -half, half, half, half, half, half, half, -half, half, -half, -half, -half, -half, -half, -half, half };
            var m = new InkMesh();
            var cap = new Color(0.86f, 0.8f, 0.7f, 0);
            const float h = 0.6f, t = 0.45f, seg = 5f;
            for (int i = 0; i + 3 < segs.Length; i += 4)
            {
                var a = new Vector3(segs[i], 0f, segs[i + 1]);
                var b = new Vector3(segs[i + 2], 0f, segs[i + 3]);
                float len = Vector3.Distance(a, b);
                if (len < 0.5f) continue;
                var dir = (b - a) / len;
                var rot = Quaternion.LookRotation(dir, Vector3.up); // local z runs along the wall
                int n = Mathf.Max(1, Mathf.RoundToInt(len / seg));
                for (int k = 0; k <= n; k++)
                {
                    var p = Vector3.Lerp(a, b, k / (float)n);
                    if (k < n)
                    {
                        var q = Vector3.Lerp(a, b, (k + 1) / (float)n);
                        m.Box((p + q) * 0.5f + Vector3.up * (h * 0.5f), new Vector3(t, h, Vector3.Distance(p, q)), Brick, rot);
                    }
                    m.Box(p + Vector3.up * 0.45f, new Vector3(0.7f, 0.9f, 0.7f), Brick, rot);
                    m.Box(p + Vector3.up * 0.95f, new Vector3(0.8f, 0.1f, 0.8f), cap, rot);
                }
            }
            return m.ToMesh("Campus_Wall");
        }

        // ------------------------------------------------------------------ collision

        static void BuildObstacles(EntityManager em)
        {
            if (blob.IsCreated) { blob.Dispose(); blob = default; }
            var s = Data.sdf;
            if (s == null || string.IsNullOrEmpty(s.walk)) return;
            var walk = Convert.FromBase64String(s.walk);
            var shot = Convert.FromBase64String(s.shot);
            int count = s.n * s.n;
            if (walk.Length != count || shot.Length != count) { Debug.LogWarning("[DiceMania] Campus obstacle grid has the wrong size."); return; }
            var bb = new BlobBuilder(Allocator.Temp);
            ref var root = ref bb.ConstructRoot<ObstacleBlob>();
            root.Res = s.res; root.Half = s.half; root.N = s.n; root.Scale = s.scale;
            var w = bb.Allocate(ref root.Walk, count);
            var sh = bb.Allocate(ref root.Shot, count);
            for (int i = 0; i < count; i++) { w[i] = unchecked((sbyte)walk[i]); sh[i] = unchecked((sbyte)shot[i]); }
            blob = bb.CreateBlobAssetReference<ObstacleBlob>(Allocator.Persistent);
            bb.Dispose();

            var q = em.CreateEntityQuery(typeof(CampusObstacles));
            if (q.CalculateEntityCount() > 0) em.DestroyEntity(q);
            obstacleEntity = em.CreateEntity(typeof(CampusObstacles));
            em.SetName(obstacleEntity, "CampusObstacles");
            em.SetComponentData(obstacleEntity, new CampusObstacles { Blob = blob });
        }

        /// <summary>Signed distance to the nearest wall or pond at a world point (positive = free). 8 when no campus.</summary>
        public static float WalkDistance(Vector2 p)
        {
            if (!blob.IsCreated) return 8f;
            ref var ob = ref blob.Value;
            return ob.Sample(ref ob.Walk, new Unity.Mathematics.float2(p.x, p.y));
        }
    }
}
