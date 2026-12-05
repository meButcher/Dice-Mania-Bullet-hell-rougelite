using DiceMania.ECS;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace DiceMania.Presentation
{
    /// <summary>
    /// Walking instead of gliding: for the hero, enemies, clones and decoys, the distance moved each frame advances a walk
    /// phase (one stride is about one body height) and sets how hard they stride. InstancedRenderSystem hands both to the
    /// ink shader, which swings the model's legs and arms (tagged in the mesh) and bobs the body. Models without tagged
    /// limbs (blobs, dolls in long dresses) just bob along.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(InstancedRenderSystem))]
    [BurstCompile]
    public partial struct WalkCycleSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            if (dt <= 0f) return;   // paused / frozen: hold the pose
            new WalkJob { Dt = dt }.ScheduleParallel();
        }

        [BurstCompile]
        [WithAny(typeof(Enemy), typeof(PlayerTag), typeof(CloneUnit), typeof(Decoy))]
        partial struct WalkJob : IJobEntity
        {
            public float Dt;

            void Execute(ref Visual v, in Pos pos)
            {
                float2 p = pos.Value;
                float d = math.distance(p, v.LastPos);
                v.LastPos = p;
                if (d > 3f) { v.Walk = 0f; return; }   // spawned / teleported / reused from the pool
                float height = math.max(0.4f, v.Scale.y);
                float speed = d / Dt;
                // Stride amount: eases in and out so starting and stopping don't snap.
                float target = math.saturate(speed / (2.2f * height));
                v.Walk = math.lerp(v.Walk, target, math.saturate(Dt * 12f));
                // One full cycle (two steps) per ~1.3 body heights; small creatures patter faster.
                v.WalkPhase += d / (1.3f * height) * math.PI * 2f;
                if (v.WalkPhase > 100f) v.WalkPhase = math.fmod(v.WalkPhase, math.PI * 2f);
            }
        }
    }
}
