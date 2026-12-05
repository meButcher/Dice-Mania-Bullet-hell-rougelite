using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Presentation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace DiceMania.Game
{
    /// <summary>
    /// Managed helper around the default ECS world: creates singletons and prefabs, spawns enemies / player,
    /// reads + clears event buffers. Entities are created from code (no SubScenes) so Web builds stay simple.
    /// </summary>
    public class EcsBridge
    {
        public EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;
        public Entity Singleton { get; private set; }
        public Entity Player { get; private set; }
        /// <summary>The current hero's model (also worn by its clones and decoys); 0 = not spawned yet.</summary>
        public byte HeroMesh { get; private set; }
        public Prefabs Prefabs { get; private set; }

        EntityQuery enemyQ, cloneQ, decoyQ, gameplayQ, enemyShotQ, decorQ, orbiterQ, auraQ, pickupQ;

        public bool Ready => World.DefaultGameObjectInjectionWorld != null && Singleton != Entity.Null;

        public void Init()
        {
            var em = Em;
            Singleton = em.CreateEntity(typeof(GameClock), typeof(PlayerStats), typeof(Buffs), typeof(GameEvents), typeof(Prefabs), typeof(Feel));
            em.AddBuffer<DamageNumber>(Singleton);
            em.AddBuffer<SpawnRequest>(Singleton);
            em.AddBuffer<SfxEvent>(Singleton);
            em.AddBuffer<KillEvent>(Singleton);
            em.SetName(Singleton, "DiceManiaSingleton");

            var pf = new Prefabs
            {
                PlayerShot = MakePrefab(typeof(Pos), typeof(Vel), typeof(Radius), typeof(Visual), typeof(Projectile)),
                EnemyShot = MakePrefab(typeof(Pos), typeof(Vel), typeof(Visual), typeof(EnemyShot)),
                Pickup = MakePrefab(typeof(Pos), typeof(Vel), typeof(Visual), typeof(Pickup)),
                Particle = MakePrefab(typeof(Pos), typeof(Vel), typeof(Visual), typeof(Particle)),
                Zone = MakePrefab(typeof(Pos), typeof(Visual), typeof(DamageZone)),
                Enemy = MakePrefab(typeof(Pos), typeof(Radius), typeof(Visual), typeof(Health), typeof(Enemy), typeof(Shooter)),
                Orbiter = MakePrefab(typeof(Pos), typeof(Radius), typeof(Visual), typeof(Projectile), typeof(Orbiter)),
                Clone = MakePrefab(typeof(Pos), typeof(Visual), typeof(CloneUnit)),
                Decoy = MakePrefab(typeof(Pos), typeof(Visual), typeof(Decoy)),
            };
            Prefabs = pf;
            em.SetComponentData(Singleton, pf);

            // Object pool for the most-spawned entities (see ECS/Pool.cs): pooled twins of the bullet / particle prefabs,
            // pre-warmed so the first big fights reuse parked entities instead of creating them.
            var pooledShot = MakePrefab(typeof(Pos), typeof(Vel), typeof(Radius), typeof(Visual), typeof(Projectile), typeof(Pooled));
            var pooledEnemyShot = MakePrefab(typeof(Pos), typeof(Vel), typeof(Visual), typeof(EnemyShot), typeof(Pooled));
            var pooledParticle = MakePrefab(typeof(Pos), typeof(Vel), typeof(Visual), typeof(Particle), typeof(Pooled));
            em.SetComponentData(pooledShot, new Pooled { Kind = PoolKind.PlayerShot });
            em.SetComponentData(pooledEnemyShot, new Pooled { Kind = PoolKind.EnemyShot });
            em.SetComponentData(pooledParticle, new Pooled { Kind = PoolKind.Particle });
            Pool.Init(pf.PlayerShot, pooledShot, pf.EnemyShot, pooledEnemyShot, pf.Particle, pooledParticle);
            Prewarm<Projectile>(pooledShot, (int)GameDatabase.Cfg("PoolPlayerShots", 256));
            Prewarm<EnemyShot>(pooledEnemyShot, (int)GameDatabase.Cfg("PoolEnemyShots", 384));
            Prewarm<Particle>(pooledParticle, (int)GameDatabase.Cfg("PoolParticles", 1536));
            PreloadModels();

            enemyQ = em.CreateEntityQuery(ComponentType.ReadOnly<Enemy>(), ComponentType.ReadOnly<Pos>(), ComponentType.ReadOnly<Health>());
            cloneQ = em.CreateEntityQuery(ComponentType.ReadOnly<CloneUnit>());
            decoyQ = em.CreateEntityQuery(ComponentType.ReadOnly<Decoy>(), ComponentType.ReadOnly<Pos>());
            enemyShotQ = em.CreateEntityQuery(ComponentType.ReadOnly<EnemyShot>());
            decorQ = em.CreateEntityQuery(ComponentType.ReadOnly<Decor>());
            orbiterQ = em.CreateEntityQuery(ComponentType.ReadOnly<Orbiter>());
            pickupQ = em.CreateEntityQuery(ComponentType.ReadOnly<Pickup>());
            auraQ = em.CreateEntityQuery(ComponentType.ReadOnly<DamageZone>());
            gameplayQ = em.CreateEntityQuery(new EntityQueryDesc
            {
                Any = new ComponentType[]
                {
                    typeof(Enemy), typeof(Projectile), typeof(EnemyShot), typeof(Pickup), typeof(Particle),
                    typeof(DamageZone), typeof(CloneUnit), typeof(Decoy), typeof(PlayerTag), typeof(PlayerGun),
                },
            });
        }

        /// <summary>Create <paramref name="count"/> parked pool entities in one batch (PoolSystem lists them next frame).</summary>
        void Prewarm<T>(Entity pooledPrefab, int count) where T : unmanaged, IComponentData, IEnableableComponent
        {
            if (count <= 0) return;
            var em = Em;
            using (var ents = new NativeArray<Entity>(count, Allocator.Temp))
            {
                em.Instantiate(pooledPrefab, ents);
                for (int i = 0; i < ents.Length; i++)
                {
                    em.SetComponentEnabled<Visual>(ents[i], false);
                    em.SetComponentEnabled<T>(ents[i], false);
                }
            }
        }

        /// <summary>
        /// Load every model up front. Models were loaded the first time something used them, so the first enemy of a new
        /// type (a wave event, a boss) loaded its prefab and rebuilt its outline mesh mid-fight: a hitch.
        /// </summary>
        void PreloadModels()
        {
            foreach (var def in GameDatabase.Enemies) EnemyModel(def);
            foreach (var name in new[] { "Player", "Gun", "Clone", "Decoy", "Missile" }) RenderAssets.ModelId(name, ShapeId.Sphere);
        }

        Entity MakePrefab(params ComponentType[] types)
        {
            var e = Em.CreateEntity(types);
            Em.AddComponent<Prefab>(e);
            return e;
        }

        public T Get<T>() where T : unmanaged, IComponentData => Em.GetComponentData<T>(Singleton);
        public void Set<T>(T v) where T : unmanaged, IComponentData => Em.SetComponentData(Singleton, v);

        public void ApplyConfig(bool running)
        {
            var c = Get<GameClock>();
            c.Running = (byte)(running ? 1 : 0);
            c.ArenaHalf = GameDatabase.Cfg("ArenaHalfSize", 55);
            c.EnemyBulletLife = GameDatabase.Cfg("EnemyBulletLife", 6);
            c.PlayerRadius = GameDatabase.Cfg("PlayerRadius", 0.5f);
            c.CritMult = GameDatabase.Cfg("CritMultiplier", 2);
            c.HealPickupChance = GameDatabase.Cfg("HealPickupChance", 0.004f);
            c.HealPickupAmount = GameDatabase.Cfg("HealPickupAmount", 20);
            c.ChestGold = GameDatabase.Cfg("ChestGold", 20);
            c.MagnetSpeed = GameDatabase.Cfg("MagnetSpeed", 24);
            c.InvulnTime = GameDatabase.Cfg("PlayerInvulnTime", 0.6f);
            c.EnemyFireMaxDist = GameDatabase.Cfg("EnemyFireMaxDistance", 17);
            Set(c);

            Set(new Feel
            {
                HitStopHurt = GameDatabase.Cfg("HitStopHurt", 0.08f),
                HitStopKill = GameDatabase.Cfg("HitStopKill", 0.025f),
                HitStopElite = GameDatabase.Cfg("HitStopElite", 0.06f),
                HitStopBoss = GameDatabase.Cfg("HitStopBoss", 0.35f),
                CorpseFreeze = GameDatabase.Cfg("CorpseFreeze", 0.07f),
                CorpseThrow = GameDatabase.Cfg("CorpseThrow", 13f),
                SplatLife = GameDatabase.Cfg("SplatLife", 14f),
                ShellLife = GameDatabase.Cfg("ShellLife", 8f),
                Recoil = GameDatabase.Cfg("Recoil", 1f),
                Kick = GameDatabase.Cfg("CameraKick", 1f),
                Shake = GameDatabase.Cfg("ScreenShake", 1f),
            });
        }

        public void SetRunning(bool running)
        {
            var c = Get<GameClock>();
            c.Running = (byte)(running ? 1 : 0);
            Set(c);
        }

        // ------------------------------------------------------------------ player

        public void SpawnPlayer(CharacterDef ch, float maxHp)
        {
            var em = Em;
            Player = em.CreateEntity(typeof(PlayerTag), typeof(Pos), typeof(Radius), typeof(Visual), typeof(Health), typeof(PlayerData), typeof(CopyForm));
            em.AddBuffer<WeaponSlot>(Player);
            em.SetName(Player, "Player");
            float r = GameDatabase.Cfg("PlayerRadius", 0.5f);
            var col = new float4(ch.Color.r, ch.Color.g, ch.Color.b, 0.5f);
            em.SetComponentData(Player, new Pos { Value = float2.zero });
            em.SetComponentData(Player, new Radius { Value = r });
            // Each hero has its own figure (Models/Hero_<id>); the plain student (Models/Player) if it is missing.
            byte hero = RenderAssets.ModelId("Hero_" + ch.Id, (ShapeId)255);
            if (hero == 255) hero = RenderAssets.ModelId("Player", ShapeId.Sphere);
            HeroMesh = hero;
            em.SetComponentData(Player, new Visual { Mesh = hero, Scale = new float3(r * 2), Y = r, Color = col });
            em.SetComponentData(Player, new Health { Value = maxHp, Max = maxHp });
            em.SetComponentData(Player, new PlayerData { Speed = ch.MoveSpeed, AimDir = new float2(1, 0), BaseColor = col, HeroMesh = hero });

            // The little gun that kicks back and flashes on every shot.
            var gun = em.CreateEntity(typeof(Pos), typeof(Visual), typeof(PlayerGun));
            em.SetName(gun, "PlayerGun");
            em.SetComponentData(gun, new Pos { Value = new float2(0.68f, 0f) });
            em.SetComponentData(gun, new PlayerGun { Dir = new float2(1, 0) });
            em.SetComponentData(gun, new Visual
            {
                Mesh = RenderAssets.ModelId("Gun", ShapeId.Cube), Scale = new float3(0.5f, 0.2f, 0.2f), Y = 0.55f, Color = new float4(0.85f, 0.92f, 1f, 0.35f),
            });
        }

        /// <summary>Hides the hero's gun right away (death); the WeaponSystem keeps it hidden afterwards.</summary>
        public void HideGun()
        {
            ForGun((ref PlayerGun g, ref Visual v) => v.Scale = float3.zero);
        }

        delegate void GunAction(ref PlayerGun gun, ref Visual vis);

        void ForGun(GunAction action)
        {
            var q = Em.CreateEntityQuery(typeof(PlayerGun), typeof(Visual));
            using (var ents = q.ToEntityArray(Allocator.Temp))
                foreach (var e in ents)
                {
                    var g = Em.GetComponentData<PlayerGun>(e);
                    var v = Em.GetComponentData<Visual>(e);
                    action(ref g, ref v);
                    Em.SetComponentData(e, g);
                    Em.SetComponentData(e, v);
                }
        }

        /// <summary>The cube beside the hero shows the current ability: its colour, dim while recharging, flash when ready.</summary>
        public void SetGunStyle(float4 color, float flash)
        {
            ForGun((ref PlayerGun g, ref Visual v) => { v.Color = color; v.Flash = math.max(v.Flash, flash); });
        }

        /// <summary>Kick the hero's gun back along <paramref name="dir"/> (managed abilities like Bullet / Melee).</summary>
        public void KickGun(float2 dir)
        {
            ForGun((ref PlayerGun g, ref Visual v) => { g.Dir = dir; g.Kick = 1f; });
        }

        public void AddRecoil(float2 impulse)
        {
            if (Player == Entity.Null) return;
            var pd = Em.GetComponentData<PlayerData>(Player);
            pd.Recoil += impulse;
            Em.SetComponentData(Player, pd);
        }

        public float2 AimDir => Player != Entity.Null ? Em.GetComponentData<PlayerData>(Player).AimDir : new float2(1f, 0f);

        public void SetShotScale(Entity shot, float3 scale)
        {
            var v = Em.GetComponentData<Visual>(shot);
            v.Scale = scale;
            Em.SetComponentData(shot, v);
        }

        public float2 PlayerPos => Player != Entity.Null && Em.Exists(Player) ? Em.GetComponentData<Pos>(Player).Value : float2.zero;
        public Health PlayerHealth => Em.GetComponentData<Health>(Player);
        public void SetPlayerHealth(Health h) => Em.SetComponentData(Player, h);
        public CopyForm PlayerCopy => Em.GetComponentData<CopyForm>(Player);

        public void SetPlayerInput(float2 move, float2 aimPoint)
        {
            var pd = Em.GetComponentData<PlayerData>(Player);
            pd.MoveInput = move;
            float2 p = PlayerPos;
            float2 d = aimPoint - p;
            if (math.lengthsq(d) > 0.01f) pd.AimDir = math.normalize(d);
            pd.AimPoint = aimPoint;
            Em.SetComponentData(Player, pd);
        }

        // ------------------------------------------------------------------ enemies

        public int EnemyCount => enemyQ.CalculateEntityCount();

        public Entity SpawnEnemy(EnemyDef def, float2 pos, bool elite, float hpMult, float dmgMult, float speedMult)
        {
            var em = Em;
            var e = em.Instantiate(Prefabs.Enemy);
            float size = def.Size * (elite ? GameDatabase.Cfg("EliteSizeMult", 1.45f) : 1f);
            float hp = def.HP * hpMult * (elite ? GameDatabase.Cfg("EliteHpMult", 4) : 1f);
            float dmg = dmgMult * (elite ? GameDatabase.Cfg("EliteDamageMult", 1.5f) : 1f);
            var col = new float4(def.Color.r, def.Color.g, def.Color.b, elite ? 0.75f : def.IsBoss ? 0.45f : 0.3f);
            if (elite) col.xyz = math.lerp(col.xyz, new float3(1f, 0.9f, 0.3f), 0.35f);

            em.SetComponentData(e, new Pos { Value = pos });
            em.SetComponentData(e, new Radius { Value = size * 0.5f });
            em.SetComponentData(e, new Health { Value = hp, Max = hp });
            em.SetComponentData(e, new Visual { Mesh = EnemyModel(def), Scale = new float3(size), Y = size * 0.5f, Color = col });
            em.SetComponentData(e, new Enemy
            {
                Def = def.Index, Behaviour = (byte)def.Behaviour, Speed = def.Speed * speedMult,
                ContactDamage = def.ContactDamage * dmg, PreferredRange = def.PreferredRange,
                Elite = (byte)(elite ? 1 : 0), Boss = (byte)(def.IsBoss ? 1 : 0),
                Xp = def.XP * (elite ? 5 : 1), GoldChance = elite ? 1f : def.GoldChance, Gold = def.Gold * (elite ? 3 : 1),
                Score = def.Score * (elite ? 5 : 1),
                SplitDef = GameDatabase.Enemy(def.SplitInto)?.Index ?? -1, SplitCount = def.SplitCount,
                BaseColor = col, Seed = UnityEngine.Random.value * 100f,
                // Bruiser / Flanker: FireCooldown = time between slams / lunges, BulletDamage = slam damage, PreferredRange = slam radius.
                AttackCooldown = math.max(0.8f, def.FireCooldown), AttackTimer = UnityEngine.Random.Range(0.8f, 2f),
                AttackDamage = def.BulletDamage * dmg, Heft = math.max(1f, size * 0.75f),
            });
            var gun = MakeShooter(def, def.Pattern, dmg);
            gun.Timer = UnityEngine.Random.Range(0.5f, math.max(0.6f, gun.Cooldown));
            em.SetComponentData(e, gun);

            if (def.IsBoss)
            {
                em.AddComponentData(e, new BossState { Index = -1, Timer = 0f });
                var buf = em.AddBuffer<BossPhase>(e);
                foreach (var ph in def.BossPhases)
                    buf.Add(new BossPhase { Gun = MakeShooter(def, ph.Pattern, dmg), Duration = ph.Duration });
            }
            return e;
        }

        /// <summary>The enemy's model: Models/&lt;Model column&gt; or Models/Enemy_&lt;id&gt;, falling back to its Shape.</summary>
        public static byte EnemyModel(EnemyDef def)
        {
            if (modelCache.TryGetValue(def, out byte id)) return id;   // no string building per spawn
            id = RenderAssets.ModelId(string.IsNullOrEmpty(def.Model) ? "Enemy_" + def.Id : def.Model, def.Shape);
            modelCache[def] = id;
            return id;
        }

        static readonly System.Collections.Generic.Dictionary<EnemyDef, byte> modelCache = new System.Collections.Generic.Dictionary<EnemyDef, byte>();

        /// <summary>Forget cached model ids (after a data hot-reload creates new EnemyDefs).</summary>
        public static void ClearModelCache() => modelCache.Clear();

        public static Shooter MakeShooter(EnemyDef def, PatternDef p, float dmgMult)
        {
            if (p == null) return new Shooter { Pattern = (byte)PatternType.None };
            var s = new Shooter
            {
                Pattern = (byte)p.Type, Count = p.Count, Spread = p.Spread, Spin = p.Spin,
                BulletSpeed = def.BulletSpeed * p.SpeedMult, Damage = def.BulletDamage * dmgMult,
                Cooldown = p.Cooldown > 0f ? p.Cooldown : def.FireCooldown > 0.05f ? def.FireCooldown : FallbackCooldown(p.Type),
                Bursts = math.max(1, p.Bursts), BurstInterval = p.BurstInterval, Range = def.Range,
                SummonDef = GameDatabase.Enemy(p.SummonEnemy)?.Index ?? -1,
            };
            if (p.Type == PatternType.Summon) s.Count = math.max(1, p.Count);
            if (p.Type == PatternType.Sandal) { s.Damage *= GameDatabase.Cfg("SandalDamageMult", 2f); s.Range = math.max(s.Range, 26f); }
            if (p.Type == PatternType.Stream) s.Damage *= GameDatabase.Cfg("StreamDamageMult", 0.5f);
            return s;
        }

        /// <summary>
        /// Rate of fire when neither the pattern nor the enemy sets one (enemies that never shoot, like the Cursed Doll,
        /// still have a pattern to copy with Morph / clones / decoys). Without this the gun would fire every frame.
        /// </summary>
        public static float FallbackCooldown(PatternType t)
        {
            switch (t)
            {
                case PatternType.Aimed: return GameDatabase.Cfg("FallbackCooldownAimed", 0.5f);
                case PatternType.Spread: return GameDatabase.Cfg("FallbackCooldownSpread", 0.8f);
                case PatternType.Spiral: return 0.2f;
                default: return GameDatabase.Cfg("FallbackCooldownRing", 1f);
            }
        }

        /// <summary>Finds the first living boss. Returns false if none.</summary>
        public bool FindBoss(out Health hp, out int def)
        {
            hp = default; def = -1;
            using (var en = enemyQ.ToComponentDataArray<Enemy>(Allocator.Temp))
            using (var h = enemyQ.ToComponentDataArray<Health>(Allocator.Temp))
            {
                for (int i = 0; i < en.Length; i++)
                {
                    if (en[i].Boss != 0 && h[i].Value > 0f) { hp = h[i]; def = en[i].Def; return true; }
                }
            }
            return false;
        }

        public NativeArray<Entity> EnemyEntities(Allocator a) => enemyQ.ToEntityArray(a);
        public NativeArray<Pos> EnemyPositions(Allocator a) => enemyQ.ToComponentDataArray<Pos>(a);

        public void KillAllEnemies(bool particles)
        {
            var em = Em;
            using (var ents = enemyQ.ToEntityArray(Allocator.Temp))
            using (var pos = enemyQ.ToComponentDataArray<Pos>(Allocator.Temp))
            {
                if (particles)
                {
                    var ecbRng = Unity.Mathematics.Random.CreateFromIndex((uint)Time.frameCount + 1);
                    var ecb = new EntityCommandBuffer(Allocator.Temp);
                    for (int i = 0; i < ents.Length; i++)
                    {
                        var vis = em.GetComponentData<Visual>(ents[i]);
                        SpawnUtil.Burst(ecb, Prefabs.Particle, pos[i].Value, 4, vis.Color, 6f, 0.25f, 0.5f, ref ecbRng);
                    }
                    ecb.Playback(em);
                    ecb.Dispose();
                }
                em.DestroyEntity(ents);
            }
            em.DestroyEntity(enemyShotQ);
            Pool.ClearFree();
        }

        public void MagnetAllPickups()
        {
            var b = Get<Buffs>();
            b.MagnetPulse = 1;
            Set(b);
        }

        public int PickupCount => pickupQ.CalculateEntityCount();

        public void ClearRun()
        {
            Em.DestroyEntity(gameplayQ);
            Pool.ClearFree();
            Player = Entity.Null;
            Em.GetBuffer<DamageNumber>(Singleton).Clear();
            Em.GetBuffer<SpawnRequest>(Singleton).Clear();
            Em.GetBuffer<SfxEvent>(Singleton).Clear();
            Em.GetBuffer<KillEvent>(Singleton).Clear();
            Set(new GameEvents());
            Set(new Buffs());
        }

        // ------------------------------------------------------------------ weapons

        public void SetWeapons(RunState run)
        {
            var em = Em;
            // Keep timers of existing slots where possible.
            var old = em.GetBuffer<WeaponSlot>(Player).ToNativeArray(Allocator.Temp);
            var slots = new NativeList<WeaponSlot>(Allocator.Temp);
            em.DestroyEntity(orbiterQ);
            // Remove aura zones (they are re-created below).
            using (var zones = auraQ.ToEntityArray(Allocator.Temp))
                foreach (var z in zones)
                    if ((em.GetComponentData<DamageZone>(z).Flags & ZoneFlags.Aura) != 0 && em.GetComponentData<DamageZone>(z).Life < 0f)
                        em.DestroyEntity(z);

            for (int i = 0; i < run.Weapons.Count; i++)
            {
                var ow = run.Weapons[i];
                var d = ow.Def;
                int l = ow.Level;
                var slot = new WeaponSlot
                {
                    Kind = (byte)d.Kind,
                    Damage = Lvl.At(d.Damage, d.DamagePerLevel, l) * run.Might,
                    Cooldown = math.max(0.05f, d.Cooldown * math.max(0.2f, 1f - d.CooldownReductionPerLevel * (l - 1)) * run.CooldownMult),
                    Count = math.max(d.Kind == WeaponKind.Aura ? 0 : 1, Lvl.AtInt(d.Count, d.CountPerLevel, l) + (d.Kind == WeaponKind.Aura ? 0 : run.ProjectileCount)),
                    Speed = d.Speed * (d.Kind == WeaponKind.Orbit ? 1f : run.ProjectileSpeed),
                    Pierce = Lvl.AtInt(d.Pierce, d.PiercePerLevel, l),
                    Area = Lvl.At(d.Area, d.AreaPerLevel, l) * run.Area,
                    Life = d.Life * run.Duration,
                    Knockback = d.Knockback,
                    Color = new float4(d.Color.r, d.Color.g, d.Color.b, 0.7f),
                    Evolved = (byte)(d.IsEvolution ? 1 : 0),
                    Timer = i < old.Length ? old[i].Timer : 0.3f,
                    Recoil = d.Recoil, Kick = d.Kick, Shake = d.Shake, Shell = (byte)math.clamp(d.Shell, 0, 2),
                };
                slots.Add(slot);

                if (d.Kind == WeaponKind.Orbit)
                {
                    for (int k = 0; k < slot.Count; k++)
                    {
                        var e = em.Instantiate(Prefabs.Orbiter);
                        // Dice shields: flat plates facing outward that block enemy bullets and bounce enemies back.
                        float size = 0.55f * math.sqrt(run.Area);
                        em.SetComponentData(e, new Pos { Value = PlayerPos });
                        em.SetComponentData(e, new Radius { Value = size * 0.9f });
                        em.SetComponentData(e, new Visual
                        {
                            Mesh = (byte)ShapeId.Cube, Scale = new float3(size * 0.32f, size * 1.25f, size * 1.8f), Y = 0.7f,
                            Color = new float4(slot.Color.xyz, 0.85f), Fx = VisualFx.Halo,
                        });
                        em.SetComponentData(e, new Projectile
                        {
                            Kind = ProjKind.Orbit, Damage = slot.Damage, Life = 1e9f, Pierce = 9999, Knockback = slot.Knockback,
                        });
                        em.SetComponentData(e, new Orbiter
                        {
                            Angle = k * math.PI * 2f / slot.Count, Distance = slot.Area, AngularSpeed = slot.Speed,
                        });
                    }
                }
                else if (d.Kind == WeaponKind.Aura)
                {
                    var z = em.Instantiate(Prefabs.Zone);
                    var zone = new DamageZone
                    {
                        Damage = slot.Damage, Interval = slot.Cooldown, Timer = slot.Cooldown, Radius = slot.Area, Life = -1f,
                        Follow = 1, Flags = ZoneFlags.Aura, Knockback = slot.Knockback, Color = new float4(slot.Color.xyz, 0.35f),
                        Lifesteal = d.IsEvolution ? 0.02f : 0f,
                    };
                    em.SetComponentData(z, new Pos { Value = PlayerPos });
                    em.SetComponentData(z, zone);
                    em.SetComponentData(z, new Visual { Mesh = (byte)ShapeId.Ring, Scale = new float3(slot.Area * 2f, 1, slot.Area * 2f), Y = 0.05f, Color = zone.Color });
                }
            }
            var buf = em.GetBuffer<WeaponSlot>(Player);
            buf.Clear();
            for (int i = 0; i < slots.Length; i++) buf.Add(slots[i]);
            old.Dispose();
            slots.Dispose();
        }

        public void PushStats(RunState run)
        {
            Set(new PlayerStats
            {
                Might = run.Might, Area = run.Area, ProjSpeed = run.ProjectileSpeed, Duration = run.Duration, Luck = run.Luck,
                Armor = run.Armor, Regen = run.Regen, PickupRadius = run.PickupRadius, Thorns = run.Thorns, Greed = run.Greed,
            });
            if (Player == Entity.Null) return;
            var pd = Em.GetComponentData<PlayerData>(Player);
            pd.Speed = run.MoveSpeed;
            Em.SetComponentData(Player, pd);
            var h = Em.GetComponentData<Health>(Player);
            float delta = run.MaxHP - h.Max;
            h.Max = run.MaxHP;
            if (delta > 0) h.Value += delta;
            h.Value = math.min(h.Value, h.Max);
            Em.SetComponentData(Player, h);
        }

        // ------------------------------------------------------------------ arena

        public void BuildArena()
        {
            var em = Em;
            em.DestroyEntity(decorQ);
            float half = GameDatabase.Cfg("ArenaHalfSize", 55);
            var rnd = new Unity.Mathematics.Random(12345);

            Entity Prop(float2 p, ShapeId mesh, float3 scale, float y, float rot, float4 col, float spin = 0f)
            {
                var e = em.CreateEntity(typeof(Pos), typeof(Visual), typeof(Decor));
                em.SetComponentData(e, new Pos { Value = p });
                em.SetComponentData(e, new Visual { Mesh = (byte)mesh, Scale = scale, Y = y, RotY = rot, Color = col, Spin = spin });
                return e;
            }

            // Cobblestones in winding paths + scattered.
            for (int path = 0; path < 4; path++)
            {
                float2 p = rnd.NextFloat2(-half * 0.8f, half * 0.8f);
                float ang = rnd.NextFloat(0, 6.28f);
                for (int i = 0; i < 90; i++)
                {
                    ang += rnd.NextFloat(-0.35f, 0.35f);
                    p += new float2(math.cos(ang), math.sin(ang)) * 1.3f;
                    if (math.any(math.abs(p) > half - 2)) { ang += math.PI; continue; }
                    for (int k = 0; k < 2; k++)
                    {
                        float2 q = p + rnd.NextFloat2(-1.2f, 1.2f);
                        float s = rnd.NextFloat(0.6f, 1.3f);
                        float g = rnd.NextFloat(0.10f, 0.16f);
                        Prop(q, ShapeId.Cube, new float3(s, 0.08f, s * rnd.NextFloat(0.6f, 1f)), 0.0f, rnd.NextFloat(0, 6.28f), new float4(g * 0.8f, g * 0.85f, g * 1.4f, 0));
                    }
                }
            }
            // Grass tufts.
            for (int i = 0; i < 380; i++)
            {
                float2 p = rnd.NextFloat2(-half + 1, half - 1);
                float s = rnd.NextFloat(0.15f, 0.3f);
                Prop(p, ShapeId.Diamond, new float3(s, s * 2.2f, s), s * 0.6f, rnd.NextFloat(0, 6.28f), new float4(0.08f, rnd.NextFloat(0.18f, 0.3f), 0.18f, 0));
            }
            // Neon campfires (the original's signature landmarks).
            float4[] fireCols =
            {
                new float4(0.75f, 1f, 0.2f, 1), new float4(0.2f, 0.7f, 1f, 1), new float4(0.6f, 0.3f, 1f, 1), new float4(1f, 0.3f, 0.75f, 1),
            };
            for (int i = 0; i < 10; i++)
            {
                float a = i * math.PI * 2f / 10f + rnd.NextFloat(-0.2f, 0.2f);
                float r = (i % 2 == 0 ? 0.45f : 0.8f) * half;
                float2 c = new float2(math.cos(a), math.sin(a)) * r;
                var col = fireCols[i % fireCols.Length];
                Prop(c, ShapeId.Disc, new float3(10f, 1f, 10f), 0.02f, 0, new float4(col.xyz, 0.12f));
                Prop(c + new float2(-0.3f, 0), ShapeId.Cube, new float3(1.4f, 0.2f, 0.25f), 0.1f, 0.6f, new float4(0.25f, 0.12f, 0.1f, 0));
                Prop(c + new float2(0.3f, 0), ShapeId.Cube, new float3(1.4f, 0.2f, 0.25f), 0.1f, -0.6f, new float4(0.25f, 0.12f, 0.1f, 0));
                for (int k = 0; k < 6; k++)
                {
                    float s = rnd.NextFloat(0.25f, 0.6f);
                    Prop(c + rnd.NextFloat2(-0.35f, 0.35f), ShapeId.Cube, new float3(s), rnd.NextFloat(0.3f, 1.4f), rnd.NextFloat(0, 6.28f), col, rnd.NextFloat(-3, 3));
                }
            }
            // Arena wall.
            for (float x = -half; x <= half; x += 2f)
            {
                float4 wc = new float4(0.16f, 0.1f, 0.3f, 0.1f);
                Prop(new float2(x, half), ShapeId.Cube, new float3(2f, 1.2f, 1f), 0.6f, 0, wc);
                Prop(new float2(x, -half), ShapeId.Cube, new float3(2f, 1.2f, 1f), 0.6f, 0, wc);
                Prop(new float2(half, x), ShapeId.Cube, new float3(1f, 1.2f, 2f), 0.6f, 0, wc);
                Prop(new float2(-half, x), ShapeId.Cube, new float3(1f, 1.2f, 2f), 0.6f, 0, wc);
            }
        }

        // ------------------------------------------------------------------ zones / effects helpers

        public Entity SpawnZone(float2 pos, DamageZone z)
        {
            var e = Em.Instantiate(Prefabs.Zone);
            Em.SetComponentData(e, new Pos { Value = pos });
            Em.SetComponentData(e, z);
            Em.SetComponentData(e, new Visual { Mesh = (byte)((z.Flags & ZoneFlags.Aura) != 0 ? ShapeId.Ring : ShapeId.Disc), Scale = new float3(z.Radius * 2, 1, z.Radius * 2), Y = 0.05f, Color = z.Color });
            return e;
        }

        public Entity SpawnPlayerShot(float2 pos, float2 dir, Projectile p, ShapeId mesh, float size, float4 color, bool halo = false)
            => SpawnPlayerShot(pos, dir, p, (byte)mesh, size, color, halo);

        public Entity SpawnPlayerShot(float2 pos, float2 dir, Projectile p, byte mesh, float size, float4 color, bool halo = false)
        {
            var e = Em.Instantiate(Prefabs.PlayerShot);
            float heading = -math.atan2(dir.y, dir.x);
            Em.SetComponentData(e, new Pos { Value = pos });
            Em.SetComponentData(e, new Vel { Value = dir * p.Speed });
            Em.SetComponentData(e, p);
            Em.SetComponentData(e, new Radius { Value = size * 0.5f });
            Em.SetComponentData(e, new Visual
            {
                Mesh = (byte)mesh, Fx = (byte)(VisualFx.Trail | (halo ? VisualFx.Halo : 0)), Scale = new float3(size), Y = 0.7f,
                RotY = heading, Heading = heading, TrailLen = math.min(1.8f, p.Speed * 0.05f), Color = color,
            });
            return e;
        }

        // ------------------------------------------------------------------ shadow clones (Clones passive)

        public int CloneCount => cloneQ.CalculateEntityCount();

        /// <summary>
        /// Makes exactly <paramref name="count"/> permanent shadow clones exist, all with the given stats and form
        /// (formDef &lt; 0 = a copy of the hero firing the default shot).
        /// </summary>
        public void SyncClones(int count, float damage, float cooldown, float4 heroColor, int formDef, float formDamage)
        {
            var em = Em;
            using (var ents = cloneQ.ToEntityArray(Allocator.Temp))
            {
                for (int i = count; i < ents.Length; i++) em.DestroyEntity(ents[i]);
                EnemyDef form = formDef >= 0 && formDef < GameDatabase.Enemies.Count ? GameDatabase.Enemies[formDef] : null;
                for (int i = 0; i < count; i++)
                {
                    Entity e;
                    bool fresh = i >= ents.Length;
                    if (fresh)
                    {
                        e = em.Instantiate(Prefabs.Clone);
                        em.SetComponentData(e, new Pos { Value = PlayerPos });
                    }
                    else e = ents[i];
                    var cu = fresh ? new CloneUnit { FireTimer = 0.3f + 0.15f * i, OrbitAngle = i * math.PI * 2f / math.max(1, count) } : em.GetComponentData<CloneUnit>(e);
                    cu.Permanent = 1;
                    cu.Life = 1f;
                    cu.Damage = damage;
                    cu.FireCooldown = cooldown;
                    cu.ShotColor = form != null ? new float4(form.Color.r, form.Color.g, form.Color.b, 0.9f) : new float4(0.62f, 0.85f, 1f, 0.9f);
                    if (form != null)
                    {
                        float keepTimer = cu.HasForm != 0 ? cu.Gun.Timer : 0.4f + 0.2f * i;
                        cu.Gun = MakeShooter(form, form.CopyPattern ?? form.Pattern, 1f);
                        cu.Gun.Damage = math.max(1f, form.BulletDamage) * form.CopyDamageMult * formDamage;
                        cu.Gun.BulletSpeed = math.max(12f, form.BulletSpeed * 1.4f);
                        cu.Gun.Range = 999f;
                        cu.Gun.Timer = keepTimer;
                        if (cu.Gun.Pattern == (byte)PatternType.Summon || cu.Gun.Pattern == (byte)PatternType.None)
                        {
                            // Melee-only enemies (rushers, swarmers...) fire a quick aimed shot instead.
                            cu.Gun.Pattern = (byte)PatternType.Aimed; cu.Gun.Count = 1; cu.Gun.Cooldown = cooldown; cu.Gun.BulletSpeed = 22f;
                            cu.Gun.Damage = damage * 1.5f;
                        }
                        cu.HasForm = 1;
                    }
                    else cu.HasForm = 0;
                    em.SetComponentData(e, cu);
                    float size = form != null ? math.clamp(form.Size, 0.7f, 1.6f) * 0.8f : 0.75f;
                    var v = fresh ? new Visual { SquashAmp = 1f } : em.GetComponentData<Visual>(e);
                    v.Mesh = form != null ? EnemyModel(form) : HeroMesh != 0 ? HeroMesh : RenderAssets.ModelId("Clone", ShapeId.Sphere);
                    v.Scale = new float3(size);
                    v.Y = size * 0.5f;
                    v.Color = form != null ? new float4(form.Color.r, form.Color.g, form.Color.b, 0.55f) : new float4(heroColor.xyz, 0.6f);
                    if (fresh) v.Flash = 1f;
                    em.SetComponentData(e, v);
                }
            }
        }

        // ------------------------------------------------------------------ decoys (Duplicate face)

        public int DecoyCount => decoyQ.CalculateEntityCount();

        /// <summary>Drops a decoy at <paramref name="pos"/>. Over <paramref name="maxCount"/>, the oldest one pops.</summary>
        public void SpawnDecoy(float2 pos, Decoy d, byte mesh, float size, int maxCount)
        {
            var em = Em;
            using (var ents = decoyQ.ToEntityArray(Allocator.Temp))
            {
                int over = ents.Length + 1 - math.max(1, maxCount);
                for (int k = 0; k < ents.Length && over > 0; k++)
                {
                    // Oldest = least life left.
                    int oldest = -1;
                    float least = float.MaxValue;
                    for (int i = 0; i < ents.Length; i++)
                    {
                        if (!em.Exists(ents[i])) continue;
                        var di = em.GetComponentData<Decoy>(ents[i]);
                        if (di.Life > 0f && di.Life < least) { least = di.Life; oldest = i; }
                    }
                    if (oldest < 0) break;
                    var od = em.GetComponentData<Decoy>(ents[oldest]);
                    od.Life = 0f; // the DecoySystem pops it next frame
                    em.SetComponentData(ents[oldest], od);
                    over--;
                }
            }
            var e = em.Instantiate(Prefabs.Decoy);
            em.SetComponentData(e, new Pos { Value = pos });
            em.SetComponentData(e, d);
            em.SetComponentData(e, new Visual { Mesh = mesh, Scale = new float3(size), Y = size * 0.5f, Color = d.Color, Flash = 1f, SquashAmp = 1f });
        }

        /// <summary>A player-owned sandal (Call Mom's big sandal): lands on <paramref name="to"/> and hits enemies only.</summary>
        public void ThrowSandal(float2 from, float2 to, float radius, float damage, float4 color)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            SpawnUtil.ThrowSandal(ecb, Prefabs, from, to, SpawnUtil.SandalFlight(math.distance(from, to), 16f), radius, damage, 0f, color);
            ecb.Playback(Em);
            ecb.Dispose();
        }

        public NativeArray<Pos> DecoyPositions(Allocator a) => decoyQ.ToComponentDataArray<Pos>(a);

        // ------------------------------------------------------------------ morph dash

        public void StartDash(float2 target, float speed, float maxTime)
        {
            var pd = Em.GetComponentData<PlayerData>(Player);
            pd.DashTarget = target;
            pd.DashSpeed = speed;
            pd.DashTime = maxTime;
            Em.SetComponentData(Player, pd);
        }

        public void SetDashTarget(float2 target)
        {
            var pd = Em.GetComponentData<PlayerData>(Player);
            pd.DashTarget = target;
            Em.SetComponentData(Player, pd);
        }

        public void EndDash()
        {
            if (Player == Entity.Null) return;
            var pd = Em.GetComponentData<PlayerData>(Player);
            pd.DashTime = 0f;
            Em.SetComponentData(Player, pd);
        }

        public bool Dashing => Player != Entity.Null && Em.GetComponentData<PlayerData>(Player).DashTime > 0f;

        /// <summary>
        /// The morph's bite: the enemy vanishes into the hero (no corpse), dropping its XP. Returns its def index, or -1.
        /// </summary>
        public int ConsumeEnemy(Entity target, out int xp, out int score)
        {
            xp = 0; score = 0;
            var em = Em;
            if (target == Entity.Null || !em.Exists(target) || !em.HasComponent<Enemy>(target)) return -1;
            var en = em.GetComponentData<Enemy>(target);
            float2 p = em.GetComponentData<Pos>(target).Value;
            float4 col = en.BaseColor;
            xp = en.Xp;
            score = en.Score;
            em.DestroyEntity(target);
            Fx((EntityCommandBuffer ecb, Entity pf, ref Unity.Mathematics.Random r) =>
            {
                ECS.Fx.Converge(ecb, pf, p, 3f, 18, 0.2f, new float4(col.xyz, 1f), ref r);
                ECS.Fx.Glow(ecb, pf, p, 0.8f, 5f, new float4(1f, 1f, 1f, 1f), 0.2f);
                ECS.Fx.Shockwave(ecb, pf, p, 0.2f, 0.5f, 4f, new float4(1f, 0.35f, 0.5f, 1f), 0.35f);
            });
            return en.Def;
        }

        // ------------------------------------------------------------------ managed access to the Fx library

        Unity.Mathematics.Random fxRng = Unity.Mathematics.Random.CreateFromIndex(4711);

        /// <summary>Spawn effects from managed code: <c>Fx(( ecb, prefab, ref rng) => DiceMania.ECS.Fx.Glow(ecb, prefab, ...))</c>.</summary>
        public delegate void FxAction(EntityCommandBuffer ecb, Entity particlePrefab, ref Unity.Mathematics.Random rng);

        public void Fx(FxAction action)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            action(ecb, Prefabs.Particle, ref fxRng);
            ecb.Playback(Em);
            ecb.Dispose();
        }

        public void Burst(float2 pos, int count, float4 color, float speed, float size, float life)
        {
            Fx((EntityCommandBuffer ecb, Entity prefab, ref Unity.Mathematics.Random r) =>
                SpawnUtil.Burst(ecb, prefab, pos, count, color, speed, size, life, ref r));
        }

        /// <summary>A temporary marker entity used for UI-ish world visuals (copy target ring, aim beam).</summary>
        public Entity MakeMarker(ShapeId mesh, float4 color)
        {
            var e = Em.CreateEntity(typeof(Pos), typeof(Visual));
            Em.SetComponentData(e, new Visual { Mesh = (byte)mesh, Scale = new float3(1), Y = 0.1f, Color = color });
            return e;
        }
    }
}
