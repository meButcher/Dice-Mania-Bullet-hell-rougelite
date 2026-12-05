using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;

namespace DiceMania.ECS
{
    /// <summary>The hero's flow field (Burst-readable through a SharedStatic). See <see cref="FlowFieldSystem"/>.</summary>
    public struct FlowFieldData
    {
        public int N;                       // cells per side
        public float Res, Half;             // cell size (world units); the grid covers -Half..Half
        public UnsafeList<float> Extra;     // per-cell extra cost near walls (keeps paths off the walls); < 0 = blocked
        public UnsafeList<float> Dist;      // path length from the cell to the hero (float.MaxValue = unreachable)
        public UnsafeList<float2> Dir;      // unit direction to walk from the cell (zero = blocked / unreachable / the goal)
        public long BlobId;                 // which obstacle grid the walkable map was built from
        public int GoalCell;                // the cell the field leads to (-1 = not built)
        public float Age;                   // seconds since the field was last rebuilt
        public byte Ready;
        public byte Off;                    // 1 = pathfinding switched off (tests compare against the old wall-sliding)
    }

    /// <summary>
    /// Flow-field pathfinding for the horde (a "Dijkstra map"). Hundreds of enemies all chase one target, so instead of
    /// one A* search per enemy there is one search per update: a Dijkstra flood out from the hero over a 1 m grid of the
    /// campus (buildings and ponds blocked), giving every cell its path length to the hero and the direction to walk.
    /// Each enemy then just reads its cell - O(1) per enemy, whatever the horde size. Enemies that can see the hero
    /// (a clear line through the distance field) walk straight at them; only those cut off by a building follow the field,
    /// so open-ground movement stays natural and nobody gets stuck in a U-shaped building any more.
    /// </summary>
    public static class FlowField
    {
        class Key { }
        static readonly SharedStatic<FlowFieldData> data = SharedStatic<FlowFieldData>.GetOrCreate<Key>();
        public static ref FlowFieldData Data => ref data.Data;

        public const float CellSize = 1f;
        /// <summary>Cells closer than this to a wall or pond are blocked (the smallest enemies still fit through).</summary>
        public const float BlockedBelow = 0.35f;
        /// <summary>Cells within this distance of a wall cost more, so paths round corners with some room.</summary>
        public const float WallMargin = 1.8f;

        public static void Dispose()
        {
            ref var d = ref Data;
            d.Ready = 0;
            d.GoalCell = -1;
            d.BlobId = 0;
            if (d.Extra.IsCreated) d.Extra.Dispose();
            if (d.Dist.IsCreated) d.Dist.Dispose();
            if (d.Dir.IsCreated) d.Dir.Dispose();
        }

        public static int CellOf(ref FlowFieldData d, float2 p)
        {
            int x = (int)math.floor((p.x + d.Half) / d.Res), z = (int)math.floor((p.y + d.Half) / d.Res);
            if (x < 0 || z < 0 || x >= d.N || z >= d.N) return -1;
            return z * d.N + x;
        }

        public static float2 CenterOf(ref FlowFieldData d, int cell) =>
            new float2((cell % d.N + 0.5f) * d.Res - d.Half, (cell / d.N + 0.5f) * d.Res - d.Half);

        /// <summary>
        /// The direction to walk from <paramref name="p"/> toward the hero along the field, blended between the four
        /// nearest cells so it turns smoothly. False when there is no field or the point cannot reach the hero.
        /// </summary>
        public static bool Sample(float2 p, out float2 dir)
        {
            dir = float2.zero;
            ref var d = ref Data;
            if (d.Ready == 0 || d.GoalCell < 0 || d.Off != 0) return false;
            float fx = (p.x + d.Half) / d.Res - 0.5f, fz = (p.y + d.Half) / d.Res - 0.5f;
            int x0 = (int)math.floor(fx), z0 = (int)math.floor(fz);
            float tx = fx - x0, tz = fz - z0;
            float2 sum = float2.zero;
            float wsum = 0f;
            for (int k = 0; k < 4; k++)
            {
                int x = x0 + (k & 1), z = z0 + (k >> 1);
                if (x < 0 || z < 0 || x >= d.N || z >= d.N) continue;
                float2 v = d.Dir[z * d.N + x];
                if (v.x == 0f && v.y == 0f) continue;
                float w = ((k & 1) != 0 ? tx : 1f - tx) * ((k >> 1) != 0 ? tz : 1f - tz);
                sum += v * w;
                wsum += w;
            }
            if (wsum <= 1e-4f) return false;
            float l = math.length(sum);
            if (l < 1e-4f) return false;
            dir = sum / l;
            return true;
        }

