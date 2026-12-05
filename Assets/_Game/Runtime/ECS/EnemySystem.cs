using DiceMania.Data;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace DiceMania.ECS
{
    /// <summary>Enemy steering behaviours, bullet patterns and boss phase cycling.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(WeaponSystem))]
    [BurstCompile]
    public partial struct EnemySystem : ISystem
    {
        Random rng;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameClock>();
            state.RequireForUpdate<PlayerTag>();
            state.RequireForUpdate<Prefabs>();
            rng = Random.CreateFromIndex(4242);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<GameClock>();
            if (clock.Running == 0) return;
            float dt = SystemAPI.Time.DeltaTime;
            float time = clock.Time;
            var pf = SystemAPI.GetSingleton<Prefabs>();
            var ecb = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            var requests = SystemAPI.GetSingletonBuffer<SpawnRequest>();
            var sfx = SystemAPI.GetSingletonBuffer<SfxEvent>();

            var player = SystemAPI.GetSingletonEntity<PlayerTag>();
            float2 ppos = SystemAPI.GetComponent<Pos>(player).Value;
            float2 heroLook = SystemAPI.GetComponent<PlayerData>(player).AimDir;
            const float SlamWindup = 0.85f, LungeTell = 0.3f, LungeTime = 0.42f;
            var copy = SystemAPI.GetComponent<CopyForm>(player);
            int disguisedAs = copy.Time > 0f ? copy.EnemyDef : -1;
            float lim = clock.ArenaHalf - 0.5f;
            bool anyShot = false;
            int muzzleBudget = 6;
            var noPlayerTpl = new Projectile();

            // ---------------- Bosses: cycle phases (writes the active pattern into Shooter) ----------------
            foreach (var (boss, gun, hp, phases, pos) in SystemAPI.Query<RefRW<BossState>, RefRW<Shooter>, RefRO<Health>, DynamicBuffer<BossPhase>, RefRO<Pos>>())
            {
                if (phases.Length == 0) continue;
                ref var b = ref boss.ValueRW;
                if (b.Enraged == 0 && hp.ValueRO.Value < hp.ValueRO.Max * 0.5f) b.Enraged = 1;
                b.Timer -= dt * (b.Enraged != 0 ? 1.3f : 1f);
                if (b.Timer <= 0f)
                {
                    b.Index = (b.Index + 1) % phases.Length;
                    var ph = phases[b.Index];
                    b.Timer = ph.Duration;
                    var g = ph.Gun;
                    if (b.Enraged != 0) g.Cooldown *= 0.7f;
                    g.Timer = 0.6f; // telegraph pause between phases
                    // The scream starts off to one side of the hero and sweeps in (readable, dodgeable).
                    if (g.Pattern == (byte)PatternType.Stream)
                        g.Angle = SpawnUtil.Angle(ppos - pos.ValueRO.Value) + (rng.NextFloat() < 0.5f ? 75f : -75f);
                    gun.ValueRW = g;
                }
                // Summon patterns: queue spawn requests for the GameDirector.
                ref var s = ref gun.ValueRW;
                if (s.Pattern == (byte)PatternType.Summon)
                {
                    s.Timer -= dt;
                    if (s.Timer <= 0f)
                    {
                        s.Timer = s.Cooldown;
                        requests.Add(new SpawnRequest { Def = s.SummonDef, Pos = pos.ValueRO.Value, Count = s.Count });
                    }
                }
                // Sandal: a huge sandal thrown at where the hero stands; it lands with a shockwave (hurts enemies too).
                else if (s.Pattern == (byte)PatternType.Sandal)
                {
                    s.Timer -= dt;
                    float2 bp0 = pos.ValueRO.Value;
                    if (s.Timer <= 0f && math.distance(bp0, ppos) <= s.Range)
                    {
                        s.Timer = s.Cooldown;
                        SpawnUtil.ThrowSandals(ecb, pf, s, bp0, ppos, s.Damage, s.Damage, new float4(1f, 0.55f, 0.35f, 1f));
                        sfx.Add(new SfxEvent { Id = Sfx.Heavy });
                    }
                }
            }

            // ---------------- Decoys (Duplicate face): enemies near one chase and hit it instead of the hero ----------------
            var decoyPos = new NativeList<float2>(Allocator.Temp);
            var decoyTaunt = new NativeList<float>(Allocator.Temp);
            var decoyEnt = new NativeList<Entity>(Allocator.Temp);
            foreach (var (d, dp, de) in SystemAPI.Query<RefRO<Decoy>, RefRO<Pos>>().WithEntityAccess())
            {
                if (d.ValueRO.Hp <= 0f || d.ValueRO.Life <= 0f) continue;
                decoyPos.Add(dp.ValueRO.Value);
                decoyTaunt.Add(d.ValueRO.Taunt);
                decoyEnt.Add(de);
            }
            var decoyDmg = new NativeArray<float>(decoyPos.Length, Allocator.Temp);
            float fireCap = clock.EnemyFireMaxDist > 0f ? clock.EnemyFireMaxDist : 999f;
            // Pathfinding: the hero's flow field (FlowFieldSystem) around the campus buildings and ponds.
            bool hasObstacles = SystemAPI.TryGetSingleton<CampusObstacles>(out var obstacles) && obstacles.Blob.IsCreated;

            // ---------------- All enemies: move + shoot ----------------
            foreach (var (enemy, pos, gun, hp, vis) in SystemAPI.Query<RefRW<Enemy>, RefRW<Pos>, RefRW<Shooter>, RefRO<Health>, RefRW<Visual>>())
            {
                if (hp.ValueRO.Value <= 0f) continue;
                ref var e = ref enemy.ValueRW;
                ref var v = ref vis.ValueRW;

                e.Push *= math.exp(-6f * dt);
                if (e.FreezeTimer > 0f)
                {
                    e.FreezeTimer -= dt;
                    v.Color = new float4(0.55f, 0.85f, 1f, 0.6f);
                    pos.ValueRW.Value = math.clamp(pos.ValueRO.Value + e.Push * dt, -lim, lim);
                    continue;
                }
                v.Color = e.BaseColor;

                float2 p = pos.ValueRO.Value;
                float2 target = ppos;
                int lure = -1;
                if (e.Boss == 0)
                {
                    float best = float.MaxValue;
                    for (int k = 0; k < decoyPos.Length; k++)
                    {
                        float dd = math.distancesq(decoyPos[k], p);
                        if (dd < decoyTaunt[k] * decoyTaunt[k] && dd < best) { best = dd; lure = k; }
                    }
                    if (lure >= 0) target = decoyPos[lure];
                }
                float2 to = target - p;
                float dist = math.length(to);
                float2 dir = dist > 1e-4f ? to / dist : new float2(1, 0);
                // Which way to walk: straight at the target when the way is clear, else along the flow field.
                float2 nav = lure < 0 && hasObstacles ? Navigate(obstacles.Blob, p, target, v.Scale.x * 0.5f, dir) : dir;
                float2 desired = float2.zero;
                e.StateTimer += dt;

                switch ((EnemyBehaviour)e.Behaviour)
                {
                    case EnemyBehaviour.Chaser:
                        desired = nav * e.Speed;
                        break;
                    case EnemyBehaviour.Keeper:
                    {
                        float2 side = new float2(-dir.y, dir.x) * (math.sin(e.Seed + time * 0.7f) > 0 ? 1f : -1f);
                        if (dist > e.PreferredRange + 1f) desired = nav * e.Speed;
                        else if (dist < e.PreferredRange - 1f) desired = -dir * e.Speed * 0.8f + side * e.Speed * 0.3f;
                        else desired = side * e.Speed * 0.6f;
                        break;
                    }
                    case EnemyBehaviour.Turret:
                        desired = dist > e.PreferredRange ? nav * e.Speed : float2.zero;
                        break;
                    case EnemyBehaviour.Rusher:
                    {
                        // Chase, and every ~3s dash at 3x speed for 0.5s.
                        float cycle = math.fmod(e.StateTimer + e.Seed, 3f);
                        bool dashing = cycle > 2.5f;
                        desired = nav * e.Speed * (dashing ? 3f : 1f);
                        if (dashing) v.Color = new float4(1f, 0.9f, 0.4f, 1f);
                        break;
                    }
                    case EnemyBehaviour.Swarm:
                    {
                        float2 side = new float2(-nav.y, nav.x);
                        desired = (nav + side * math.sin(time * 4f + e.Seed) * 0.6f) * e.Speed;
                        break;
                    }
                    case EnemyBehaviour.Bruiser:
                    {
                        // Heavy melee: plods in; in reach it stops, glows and slams (the ring shows where it will land).
                        float reach = math.max(1.5f, e.PreferredRange);
                        if (e.Windup > 0f)
                        {
                            e.Windup -= dt;
                            float k = 1f - math.saturate(e.Windup / SlamWindup);
                            v.Flash = math.max(v.Flash, k * 0.85f);
                            v.SquashAmp = math.max(v.SquashAmp, 0.15f * k);
                            if (e.Windup <= 0f) { v.SquashAmp = 0.9f; v.SquashT = 0f; }
                            break;
                        }
                        desired = nav * e.Speed;
                        e.AttackTimer -= dt;
                        if (e.AttackTimer <= 0f && dist < reach + v.Scale.x * 0.5f)
                        {
                            e.Windup = SlamWindup;
                            e.AttackTimer = e.AttackCooldown;
                            if (lure < 0)
                                SpawnUtil.Slam(ecb, pf, p + dir * v.Scale.x * 0.3f, reach, SlamWindup, math.max(1f, e.AttackDamage),
                                    new float4(0.85f, 0.25f, 0.2f, 1f));
                        }
                        break;
                    }
                    case EnemyBehaviour.Flanker:
                    {
                        // The betrayer: sneaks round behind the hero (opposite where they look), flashes, then lunges in.
                        if (e.Windup > 0f)
                        {
                            e.Windup -= dt;
                            if (e.Windup > LungeTime) { v.Flash = math.max(v.Flash, 0.7f); desired = float2.zero; }
                            else { desired = e.LungeDir * e.Speed * 3.4f; v.Color = new float4(1f, 0.95f, 0.85f, 1f); }
                            break;
                        }
                        float2 spot = lure >= 0 ? target : target - heroLook * 3.2f;
                        float2 ts = spot - p;
                        float ds = math.length(ts);
                        float2 side = new float2(-dir.y, dir.x) * (math.frac(e.Seed) < 0.5f ? 1f : -1f);
                        desired = (ds > 0.3f ? ts / ds : dir) * e.Speed + (dist < 4f ? side * e.Speed * 0.5f : float2.zero);
                        if (math.any(nav != dir)) desired = nav * e.Speed;   // cut off by a building: path round it first
                        e.AttackTimer -= dt;
                        bool behind = math.dot(SpawnUtil.SafeNormalize(p - target, dir), heroLook) < -0.25f || lure >= 0;
                        if (e.AttackTimer <= 0f && dist < 5.5f && (behind || e.AttackTimer < -4f))
                        {
                            e.Windup = LungeTell + LungeTime;
                            e.LungeDir = dir;
                            e.AttackTimer = e.AttackCooldown;
                        }
                        break;
                    }
                    case EnemyBehaviour.Boss:
                    {
                        float2 side = new float2(-dir.y, dir.x);
                        if (dist > e.PreferredRange) desired = nav * e.Speed;
                        else desired = side * e.Speed * 0.5f;
                        break;
                    }
                }

                pos.ValueRW.Value = math.clamp(p + (desired + e.Push) * dt, -lim, lim);
                float2 look = math.any(nav != dir) && math.lengthsq(desired) > 0.01f ? nav : dir;  // face the way they walk round a corner
                v.RotY = -math.atan2(look.y, look.x);
                if (lure >= 0 && dist < v.Scale.x * 0.5f + 0.6f) decoyDmg[lure] += e.ContactDamage * dt * 2f;

                // Shooting (enemies of the type the player copied are fooled and hold fire).
                ref var g = ref gun.ValueRW;
                if (g.Pattern == (byte)PatternType.Sandal && g.Timer < 0.45f) v.Flash = math.max(v.Flash, (0.45f - math.max(0f, g.Timer)) * 1.6f); // wind-up
                if (g.Pattern == (byte)PatternType.None || g.Pattern == (byte)PatternType.Summon || g.Pattern == (byte)PatternType.Sandal) continue;
                // Only from about the edge of the screen inwards, so bullets never come out of nowhere.
                bool canFire = dist <= (e.Boss != 0 ? g.Range : math.min(g.Range, fireCap)) && e.Def != disguisedAs;
                // Wind-up (anticipation): slow shooters brighten just before a volley so it can be read and dodged.
                if (canFire && g.Cooldown >= 0.8f && g.BurstLeft == 0 && g.Timer < 0.3f)
                    v.Flash = math.max(v.Flash, (0.3f - math.max(0f, g.Timer)) * 1.4f);
                if (SpawnUtil.TickShooter(ref g, dt, canFire))
                {
                    float4 bc = e.Boss != 0 ? new float4(1f, 0.35f, 0.85f, 1f) : new float4(1f, 0.2f, 0.25f, 1f);
                    float size = e.Boss != 0 ? 0.42f : 0.3f;
                    SpawnUtil.FireVolley(ecb, pf, ref g, pos.ValueRO.Value, dir, false, clock.EnemyBulletLife, bc, size, ref rng, noPlayerTpl);
                    anyShot = true;
                    if (g.Cooldown >= 0.5f)
                    {
                        v.SquashAmp = math.max(v.SquashAmp, 0.3f);
                        v.SquashT = 0f;
                    }
                    if (g.Pattern == (byte)PatternType.Stream && rng.NextFloat() < 0.3f)
                        Fx.Shockwave(ecb, pf.Particle, pos.ValueRO.Value + SpawnUtil.Dir(g.Angle) * (v.Scale.x * 0.5f + 0.4f), 0.8f, 0.3f, 2.6f,
                            new float4(0.85f, 0.9f, 1f, 0.55f), 0.3f);
                    if (muzzleBudget-- > 0)
                        Fx.Glow(ecb, pf.Particle, pos.ValueRO.Value + dir * (v.Scale.x * 0.5f + 0.2f), 0.6f, 1f + size, new float4(bc.xyz, 0.8f), 0.07f);
                }
            }
            if (anyShot) sfx.Add(new SfxEvent { Id = Sfx.EnemyShoot });

            for (int k = 0; k < decoyEnt.Length; k++)
            {
                if (decoyDmg[k] <= 0f) continue;
                var d = SystemAPI.GetComponent<Decoy>(decoyEnt[k]);
                d.Hp -= decoyDmg[k];
                SystemAPI.SetComponent(decoyEnt[k], d);
            }
            decoyPos.Dispose(); decoyTaunt.Dispose(); decoyEnt.Dispose(); decoyDmg.Dispose();
        }

        /// <summary>
        /// The direction an enemy at <paramref name="p"/> walks to reach <paramref name="target"/> (the hero): straight
        /// at them when nothing is in the way or they are close, otherwise the flow field's way round the buildings.
        /// </summary>
        static float2 Navigate(BlobAssetReference<ObstacleBlob> blob, float2 p, float2 target, float radius, float2 direct)
        {
            if (math.distancesq(p, target) < 2.5f * 2.5f) return direct;
            ref var ob = ref blob.Value;
            if (FlowField.ClearLine(ref ob, p, target, radius)) return direct;
            return FlowField.Sample(p, out var flow) ? flow : direct;
        }
    }
}
