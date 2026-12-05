using System.Collections;
using System.IO;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Game;
using DiceMania.Presentation;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiceMania.Tests
{
    /// <summary>
    /// End-to-end smoke tests: a bot plays the real game (menu, waves, dice, Copy, level-ups, Forge, boss, death)
    /// at 3x speed. Any error or exception logged during a run fails the test (Unity Test Framework default).
    /// Camera captures go to $DICEMANIA_CAPTURE_DIR (default: Builds/Captures) so the visuals can be reviewed.
    /// </summary>
    public class SmokePlayTests
    {
        const string TestSaveKey = "dicemania_save_playmode_test";
        const string RealSaveKey = "dicemania_save_v1";

        class Bot
        {
            public float T;
            public bool RollNext, LmbDownNext, LmbUpNext, LmbHeld, PauseNext, Still;
            public int SlotDownNext = -1, SlotHeld = -1;
            public Vector2 Mouse;

            public void Apply()
            {
                GameInput.Move = Still ? Vector2.zero : new Vector2(Mathf.Cos(T * 0.9f), Mathf.Sin(T * 0.63f));
                GameInput.MousePos = Mouse;
                GameInput.Roll = RollNext; RollNext = false;
                GameInput.Pause = PauseNext; PauseNext = false;
                GameInput.LmbDown = LmbDownNext; LmbDownNext = false;
                GameInput.LmbUp = LmbUpNext; LmbUpNext = false;
                GameInput.LmbHeld = LmbHeld;
                for (int i = 0; i < GameInput.Slots; i++)
                {
                    GameInput.SlotDown[i] = i == SlotDownNext;
                    GameInput.SlotHeld[i] = i == SlotHeld || i == SlotDownNext;
                    GameInput.SlotUp[i] = false;
                }
                SlotDownNext = -1;
            }
        }

        string captureDir;
        static int captureIndex;
        bool captureRequested;
        string captureLabel;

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
            Assert.IsNotNull(GameDirector.Instance, "GameDirector did not boot");
            Assert.AreEqual(GameState.MainMenu, GameDirector.Instance.State, "game should reach the main menu");

            // Never touch the player's real save.
            MetaProgress.Key = TestSaveKey;
            PlayerPrefs.DeleteKey(TestSaveKey);
            MetaProgress.Load();
            MetaProgress.Data.SeenTutorial = true;   // the guided tutorial has its own test (TutorialTests)

            captureDir = System.Environment.GetEnvironmentVariable("DICEMANIA_CAPTURE_DIR");
            if (string.IsNullOrEmpty(captureDir)) captureDir = Path.Combine(Application.dataPath, "../Builds/Captures");
            Directory.CreateDirectory(captureDir);
            InstancedRenderSystem.AfterDraw = OnAfterDraw;
        }

        [TearDown]
        public void TearDown()
        {
            GameInput.Bot = null;
            GameDirector.DebugTimeScale = 1f;
            InstancedRenderSystem.AfterDraw = null;
            PlayerPrefs.DeleteKey(TestSaveKey);
            MetaProgress.Key = RealSaveKey;
            MetaProgress.Load();
        }

        // ------------------------------------------------------------------ tests

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator BotPlaysSeveralWavesThenDies()
        {
            var d = GameDirector.Instance;
            var bot = new Bot();
            GameInput.Bot = bot.Apply;
            GameDirector.DebugTimeScale = 3f;

            d.StartRun(GameDatabase.Characters[0]);
            Assert.AreEqual(GameState.Playing, d.State);
            Capture("run_start");

            int levelUps = 0, forgeVisits = 0, rolls = 0, copies = 0, maxEnemies = 0, frames = 0, copyState = 0, abilityUses = 0;
            float rollTimer = 1.5f, captureTimer = 2.5f, copyHold = 0f, maxFrame = 0f, frameSum = 0f;
            bool pauseTested = false;
            float start = Time.realtimeSinceStartup;

            while (Time.realtimeSinceStartup - start < 260f)
            {
                yield return null;
                frames++;
                float rdt = Time.unscaledDeltaTime;
                frameSum += rdt;
                if (frames > 10) maxFrame = Mathf.Max(maxFrame, rdt);
                var run = d.Run;
                switch (d.State)
                {
                    case GameState.Playing:
                    {
                        bot.T += rdt;
                        maxEnemies = Mathf.Max(maxEnemies, d.Ecs.EnemyCount);
                        // The bot can't dodge: keep it alive (it still takes hits, so hurt feedback runs) to cover the flow.
                        var hp = d.Ecs.PlayerHealth;
                        if (hp.Value > 0f && hp.Value < hp.Max * 0.4f) { hp.Value = hp.Max; d.Ecs.SetPlayerHealth(hp); }
                        rollTimer -= rdt;
                        if (rollTimer <= 0f && run.RollsLeft > 0 && d.RollAnimTime <= 0f && d.Copy == CopyPhase.None)
                        {
                            bot.RollNext = true;
                            rolls++;
                            rollTimer = 2.2f;
                        }
                        var ab = d.Ability;
                        if (copyState == 0 && ab != null && ab.Face.Id == "copy" && ab.Ready && d.Copy == CopyPhase.None && d.RollAnimTime <= 0f)
                        {
                            // Morph: hold on an enemy, release.
                            if (TryNearestEnemyScreen(d, out var sp))
                            {
                                bot.Mouse = sp; bot.LmbDownNext = true; bot.LmbHeld = true;
                                copyState = 1; copyHold = 0.35f;
                            }
                        }
                        else if (copyState == 1)
                        {
                            if (TryNearestEnemyScreen(d, out var sp)) bot.Mouse = sp;
                            copyHold -= rdt;
                            if (copyHold <= 0f) { bot.LmbHeld = false; bot.LmbUpNext = true; copyState = 0; copies++; }
                        }
                        else if (ab != null && ab.Face.Id != "copy" && ab.Ready && d.RollAnimTime <= 0f)
                        {
                            // Every other face: click on the nearest enemy.
                            if (TryNearestEnemyScreen(d, out var sp)) bot.Mouse = sp;
                            bot.LmbDownNext = true;
                            abilityUses++;
                        }
                        if (!pauseTested && run.Wave == 1 && d.WaveElapsed > 6f)
                        {
                            bot.PauseNext = true;
                            yield return null;
                            Assert.AreEqual(GameState.Paused, d.State, "ESC should pause");
                            bot.PauseNext = true;
                            yield return null;
                            Assert.AreEqual(GameState.Playing, d.State, "ESC should resume");
                            pauseTested = true;
                        }
                        captureTimer -= rdt;
                        if (captureTimer <= 0f) { captureTimer = 6f; Capture($"w{run.Wave}_play"); }
                        break;
                    }
                    case GameState.LevelUp:
                        levelUps++;
                        d.PickOffer(levelUps % Mathf.Max(1, d.LevelOffers.Count));
                        break;
                    case GameState.Forge:
                        forgeVisits++;
                        Capture($"w{run.Wave}_after_forge");
                        ShopOnce(d);
                        d.LeaveForge();
                        break;
                    case GameState.GameOver:
                    case GameState.Victory:
                        Assert.Fail($"run ended unexpectedly in state {d.State} at wave {run.Wave}");
                        break;
                }
                if (forgeVisits >= 3 && run.Wave >= 4) break;
            }

            var r = d.Run;
            Debug.Log($"[Smoke] wave {r.Wave} kills {r.Kills} level {r.Level} levelUps {levelUps} forge {forgeVisits} rolls {rolls} " +
                      $"copies {copies} abilityUses {abilityUses} maxEnemies {maxEnemies} frames {frames} avgFrame {frameSum / Mathf.Max(1, frames) * 1000f:0.0}ms " +
                      $"maxFrame {maxFrame * 1000f:0}ms weapons {r.Weapons.Count} passives {r.Passives.Count} relics {r.Relics.Count}");
            Assert.Greater(r.Kills, 20, "the bot should kill enemies");
            Assert.GreaterOrEqual(r.Wave, 3, "the bot should clear waves");
            Assert.Greater(levelUps, 0, "level-ups should happen");
            Assert.Greater(forgeVisits, 0, "the Forge should open between waves");
            Assert.Greater(rolls, 0, "dice should be rolled");
            Assert.Greater(abilityUses, 0, "rolled faces should be used by clicking");
            Assert.IsTrue(pauseTested, "pause should be tested");

            // Death -> Game Over -> menu.
            float t = Time.realtimeSinceStartup;
            while (d.State != GameState.Playing && Time.realtimeSinceStartup - t < 15f)
            {
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                if (d.State == GameState.Forge) d.LeaveForge();
                yield return null;
            }
            d.Run.RevivalsLeft = 0;
            d.DebugKillPlayer();
            Assert.AreEqual(GameState.Dying, d.State);
            Capture("dying");
            t = Time.realtimeSinceStartup;
            while (d.State == GameState.Dying && Time.realtimeSinceStartup - t < 15f) yield return null;
            Assert.AreEqual(GameState.GameOver, d.State);
            Assert.Greater(MetaProgress.Data.Chips, 0, "a run should award chips");
            d.QuitToMenu();
            Assert.AreEqual(GameState.MainMenu, d.State);
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator BossWaveSpawnsBossAndKillingItClearsTheWave()
        {
            var d = GameDirector.Instance;
            var bot = new Bot();
            GameInput.Bot = bot.Apply;
            GameDirector.DebugTimeScale = 2f;

            d.StartRun(GameDatabase.Characters[0]);
            d.DebugStartWave(5);
            Assert.AreEqual(GameState.Playing, d.State);
            Assert.IsTrue(d.BossAlive, "wave 5 should spawn a boss");
            var b = d.Ecs.Get<Buffs>(); b.Invuln = 999f; d.Ecs.Set(b);

            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 8f)
            {
                yield return null;
                bot.T += Time.unscaledDeltaTime;
                if (d.State == GameState.LevelUp) d.PickOffer(0);
            }
            Capture("boss_fight");
            Assert.IsTrue(d.BossAlive, "boss should still be alive after a few seconds");
            Assert.Greater(d.BossHpFrac, 0f);

            // Bring the boss to 1 HP and shoot it directly (the auto gun prefers the swarmers crowding the bot).
            start = Time.realtimeSinceStartup;
            bool sawKill = false;
            while (Time.realtimeSinceStartup - start < 20f)
            {
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                if (!d.BossAlive) { sawKill = true; break; }
                using (var ents = d.Ecs.EnemyEntities(Allocator.Temp))
                {
                    foreach (var e in ents)
                    {
                        var en = d.Ecs.Em.GetComponentData<Enemy>(e);
                        if (en.Boss == 0) continue;
                        var h = d.Ecs.Em.GetComponentData<Health>(e);
                        if (h.Value > 1f) { h.Value = 1f; d.Ecs.Em.SetComponentData(e, h); }
                        var bp = d.Ecs.Em.GetComponentData<Pos>(e).Value;
                        d.Ecs.SpawnPlayerShot(bp - new float2(3f, 0f), new float2(1f, 0f),
                            new Projectile { Kind = ProjKind.Normal, Damage = 5f, Life = 1f, Speed = 20f, Knockback = 1f }, Data.ShapeId.Cube, 0.4f,
                            new float4(1f, 1f, 1f, 1f));
                    }
                }
                yield return null;
            }
            Assert.IsTrue(sawKill, "killing the boss should end the boss fight");
            Capture("boss_dead");
            Assert.AreEqual(1, d.Run.BossesKilled);
            start = Time.realtimeSinceStartup;
            while (d.State != GameState.Forge && Time.realtimeSinceStartup - start < 20f)
            {
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                yield return null;
            }
            Assert.AreEqual(GameState.Forge, d.State, "boss kill should lead to the Forge");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator FaceEffectsGallery()
        {
            var d = GameDirector.Instance;
            var bot = new Bot { Still = true };
            GameInput.Bot = bot.Apply;
            GameDirector.DebugTimeScale = 1f;
            d.StartRun(GameDatabase.Characters[0]);
            var grunt = GameDatabase.Enemy("grunt");
            Assert.IsNotNull(grunt);

            // Kill feel: a line of grunts right in front of the gun -> flash, squash, freeze, throw, splat, shells.
            yield return WaitReal(0.5f);
            var pp0 = d.Ecs.PlayerPos;
            for (int i = 0; i < 6; i++) d.Ecs.SpawnEnemy(grunt, pp0 + new float2(3f + i * 0.9f, (i % 2) * 0.8f - 0.4f), false, 0.3f, 0f, 0f);
            for (int f = 0; f < 40; f++)
            {
                if (f % 4 == 0) Capture($"kill_seq_{f:00}");
                yield return null;
            }

            string[] faces = { "bolt", "melee", "mend", "twin", "devour", "reroll", "meteor", "frost", "aegis", "goldrush", "magnet" };
            foreach (var id in faces)
            {
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                var b = d.Ecs.Get<Buffs>(); b.Invuln = 999f; d.Ecs.Set(b);
                var pp = d.Ecs.PlayerPos;
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI * 2f / 10f;
                    d.Ecs.SpawnEnemy(grunt, pp + new float2(Mathf.Cos(a), Mathf.Sin(a)) * 6f, false, 2f, 0f, 0.2f);
                }
                yield return WaitReal(0.3f);
                d.DebugActivateFace(id, 3);
                yield return WaitReal(id == "meteor" ? 0.5f : 0.1f);
                Capture($"face_{id}_a");
                yield return WaitReal(id == "meteor" ? 0.45f : 0.35f);
                Capture($"face_{id}_b");
                yield return WaitReal(1.2f);
            }
            Assert.AreEqual(GameState.Playing, d.State == GameState.LevelUp ? GameState.Playing : d.State);
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator RolledFaceIsUsedByClickingWithCooldown()
        {
            var d = GameDirector.Instance;
            var bot = new Bot { Still = true, Mouse = new Vector2(Screen.width * 0.5f, Screen.height * 0.6f) };
            GameInput.Bot = bot.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            Assert.IsNull(d.Ability, "a new run starts without an ability");

            // Melee: click -> cooldown starts -> it comes back.
            d.DebugSetAbility("melee", 1);
            Assert.IsNotNull(d.Ability);
            Assert.IsTrue(d.Ability.Ready);
            bot.LmbDownNext = true;
            yield return null;
            yield return null;
            Assert.IsFalse(d.Ability.Ready, "using the ability should start its cooldown");
            Assert.Greater(d.Ability.CooldownLeft, 0f);
            float t0 = Time.realtimeSinceStartup;
            while (!d.Ability.Ready && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            Assert.IsTrue(d.Ability.Ready, "the cooldown should finish");

            // Clicking during the cooldown does nothing but shake the ring.
            d.DebugSetAbility("devour", 1);
            bot.LmbDownNext = true;
            yield return null;
            yield return null;
            float cd = d.Ability.CooldownLeft;
            Assert.Greater(cd, 1f, "Devour has a long cooldown");
            bot.LmbDownNext = true;
            yield return null;
            Assert.LessOrEqual(d.Ability.CooldownLeft, cd, "a click during the cooldown must not restart it");

            // Refresh is a one-use face: it refills the roll count to full and is spent.
            d.DebugSetAbility("reroll", 1);
            d.Run.RollsLeft = 0;
            bot.LmbDownNext = true;
            yield return null;
            yield return null;
            Assert.IsNull(d.Ability, "Refresh is used up after one click");
            Assert.GreaterOrEqual(d.Run.RollsLeft, d.Run.RollsPerWave, "Refresh refills the dice rolls");
            Assert.Greater(d.Run.RollsLeft, 0);

            // Rolling sets a new ability once the dice land.
            bot.RollNext = true;
            yield return WaitReal(1.2f);
            Assert.IsNotNull(d.Ability, "the rolled face becomes the current ability");
            Capture("ability_after_roll");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator MorphDashesIntoTheTargetAndBecomesIt()
        {
            var d = GameDirector.Instance;
            var bot = new Bot { Still = true };
            GameInput.Bot = bot.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            var grunt = GameDatabase.Enemy("grunt");
            var target = d.Ecs.SpawnEnemy(grunt, d.Ecs.PlayerPos + new float2(5f, 0f), false, 50f, 0f, 0f); // tough, harmless, still
            d.DebugSetAbility("copy", 1);
            yield return null;
            var sp = d.Rig.Cam.WorldToScreenPoint(new Vector3(d.Ecs.PlayerPos.x + 5f, 0f, d.Ecs.PlayerPos.y));
            bot.Mouse = new Vector2(sp.x, sp.y);
            bot.LmbDownNext = true;
            bot.LmbHeld = true;
            yield return WaitReal(0.3f);
            Assert.AreEqual(CopyPhase.Aiming, d.Copy, "holding on an enemy aims the Morph (slow motion)");
            Assert.AreEqual(target, d.CopyTarget);
            bot.LmbHeld = false;
            bot.LmbUpNext = true;
            yield return null;
            yield return null;
            Assert.AreEqual(CopyPhase.Dashing, d.Copy, "releasing locks the target and dashes");
            float t0 = Time.realtimeSinceStartup;
            while (d.Ecs.PlayerCopy.Time <= 0f && Time.realtimeSinceStartup - t0 < 2f) yield return null;
            var form = d.Ecs.PlayerCopy;
            Assert.Greater(form.Time, 0f, "the hero should have eaten the target and morphed");
            Assert.AreEqual(grunt.Index, form.EnemyDef);
            Assert.IsFalse(d.Ecs.Em.Exists(target), "the target is consumed");
            Assert.Less(Time.realtimeSinceStartup - t0, 1.2f, "the dash is quick");
            Assert.IsFalse(d.Ability.Ready, "Morph goes on cooldown");
            yield return WaitReal(0.5f);
            Capture("morphed_after_dash");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator DuplicateDropsDecoysThatPullEnemies()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = new Bot { Still = true }.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            float2 pp = d.Ecs.PlayerPos;
            var grunt = GameDatabase.Enemy("grunt");
            var e = d.Ecs.SpawnEnemy(grunt, pp + new float2(5f, 0f), false, 20f, 0f, 1f);
            d.DebugActivateFace("twin", 1);
            yield return null;
            Assert.AreEqual(1, d.Ecs.DecoyCount, "level 1 Duplicate drops one decoy");
            // Move the hero away; the enemy should go for the decoy, not the hero.
            d.Ecs.Em.SetComponentData(d.Ecs.Player, new Pos { Value = pp + new float2(-12f, 0f) });
            yield return WaitReal(1.2f);
            float2 ep = d.Ecs.Em.GetComponentData<Pos>(e).Value;
            Assert.Less(math.distance(ep, pp), 3.5f, "an enemy within the taunt radius chases the decoy");
            // Level 4 = up to four at once; dropping more replaces the oldest.
            for (int i = 0; i < 6; i++) { d.DebugActivateFace("twin", 4); yield return null; }
            yield return null;
            Assert.LessOrEqual(d.Ecs.DecoyCount, 4, "no more than four decoys stand at once");
            Assert.GreaterOrEqual(d.Ecs.DecoyCount, 3);
            Capture("decoys");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator ShadowClonesGrowToFiveAndTakeEnemyForms()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = new Bot { Still = true }.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            var def = GameDatabase.Weapons.Find(w => w.Kind == WeaponKind.Clones);
            Assert.IsNotNull(def, "Weapons sheet has the Shadow Clones passive");
            var owned = new OwnedWeapon { Def = def, Level = 3 };
            d.Run.Weapons.Add(owned);
            d.RefreshBuild();
            yield return null;
            Assert.AreEqual(3, d.Ecs.CloneCount);
            owned.Level = 5;
            d.RefreshBuild();
            yield return null;
            Assert.AreEqual(5, d.Ecs.CloneCount, "max level = five clones");
            d.Run.CloneForm = GameDatabase.Enemy("gunner").Index;
            d.RefreshBuild();
            yield return null;
            using (var q = d.Ecs.Em.CreateEntityQuery(typeof(CloneUnit)).ToComponentDataArray<CloneUnit>(Allocator.Temp))
                foreach (var c in q) Assert.AreEqual(1, c.HasForm, "clones wear the chosen enemy form");
            d.Run.Weapons.Remove(owned);
            d.RefreshBuild();
            yield return null;
            Assert.AreEqual(0, d.Ecs.CloneCount);
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator EnemiesSpawnOffScreenAndTheStartIsCalm()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = new Bot { Still = true }.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return WaitReal(1f);
            Assert.AreEqual(0, d.Ecs.EnemyCount, "wave 1 opens with a few calm seconds");
            GameDirector.DebugTimeScale = 3f;
            var seen = new System.Collections.Generic.HashSet<Unity.Entities.Entity>();
            int checkedSpawns = 0;
            float t0 = Time.realtimeSinceStartup;
            while (checkedSpawns < 8 && Time.realtimeSinceStartup - t0 < 30f)
            {
                using (var ents = d.Ecs.EnemyEntities(Allocator.Temp))
                using (var pos = d.Ecs.EnemyPositions(Allocator.Temp))
                    for (int i = 0; i < ents.Length; i++)
                    {
                        if (!seen.Add(ents[i])) continue;
                        var vp = d.Rig.Cam.WorldToViewportPoint(new Vector3(pos[i].Value.x, 0f, pos[i].Value.y));
                        bool onScreen = vp.x > 0.02f && vp.x < 0.98f && vp.y > 0.02f && vp.y < 0.98f;
                        Assert.IsFalse(onScreen, $"enemy appeared on screen at viewport {vp}");
                        checkedSpawns++;
                    }
                yield return null;
            }
            Assert.GreaterOrEqual(checkedSpawns, 8, "enemies should keep coming");
            Assert.LessOrEqual(d.Ecs.EnemyCount, 20, "wave 1 stays small");
            GameDirector.DebugTimeScale = 1f;
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator UiIsTheAuthoredCanvasWithPanels()
        {
            var d = GameDirector.Instance;
            var ui = Object.FindFirstObjectByType<UiRefs>();
            Assert.IsNotNull(ui, "the UI prefab (Resources/UI/GameCanvas) is instantiated");
            var scaler = ui.GetComponent<UnityEngine.UI.CanvasScaler>();
            Assert.AreEqual(UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize, scaler.uiScaleMode);
            yield return null;
            Assert.IsTrue(ui.Menu.activeInHierarchy, "main menu panel is shown at the menu");
            Assert.IsFalse(ui.Hud.activeInHierarchy);
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            yield return null;
            Assert.IsTrue(ui.Hud.activeInHierarchy, "HUD panel during a run");
            Assert.IsFalse(ui.Menu.activeInHierarchy);
            StringAssert.StartsWith("Wave: 01", ui.WaveText.text);
            d.DebugSetAbility("melee", 1);
            yield return null;
            Assert.IsNotNull(ui.AbilityBar, "the HUD has the bottom-centre ability bar");
            Assert.IsTrue(ui.AbilitySlots[0].Root.gameObject.activeInHierarchy, "one ability button per die");
            Assert.IsFalse(ui.AbilitySlots[1].Root.gameObject.activeInHierarchy, "one die = one button");
            Assert.AreEqual("MELEE", ui.AbilitySlots[0].Name.text);
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator TripleDiceGiveThreeAbilitiesUsedByKeysAndButtons()
        {
            var d = GameDirector.Instance;
            var ui = Object.FindFirstObjectByType<UiRefs>();
            var bot = new Bot { Still = true, Mouse = new Vector2(Screen.width * 0.6f, Screen.height * 0.6f) };
            GameInput.Bot = bot.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            d.DebugAddDie();
            d.DebugAddDie();
            d.DebugAddDie(); // capped at three
            Assert.AreEqual(3, d.Run.Dice.Count, "Triple Dice is the max");

            // One roll fills all three slots.
            bot.RollNext = true;
            yield return WaitReal(1.2f);
            for (int i = 0; i < 3; i++) Assert.IsNotNull(d.Abilities[i], $"die {i + 1} gives slot {i + 1} an ability");
            yield return null;
            for (int i = 0; i < 3; i++) Assert.IsTrue(ui.AbilitySlots[i].Root.gameObject.activeInHierarchy, $"button {i + 1} shows");
            Capture("triple_dice_bar");

            // E / 2 uses the second slot, at the cursor.
            d.DebugSetAbility("melee", 1, 0);
            d.DebugSetAbility("devour", 1, 1);
            d.DebugSetAbility("mend", 1, 2);
            bot.SlotDownNext = 1;
            yield return null;
            yield return null;
            Assert.IsFalse(d.Abilities[1].Ready, "E uses slot 2");
            Assert.IsTrue(d.Abilities[0].Ready, "slot 1 is untouched");
            Assert.IsTrue(d.Abilities[2].Ready, "slot 3 is untouched");
            Assert.AreEqual(1, d.SelectedSlot, "the used slot becomes the selected one");

            // A tap on the third button (a press inside it) uses slot 3 and never reaches the battlefield.
            var btn = ui.AbilitySlots[2].Background.rectTransform;
            Vector2 center = RectTransformUtility.WorldToScreenPoint(null, btn.TransformPoint(btn.rect.center));
            Assert.AreEqual(2, GameDirector.AbilityButtonAt(center), "the HUD reports the button under the finger");
            bot.Mouse = center;
            bot.LmbDownNext = true;
            yield return null;
            yield return null;
            Assert.IsFalse(d.Abilities[2].Ready, "tapping button 3 uses slot 3");
            Assert.IsTrue(d.Abilities[0].Ready, "the tap did not also use the selected slot");

            // A click on the battlefield uses the selected slot (now 3, on cooldown) - so slot 1 stays ready.
            bot.Mouse = new Vector2(Screen.width * 0.6f, Screen.height * 0.6f);
            bot.LmbDownNext = true;
            yield return null;
            Assert.IsTrue(d.Abilities[0].Ready);
            bot.SlotDownNext = 0;
            yield return null;
            yield return null;
            Assert.IsFalse(d.Abilities[0].Ready, "Q uses slot 1");
            Capture("triple_dice_used");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(150000)]
        public IEnumerator SandalMomThrowsScreamsAndRewardsCallMom()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = new Bot { Still = true }.Apply;
            GameDirector.DebugTimeScale = 2f;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            var mom = GameDatabase.Enemy("mom");
            float2 pp = d.Ecs.PlayerPos;
            var boss = d.Ecs.SpawnEnemy(mom, pp + new float2(0f, 9f), false, 1f, 1f, 0f);
            var em = d.Ecs.Em;
            var zoneQ = em.CreateEntityQuery(typeof(DamageZone));
            var shotQ = em.CreateEntityQuery(typeof(EnemyShot));
            float hp0 = d.Ecs.PlayerHealth.Value;

            // Her first phase throws a huge sandal at you (a telegraphed ring that hurts you when it lands).
            bool sawSandal = false, hurt = false;
            int maxShots = 0;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 14f && !(sawSandal && hurt && maxShots >= 12))
            {
                using (var zs = zoneQ.ToComponentDataArray<DamageZone>(Allocator.Temp))
                    foreach (var z in zs) if (z.Vfx == ZoneVfx.Sandal && z.PlayerDamage > 0f) sawSandal = true;
                if (d.Ecs.PlayerHealth.Value < hp0) hurt = true;
                maxShots = Mathf.Max(maxShots, shotQ.CalculateEntityCount());
                if (sawSandal && !hurt) { var h = d.Ecs.PlayerHealth; h.Value = Mathf.Max(h.Value, 60f); d.Ecs.SetPlayerHealth(h); }
                if (hurt) { var b = d.Ecs.Get<Buffs>(); b.Invuln = 999f; d.Ecs.Set(b); }
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                yield return null;
            }
            Capture("sandal_mom");
            Assert.IsTrue(sawSandal, "the Sandal Mom throws a sandal at the hero");
            Assert.IsTrue(hurt, "a sandal landing on the hero hurts");
            Assert.GreaterOrEqual(maxShots, 12, "her scream is a stream of bullets");

            // Kill her: Call Mom.
            Assert.IsNull(d.Run.FindWeapon("mom"));
            start = Time.realtimeSinceStartup;
            while (em.Exists(boss) && Time.realtimeSinceStartup - start < 15f)
            {
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                var h = em.GetComponentData<Health>(boss);
                if (h.Value > 1f) { h.Value = 1f; em.SetComponentData(boss, h); }
                var bp = em.GetComponentData<Pos>(boss).Value;
                d.Ecs.SpawnPlayerShot(bp - new float2(3f, 0f), new float2(1f, 0f),
                    new Projectile { Kind = ProjKind.Normal, Damage = 5f, Life = 1f, Speed = 20f, Knockback = 1f }, Data.ShapeId.Cube, 0.4f, new float4(1f));
                yield return null;
            }
            yield return WaitReal(0.3f);
            var reward = d.Run.FindWeapon("mom");
            Assert.IsNotNull(reward, "killing the Sandal Mom gives Call Mom");
            Assert.AreEqual(1, reward.Level);

            // She comes back as your clone and throws sandals at enemies; from Lv 2 a giant sandal falls too.
            var grunt = GameDatabase.Enemy("grunt");
            for (int i = 0; i < 4; i++) d.Ecs.SpawnEnemy(grunt, d.Ecs.PlayerPos + new float2(6f + i, 3f), false, 50f, 0f, 0f);
            yield return WaitReal(1.6f);
            Assert.GreaterOrEqual(d.Ecs.DecoyCount, 1, "Call Mom brings the Mom clone");
            d.DebugSetMom(2);
            bool ownSandal = false;
            start = Time.realtimeSinceStartup;
            while (!ownSandal && Time.realtimeSinceStartup - start < 6f)
            {
                using (var zs = zoneQ.ToComponentDataArray<DamageZone>(Allocator.Temp))
                    foreach (var z in zs) if (z.Vfx == ZoneVfx.Sandal && z.PlayerDamage <= 0f && z.Damage > 0f) ownSandal = true;
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                yield return null;
            }
            Capture("call_mom");
            Assert.IsTrue(ownSandal, "the Mom clone / giant sandal hits enemies");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator DiceShieldsBlockEnemyBullets()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = new Bot { Still = true }.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            d.Run.Weapons.Add(new OwnedWeapon { Def = GameDatabase.Weapon("orbit"), Level = 1 });
            d.RefreshBuild();
            yield return null;
            yield return null;
            var em = d.Ecs.Em;
            var orbQ = em.CreateEntityQuery(typeof(Orbiter), typeof(Pos));
            float2 shieldPos;
            using (var op = orbQ.ToComponentDataArray<Pos>(Allocator.Temp))
            {
                Assert.Greater(op.Length, 0, "Dice Shields circle the hero");
                shieldPos = op[0].Value;
            }
            var pf = d.Ecs.Prefabs;
            Entity Shot(float2 at)
            {
                var e = em.Instantiate(pf.EnemyShot);
                em.SetComponentData(e, new Pos { Value = at });
                em.SetComponentData(e, new Vel { Value = float2.zero });
                em.SetComponentData(e, new EnemyShot { Damage = 5f, Life = 3f, Radius = 0.15f });
                em.SetComponentData(e, new Visual { Mesh = (byte)Data.ShapeId.Sphere, Scale = new float3(0.3f), Y = 0.6f, Color = new float4(1f) });
                return e;
            }
            var onShield = Shot(shieldPos);
            // Somewhere in the open: campus buildings stop bullets, so pick a spot clear of them.
            float2 farAt = d.Ecs.PlayerPos + new float2(14f, 14f);
            foreach (var c in new[] { new float2(14f, 14f), new float2(-14f, 10f), new float2(12f, -12f), new float2(-12f, -12f), new float2(0f, 10f) })
                if (Presentation.CampusView.WalkDistance(new Vector2(d.Ecs.PlayerPos.x + c.x, d.Ecs.PlayerPos.y + c.y)) > 1.5f) { farAt = d.Ecs.PlayerPos + c; break; }
            var far = Shot(farAt);
            yield return null;
            yield return null;
            Assert.IsFalse(em.Exists(onShield), "a bullet touching a shield is blocked");
            Assert.IsTrue(em.Exists(far), "bullets elsewhere keep flying");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator SplitOffsPopOutStunned()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = new Bot { Still = true }.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            var em = d.Ecs.Em;
            var sp = d.Ecs.SpawnEnemy(GameDatabase.Enemy("splitter"), d.Ecs.PlayerPos + new float2(8f, 0f), false, 1f, 1f, 0f);
            var h = em.GetComponentData<Health>(sp); h.Value = 0.5f; em.SetComponentData(sp, h);
            float2 at = em.GetComponentData<Pos>(sp).Value;
            d.Ecs.SpawnPlayerShot(at - new float2(2f, 0f), new float2(1f, 0f),
                new Projectile { Kind = ProjKind.Normal, Damage = 5f, Life = 1f, Speed = 20f, Knockback = 0f }, Data.ShapeId.Cube, 0.4f, new float4(1f));
            int swarmerDef = GameDatabase.Enemy("swarmer").Index;
            bool found = false;
            float start = Time.realtimeSinceStartup;
            while (!found && Time.realtimeSinceStartup - start < 3f)
            {
                yield return null;
                using (var ents = d.Ecs.EnemyEntities(Allocator.Temp))
                    foreach (var e in ents)
                    {
                        var en = em.GetComponentData<Enemy>(e);
                        if (en.Def != swarmerDef) continue;
                        found = true;
                        Assert.Greater(en.FreezeTimer, 0f, "a split-off swarmer starts stunned");
                    }
            }
            Assert.IsTrue(found, "the splitter splits");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator DevModeStartsADraftedRun()
        {
            var d = GameDirector.Instance;
            var ui = Object.FindFirstObjectByType<UiRefs>();
            Assert.IsNotNull(ui.PageDev, "the menu has the Dev Mode page");
            Assert.IsNotNull(ui.DevModeButton.Button, "and a Dev Mode button");
            GameInput.Bot = new Bot { Still = true }.Apply;
            var v = new DevSettings
            {
                Character = GameDatabase.Characters[0].Id, Dice = 3, FaceLevel = 3, Wave = 7, Boss = "mom", Level = 5,
                Weapon = "orbit", MomLevel = 2, God = true, FreeRolls = true,
            };
            for (int i = 0; i < 6; i++) v.Faces[i] = "meteor";
            v.Faces[6] = "frost";
            d.StartRun(GameDatabase.Characters[0], v);
            Assert.IsTrue(d.DevRun);
            Assert.AreEqual(7, d.Run.Wave, "starts at the drafted wave");
            Assert.AreEqual(3, d.Run.Dice.Count, "with the drafted number of dice");
            Assert.AreEqual("meteor", d.Run.Dice[0].Slots[3].Face.Id, "and the drafted faces");
            Assert.AreEqual("frost", d.Run.Dice[1].Slots[0].Face.Id);
            Assert.AreEqual(3, d.Run.Dice[0].Slots[0].Level);
            Assert.AreEqual(5, d.Run.Level);
            Assert.IsNotNull(d.Run.FindWeapon("orbit"));
            Assert.AreEqual(2, d.Run.FindWeapon("mom").Level);
            Assert.IsTrue(d.BossAlive, "the drafted boss comes in at the start");
            yield return WaitReal(0.5f);
            Assert.AreEqual(mom(), d.BossName);
            var h = d.Ecs.PlayerHealth; h.Value = 5f; d.Ecs.SetPlayerHealth(h);
            yield return WaitReal(0.3f);
            Assert.Greater(d.Ecs.PlayerHealth.Value, 5f, "God mode refills HP");
            d.Run.RollsLeft = 0;
            yield return WaitReal(0.2f);
            Assert.GreaterOrEqual(d.Run.RollsLeft, 1, "free rolls");
            Capture("dev_run");
            d.QuitToMenu();
            Assert.IsFalse(d.DevRun && d.State == GameState.Playing);
        }

        static string mom() => GameDatabase.Enemy("mom").Name;

        // ------------------------------------------------------------------ helpers

        static IEnumerator WaitReal(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                var d = GameDirector.Instance;
                if (d != null && d.State == GameState.LevelUp) d.PickOffer(0);
                yield return null;
            }
        }

        static void ShopOnce(GameDirector d)
        {
            // Free swap and swap back.
            d.ClickDieSlot(0, 0); d.ClickDieSlot(0, 1);
            d.ClickDieSlot(0, 1); d.ClickDieSlot(0, 0);
            foreach (var o in d.ShopOffers.ToArray())
            {
                if (o.Sold || d.Run.Gold < o.Cost) continue;
                d.BuyShopOffer(o);
                if (d.Placing != PlaceMode.None) d.ClickDieSlot(0, 5);
            }
            if (d.Run.Gold >= d.ShopRerollCost) d.RerollShop();
        }

        static bool TryNearestEnemyScreen(GameDirector d, out Vector2 screen)
        {
            screen = default;
            var pp = d.Ecs.PlayerPos;
            using (var pos = d.Ecs.EnemyPositions(Allocator.Temp))
            {
                int best = -1;
                float bd = 400f;
                for (int i = 0; i < pos.Length; i++)
                {
                    float dd = math.distancesq(pos[i].Value, pp);
                    if (dd < bd) { bd = dd; best = i; }
                }
                if (best < 0) return false;
                var s = d.Rig.Cam.WorldToScreenPoint(new Vector3(pos[best].Value.x, 0f, pos[best].Value.y));
                screen = new Vector2(s.x, s.y);
                return true;
            }
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator HeroFacesTheCursor()
        {
            var d = GameDirector.Instance;
            var bot = new Bot { Still = true };
            GameInput.Bot = bot.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            foreach (float side in new[] { 1f, -1f })
            {
                float2 pp = d.Ecs.PlayerPos;
                var sp = d.Rig.Cam.WorldToScreenPoint(new Vector3(pp.x + side * 6f, 0f, pp.y));
                bot.Mouse = new Vector2(sp.x, sp.y);
                yield return WaitReal(0.4f);
                var v = d.Ecs.Em.GetComponentData<Visual>(d.Ecs.Player);
                float lookX = math.cos(-v.RotY);
                Assert.Greater(lookX * side, 0.9f, "the hero turns to face the cursor");
            }
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator HeavyMeleeEnemiesSlamAndBetrayersLunge()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = new Bot { Still = true }.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            int melee = 0, ranged = 0;
            foreach (var e in GameDatabase.Enemies)
            {
                if (e.IsBoss) continue;
                if (e.Pattern == null || e.Pattern.Type == PatternType.None) melee++; else ranged++;
            }
            Assert.Greater(melee, ranged * 2, "most regular enemies fight up close");
            float2 pp = d.Ecs.PlayerPos;
            var uncle = GameDatabase.Enemy("brute");
            Assert.AreEqual(EnemyBehaviour.Bruiser, uncle.Behaviour);
            Assert.Greater(uncle.Size, 1.8f, "heavy melee enemies are big");
            var e1 = d.Ecs.SpawnEnemy(uncle, pp + new float2(3f, 0f), false, 50f, 1f, 1f);
            bool slam = false;
            float t0 = Time.realtimeSinceStartup;
            while (!slam && Time.realtimeSinceStartup - t0 < 6f)
            {
                using (var zs = d.Ecs.Em.CreateEntityQuery(typeof(DamageZone)).ToComponentDataArray<DamageZone>(Allocator.Temp))
                    foreach (var z in zs) if (z.Vfx == ZoneVfx.Slam && z.PlayerDamage > 0f) slam = true;
                yield return null;
            }
            Assert.IsTrue(slam, "a judgmental uncle in reach winds up a telegraphed ground slam");
            Capture("uncle_slam");
            d.Ecs.KillAllEnemies(false);
            yield return null;

            // The betrayer circles to the hero's back before lunging.
            var betrayer = GameDatabase.Enemy("lancer");
            Assert.AreEqual(EnemyBehaviour.Flanker, betrayer.Behaviour);
            pp = d.Ecs.PlayerPos;
            var e2 = d.Ecs.SpawnEnemy(betrayer, pp + new float2(6f, 0f), false, 50f, 0f, 1f);
            yield return WaitReal(0.8f);
            bool lunged = false;
            t0 = Time.realtimeSinceStartup;
            while (!lunged && Time.realtimeSinceStartup - t0 < 8f)
            {
                if (d.Ecs.Em.Exists(e2) && d.Ecs.Em.GetComponentData<Enemy>(e2).Windup > 0f) lunged = true;
                yield return null;
            }
            Assert.IsTrue(lunged, "the betrayer lunges");
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator MeleeWeaponsGrowAndBossPowersKeepTheirSlot()
        {
            var d = GameDirector.Instance;
            var bot = new Bot { Still = true, Mouse = new Vector2(Screen.width * 0.6f, Screen.height * 0.6f) };
            GameInput.Bot = bot.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;

            // Melee weapons: every rarity exists; a swing's width grows with level.
            for (int r = 0; r <= (int)Rarity.Legendary; r++)
                Assert.IsTrue(GameDatabase.MeleeWeapons.Exists(m => (int)m.Rarity == r), $"a {(Rarity)r} melee weapon exists");
            Assert.AreEqual("ruler", d.Run.Melee.Id, "runs start with the ruler");
            d.DebugSetMelee("lathi");
            d.DebugSetAbility("melee", 1, 0);
            bot.SlotDownNext = 0;
            yield return null;
            float cone1 = 2f;
            using (var zs = d.Ecs.Em.CreateEntityQuery(typeof(DamageZone)).ToComponentDataArray<DamageZone>(Allocator.Temp))
                foreach (var z in zs) if (z.Vfx == ZoneVfx.Slash) cone1 = math.min(cone1, z.ConeCos);
            Assert.Less(cone1, 1f, "the swing made a slash zone");
            d.Run.Level = 20;
            d.DebugSetAbility("melee", 5, 0);
            yield return WaitReal(0.3f);
            bot.SlotDownNext = 0;
            yield return null;
            float cone2 = 2f;
            using (var zs = d.Ecs.Em.CreateEntityQuery(typeof(DamageZone)).ToComponentDataArray<DamageZone>(Allocator.Temp))
                foreach (var z in zs) if (z.Vfx == ZoneVfx.Slash) cone2 = math.min(cone2, z.ConeCos);
            Assert.Less(cone2, cone1, "higher levels swing wider");
            Capture("lathi_swing");

            // Boss power: beating the Sandal Mom puts her throw in the first boss slot (Z) - its own slot, apart from the
            // dice's Q / E / R. Rolls never touch it, and every die keeps its own slot.
            d.DebugSetBossPower("mom", 0);
            int zSlot = GameDirector.BossAbilitySlot(0);
            Assert.AreEqual(3, zSlot, "boss slots come after the 3 dice slots");
            Assert.AreEqual("sandalthrow", d.Abilities[zSlot].Face.Id);
            Assert.AreEqual("melee", d.Abilities[0].Face.Id, "the boss power did not take a dice slot");
            bot.RollNext = true;
            yield return WaitReal(1.2f);
            Assert.IsNotNull(d.Abilities[zSlot], "the boss slot survives a roll");
            Assert.AreEqual("sandalthrow", d.Abilities[zSlot].Face.Id, "dice never overwrite the boss power");
            Assert.IsNotNull(d.Abilities[0], "die 1 fills Q");
            for (int s = 0; s < GameDirector.MaxAbilitySlots; s++)
                Assert.IsFalse(d.Abilities[s] != null && d.Abilities[s].Face.IsBossPower, "no boss power in a dice slot");
            Assert.IsTrue(Object.FindFirstObjectByType<UiRefs>().BossPowerBar.gameObject.activeInHierarchy, "the boss row is on the HUD");
            bot.SlotDownNext = zSlot;
            yield return null;
            yield return null;
            bool sandal = false;
            using (var zs = d.Ecs.Em.CreateEntityQuery(typeof(DamageZone)).ToComponentDataArray<DamageZone>(Allocator.Temp))
                foreach (var zz in zs) if (zz.Vfx == ZoneVfx.Sandal && zz.PlayerDamage <= 0f) sandal = true;
            Assert.IsTrue(sandal, "Z throws the boss's sandal");

            // Beating her again levels the power up instead of taking another slot.
            d.DebugBeatBoss("mom");
            Assert.AreEqual(2, d.Abilities[zSlot].Level);
            Assert.AreEqual(1, d.Run.BossPowerCount);
            d.QuitToMenu();
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator DecoysCanBeUpgradedToShoot()
        {
            var d = GameDirector.Instance;
            GameInput.Bot = new Bot { Still = true }.Apply;
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            d.Run.DecoyBonus = 2;
            for (int i = 0; i < 6; i++) { d.DebugActivateFace("twin", 1); yield return null; }
            yield return null;
            Assert.AreEqual(3, d.Ecs.DecoyCount, "extra decoy upgrades raise how many stand at once");
            d.Ecs.KillAllEnemies(false);
            d.Run.DecoyRanged = true;
            d.DebugActivateFace("twin", 1);
            yield return null;
            bool gun = false;
            using (var ds = d.Ecs.Em.CreateEntityQuery(typeof(Decoy)).ToComponentDataArray<Decoy>(Allocator.Temp))
                foreach (var dc in ds) if (dc.Boss == 0 && dc.Gun.Pattern != (byte)PatternType.None) gun = true;
            Assert.IsTrue(gun, "ranged decoys carry a gun");
            d.Run.DecoyRanged = false;
            d.Run.DecoyForm = GameDatabase.Enemy("gunner").Index;
            d.DebugActivateFace("twin", 1);
            yield return null;
            Capture("decoys_upgraded");
            d.QuitToMenu();
        }

        void Capture(string label)
        {
            captureRequested = true;
            captureLabel = label;
        }

        void OnAfterDraw()
        {
            if (!captureRequested) return;
            captureRequested = false;
            var d = GameDirector.Instance;
            if (d == null || d.Rig == null || d.Rig.Cam == null) return;
            var cam = d.Rig.Cam;
            const int w = 960, h = 540;
            var rt = RenderTexture.GetTemporary(w, h, 24);
            var prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(captureDir, $"{captureIndex++:000}_{captureLabel}.png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
