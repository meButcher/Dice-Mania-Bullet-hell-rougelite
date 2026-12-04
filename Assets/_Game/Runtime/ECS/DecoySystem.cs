using DiceMania.Data;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace DiceMania.ECS
{
    /// <summary>
    /// Decoys dropped by the Duplicate face: they stand where they were dropped, slash everything in reach every
    /// Interval (enemies are pulled to them by the EnemySystem) and pop when their time or HP runs out.
    /// Boss-form decoys also fire the boss's pattern at the nearest enemy.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(EnemySystem))]
    [BurstCompile]
    public partial struct DecoySystem : ISystem
    {
        Random rng;
        EntityQuery enemyQ;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameClock>();
            state.RequireForUpdate<Prefabs>();
            rng = Random.CreateFromIndex(9091);
            enemyQ = SystemAPI.QueryBuilder().WithAll<Enemy, Pos, Health>().Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<GameClock>();
            if (clock.Running == 0) return;
            float dt = SystemAPI.Time.DeltaTime;
            var pf = SystemAPI.GetSingleton<Prefabs>();
            var stats = SystemAPI.GetSingleton<PlayerStats>();
            var ecb = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            var sfx = SystemAPI.GetSingletonBuffer<SfxEvent>();
            NativeArray<Pos> ep = default;
            bool slashed = false;

            foreach (var (decoy, pos, vis, e) in SystemAPI.Query<RefRW<Decoy>, RefRO<Pos>, RefRW<Visual>>().WithEntityAccess())
            {
                ref var d = ref decoy.ValueRW;
                ref var v = ref vis.ValueRW;
                float2 p = pos.ValueRO.Value;
                d.Life -= dt;
                if (d.Life <= 0f || d.Hp <= 0f)
                {
                    SpawnUtil.Burst(ecb, pf.Particle, p, d.Boss != 0 ? 22 : 10, d.Color, 7f, 0.25f, 0.55f, ref rng);
                    Fx.Shockwave(ecb, pf.Particle, p, 0.2f, 0.4f, d.Boss != 0 ? 4f : 2f, new float4(d.Color.xyz, 0.9f), 0.3f);
                    ecb.DestroyEntity(e);
                    continue;
                }

                // Readable state: dims as it is worn down, blinks in its last second.
                float hpFrac = math.saturate(d.Hp / math.max(1f, d.MaxHp));
                v.Color = new float4(math.lerp(d.Color.xyz * 0.45f, d.Color.xyz, hpFrac), d.Life < 1f && math.frac(d.Life * 6f) < 0.5f ? 0f : d.Color.w);

                d.Timer -= dt;
                if (d.Timer <= 0f)
                {
                    d.Timer = d.Interval;
                    d.Flip = (byte)(1 - d.Flip);
                    float a = rng.NextFloat(0f, 360f);
                    var z = ecb.Instantiate(pf.Zone);
                    ecb.SetComponent(z, new Pos { Value = p });
                    ecb.SetComponent(z, new DamageZone
                    {
                        Damage = d.Damage * stats.Might, Radius = d.Reach, Life = 0.12f, Flags = ZoneFlags.SingleTick, Knockback = 4f,
                        Dir = SpawnUtil.Dir(a), Color = new float4(d.Color.xyz, 0f), Vfx = ZoneVfx.Slash, VfxFlip = d.Flip,
                    });
                    ecb.SetComponent(z, new Visual { Mesh = (byte)ShapeId.Disc, Scale = new float3(d.Reach * 2f, 1f, d.Reach * 2f), Y = 0.05f, Color = new float4(d.Color.xyz, 0f) });
                    v.SquashAmp = 0.6f;
                    v.SquashT = 0f;
                    v.RotY = -math.radians(a);
                    slashed = true;
                }

                // Boss-form, ranged and enemy-form decoys also shoot at the nearest enemy.
                if (d.Gun.Pattern != (byte)PatternType.None)
                {
                    if (!ep.IsCreated) ep = enemyQ.ToComponentDataArray<Pos>(Allocator.Temp);
                    int best = -1;
                    float reach = d.Gun.Pattern == (byte)PatternType.Sandal ? 20f : 16f;
                    float bd = reach * reach;
                    for (int i = 0; i < ep.Length; i++)
                    {
                        float dd = math.distancesq(ep[i].Value, p);
                        if (dd < bd) { bd = dd; best = i; }
                    }
                    if (d.Gun.Pattern == (byte)PatternType.Sandal)
                    {
                        d.Gun.Timer -= dt;
                        if (d.Gun.Timer <= 0f && best >= 0)
                        {
                            d.Gun.Timer = d.Gun.Cooldown;
                            SpawnUtil.ThrowSandals(ecb, pf, d.Gun, p, ep[best].Value, d.Gun.Damage * stats.Might, 0f, new float4(d.Color.xyz, 1f));
                            v.SquashAmp = 0.8f;
                            v.SquashT = 0f;
                            sfx.Add(new SfxEvent { Id = Sfx.Heavy });
                        }
                    }
                    else if (SpawnUtil.TickShooter(ref d.Gun, dt, best >= 0))
                    {
                        float2 aim = SpawnUtil.SafeNormalize(ep[best].Value - p, new float2(1, 0));
                        var tpl = new Projectile { Kind = ProjKind.Normal, Life = 2f, Pierce = 1, Knockback = 0.8f, Homing = (byte)(d.Boss != 0 ? 0 : 1), TurnRate = 2.5f };
                        SpawnUtil.FireVolley(ecb, pf, ref d.Gun, p, aim, true, 0f, new float4(d.Color.xyz, 0.9f), 0.36f, ref rng, tpl);
                    }
                }
            }
            if (slashed) sfx.Add(new SfxEvent { Id = Sfx.Hit });
            if (ep.IsCreated) ep.Dispose();
        }
    }
}