        /// <summary>
        /// Is the straight line from a to b free of walls and ponds for a body of this radius? Sphere-traces the
        /// signed-distance grid (big steps across open ground, so it is cheap).
        /// </summary>
        public static bool ClearLine(ref ObstacleBlob ob, float2 a, float2 b, float radius)
        {
            float2 ab = b - a;
            float len = math.length(ab);
            if (len < 1e-3f) return true;
            float2 dir = ab / len;
            float t = 0f;
            for (int i = 0; i < 48 && t < len; i++)
            {
                float sd = ob.Sample(ref ob.Walk, a + dir * t) - radius * 0.8f;
                if (sd < 0.02f) return false;
                t += math.max(sd, 0.25f);
            }
            return true;
        }
    }

    /// <summary>
    /// Rebuilds the flow field when the hero steps into another cell (and at least every second, in case they stand
    /// still while the walkable map changes). Runs just before <see cref="EnemySystem"/>.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(EnemySystem))]
    [UpdateAfter(typeof(PlayerSystem))]
    [BurstCompile]
    public partial struct FlowFieldSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<CampusObstacles>();
            state.RequireForUpdate<GameClock>();
            state.RequireForUpdate<PlayerTag>();
        }

        public void OnDestroy(ref SystemState state) => FlowField.Dispose();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<GameClock>();
            if (clock.Running == 0) return;
            var blobRef = SystemAPI.GetSingleton<CampusObstacles>().Blob;
            if (!blobRef.IsCreated) return;
            ref var ob = ref blobRef.Value;
            ref var d = ref FlowField.Data;

            unsafe
            {
                long id = (long)blobRef.GetUnsafePtr();
                if (d.Ready == 0 || d.BlobId != id) BuildWalkable(ref d, ref ob, id);
            }

            float2 hero = SystemAPI.GetComponent<Pos>(SystemAPI.GetSingletonEntity<PlayerTag>()).Value;
            int goal = FlowField.CellOf(ref d, hero);
            d.Age += SystemAPI.Time.DeltaTime;
            if (goal < 0 || (goal == d.GoalCell && d.Age < 1f)) return;
            if (d.Extra[goal] < 0f) goal = NearestOpen(ref d, goal);
            if (goal < 0) return;
            Flood(ref d, goal);
            d.GoalCell = FlowField.CellOf(ref d, hero);   // compare against the hero's own cell next frame
            d.Age = 0f;
        }

        static void BuildWalkable(ref FlowFieldData d, ref ObstacleBlob ob, long id)
        {
            FlowField.Dispose();
            d.Res = FlowField.CellSize;
            d.Half = ob.Half;
            d.N = (int)math.ceil(ob.Half * 2f / d.Res);
            int count = d.N * d.N;
            d.Extra = new UnsafeList<float>(count, Allocator.Persistent);
            d.Dist = new UnsafeList<float>(count, Allocator.Persistent);
            d.Dir = new UnsafeList<float2>(count, Allocator.Persistent);
            d.Extra.Resize(count);
            d.Dist.Resize(count);
            d.Dir.Resize(count, NativeArrayOptions.ClearMemory);
            for (int c = 0; c < count; c++)
            {
                float sd = ob.Sample(ref ob.Walk, FlowField.CenterOf(ref d, c));
                d.Extra[c] = sd < FlowField.BlockedBelow ? -1f
                    : sd < FlowField.WallMargin ? (FlowField.WallMargin - sd) * 1.2f : 0f;
            }
            d.BlobId = id;
            d.GoalCell = -1;
            d.Age = 99f;
            d.Ready = 1;
        }

        static int NearestOpen(ref FlowFieldData d, int cell)
        {
            int cx = cell % d.N, cz = cell / d.N;
            for (int r = 1; r < 6; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if (x < 0 || z < 0 || x >= d.N || z >= d.N) continue;
                if (d.Extra[z * d.N + x] >= 0f) return z * d.N + x;
            }
            return -1;
        }

        /// <summary>Dijkstra from the goal over 8-connected cells (no cutting across blocked corners), then directions.</summary>
        static void Flood(ref FlowFieldData d, int goal)
        {
            int n = d.N, count = n * n;
            for (int c = 0; c < count; c++) d.Dist[c] = float.MaxValue;
            var heap = new NativeList<HeapItem>(4096, Allocator.Temp);
            d.Dist[goal] = 0f;
            Push(ref heap, new HeapItem { Cost = 0f, Cell = goal });
            const float Diag = 1.41421356f;
            while (heap.Length > 0)
            {
                var top = Pop(ref heap);
                if (top.Cost > d.Dist[top.Cell]) continue;   // stale entry
                int x = top.Cell % n, z = top.Cell / n;
                float here = d.Extra[top.Cell];
                for (int k = 0; k < 8; k++)
                {
                    int ox = k < 3 ? -1 : k < 5 ? 0 : 1;            // offsets: (-1,-1)(-1,0)(-1,1)(0,-1)(0,1)(1,-1)(1,0)(1,1)
                    int oz = k < 3 ? k - 1 : k < 5 ? (k == 3 ? -1 : 1) : k - 6;
                    int nx = x + ox, nz = z + oz;
                    if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                    int nc = nz * n + nx;
                    float extra = d.Extra[nc];
                    if (extra < 0f) continue;
                    bool diag = ox != 0 && oz != 0;
                    if (diag && (d.Extra[z * n + nx] < 0f || d.Extra[nz * n + x] < 0f)) continue;
                    float cost = top.Cost + (diag ? Diag : 1f) * (1f + 0.5f * (here + extra));
                    if (cost >= d.Dist[nc]) continue;
                    d.Dist[nc] = cost;
                    Push(ref heap, new HeapItem { Cost = cost, Cell = nc });
                }
            }
            heap.Dispose();

            // Each cell points at its cheapest neighbour (diagonals allowed when both sides are open).
            for (int c = 0; c < count; c++)
            {
                float best = d.Dist[c];
                if (d.Extra[c] < 0f || best == float.MaxValue || c == goal) { d.Dir[c] = float2.zero; continue; }
                int x = c % n, z = c / n;
                float2 dir = float2.zero;
                for (int oz = -1; oz <= 1; oz++)
                for (int ox = -1; ox <= 1; ox++)
                {
                    if (ox == 0 && oz == 0) continue;
                    int nx = x + ox, nz = z + oz;
                    if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                    int nc = nz * n + nx;
                    if (d.Extra[nc] < 0f) continue;
                    if (ox != 0 && oz != 0 && (d.Extra[z * n + nx] < 0f || d.Extra[nz * n + x] < 0f)) continue;
                    if (d.Dist[nc] < best) { best = d.Dist[nc]; dir = math.normalize(new float2(ox, oz)); }
                }
                d.Dir[c] = dir;
            }
        }

        struct HeapItem { public float Cost; public int Cell; }

        static void Push(ref NativeList<HeapItem> h, HeapItem item)
        {
            h.Add(item);
            int i = h.Length - 1;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (h[p].Cost <= item.Cost) break;
                h[i] = h[p];
                i = p;
            }
            h[i] = item;
        }

        static HeapItem Pop(ref NativeList<HeapItem> h)
        {
            var top = h[0];
            var last = h[h.Length - 1];
            h.RemoveAt(h.Length - 1);
            int n = h.Length;
            if (n == 0) return top;
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1;
                if (l >= n) break;
                int r = l + 1;
                int m = r < n && h[r].Cost < h[l].Cost ? r : l;
                if (h[m].Cost >= last.Cost) break;
                h[i] = h[m];
                i = m;
            }
            h[i] = last;
            return top;
        }
    }
}
