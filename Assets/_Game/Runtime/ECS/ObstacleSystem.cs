using DiceMania.Data;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace DiceMania.ECS
{
    /// <summary>Signed-distance grids of the arena's solid scenery (built from the campus map, see Tools/Campus).</summary>
    public struct ObstacleBlob
    {
        public float Res;          // world units per cell
        public float Half;         // the grid covers -Half..Half on both axes
        public int N;              // cells per side
        public float Scale;        // stored value * Scale = distance in world units
        public BlobArray<sbyte> Walk;   // buildings, stands, monuments and water: blocks walking
        public BlobArray<sbyte> Shot;   // buildings, stands and monuments: stops bullets (they fly over water)

        public float Sample(ref BlobArray<sbyte> g, float2 p)
        {
            float fx = (p.x + Half) / Res - 0.5f, fz = (p.y + Half) / Res - 0.5f;
            int x0 = (int)math.floor(fx), z0 = (int)math.floor(fz);
            if (x0 < 0 || z0 < 0 || x0 >= N - 1 || z0 >= N - 1) return 8f;
            float tx = fx - x0, tz = fz - z0;
            int i = z0 * N + x0;
            float a = g[i], b = g[i + 1], c = g[i + N], d = g[i + N + 1];
            return math.lerp(math.lerp(a, b, tx), math.lerp(c, d, tx), tz) * Scale;
        }

        public float2 Gradient(ref BlobArray<sbyte> g, float2 p)
        {
            float e = Res * 0.5f;
            float gx = Sample(ref g, p + new float2(e, 0)) - Sample(ref g, p - new float2(e, 0));
            float gz = Sample(ref g, p + new float2(0, e)) - Sample(ref g, p - new float2(0, e));
            float2 v = new float2(gx, gz);
            float l = math.length(v);
            return l > 1e-5f ? v / l : float2.zero;
        }
    }

    /// <summary>Singleton holding the obstacle grids. Without it (no campus loaded) the arena is open.</summary>
    public struct CampusObstacles : IComponentData { public BlobAssetReference<ObstacleBlob> Blob; }

    /// <summary>
    /// Keeps everything out of the campus buildings and ponds: pushes the hero, enemies, decoys and clones out along the
    /// distance-field gradient, lets chasing enemies slide around corners toward the hero, and stops bullets (both sides)
    /// that fly into a wall with a puff of plaster dust.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CombatSystem))]
    [UpdateAfter(typeof(DecoySystem))]
    [BurstCompile]
    public partial struct ObstacleSystem : ISystem
    {
        Random rng;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<CampusObstacles>();
            state.RequireForUpdate<GameClock>();
            state.RequireForUpdate<Prefabs>();
            rng = Random.CreateFromIndex(4242);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<GameClock>();
            if (clock.Running == 0) return;
            var blobRef = SystemAPI.GetSingleton<CampusObstacles>().Blob;
            if (!blobRef.IsCreated) return;
            ref var ob = ref blobRef.Value;
            float dt = SystemAPI.Time.DeltaTime;
            var pf = SystemAPI.GetSingleton<Prefabs>();
            var ecb = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);

            float2 hero = float2.zero;
            bool hasHero = false;
            foreach (var (pos, r) in SystemAPI.Query<RefRW<Pos>, RefRO<Radius>>().WithAll<PlayerTag>())
            {
                PushOut(ref ob, ref pos.ValueRW.Value, r.ValueRO.Value);
                hero = pos.ValueRO.Value;
                hasHero = true;
            }

            // Enemies: slide along walls toward the hero, then get pushed out.
            foreach (var (pos, r, en) in SystemAPI.Query<RefRW<Pos>, RefRO<Radius>, RefRO<Enemy>>())
            {
                float2 p = pos.ValueRO.Value;
                float rad = r.ValueRO.Value;
                float d = ob.Sample(ref ob.Walk, p);
                if (hasHero && d < rad + 0.9f && en.ValueRO.FreezeTimer <= 0f)
                {
                    float2 g = ob.Gradient(ref ob.Walk, p);
                    // Slide toward where the path goes (the flow field), not straight at the hero: in a U-shaped
                    // building the straight way slides them deeper into the corner.
                    float2 toHero = FlowField.Sample(p, out var flow) ? flow : hero - p;
                    if (math.dot(g, toHero) < 0f)   // the wall is between us and the hero
                    {
                        float2 t = new float2(-g.y, g.x);
                        if (math.dot(t, toHero) < 0f) t = -t;
                        p += t * en.ValueRO.Speed * dt * 0.9f;
                    }
                }
                PushOut(ref ob, ref p, rad);
                pos.ValueRW.Value = p;
            }

            foreach (var (pos, r) in SystemAPI.Query<RefRW<Pos>, RefRO<Radius>>().WithAny<Decoy, CloneUnit>().WithNone<Enemy, PlayerTag>())
                PushOut(ref ob, ref pos.ValueRW.Value, r.ValueRO.Value);

            // Bullets stop at walls (they fly over water).
            int puffs = 0;
            float4 dust = new float4(0.86f, 0.8f, 0.68f, 0f);
            foreach (var (pos, vel, e) in SystemAPI.Query<RefRO<Pos>, RefRO<Vel>>().WithAll<Projectile>().WithNone<Orbiter>().WithEntityAccess())
            {
                if (ob.Sample(ref ob.Shot, pos.ValueRO.Value) >= 0f) continue;
                Pool.Free(ecb, e, PoolKind.PlayerShot, SystemAPI.HasComponent<Pooled>(e));
                if (puffs++ < 20) Puff(ecb, pf.Particle, ref ob, pos.ValueRO.Value, vel.ValueRO.Value, dust, ref rng);
            }
            foreach (var (pos, vel, e) in SystemAPI.Query<RefRO<Pos>, RefRO<Vel>>().WithAll<EnemyShot>().WithEntityAccess())
            {
                if (ob.Sample(ref ob.Shot, pos.ValueRO.Value) >= 0f) continue;
                Pool.Free(ecb, e, PoolKind.EnemyShot, SystemAPI.HasComponent<Pooled>(e));
                if (puffs++ < 20) Puff(ecb, pf.Particle, ref ob, pos.ValueRO.Value, vel.ValueRO.Value, dust, ref rng);
            }
        }

        static void PushOut(ref ObstacleBlob ob, ref float2 p, float radius)
        {
            for (int k = 0; k < 2; k++)
            {
                float d = ob.Sample(ref ob.Walk, p);
                if (d >= radius) return;
                float2 g = ob.Gradient(ref ob.Walk, p);
                if (math.all(g == float2.zero)) return;
                p += g * (radius - d + 0.01f);
            }
        }

        static void Puff(EntityCommandBuffer ecb, Entity prefab, ref ObstacleBlob ob, float2 at, float2 vel, float4 dust, ref Random rng)
        {
            float2 n = ob.Gradient(ref ob.Shot, at);
            float2 back = math.lengthsq(n) > 0f ? n : -math.normalizesafe(vel);
            Fx.Debris(ecb, prefab, at + back * 0.15f, 0.6f, 3, dust, 3.5f, 0.12f, 0.35f, ref rng, (byte)ShapeId.Cube, back * 2.5f);
            Fx.Glow(ecb, prefab, at + back * 0.1f, 0.65f, 0.9f, new float4(0.96f, 0.93f, 0.85f, 0.85f), 0.18f, 1.6f);
        }
    }
}
