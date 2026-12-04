using DiceMania.Data;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace DiceMania.ECS
{
    /// <summary>Moves the player, handles regen/invulnerability and the Copy transformation (look + borrowed attack).</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [BurstCompile]
    public partial struct PlayerSystem : ISystem
    {
        Random rng;

        static float LerpAngle(float a, float b, float t)
        {
            float d = b - a;
            d -= math.PI * 2f * math.round(d / (math.PI * 2f)); // shortest way round
            return a + d * t;
        }

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameClock>();
            state.RequireForUpdate<PlayerTag>();
            state.RequireForUpdate<Prefabs>();
            rng = Random.CreateFromIndex(1234);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<GameClock>();
            if (clock.Running == 0) return;
            float dt = SystemAPI.Time.DeltaTime;
            var stats = SystemAPI.GetSingleton<PlayerStats>();
            var buffs = SystemAPI.GetSingleton<Buffs>();
            var pf = SystemAPI.GetSingleton<Prefabs>();
            var ecb = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);

            foreach (var (pd, pos, vis, hp, copy) in SystemAPI.Query<RefRW<PlayerData>, RefRW<Pos>, RefRW<Visual>, RefRW<Health>, RefRW<CopyForm>>()
                         .WithAll<PlayerTag>())
            {
                ref var c = ref copy.ValueRW;
                bool copied = c.Time > 0f;

                // Dead: stay shattered (the GameDirector plays the death; don't re-show or move the body).
                if (hp.ValueRO.Value <= 0f)
                {
                    vis.ValueRW.Scale = float3.zero;
                    pd.ValueRW.Recoil = float2.zero;
                    continue;
                }

                float heroSize = clock.PlayerRadius * 2f;

                // Morph dash: a white streak straight into the locked target (the GameDirector keeps DashTarget on it).
                if (pd.ValueRO.DashTime > 0f)
                {
                    ref var dpd = ref pd.ValueRW;
                    float2 to = dpd.DashTarget - pos.ValueRO.Value;
                    float dl = math.length(to);
                    float step = dpd.DashSpeed * dt;
                    float2 ddir = dl > 1e-4f ? to / dl : dpd.AimDir;
                    pos.ValueRW.Value = dl <= step ? dpd.DashTarget : pos.ValueRO.Value + ddir * step;
                    dpd.DashTime = math.max(0f, dpd.DashTime - dt);
                    dpd.InvulnTimer = math.max(dpd.InvulnTimer, 0.35f);
                    dpd.Recoil = float2.zero;
                    ref var dv = ref vis.ValueRW;
                    float heading = -math.atan2(ddir.y, ddir.x);
                    dv.Mesh = copied ? c.Mesh : dpd.HeroMesh;
                    dv.Scale = new float3(heroSize * 1.45f, heroSize * 0.75f, heroSize * 0.75f); // stretched along the dash
                    dv.RotY = heading;
                    dv.Heading = heading;
                    dv.Fx = VisualFx.Trail;
                    dv.TrailLen = 3.2f;
                    dv.Color = new float4(1f, 1f, 1f, 1f);
                    dv.Flash = 1f;
                    continue;
                }

                float speed = pd.ValueRO.Speed * (copied ? c.SpeedMult : 1f);
                float2 move = pd.ValueRO.MoveInput;
                float ml = math.length(move);
                if (ml > 1f) move /= ml;
                // Recoil: shots and hits shove the hero; the impulse dies off fast so control stays tight.
                float2 recoil = pd.ValueRO.Recoil;
                float2 p = pos.ValueRO.Value + (move * speed + recoil) * dt;
                pd.ValueRW.Recoil = recoil * math.exp(-11f * dt);
                float lim = clock.ArenaHalf - 1f;
                pos.ValueRW.Value = math.clamp(p, -lim, lim);

                pd.ValueRW.InvulnTimer = math.max(0f, pd.ValueRO.InvulnTimer - dt);

                if (stats.Regen > 0f && hp.ValueRO.Value > 0f)
                    hp.ValueRW.Value = math.min(hp.ValueRO.Max, hp.ValueRO.Value + stats.Regen * dt);

                ref var v = ref vis.ValueRW;
                v.Fx = 0;
                // Face the cursor: snap most of the way within a few frames (reads as instant, without popping).
                float2 aim = pd.ValueRO.AimDir;
                float yaw = -math.atan2(aim.y, aim.x);
                v.RotY = LerpAngle(v.RotY, yaw, 1f - math.exp(-30f * dt));
                v.Heading = v.RotY;
                // Walking: a quick hop and squash per step, so the hero never looks frozen while moving.
                bool walking = ml > 0.1f;
                float stepPhase = clock.Time * 13f;
                float hop = walking ? math.abs(math.sin(stepPhase)) : 0f;
                if (copied)
                {
                    c.Time = math.max(0f, c.Time - dt);
                    const float squeeze = 0.1f, grow = 0.3f;
                    float mt = c.MorphT;
                    c.MorphT += dt;
                    if (mt < squeeze)
                    {
                        // Squeeze: the hero collapses into a ball of white light...
                        float k = mt / squeeze;
                        v.Mesh = pd.ValueRO.HeroMesh;
                        v.Scale = new float3(heroSize * math.lerp(1f, 0.3f, k));
                        v.Y = clock.PlayerRadius;
                        v.Color = new float4(1f, 1f, 1f, 1f);
                        v.Flash = 1f;
                        v.Spin = 0f;
                    }
                    else if (mt < squeeze + grow)
                    {
                        // ...and grows out of it in the enemy's shape, overshooting a little, the white fading into its colour.
                        float k = (mt - squeeze) / grow;
                        float back = 1f + 2.2f * math.pow(k - 1f, 3f) + 1.2f * math.pow(k - 1f, 2f); // ease-out-back
                        float sz = math.lerp(heroSize * 0.3f, c.Size, back);
                        v.Mesh = c.Mesh;
                        v.Scale = new float3(math.max(0.05f, sz));
                        v.Y = math.max(0.05f, sz) * 0.5f;
                        v.Color = math.lerp(new float4(1f, 1f, 1f, 1f), c.Color, k);
                        v.Flash = 1f - k;
                        v.Spin = 8f * (1f - k);
                    }
                    else
                    {
                        v.Mesh = c.Mesh;
                        v.Scale = new float3(c.Size);
                        v.Y = c.Size * 0.5f + hop * c.Size * 0.08f;
                        // Blink during the last 2 seconds as a warning.
                        bool blink = c.Time < 2f && math.frac(c.Time * 4f) < 0.5f;
                        v.Color = blink ? pd.ValueRO.BaseColor : c.Color;
                        v.Spin = 0f;
                    }

                    if (c.Gun.Pattern != (byte)PatternType.None)
                    {
                        if (SpawnUtil.TickShooter(ref c.Gun, dt, true))
                        {
                            var tpl = new Projectile
                            {
                                Kind = ProjKind.Normal, Life = 2.2f, Pierce = 1, Knockback = 0.8f,
                            };
                            c.Gun.Damage = c.BulletDamage * stats.Might;
                            c.Gun.BulletSpeed = c.BulletSpeed * stats.ProjSpeed;
                            SpawnUtil.FireVolley(ecb, pf, ref c.Gun, pos.ValueRO.Value, pd.ValueRO.AimDir, true, 0f,
                                new float4(c.Color.xyz, 0.9f), 0.35f, ref rng, tpl);
                        }
                    }
                }
                else
                {
                    v.Mesh = pd.ValueRO.HeroMesh;
                    float sq = walking ? 0.07f * (hop - 0.5f) : 0.025f * math.sin(clock.Time * 3f); // idle: breathing
                    v.Scale = new float3(heroSize * (1f - sq * 0.5f), heroSize * (1f + sq), heroSize * (1f - sq * 0.5f));
                    v.Y = clock.PlayerRadius + hop * heroSize * 0.14f;
                    v.Spin = 0f;
                    bool invuln = pd.ValueRO.InvulnTimer > 0f || buffs.Invuln > 0f;
                    bool blink = pd.ValueRO.InvulnTimer > 0f && math.frac(pd.ValueRO.InvulnTimer * 10f) < 0.5f;
                    float4 col = pd.ValueRO.BaseColor;
                    if (buffs.Invuln > 0f) col = new float4(1f, 0.85f, 0.4f, 1f);
                    v.Color = blink ? new float4(1, 1, 1, 1) : col;
                    if (!invuln) v.Color.w = 0.5f;
                }
            }
        }
    }
}
