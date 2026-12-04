using DiceMania.Data;
using Unity.Entities;
using Unity.Mathematics;

namespace DiceMania.ECS
{
    /// <summary>Burst-compatible spawn helpers shared by systems (all spawns go through an ECB).</summary>
    public static class SpawnUtil
    {
        public static float2 Dir(float degrees)
        {
            math.sincos(math.radians(degrees), out float s, out float c);
            return new float2(c, s);
        }

        public static float Angle(float2 dir) => math.degrees(math.atan2(dir.y, dir.x));

        public static float2 SafeNormalize(float2 v, float2 fallback)
        {
            float l = math.length(v);
            return l > 1e-5f ? v / l : fallback;
        }

        public static Entity PlayerShot(EntityCommandBuffer ecb, Entity prefab, float2 pos, float2 dir, Projectile p,
            byte mesh, float size, float4 color)
        {
            var e = Pool.Take(ecb, prefab);
            ecb.SetComponent(e, new Pos { Value = pos });
            ecb.SetComponent(e, new Vel { Value = dir * p.Speed });
            ecb.SetComponent(e, p);
            ecb.SetComponent(e, new Radius { Value = size * 0.5f });
            float heading = -math.atan2(dir.y, dir.x);
            ecb.SetComponent(e, new Visual
            {
                Mesh = mesh, Fx = VisualFx.Trail, Scale = new float3(size), Y = 0.6f, RotY = heading, Heading = heading,
                TrailLen = math.min(1.8f, p.Speed * 0.05f), Spin = mesh == (byte)ShapeId.Cube ? 8f : 0f, Color = color,
            });
            return e;
        }

        public static void EnemyShot(EntityCommandBuffer ecb, Entity prefab, float2 pos, float2 dir, float speed, float damage,
            float life, float size, float4 color)
        {
            var e = Pool.Take(ecb, prefab);
            ecb.SetComponent(e, new Pos { Value = pos });
            ecb.SetComponent(e, new Vel { Value = dir * speed });
            ecb.SetComponent(e, new EnemyShot { Damage = damage, Life = life, Radius = size * 0.5f });
            ecb.SetComponent(e, new Visual { Mesh = Models.Table.EnemyBullet, Fx = VisualFx.Halo, Scale = new float3(size), Y = 0.6f, Color = color });
        }

        /// <summary>
        /// Fire one volley of a pattern. Player shots use <paramref name="playerTemplate"/>, enemy shots use damage/speed from the shooter.
        /// Returns the number of bullets spawned. Summon patterns spawn nothing (handled by callers).
        /// </summary>
        public static int FireVolley(EntityCommandBuffer ecb, in Prefabs pf, ref Shooter s, float2 origin, float2 aim, bool player,
            float enemyLife, float4 color, float size, ref Random rng, Projectile playerTemplate)
        {
            int n = 0;
            float baseAngle = Angle(aim);
            switch ((PatternType)s.Pattern)
            {
                case PatternType.Aimed:
                    Emit(ecb, pf, origin, Dir(baseAngle), player, ref s, enemyLife, color, size, playerTemplate); n = 1;
                    break;
                case PatternType.Spread:
                {
                    int c = math.max(1, s.Count);
                    float step = c > 1 ? s.Spread / (c - 1) : 0f;
                    float start = baseAngle - s.Spread * 0.5f;
                    for (int i = 0; i < c; i++) Emit(ecb, pf, origin, Dir(start + step * i), player, ref s, enemyLife, color, size, playerTemplate);
                    n = c;
                    break;
                }
                case PatternType.Ring:
                {
                    int c = math.max(1, s.Count);
                    float step = 360f / c;
                    for (int i = 0; i < c; i++) Emit(ecb, pf, origin, Dir(s.Angle + step * i), player, ref s, enemyLife, color, size, playerTemplate);
                    s.Angle += step * 0.5f;
                    n = c;
                    break;
                }
                case PatternType.Spiral:
                {
                    int c = math.max(1, s.Count);
                    float step = 360f / c;
                    for (int i = 0; i < c; i++) Emit(ecb, pf, origin, Dir(s.Angle + step * i), player, ref s, enemyLife, color, size, playerTemplate);
                    s.Angle += s.Spin;
                    n = c;
                    break;
                }
                case PatternType.Stream:
                {
                    // The scream: a cone of bullets that slowly swings toward the target (Spin = max turn in degrees per volley).
                    float delta = baseAngle - s.Angle;
                    delta -= 360f * math.floor((delta + 180f) / 360f);
                    float turn = s.Spin > 0f ? s.Spin : 3f;
                    s.Angle += math.clamp(delta, -turn, turn);
                    int c = math.max(1, s.Count);
                    for (int i = 0; i < c; i++)
                        Emit(ecb, pf, origin, Dir(s.Angle + rng.NextFloat(-0.5f, 0.5f) * s.Spread), player, ref s, enemyLife, color, size, playerTemplate);
                    n = c;
                    break;
                }
                case PatternType.Random:
                {
                    int c = math.max(1, s.Count);
                    for (int i = 0; i < c; i++)
                        Emit(ecb, pf, origin, Dir(baseAngle + rng.NextFloat(-s.Spread, s.Spread) * 0.5f), player, ref s, enemyLife, color, size, playerTemplate);
                    n = c;
                    break;
                }
            }
            return n;
        }

