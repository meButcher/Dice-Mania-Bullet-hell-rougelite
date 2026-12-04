using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;

namespace DiceMania.ECS
{
    /// <summary>Free lists + prefabs of the entity pool (Burst-readable through a SharedStatic).</summary>
    public struct PoolData
    {
        public UnsafeList<Entity> FreeShots, FreeEnemyShots, FreeParticles;
        public Entity ShotPrefab, EnemyShotPrefab, ParticlePrefab;                    // the prefabs callers spawn from
        public Entity PooledShotPrefab, PooledEnemyShotPrefab, PooledParticlePrefab;  // the same + the Pooled tag
        public int Reused, Created;                                                   // lifetime stats (tests / profiling)
        public byte Ready;
    }

    /// <summary>
    /// Object pooling that stays inside ECS. Player bullets, enemy bullets and particles are by far the most-spawned
    /// entities (a horde can make and kill thousands a second). Creating and destroying entities are structural changes
    /// that move memory between chunks at the command-buffer sync point, so instead:
    /// <list type="bullet">
    /// <item>a dying pooled entity is <b>parked</b>: its Visual and its Projectile / EnemyShot / Particle are disabled
    /// (enableable components - flipping a bit, not a structural change). Every query skips it and nothing draws it.</item>
    /// <item><see cref="PoolSystem"/> collects the parked entities into free lists at the start of each simulation frame.</item>
    /// <item>spawns (<see cref="SpawnUtil.PlayerShot"/>, <see cref="SpawnUtil.EnemyShot"/>, <see cref="Fx.Emit"/>) pop a parked
    /// entity, re-enable it and overwrite every component. Only when the free list is empty is a new entity instantiated
    /// (from the pooled prefab, so it joins the pool when it dies).</item>
    /// </list>
    /// Entities made by managed code straight from the plain prefabs (the Copy shot, markers) are not pooled: they are
    /// destroyed as before, so code that holds them and checks <c>Exists</c> keeps working.
    /// </summary>
    public static class Pool
    {
        class Key { }
        static readonly SharedStatic<PoolData> data = SharedStatic<PoolData>.GetOrCreate<Key>();

        public static ref PoolData Data => ref data.Data;

        public static void Init(Entity shot, Entity pooledShot, Entity enemyShot, Entity pooledEnemyShot, Entity particle, Entity pooledParticle)
        {
            Dispose();
            ref var d = ref Data;
            d.FreeShots = new UnsafeList<Entity>(256, Allocator.Persistent);
            d.FreeEnemyShots = new UnsafeList<Entity>(512, Allocator.Persistent);
            d.FreeParticles = new UnsafeList<Entity>(1024, Allocator.Persistent);
            d.ShotPrefab = shot; d.PooledShotPrefab = pooledShot;
            d.EnemyShotPrefab = enemyShot; d.PooledEnemyShotPrefab = pooledEnemyShot;
            d.ParticlePrefab = particle; d.PooledParticlePrefab = pooledParticle;
            d.Reused = d.Created = 0;
            d.Ready = 1;
        }

        public static void Dispose()
        {
            ref var d = ref Data;
            d.Ready = 0;
            if (d.FreeShots.IsCreated) d.FreeShots.Dispose();
            if (d.FreeEnemyShots.IsCreated) d.FreeEnemyShots.Dispose();
            if (d.FreeParticles.IsCreated) d.FreeParticles.Dispose();
        }

        /// <summary>Forget the free lists (call after destroying entities in bulk; <see cref="PoolSystem"/> rebuilds them).</summary>
        public static void ClearFree()
        {
            ref var d = ref Data;
            if (d.FreeShots.IsCreated) d.FreeShots.Clear();
            if (d.FreeEnemyShots.IsCreated) d.FreeEnemyShots.Clear();
            if (d.FreeParticles.IsCreated) d.FreeParticles.Clear();
        }

