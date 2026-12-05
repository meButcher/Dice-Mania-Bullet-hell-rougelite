using System.Collections;
using System.Linq;
using DiceMania.Data;
using DiceMania.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiceMania.Tests
{
    /// <summary>The guided tutorial on a first run, and the codex pages (heroes, enemies &amp; bosses, abilities).</summary>
    public class TutorialTests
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
            MetaProgress.Load();   // a fresh save: the tutorial has not been seen
        }

        [TearDown]
        public void TearDown()
        {
            GameInput.Bot = null;
            if (GameDirector.Instance != null && GameDirector.Instance.State != GameState.MainMenu) GameDirector.Instance.QuitToMenu();
        }

        static UiRefs Ui => Object.FindFirstObjectByType<UiRefs>();

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator FirstRunWalksThroughTheTutorial()
        {
            var d = GameDirector.Instance;
            Assert.IsFalse(MetaProgress.Data.SeenTutorial);
            bool move = true, roll = false, useQ = false;
            GameInput.Bot = () =>
            {
                GameInput.Move = move ? new Vector2(Mathf.Cos(Time.unscaledTime), Mathf.Sin(Time.unscaledTime * 0.7f)) : Vector2.zero;
                GameInput.MousePos = new Vector2(Screen.width * 0.6f, Screen.height * 0.5f);
                GameInput.Roll = roll; roll = false;
                GameInput.Pause = false; GameInput.LmbDown = false; GameInput.LmbUp = false; GameInput.LmbHeld = false;
                for (int i = 0; i < 3; i++) { GameInput.SlotDown[i] = i == 0 && useQ; GameInput.SlotHeld[i] = false; GameInput.SlotUp[i] = false; }
                useQ = false;
            };
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            Assert.IsTrue(d.TutorialActive, "a first run starts the guided tutorial");
            Assert.AreEqual(0, d.TutorialStep);
            float clock0 = d.WaveTimeLeft;

            // 1 Move, 2 auto-fire
            yield return WaitFor(() => d.TutorialStep >= 2, 20f);
            Assert.AreEqual(2, d.TutorialStep, "moving and watching auto-fire lead to the roll step");
            yield return null; yield return null;   // the card shows the new step from the next frame
            var tu = Ui.Tutorial;
            Assert.IsTrue(tu.Root.activeInHierarchy, "the tutorial card is on screen");
            StringAssert.Contains("ROLL", tu.Title.text);
            Assert.AreEqual(TutorialTarget.Die, d.TutorialPoint);
            Assert.IsTrue(tu.Pointer.gameObject.activeInHierarchy, "the pointer ring circles the die");

            // 3 Roll -> 4 Use it
            roll = true;
            yield return WaitFor(() => d.TutorialStep >= 3, 6f);
            Assert.AreEqual(3, d.TutorialStep, "rolling moves on to using the ability");
            yield return new WaitForSecondsRealtime(0.3f);
            for (int i = 0; i < 40 && d.TutorialStep == 3; i++)
            {
                useQ = true;
                yield return new WaitForSecondsRealtime(0.25f);
            }
            Assert.AreEqual(4, d.TutorialStep, "using the rolled ability moves on to gems and levels");
            Assert.AreEqual(clock0, d.WaveTimeLeft, 0.6f, "the wave clock waits during the first lessons");

            // Skip from the card's button.
            tu.Skip.Button.onClick.Invoke();
            yield return null;
            Assert.IsFalse(d.TutorialActive);
            Assert.IsTrue(MetaProgress.Data.SeenTutorial, "skipping counts as seen");
            Assert.IsFalse(tu.Root.activeInHierarchy);
            d.QuitToMenu();
            yield return null;

            // Seen: the next run starts without it; the menu's Tutorial button brings it back.
            d.StartRun(GameDatabase.Characters[0]);
            yield return null;
            Assert.IsFalse(d.TutorialActive);
            d.QuitToMenu();
            yield return null;
            Ui.TutorialButton.Button.onClick.Invoke();
            yield return null;
            Assert.AreEqual(GameState.Playing, d.State);
            Assert.IsTrue(d.TutorialActive, "the Tutorial button replays it");
        }

        [UnityTest]
        public IEnumerator CodexPagesShowEveryHeroEnemyAndAbility()
        {
            var ui = Ui;
            Assert.IsNotNull(ui.CodexHeroes.Root, "Page_Heroes is in the UI prefab");

            ui.HeroesButton.Button.onClick.Invoke();
            yield return null;
            Assert.IsTrue(ui.CodexHeroes.Root.activeInHierarchy);
            Assert.AreEqual(GameDatabase.Characters.Count, ui.CodexHeroes.Entries.Count(e => e.Root.gameObject.activeSelf));
            Assert.IsTrue(ui.CodexHeroes.Portrait.gameObject.activeSelf && ui.CodexHeroes.Portrait.sprite != null, "heroes have baked portraits");
            StringAssert.Contains("Die 1", ui.CodexHeroes.Body.text);
            ui.CodexHeroes.Entries[1].Button.Button.onClick.Invoke();
            yield return null;
            Assert.AreEqual(GameDatabase.Characters[1].Name, ui.CodexHeroes.Title.text);
            ui.BackButtons[0].Button.onClick.Invoke();

            ui.BestiaryButton.Button.onClick.Invoke();
            yield return null;
            var best = ui.CodexBestiary;
            int rows = GameDatabase.Enemies.Count + 2;   // + the ENEMIES and BOSSES headings
            Assert.AreEqual(rows, best.Entries.Count(e => e.Root.gameObject.activeSelf), "every enemy and boss is listed");
            foreach (var e in GameDatabase.Enemies)
            {
                int i = CodexText.Bestiary().FindIndex(x => x.Def == e);
                best.Entries[i].Button.Button.onClick.Invoke();
                yield return null;
                Assert.AreEqual(e.Name, best.Title.text);
                Assert.IsNotNull(best.Portrait.sprite, $"{e.Name} has a portrait");
                Assert.Greater(best.Body.text.Length, 60);
                if (Resources.Load<Texture2D>("CodexClips/enemy_" + e.Id) != null)
                    Assert.IsTrue(best.Clip.gameObject.activeSelf && best.Clip.texture != null, $"{e.Name} plays its clip");
            }

            ui.AbilitiesButton.Button.onClick.Invoke();
            yield return null;
            var ab = ui.CodexAbilities;
            var list = CodexText.Abilities();
            Assert.LessOrEqual(list.Count, ab.Entries.Length, "the abilities list fits the page's rows");
            Assert.AreEqual(list.Count, ab.Entries.Count(e => e.Root.gameObject.activeSelf));
            int bolt = list.FindIndex(x => x.Def is FaceDef f && f.Id == "bolt");
            ab.Entries[bolt].Button.Button.onClick.Invoke();
            yield return null;
            var face = GameDatabase.Face("bolt");
            StringAssert.Contains("Lv " + face.MaxLevel, ab.Body.text, "every upgrade level is listed");
        }

        static IEnumerator WaitFor(System.Func<bool> done, float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!done() && Time.realtimeSinceStartup - t0 < seconds)
            {
                var d = GameDirector.Instance;
                if (d.State == GameState.LevelUp) d.PickOffer(0);
                if (d.State == GameState.Playing) { var h = d.Ecs.PlayerHealth; h.Value = h.Max; d.Ecs.SetPlayerHealth(h); }
                yield return null;
            }
        }
    }
}