        /// <summary>
        /// Throw a huge sandal: it arcs to <paramref name="to"/> (telegraphed by a ring) and lands with a shockwave that hits
        /// every enemy in <paramref name="radius"/> for <paramref name="enemyDamage"/> and, for a boss's sandal, the hero for <paramref name="playerDamage"/>.
        /// </summary>
        public static void ThrowSandal(EntityCommandBuffer ecb, in Prefabs pf, float2 from, float2 to, float flight, float radius,
            float enemyDamage, float playerDamage, float4 color)
        {
            var z = ecb.Instantiate(pf.Zone);
            ecb.SetComponent(z, new Pos { Value = to });
            ecb.SetComponent(z, new DamageZone
            {
                Damage = enemyDamage, Radius = radius, Delay = flight, Life = 0.35f, Interval = 1f, Timer = 0f, Flags = ZoneFlags.SingleTick,
                Knockback = 9f, Color = new float4(color.xyz, 0.45f), Vfx = ZoneVfx.Sandal, PlayerDamage = playerDamage,
            });
            ecb.SetComponent(z, new Visual { Mesh = (byte)ShapeId.Ring, Scale = new float3(radius * 2f, 1f, radius * 2f), Y = 0.05f, Color = new float4(color.xyz, 0.4f) });
            Fx.ThrownSandal(ecb, pf.Particle, from, to, flight, math.clamp(radius * 0.55f, 1.2f, 4f), new float4(color.xyz, 0.35f));
        }

        /// <summary>
        /// A heavy enemy's ground slam: a pulsing ring for <paramref name="delay"/> seconds (the telegraph - step out of it),
        /// then a shockwave that hurts the hero inside <paramref name="radius"/>.
        /// </summary>
        public static void Slam(EntityCommandBuffer ecb, in Prefabs pf, float2 at, float radius, float delay, float playerDamage, float4 color)
        {
            var z = ecb.Instantiate(pf.Zone);
            ecb.SetComponent(z, new Pos { Value = at });
            ecb.SetComponent(z, new DamageZone
            {
                Damage = 0f, Radius = radius, Delay = delay, Life = 0.3f, Interval = 1f, Timer = 0f, Flags = ZoneFlags.SingleTick,
                Color = new float4(color.xyz, 0.45f), Vfx = ZoneVfx.Slam, PlayerDamage = playerDamage,
            });
            ecb.SetComponent(z, new Visual { Mesh = (byte)ShapeId.Ring, Scale = new float3(radius * 2f, 1f, radius * 2f), Y = 0.05f, Color = new float4(color.xyz, 0.4f) });
        }

        /// <summary>Flight time of a thrown sandal: farther throws take longer (0.7 - 1.6 s).</summary>
        public static float SandalFlight(float dist, float speed) => math.clamp(dist / math.max(4f, speed), 0.7f, 1.6f);

        /// <summary>Throw Count sandals at <paramref name="target"/>: one on it, the rest beside it (Spread = blast radius).</summary>
        public static void ThrowSandals(EntityCommandBuffer ecb, in Prefabs pf, in Shooter s, float2 from, float2 target, float enemyDamage,
            float playerDamage, float4 color)
        {
            float2 d = SafeNormalize(target - from, new float2(1f, 0f));
            float2 side = new float2(-d.y, d.x);
            float radius = s.Spread > 0f ? s.Spread : 4f;
            int c = math.max(1, s.Count);
            for (int i = 0; i < c; i++)
            {
                float k = i == 0 ? 0f : (i % 2 == 1 ? 1f : -1f) * ((i + 1) / 2) * radius * 1.5f;
                float2 to = target + side * k;
                ThrowSandal(ecb, pf, from, to, SandalFlight(math.distance(from, to), s.BulletSpeed), radius, enemyDamage, playerDamage, color);
            }
        }

