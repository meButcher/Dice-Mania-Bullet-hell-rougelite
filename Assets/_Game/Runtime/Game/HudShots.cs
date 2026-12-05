using System.Collections;
using System.IO;
using DiceMania.Data;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace DiceMania.Game
{
    /// <summary>
    /// Command line <c>-hudshots &lt;folder&gt;</c>: plays a short scripted run with bot input, saves screenshots of the HUD
    /// (menu, rolling 3D die, the rolled ability, cooldown ring, Melee, Bullet, two dice, game over) and quits.
    /// Lets a build's UI be checked with nobody at the keyboard. Uses its own save slot, never the player's.
    /// </summary>
    public class HudShots : MonoBehaviour
    {
        const string SaveKey = "dicemania_save_hudshots";
        string dir;
        int index;
        Vector2 mouse;
        bool lmbDown, lmbHeld, roll;
        int slotKey = -1;

        public static void StartIfRequested(GameDirector d)
        {
            if (Application.platform == RuntimePlatform.WebGLPlayer || Application.isEditor) return;
            string[] args;
            try { args = System.Environment.GetCommandLineArgs(); }
            catch (System.Exception) { return; }
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-hudshots")
                {
                    d.gameObject.AddComponent<HudShots>().dir = args[i + 1];
                    return;
                }
        }

        void Start()
        {
            Application.runInBackground = true;
            MetaProgress.Key = SaveKey;
            PlayerPrefs.DeleteKey(SaveKey);
            MetaProgress.Load();
            StartCoroutine(Script());
        }

        void Bot()
        {
            GameInput.Move = Vector2.zero;
            GameInput.MousePos = mouse;
            GameInput.LmbDown = lmbDown;
            lmbDown = false;
            GameInput.LmbHeld = lmbHeld || GameInput.LmbDown;
            GameInput.Roll = roll;
            roll = false;
            for (int i = 0; i < 3; i++) GameInput.SlotDown[i] = GameInput.SlotHeld[i] = i == slotKey;
            slotKey = -1;
        }

        IEnumerator Shot(string name)
        {
            // End of frame: the back buffer holds the finished frame, HUD included.
            yield return new WaitForEndOfFrame();
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            tex.Apply(false);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, $"{index++:00}_{name}.png"), tex.EncodeToPNG());
            Destroy(tex);
            yield return null;
        }

        static IEnumerator Wait(float seconds) { yield return new WaitForSecondsRealtime(seconds); }

        void AimAtNearestEnemy(GameDirector d)
        {
            if (d.Rig == null || d.Rig.Cam == null || d.Ecs == null) return;
            float2 pp = d.Ecs.PlayerPos, best = pp + new float2(4f, 1f);
            float bd = float.MaxValue;
            using (var ep = d.Ecs.EnemyPositions(Allocator.Temp))
                for (int i = 0; i < ep.Length; i++)
                {
                    float dd = math.distancesq(ep[i].Value, pp);
                    if (dd < bd) { bd = dd; best = ep[i].Value; }
                }
            var sp = d.Rig.Cam.WorldToScreenPoint(new Vector3(best.x, 0f, best.y));
            mouse = new Vector2(sp.x, sp.y);
        }

        IEnumerator Use(GameDirector d, string face, int level, string shot, float shotDelay)
        {
            d.DebugSetAbility(face, level);
            yield return Wait(0.35f);
            AimAtNearestEnemy(d);
            lmbDown = true;
            yield return Wait(shotDelay);
            yield return Shot(shot);
        }

        IEnumerator Script()
        {
            var d = GameDirector.Instance;
            while (d == null || d.State != GameState.MainMenu) { yield return null; d = GameDirector.Instance; }
            yield return Wait(1.2f);
            yield return Shot("menu");

            // The codex pages: heroes, a boss in the bestiary, an ability with its levels.
            var cx = FindFirstObjectByType<UiRefs>();
            if (cx != null && cx.HeroesButton != null && cx.HeroesButton.Button != null && cx.CodexHeroes.Root != null)
            {
                cx.HeroesButton.Button.onClick.Invoke();
                yield return Wait(0.4f);
                yield return Shot("codex_heroes");
                cx.BestiaryButton.Button.onClick.Invoke();
                int mom = CodexText.Bestiary().FindIndex(x => x.Def is EnemyDef e && e.Id == "mom");
                if (mom >= 0 && mom < cx.CodexBestiary.Entries.Length) cx.CodexBestiary.Entries[mom].Button.Button.onClick.Invoke();
                yield return Wait(0.4f);
                yield return Shot("codex_bestiary_boss");
                int brute = CodexText.Bestiary().FindIndex(x => x.Def is EnemyDef e && e.Id == "brute");
                if (brute >= 0 && brute < cx.CodexBestiary.Entries.Length) cx.CodexBestiary.Entries[brute].Button.Button.onClick.Invoke();
                yield return Wait(0.4f);
                yield return Shot("codex_bestiary_enemy");
                cx.AbilitiesButton.Button.onClick.Invoke();
                int melee = CodexText.Abilities().FindIndex(x => x.Def is FaceDef f && f.Id == "melee");
                if (melee >= 0 && melee < cx.CodexAbilities.Entries.Length) cx.CodexAbilities.Entries[melee].Button.Button.onClick.Invoke();
                yield return Wait(0.4f);
                yield return Shot("codex_abilities");
                cx.BackButtons[0].Button.onClick.Invoke();
                yield return Wait(0.3f);
                yield return Shot("menu_with_codex");
            }

            GameInput.Bot = Bot;
            mouse = new Vector2(Screen.width * 0.62f, Screen.height * 0.55f);
            d.StartRun(GameDatabase.Characters[0]);
            yield return Wait(3f);
            yield return Shot("run_start");

            roll = true;
            yield return Wait(0.16f);
            yield return Shot("die_tumbling");
            float t0 = Time.realtimeSinceStartup;
            while (d.Ability == null && Time.realtimeSinceStartup - t0 < 3f) yield return null;
            yield return Wait(0.12f);
            yield return Shot("die_landed");

            yield return Use(d, "melee", 2, "melee_slash", 0.05f);
            yield return Wait(0.12f);
            yield return Shot("melee_cooldown");

            yield return Use(d, "devour", 1, "devour", 0.5f);
            yield return Wait(2.2f);
            yield return Shot("devour_cooldown_ring");
            lmbDown = true; // clicking during the cooldown shakes the ring
            yield return Wait(0.05f);
            yield return Shot("cooldown_deny");

            d.DebugSetAbility("bolt", 3);
            yield return Wait(0.3f);
            AimAtNearestEnemy(d);
            lmbDown = true;
            lmbHeld = true;
            yield return Wait(0.07f);
            yield return Shot("bullet_fire");
            yield return Wait(0.6f);
            yield return Shot("bullet_hold");
            lmbHeld = false;

            d.DebugSetAbility("reroll", 1);
            yield return Wait(0.4f);
            yield return Shot("refresh_ready");

            // Morph: hold on an enemy (slow motion, marker + beam), release to fire, become the enemy.
            d.DebugSetAbility("copy", 1);
            yield return Wait(0.4f);
            AimAtNearestEnemy(d);
            lmbDown = true;
            lmbHeld = true;
            yield return Wait(0.35f);
            AimAtNearestEnemy(d);
            yield return Wait(0.1f);
            yield return Shot("morph_aim");
            lmbHeld = false;
            yield return Wait(0.25f);
            yield return Shot("morph_shot");
            t0 = Time.realtimeSinceStartup;
            while (d.Copy != CopyPhase.None && Time.realtimeSinceStartup - t0 < 6f) yield return null;
            yield return Wait(0.5f);
            yield return Shot("morphed");

            // A two-dice hero (the Gambler) for the multi-dice layout.
            var gambler = GameDatabase.Character("gambler");
            if (gambler != null)
            {
                d.QuitToMenu();
                yield return Wait(0.5f);
                d.StartRun(gambler);
                yield return Wait(2f);
                roll = true;
                yield return Wait(0.16f);
                yield return Shot("two_dice_tumbling");
                yield return Wait(1f);
                yield return Shot("two_dice_landed");

                // Triple Dice: three abilities in the bottom-centre bar; E uses the second, a tap on a button the third.
                d.DebugAddDie();
                yield return Wait(0.3f);
                roll = true;
                yield return Wait(1.2f);
                yield return Shot("three_dice_bar");
                d.DebugSetAbility("melee", 2, 1);
                d.DebugSetAbility("bolt", 2, 2);
                AimAtNearestEnemy(d);
                yield return Wait(0.2f);
                slotKey = 1;
                yield return Wait(0.08f);
                yield return Shot("key_e_used");
                d.PressAbilitySlot(2, true, Vector3.zero);
                yield return Wait(0.1f);
                yield return Shot("button_tap_used");
            }

            // Dev Mode: the page, then a drafted run straight into the Sandal Mom (wave 10) with Dice Shields.
            d.QuitToMenu();
            yield return Wait(0.5f);
            var ui = FindAnyObjectByType<UiRefs>();
            if (ui != null && ui.DevModeButton != null && ui.DevModeButton.Button != null)
            {
                ui.DevModeButton.Button.onClick.Invoke();
                yield return Wait(0.4f);
                yield return Shot("dev_mode_page");
                if (ui.BackButtons != null && ui.BackButtons.Length > 0) ui.BackButtons[ui.BackButtons.Length - 1].Button.onClick.Invoke();
            }
            var dev = new DevSettings { Character = "roller", Dice = 2, Wave = 10, Boss = "mom", Weapon = "orbit", God = true, FreeRolls = true };
            d.StartRun(GameDatabase.Characters[0], dev);
            var em = d.Ecs.Em;
            var zoneQ = em.CreateEntityQuery(typeof(DiceMania.ECS.DamageZone));
            var shotQ = em.CreateEntityQuery(typeof(DiceMania.ECS.EnemyShot));
            bool SandalInFlight(bool hostile, float maxLeft = 99f)
            {
                using (var zs = zoneQ.ToComponentDataArray<DiceMania.ECS.DamageZone>(Allocator.Temp))
                    foreach (var z in zs)
                        if (z.Vfx == DiceMania.ECS.ZoneVfx.Sandal && z.Delay > 0.2f && z.Delay < maxLeft && (z.PlayerDamage > 0f) == hostile) return true;
                return false;
            }
            t0 = Time.realtimeSinceStartup;
            while (!SandalInFlight(true, 0.55f) && Time.realtimeSinceStartup - t0 < 8f) { if (d.State == GameState.LevelUp) d.PickOffer(0); yield return null; }
            yield return Shot("sandal_in_flight");
            t0 = Time.realtimeSinceStartup;
            while (SandalInFlight(true) && Time.realtimeSinceStartup - t0 < 3f) yield return null;
            yield return Wait(0.3f);
            yield return Shot("sandal_landed");
            t0 = Time.realtimeSinceStartup;
            while (shotQ.CalculateEntityCount() < 25 && Time.realtimeSinceStartup - t0 < 12f) { if (d.State == GameState.LevelUp) d.PickOffer(0); yield return null; }
            yield return Shot("scream_vs_shields");

            // Call Mom (the reward for killing her): the clone throws sandals; Lv 2 adds the giant sandal.
            d.DebugSetMom(2);
            var grunt = GameDatabase.Enemy("grunt");
            for (int i = 0; i < 6; i++) d.Ecs.SpawnEnemy(grunt, d.Ecs.PlayerPos + new float2(-8f + i, -5f), false, 40f, 0f, 0.3f);
            t0 = Time.realtimeSinceStartup;
            while (!SandalInFlight(false, 0.6f) && Time.realtimeSinceStartup - t0 < 6f) { if (d.State == GameState.LevelUp) d.PickOffer(0); yield return null; }
            yield return Shot("call_mom");

            d.QuitToMenu();
            yield return Wait(0.5f);
            d.StartRun(GameDatabase.Characters[0]);
            yield return Wait(1.5f);

            // The end screen: one HP left, and the next hit ends the run (the death check runs when damage lands).
            t0 = Time.realtimeSinceStartup;
            while (d.State != GameState.GameOver && Time.realtimeSinceStartup - t0 < 25f)
            {
                if (d.State == GameState.Playing && d.Ecs.Player != Unity.Entities.Entity.Null)
                {
                    var h = d.Ecs.PlayerHealth;
                    if (h.Value > 1f) { h.Value = 1f; d.Ecs.SetPlayerHealth(h); }
                }
                yield return null;
            }
            yield return Wait(0.8f);
            yield return Shot("game_over");

            GameInput.Bot = null;
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
            yield return Wait(0.5f);
            Application.Quit();
        }
    }
}
