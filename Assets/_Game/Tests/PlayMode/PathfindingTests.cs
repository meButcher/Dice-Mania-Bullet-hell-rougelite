using System.Collections;
using System.Collections.Generic;
using System.Text;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Game;
using DiceMania.Presentation;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiceMania.Tests
{
    /// <summary>
    /// Enemies that start with a building or pond between them and the hero must find their way round it (flow field),
    /// not get stuck against the wall.
    /// </summary>
    public class PathfindingTests
    {
        const string TestSaveKey = "dicemania_save_playmode_test";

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
        }

        [TearDown]
        public void TearDown()
        {
            GameInput.Bot = null;
            Time.timeScale = 1f;
            FlowField.Data.Off = 0;
            if (GameDirector.Instance != null && GameDirector.Instance.State != GameState.MainMenu) GameDirector.Instance.QuitToMenu();
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator EnemiesWalkRoundBuildingsToTheHero()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = () =>
            {
                GameInput.Move = Vector2.zero; GameInput.MousePos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                GameInput.Roll = false; GameInput.Pause = false; GameInput.LmbDown = false; GameInput.LmbUp = false; GameInput.LmbHeld = false;
                for (int i = 0; i < 3; i++) { GameInput.SlotDown[i] = false; GameInput.SlotHeld[i] = false; GameInput.SlotUp[i] = false; }
            };
            d.StartRun(GameDatabase.Characters[0]);
            for (int i = 0; i < 5; i++) yield return null;

            var em = d.Ecs.Em;
            var q = em.CreateEntityQuery(typeof(CampusObstacles));
            Assert.AreEqual(1, q.CalculateEntityCount(), "the campus obstacle grid should be loaded");
            var blob = q.GetSingleton<CampusObstacles>().Blob;
            float2 hero = d.Ecs.PlayerPos;

            // Spots with a wall or pond on the straight line to the hero, but a way round it.
            var zombie = GameDatabase.Enemies.Find(e => e.Id == "grunt");
            var rng = new Unity.Mathematics.Random(11);
            var spots = new List<float2>();
            for (int tries = 0; tries < 6000 && spots.Count < 20; tries++)
            {
                float a = rng.NextFloat(0f, 6.283f), r = rng.NextFloat(12f, 32f);
                float2 p = hero + new float2(math.cos(a), math.sin(a)) * r;
                if (CampusView.WalkDistance(new Vector2(p.x, p.y)) < 1.2f) continue;
                if (FlowField.ClearLine(ref blob.Value, p, hero, 0.5f)) continue;
                if (!FlowField.Sample(p, out _)) continue;   // cut off from the hero entirely (e.g. a closed courtyard)
                spots.Add(p);
            }
            Assert.Greater(spots.Count, 8, "the campus should have plenty of spots hidden behind buildings");

            // Before: the old behaviour (slide along the wall in the way) for comparison, then with the flow field.
            var off = new int[1];
            yield return Chase(d, zombie, spots, false, off);
            var on = new int[1];
            yield return Chase(d, zombie, spots, true, on);
            Debug.Log($"[Path] reached the hero: {off[0]}/{spots.Count} without pathfinding, {on[0]}/{spots.Count} with the flow field");
            int reached = on[0];
            var ents = spots;
            Assert.GreaterOrEqual(reached, Mathf.CeilToInt(ents.Count * 0.9f), $"only {reached}/{ents.Count} zombies found their way round the buildings");
        }

        static IEnumerator Chase(GameDirector d, EnemyDef zombie, List<float2> spots, bool pathfinding, int[] result)
        {
            var em = d.Ecs.Em;
            FlowField.Data.Off = (byte)(pathfinding ? 0 : 1);
            d.Ecs.KillAllEnemies(false);
            yield return null;
            float2 hero = d.Ecs.PlayerPos;
            var ents = new List<Entity>();
            foreach (var p in spots) ents.Add(d.Ecs.SpawnEnemy(zombie, p, false, 1000f, 0f, 1f));
            var best = new float[ents.Count];
            for (int i = 0; i < best.Length; i++) best[i] = float.MaxValue;

            Time.timeScale = 3f;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 14f)
            {
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                if (d.State == GameState.Playing)
                {
                    var h = d.Ecs.PlayerHealth; h.Value = h.Max; d.Ecs.SetPlayerHealth(h);
                    hero = d.Ecs.PlayerPos;
                    for (int i = 0; i < ents.Count; i++)
                        if (em.Exists(ents[i]) && em.HasComponent<Pos>(ents[i]))
                            best[i] = math.min(best[i], math.distance(em.GetComponentData<Pos>(ents[i]).Value, hero));
                }
                yield return null;
            }
            Time.timeScale = 1f;

            int reached = 0;
            var sb = new StringBuilder($"[Path] pathfinding {(pathfinding ? "ON" : "OFF")}: closest approach per zombie (start -> metres):");
            for (int i = 0; i < ents.Count; i++)
            {
                if (best[i] < 4f) reached++;
                sb.Append($"\n[Path]   ({spots[i].x:0},{spots[i].y:0}) -> {best[i]:0.0}");
            }
            Debug.Log(sb.ToString());
            result[0] = reached;
            FlowField.Data.Off = 0;
        }
    }
}