        static void Emit(EntityCommandBuffer ecb, in Prefabs pf, float2 origin, float2 dir, bool player, ref Shooter s,
            float enemyLife, float4 color, float size, Projectile t)
        {
            if (player)
            {
                t.Speed = s.BulletSpeed;
                t.Damage = s.Damage;
                PlayerShot(ecb, pf.PlayerShot, origin + dir * 0.6f, dir, t, Models.Table.PlayerBullet, size, color);
            }
            else
            {
                EnemyShot(ecb, pf.EnemyShot, origin + dir * 0.5f, dir, s.BulletSpeed, s.Damage, enemyLife, size, color);
            }
        }

        /// <summary>
        /// Advance a shooter's timers. Returns true when a volley should be fired this frame.
        /// </summary>
        public static bool TickShooter(ref Shooter s, float dt, bool canFire)
        {
            if (s.Pattern == (byte)PatternType.None) return false;
            if (s.BurstLeft > 0)
            {
                s.BurstTimer -= dt;
                if (s.BurstTimer <= 0f)
                {
                    s.BurstLeft--;
                    s.BurstTimer = s.BurstInterval;
                    if (s.BurstLeft == 0) s.Timer = s.Cooldown;
                    return true;
                }
                return false;
            }
            s.Timer -= dt;
            if (s.Timer <= 0f && canFire)
            {
                s.BurstLeft = math.max(1, s.Bursts);
                s.BurstTimer = 0f;
                // Fire the first shot immediately.
                s.BurstLeft--;
                s.BurstTimer = s.BurstInterval;
                if (s.BurstLeft == 0) s.Timer = s.Cooldown;
                return true;
            }
            if (s.Timer < 0f) s.Timer = 0f;
            return false;
        }

        /// <summary>Debris burst that arcs, bounces and shrinks (see Fx.Debris).</summary>
        public static void Burst(EntityCommandBuffer ecb, Entity prefab, float2 pos, int count, float4 color, float speed, float size,
            float life, ref Random rng, byte mesh = (byte)ShapeId.Cube)
            => Fx.Debris(ecb, prefab, pos, 0.6f, count, color, speed, size, life, ref rng, mesh);

        public static void Pickup(EntityCommandBuffer ecb, Entity prefab, float2 pos, byte kind, float value, ref Random rng)
        {
            var e = ecb.Instantiate(prefab);
            float2 jitter = Dir(rng.NextFloat(0, 360)) * rng.NextFloat(0f, 0.6f);
            ecb.SetComponent(e, new Pos { Value = pos + jitter });
            ecb.SetComponent(e, new Vel { Value = jitter * 3f });
            ecb.SetComponent(e, new Pickup { Kind = kind, Value = value });
            float4 col; byte mesh; float scale;
            switch (kind)
            {
                case PickupKind.Gold: col = new float4(1f, 0.82f, 0.15f, 0.8f); mesh = Models.Table.Gold; scale = 0.38f; break;
                case PickupKind.Heal: col = new float4(0.3f, 1f, 0.4f, 0.9f); mesh = Models.Table.Heal; scale = 0.55f; break;
                case PickupKind.Chest: col = new float4(1f, 0.9f, 0.4f, 0.9f); mesh = Models.Table.Chest; scale = 0.9f; break;
                default:
                    mesh = Models.Table.Xp;
                    scale = value >= 10 ? 0.6f : value >= 3 ? 0.45f : 0.32f;
                    col = value >= 10 ? new float4(1f, 0.3f, 0.9f, 0.9f) : value >= 3 ? new float4(0.3f, 1f, 0.5f, 0.9f) : new float4(0.3f, 0.7f, 1f, 0.9f);
                    break;
            }
            byte fx = kind == PickupKind.Chest || kind == PickupKind.Heal || (kind == PickupKind.Xp && value >= 10) ? VisualFx.Halo : (byte)0;
            ecb.SetComponent(e, new Visual { Mesh = mesh, Fx = fx, Scale = new float3(scale), Y = 0.4f, Spin = 2.5f, Color = col });
        }

        public static Entity Zone(EntityCommandBuffer ecb, Entity prefab, float2 pos, DamageZone z)
        {
            var e = ecb.Instantiate(prefab);
            ecb.SetComponent(e, new Pos { Value = pos });
            ecb.SetComponent(e, z);
            ecb.SetComponent(e, new Visual { Mesh = (byte)ShapeId.Disc, Scale = new float3(z.Radius * 2f, 1f, z.Radius * 2f), Y = 0.05f, Color = z.Color });
            return e;
        }
    }
}
