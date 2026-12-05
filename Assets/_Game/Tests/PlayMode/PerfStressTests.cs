using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Game;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiceMania.Tests
{
    /// <summary>
    /// Frame-time stress test: a horde of ~380 mixed enemies (melee + shooters) with the hero firing constantly and
    /// abilities going off, frame rate uncapped so the numbers show the real cost. Logs frame-time percentiles, the
    /// costliest systems on the worst frames, garbage per frame and object-pool reuse.
    /// Run on its own: -testFilter DiceMania.Tests.PerfStressTests
    /// </summary>
    public class PerfStressTests
    {
        const string TestSaveKey = "dicemania_save_playmode_test";

        // Systems / engine markers sampled every frame (name -> recorder). "Default World X" = ECS system X.
        static readonly string[] Markers =
        {
            "Default World Unity.Entities.SimulationSystemGroup",   // every gameplay ECS system (Burst)
            "Default World Unity.Entities.EndSimulationEntityCommandBufferSystem",
            "Default World DiceMania.Presentation.InstancedRenderSystem",
            "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate", "PostLateUpdate.PlayerUpdateCanvases",
            "GC.Collect", "Gfx.WaitForPresentOnGfxThread", "PlayerLoop",
        };

        int savedTarget, savedVsync;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            float t0 = Time.realtimeSinceStartup;
            while ((GameDirector.Instance == null || GameDirector.Instance.State != GameState.MainMenu)
                   && Time.realtimeSinceStartup - t0 < 30f)
            {
                if (GameDirector.Instance != null && GameDirector.Instance.State != GameState.Boot
                    && GameDirector.Instance.State != GameState.MainMenu)
                    GameDirector.Instance.QuitToMenu();
                yield return null;
            }
            MetaProgress.Key = TestSaveKey;
            PlayerPrefs.DeleteKey(TestSaveKey);
            MetaProgress.Load();
            MetaProgress.Data.SeenTutorial = true;   // the guided tutorial has its own test (TutorialTests)
            savedTarget = Application.targetFrameRate;
            savedVsync = QualitySettings.vSyncCount;
        }

        [TearDown]
        public void TearDown()
        {
            GameInput.Bot = null;
            Application.targetFrameRate = savedTarget;
            QualitySettings.vSyncCount = savedVsync;
            if (GameDirector.Instance != null && GameDirector.Instance.State != GameState.MainMenu) GameDirector.Instance.QuitToMenu();
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator HordeFrameTimesStaySmooth()
        {
            var d = GameDirector.Instance;
            Assert.IsNotNull(d);
            float botT = 0f;
            GameInput.Bot = () =>
            {
                botT += Time.unscaledDeltaTime;
                GameInput.Move = new Vector2(Mathf.Cos(botT * 0.9f), Mathf.Sin(botT * 0.63f));
                GameInput.MousePos = new Vector2(Screen.width * (0.5f + 0.3f * Mathf.Cos(botT * 2f)), Screen.height * (0.5f + 0.3f * Mathf.Sin(botT * 2f)));
                GameInput.Roll = false; GameInput.Pause = false;
                GameInput.LmbDown = false; GameInput.LmbUp = false; GameInput.LmbHeld = true;
                for (int i = 0; i < 3; i++) { GameInput.SlotDown[i] = false; GameInput.SlotHeld[i] = false; GameInput.SlotUp[i] = false; }
            };
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            d.DebugStartWave(12);
            yield return null;

            var regular = GameDatabase.Enemies.Where(e => !e.IsBoss).ToList();
            var rng = new Unity.Mathematics.Random(7);
            var gcRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            var recs = Markers.Select(m => ProfilerRecorder.StartNew(ProfilerCategory.Scripts, m, 1)).ToArray();
            var totals = new double[Markers.Length];
            int reused0 = Pool.Data.Reused, created0 = Pool.Data.Created;

            float warm = 2f, measure = 15f, start = Time.realtimeSinceStartup, nextSpawn = 0f, nextFace = 0f;
            var frames = new List<float>();
            var worst = new List<(float ms, string top, int enemies, int entities)>();
            int maxEnemies = 0, gcStart = -1;
            string[] faces = { "bolt", "meteor", "frost", "melee" };
            int faceIdx = 0;
            var sample = new double[Markers.Length];

            while (true)
            {
                float t = Time.realtimeSinceStartup - start;
                if (t > warm + measure) break;
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                if (d.State != GameState.Playing) { yield return null; continue; }

                var h = d.Ecs.PlayerHealth; h.Value = h.Max; d.Ecs.SetPlayerHealth(h);
                int alive = d.Ecs.EnemyCount;
                maxEnemies = Mathf.Max(maxEnemies, alive);
                if (t >= nextSpawn)
                {
                    nextSpawn = t + 1.5f;
                    float2 pp = d.Ecs.PlayerPos;
                    for (int i = 0; i < 40 && alive < 380; i++, alive++)
                    {
                        var def = regular[rng.NextInt(regular.Count)];
                        float a = rng.NextFloat(0f, 6.283f), r = rng.NextFloat(10f, 18f);
                        d.Ecs.SpawnEnemy(def, pp + new float2(math.cos(a), math.sin(a)) * r, false, 6f, 0.2f, 1f);
                    }
                }
                if (t >= nextFace) { nextFace = t + 0.5f; d.DebugActivateFace(faces[faceIdx++ % faces.Length], 4); }

                yield return null;

                if (t < warm) continue;
                if (gcStart < 0) gcStart = System.GC.CollectionCount(0);
                float ms = Time.unscaledDeltaTime * 1000f;
                frames.Add(ms);
                for (int m = 0; m < recs.Length; m++) { sample[m] = recs[m].LastValue / 1e6; totals[m] += sample[m]; }
                if (worst.Count < 12 || ms > worst.Min(w => w.ms))
                {
                    string top = string.Join(", ", Enumerable.Range(0, Markers.Length).Where(m => Markers[m] != "PlayerLoop")
                        .OrderByDescending(m => sample[m]).Take(5).Select(m => $"{Short(Markers[m])} {sample[m]:0.00}"));
                    worst.Add((ms, top, alive, d.Ecs.Em.UniversalQuery.CalculateEntityCount()));
                    if (worst.Count > 12) worst.Remove(worst.OrderBy(w => w.ms).First());
                }
            }

            int collections = System.GC.CollectionCount(0) - gcStart;
            int reused = Pool.Data.Reused - reused0, created = Pool.Data.Created - created0;
            var sorted = frames.OrderBy(x => x).ToList();
            float P(float q) => sorted[Mathf.Clamp((int)(q * (sorted.Count - 1)), 0, sorted.Count - 1)];
            var sb = new StringBuilder();
            sb.AppendLine($"[Perf] frames {frames.Count}  max enemies {maxEnemies}  avg {frames.Average():0.00} ms ({1000f / frames.Average():0} fps)  p50 {P(0.5f):0.00}  p95 {P(0.95f):0.00}  p99 {P(0.99f):0.00}  max {sorted[sorted.Count - 1]:0.00}");
            sb.AppendLine($"[Perf] frames over 2x median: {frames.Count(f => f > P(0.5f) * 2f)}   GC collections: {collections}");
            sb.AppendLine($"[Perf] pool: reused {reused} entities, created {created} new (free now {Pool.FreeCount})");
            sb.AppendLine("[Perf] average ms per frame:");
            for (int m = 0; m < Markers.Length; m++) sb.AppendLine($"[Perf]   {totals[m] / Mathf.Max(1, frames.Count),7:0.000}  {Markers[m]}");
            sb.AppendLine("[Perf] worst frames:");
            foreach (var w in worst.OrderByDescending(x => x.ms))
                sb.AppendLine($"[Perf]   {w.ms,6:0.0} ms  enemies {w.enemies}  entities {w.entities} | {w.top}");
            Debug.Log(sb.ToString());

            foreach (var r in recs) r.Dispose();
            gcRec.Dispose();
            d.QuitToMenu();

            Assert.Greater(maxEnemies, 200, "the stress horde should reach a few hundred enemies");
            Assert.Greater(reused, created * 4, "bullets and particles should mostly be reused from the pool, not created");
        }

        static string Short(string marker) => marker.Replace("Default World ", "").Replace("DiceMania.ECS.", "").Replace("DiceMania.Presentation.", "")
            .Replace("Unity.Entities.", "");
    }
}
