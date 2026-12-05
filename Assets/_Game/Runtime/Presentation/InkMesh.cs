using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiceMania.Presentation
{
    /// <summary>
    /// Builds meshes for the hand-drawn look: vertex colours (rgb = paint, a = how much the instance tint replaces it),
    /// optional facade data in UV1 and smoothed normals in UV3 for the ink outline. Parts are added one at a time;
    /// <see cref="EndPart"/> welds the part's normals so its outline has no cracks.
    /// </summary>
    public class InkMesh
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Color> C = new List<Color>();
        public readonly List<Vector2> UV0 = new List<Vector2>();
        public readonly List<Vector2> UV1 = new List<Vector2>();
        public readonly List<Vector2> UV2 = new List<Vector2>();
        public readonly List<Vector3> UV3 = new List<Vector3>();
        public readonly List<int> T = new List<int>();
        int partStart;
        bool anyLimb;

        /// <summary>
        /// Walk-cycle tag stamped into UV2 of every vertex added while it is set: x = limb (0 body, 1 / 2 = left / right
        /// leg, 3 / 4 = left / right arm), y = the pivot height (hip or shoulder). The shader swings tagged limbs.
        /// </summary>
        public Vector2 Limb;
        public const int LegL = 1, LegR = 2, ArmL = 3, ArmR = 4;
        public void SetLimb(int limb, float pivotY) => Limb = new Vector2(limb, pivotY);
        public void Body() => Limb = Vector2.zero;

        public int Count => V.Count;

        public int Add(Vector3 p, Vector3 n, Color c, Vector2 uv0 = default, Vector2 uv1 = default)
        {
            V.Add(p); N.Add(n); C.Add(c); UV0.Add(uv0); UV1.Add(uv1); UV2.Add(Limb); UV3.Add(Vector3.zero);
            if (Limb.x > 0f) anyLimb = true;
            return V.Count - 1;
        }

        /// <summary>Adds a triangle facing along <paramref name="facing"/> (Unity winding is fixed up automatically).</summary>
        public void Tri(int a, int b, int c, Vector3 facing)
        {
            var cr = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
            if (Vector3.Dot(cr, facing) < 0f) (b, c) = (c, b);
            T.Add(a); T.Add(b); T.Add(c);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, Vector2 uv1 = default,
            Vector2 ua = default, Vector2 ub = default, Vector2 uc = default, Vector2 ud = default)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            int i0 = Add(a, n, col, ua, uv1), i1 = Add(b, n, col, ub, uv1), i2 = Add(c, n, col, uc, uv1), i3 = Add(d, n, col, ud, uv1);
            T.Add(i0); T.Add(i1); T.Add(i2); T.Add(i0); T.Add(i2); T.Add(i3);
        }

        /// <summary>Marks the start of a new part (for welding).</summary>
        public void BeginPart() => partStart = V.Count;

        /// <summary>Welds the current part: vertices sharing a position get the average normal in UV3 (outline).</summary>
        public void EndPart()
        {
            var sum = new Dictionary<Vector3Int, Vector3>();
            for (int i = partStart; i < V.Count; i++)
            {
                var k = Key(V[i]);
                sum.TryGetValue(k, out var s);
                sum[k] = s + N[i];
            }
            for (int i = partStart; i < V.Count; i++)
            {
                var s = sum[Key(V[i])];
                UV3[i] = s.sqrMagnitude > 1e-8f ? s.normalized : N[i];
            }
            partStart = V.Count;
        }

        static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (V.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(V);
            m.SetNormals(N);
            m.SetColors(C);
            m.SetUVs(0, UV0);
            m.SetUVs(1, UV1);
            if (anyLimb) m.SetUVs(2, UV2);
            m.SetUVs(3, UV3);
            m.SetTriangles(T, 0);
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ primitives (each is one welded part)

        static List<Vector3> icoV;
        static List<int> icoT;
        static int icoLevel = -1;

        static void Ico(int level)
        {
            if (icoLevel == level) return;
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var verts = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
                new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            var tris = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int l = 0; l < level; l++)
            {
                var cache = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int idx)) return idx;
                    verts.Add((verts[a] + verts[b]) * 0.5f);
                    cache[key] = verts.Count - 1;
                    return verts.Count - 1;
                }
                var nt = new List<int>();
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = nt;
            }
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            icoV = verts; icoT = tris; icoLevel = level;
        }

        /// <summary>Smooth-shaded ellipsoid. <paramref name="lumpy"/> &gt; 0 makes a cloud/foliage blob.</summary>
        public void Ellipsoid(Vector3 c, Vector3 r, Color col, int level = 2, Quaternion? rot = null, float lumpy = 0f, int seed = 0)
        {
            Ico(level);
            BeginPart();
            var q = rot ?? Quaternion.identity;
            int b = V.Count;
            for (int i = 0; i < icoV.Count; i++)
            {
                var d = icoV[i];
                float k = 1f;
                if (lumpy > 0f)
                    k = 1f + lumpy * (Mathf.Sin(d.x * 5.1f + seed) * Mathf.Sin(d.y * 4.3f + seed * 0.7f) * Mathf.Sin(d.z * 4.7f + seed * 1.3f) * 1.6f
                                      + 0.35f * Mathf.Sin(d.x * 11f + d.z * 9f + seed));
                var p = Vector3.Scale(d * k, r);
                var n = new Vector3(d.x / Mathf.Max(r.x, 1e-4f), d.y / Mathf.Max(r.y, 1e-4f), d.z / Mathf.Max(r.z, 1e-4f)).normalized;
                Add(c + q * p, q * n, col);
            }
            for (int i = 0; i < icoT.Count; i += 3)
            {
                T.Add(b + icoT[i]); T.Add(b + icoT[i + 1]); T.Add(b + icoT[i + 2]);   // icosahedron order already faces out
            }
            EndPart();
        }

        public void Sphere(Vector3 c, float r, Color col, int level = 2) => Ellipsoid(c, new Vector3(r, r, r), col, level);

        /// <summary>Flat-shaded box (size = full extents), optionally rotated.</summary>
        public void Box(Vector3 c, Vector3 size, Color col, Quaternion? rot = null)
        {
            BeginPart();
            var q = rot ?? Quaternion.identity;
            Vector3 h = size * 0.5f;
            Vector3[] dirs = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            foreach (var f in dirs)
            {
                Vector3 u = Mathf.Abs(f.y) > 0.5f ? Vector3.forward : Vector3.up;
                Vector3 r = Vector3.Cross(u, f);
                Vector3 P(Vector3 o) => c + q * Vector3.Scale(o, h);
                var n = q * f;
                int i0 = Add(P(f - r - u), n, col), i1 = Add(P(f - r + u), n, col), i2 = Add(P(f + r + u), n, col), i3 = Add(P(f + r - u), n, col);
                Tri(i0, i1, i2, n); Tri(i0, i2, i3, n);
            }
            EndPart();
        }

        /// <summary>Cylinder / cone frustum from <paramref name="a"/> to <paramref name="b"/>, capped.</summary>
        public void Cylinder(Vector3 a, Vector3 b, float ra, float rb, Color col, int seg = 10)
        {
            BeginPart();
            var axis = (b - a).normalized;
            var side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            var fwd = Vector3.Cross(axis, side);
            int b0 = V.Count;
            float slope = (ra - rb) / Mathf.Max(1e-4f, (b - a).magnitude);
            for (int i = 0; i <= seg; i++)
            {
                float ang = i * Mathf.PI * 2f / seg;
                var d = side * Mathf.Cos(ang) + fwd * Mathf.Sin(ang);
                var n = (d + axis * slope).normalized;
                Add(a + d * ra, n, col);
                Add(b + d * rb, n, col);
            }
            for (int i = 0; i < seg; i++)
            {
                int i0 = b0 + i * 2;
                var mid = (a + b) * 0.5f;
                var outward = ((V[i0] + V[i0 + 3]) * 0.5f - mid);
                Tri(i0, i0 + 1, i0 + 3, outward); Tri(i0, i0 + 3, i0 + 2, outward);
            }
            foreach (var (cap, r, n) in new[] { (a, ra, -axis), (b, rb, axis) })
            {
                if (r <= 1e-4f) continue;
                int ci = Add(cap, n, col);
                int first = V.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float ang = i * Mathf.PI * 2f / seg;
                    Add(cap + (side * Mathf.Cos(ang) + fwd * Mathf.Sin(ang)) * r, n, col);
                }
                for (int i = 0; i < seg; i++) Tri(ci, first + i, first + i + 1, n);
            }
            EndPart();
        }

        /// <summary>Gives any mesh smoothed outline normals in UV3 (copy), unless it already has them.</summary>
        public static Mesh WithOutlineNormals(Mesh src)
        {
            if (src == null || !src.isReadable) return src;
            var uv3 = new List<Vector3>();
            src.GetUVs(3, uv3);
            if (uv3.Count == src.vertexCount && uv3.Count > 0) return src;
            var m = Object.Instantiate(src);
            m.name = src.name;
            var v = m.vertices;
            var n = m.normals;
            if (n == null || n.Length != v.Length) { m.RecalculateNormals(); n = m.normals; }
            var sum = new Dictionary<Vector3Int, Vector3>();
            for (int i = 0; i < v.Length; i++) { var k = Key(v[i]); sum.TryGetValue(k, out var s); sum[k] = s + n[i]; }
            var outN = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) { var s = sum[Key(v[i])]; outN[i] = s.sqrMagnitude > 1e-8f ? s.normalized : n[i]; }
            m.SetUVs(3, outN);
            return m;
        }
    }
}