        public static int FreeCount
        {
            get
            {
                ref var d = ref Data;
                return d.Ready == 0 ? 0 : d.FreeShots.Length + d.FreeEnemyShots.Length + d.FreeParticles.Length;
            }
        }

        /// <summary>
        /// An entity to spawn as <paramref name="prefab"/>: a parked one re-enabled through <paramref name="ecb"/>, or a new
        /// instance. Callers must then set every component (Pos, Vel, Visual and the type's own data).
        /// </summary>
        public static Entity Take(EntityCommandBuffer ecb, Entity prefab)
        {
            ref var d = ref Data;
            if (d.Ready == 0) return ecb.Instantiate(prefab);
            if (prefab == d.ParticlePrefab) return TakeFrom(ref d.FreeParticles, ecb, d.PooledParticlePrefab, PoolKind.Particle, ref d);
            if (prefab == d.EnemyShotPrefab) return TakeFrom(ref d.FreeEnemyShots, ecb, d.PooledEnemyShotPrefab, PoolKind.EnemyShot, ref d);
            if (prefab == d.ShotPrefab) return TakeFrom(ref d.FreeShots, ecb, d.PooledShotPrefab, PoolKind.PlayerShot, ref d);
            return ecb.Instantiate(prefab);
        }

        static Entity TakeFrom(ref UnsafeList<Entity> free, EntityCommandBuffer ecb, Entity pooledPrefab, byte kind, ref PoolData d)
        {
            if (free.Length == 0)
            {
                d.Created++;
                return ecb.Instantiate(pooledPrefab);
            }
            int last = free.Length - 1;
            var e = free[last];
            free.RemoveAtSwapBack(last);
            ecb.SetComponentEnabled<Visual>(e, true);
            SetEnabled(ecb, e, kind, true);
            d.Reused++;
            return e;
        }

        /// <summary>
        /// Retire a bullet / particle: park it when it is <paramref name="pooled"/> (has the Pooled tag), otherwise destroy it.
        /// Parking twice in a frame is harmless.
        /// </summary>
        public static void Free(EntityCommandBuffer ecb, Entity e, byte kind, bool pooled)
        {
            if (!pooled)
            {
                ecb.DestroyEntity(e);
                return;
            }
            ecb.SetComponentEnabled<Visual>(e, false);
            SetEnabled(ecb, e, kind, false);
        }

        static void SetEnabled(EntityCommandBuffer ecb, Entity e, byte kind, bool on)
        {
            switch (kind)
            {
                case PoolKind.PlayerShot: ecb.SetComponentEnabled<Projectile>(e, on); break;
                case PoolKind.EnemyShot: ecb.SetComponentEnabled<EnemyShot>(e, on); break;
                default: ecb.SetComponentEnabled<Particle>(e, on); break;
            }
        }
    }

    /// <summary>
    /// First thing each simulation frame: gather the parked (disabled) pooled entities into the free lists, so this
    /// frame's spawns reuse them. Runs before every system that spawns; parked entities only change state at
    /// command-buffer playback, so the lists stay valid for the whole frame.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [BurstCompile]
    public partial struct PoolSystem : ISystem
    {
        EntityQuery shots, enemyShots, particles;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            shots = SystemAPI.QueryBuilder().WithDisabled<Projectile>().WithAll<Pooled>().Build();
            enemyShots = SystemAPI.QueryBuilder().WithDisabled<EnemyShot>().WithAll<Pooled>().Build();
            particles = SystemAPI.QueryBuilder().WithDisabled<Particle>().WithAll<Pooled>().Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            ref var d = ref Pool.Data;
            if (d.Ready == 0) return;
            Fill(ref d.FreeShots, shots);
            Fill(ref d.FreeEnemyShots, enemyShots);
            Fill(ref d.FreeParticles, particles);
        }

        static void Fill(ref UnsafeList<Entity> list, EntityQuery q)
        {
            list.Clear();
            var ents = q.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < ents.Length; i++) list.Add(ents[i]);
            ents.Dispose();
        }
    }
}
