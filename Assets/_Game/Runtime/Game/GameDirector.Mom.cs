using System.Collections.Generic;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Presentation;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace DiceMania.Game
{
    /// <summary>
    /// Boss rewards (Enemies sheet: Reward) - killing the Sandal Mom gives "Call Mom": she comes back as a clone every
    /// few seconds and throws sandals at the enemies; from Lv 2 a giant sandal also falls on them every few seconds.
    /// Also Dev Mode runs (drafted hero, dice, wave, boss, level, weapons).
    /// </summary>
    public partial class GameDirector
    {
        float momCallTimer, momBigTimer;
        readonly List<EnemyDef> pendingRewards = new List<EnemyDef>();

        /// <summary>True while the run was started from Dev Mode (no chips or best scores are saved).</summary>
        public bool DevRun { get; private set; }
        string devBoss = "";
        bool devGod, devFreeRolls, devBossPending;

        void ResetBossRewards()
        {
            momCallTimer = 1.5f;
            momBigTimer = GameDatabase.Cfg("MomBigSandalEvery", 6f);
            pendingRewards.Clear();
        }

        void QueueBossReward(EnemyDef d)
        {
            if (d != null && !string.IsNullOrEmpty(d.Reward)) pendingRewards.Add(d);
        }

        /// <summary>Runs after the ECS buffers are read (adding a weapon rebuilds entities).</summary>
        void GrantPendingRewards()
        {
            if (pendingRewards.Count == 0 || Run == null) return;
            foreach (var d in pendingRewards) GrantReward(d.Reward, d);
            pendingRewards.Clear();
        }

        /// <summary>Gives (or levels up) the reward weapon <paramref name="weaponId"/>. Returns false if there is nothing to give.</summary>
        public bool GrantReward(string weaponId, EnemyDef from = null)
        {
            var wd = GameDatabase.Weapon(weaponId);
            if (wd == null || Run == null) return false;
            var owned = Run.FindWeapon(wd.Id);
            string who = from != null ? from.Name.ToUpper() + " DEFEATED!  " : "";
            if (owned == null)
            {
                Run.Weapons.Add(new OwnedWeapon { Def = wd, Level = 1 });
                ShowBanner(who + "NEW: " + wd.Name.ToUpper(), wd.Color, 3.2f);
            }
            else if (owned.Level < wd.MaxLevel)
            {
                owned.Level++;
                ShowBanner(who + wd.Name.ToUpper() + " Lv " + owned.Level, wd.Color, 3.2f);
            }
            else return false;
            if (wd.Kind == WeaponKind.Mom) momCallTimer = Mathf.Min(momCallTimer, 1f);
            RefreshBuild();
            return true;
        }

        /// <summary>Test / debug hook: give Call Mom at a level.</summary>
        public void DebugSetMom(int level)
        {
            var wd = GameDatabase.Weapons.Find(w => w.Kind == WeaponKind.Mom);
            if (wd == null || Run == null) return;
            Run.Weapons.RemoveAll(w => w.Def.Kind == WeaponKind.Mom);
            if (level > 0) Run.Weapons.Add(new OwnedWeapon { Def = wd, Level = Mathf.Clamp(level, 1, wd.MaxLevel) });
            momCallTimer = 0.5f;
            momBigTimer = 1.5f;
            RefreshBuild();
        }

        /// <summary>The boss whose reward is this weapon (her look is used for the clone).</summary>
        static EnemyDef RewardBoss(WeaponDef w) => GameDatabase.Enemies.Find(e => e.Reward == w.Id);

        void UpdateBossRewards(float dt)
        {
            var w = Run.Weapons.Find(x => x.Def.Kind == WeaponKind.Mom);
            if (w == null) return;
            var d = w.Def;
            int l = w.Level;
            float dmg = Lvl.At(d.Damage, d.DamagePerLevel, l);
            float radius = Lvl.At(d.Area, d.AreaPerLevel, l) * Run.Area;
            float cd = Mathf.Max(2f, d.Cooldown * Mathf.Max(0.2f, 1f - d.CooldownReductionPerLevel * (l - 1)) * Run.CooldownMult);

            momCallTimer -= dt;
            if (momCallTimer <= 0f)
            {
                momCallTimer = cd;
                CallMom(w, dmg, radius);
            }

            if (l >= Mathf.RoundToInt(GameDatabase.Cfg("MomBigSandalLevel", 2)))
            {
                momBigTimer -= dt;
                if (momBigTimer <= 0f)
                {
                    float2 pp = Ecs.PlayerPos;
                    if (NearestEnemy(pp, 22f, out float2 target))
                    {
                        momBigTimer = Mathf.Max(1.5f, GameDatabase.Cfg("MomBigSandalEvery", 6f) * Run.CooldownMult);
                        float big = radius * GameDatabase.Cfg("MomBigSandalRadiusMult", 2f);
                        float bigDmg = dmg * Run.Might * GameDatabase.Cfg("MomBigSandalDamageMult", 3f);
                        float2 from = MomPosition(out var p) ? p : pp + new float2(-3f, 4f);
                        Ecs.ThrowSandal(from, target, big, bigDmg, F4(d.Color, 1f));
                        Floaters.Add(new FloatingText
                        {
                            World = new Vector3(from.x, 2.6f, from.y), Vel = new Vector3(0f, 2.5f, 0f), Text = "BIG SANDAL!",
                            Color = d.Color, Size = 1.1f, Pop = 1.2f, Life = 0.9f,
                        });
                        Audio.Play(SfxPlayer.Id.Heavy, 0.05f, 0.9f, 0.7f);
                    }
                    else momBigTimer = 0.5f;
                }
            }
        }

        void CallMom(OwnedWeapon w, float dmg, float radius)
        {
            var d = w.Def;
            int l = w.Level;
            var boss = RewardBoss(d);
            float2 pp = Ecs.PlayerPos;
            float2 at = pp + (float2)(Vector2)(UnityEngine.Random.insideUnitCircle.normalized * 2.6f);
            float life = d.Life * Run.Duration;
            var decoy = new Decoy
            {
                Life = life, MaxLife = life, Hp = 200f + 100f * l, MaxHp = 200f + 100f * l,
                Taunt = GameDatabase.Cfg("MomTaunt", 5f), Reach = 2.4f, Damage = dmg * 0.3f, Interval = 0.9f, Timer = 0.6f, Boss = 1,
                Gun = new Shooter
                {
                    Pattern = (byte)PatternType.Sandal, Count = Mathf.Max(1, Lvl.AtInt(d.Count, d.CountPerLevel, l)), Spread = radius,
                    BulletSpeed = 15f, Damage = dmg, Cooldown = GameDatabase.Cfg("MomThrowEvery", 1.3f), Timer = 0.4f, Range = 20f,
                },
                Color = F4(d.Color, 0.6f),
            };
            float size = boss != null ? Mathf.Clamp(boss.Size * 0.5f, 1.2f, 2.6f) : 2f;
            byte mesh = boss != null ? EcsBridge.EnemyModel(boss) : (byte)ShapeId.Cube;
            Ecs.SpawnDecoy(at, decoy, mesh, size, 99);
            var c = F4(d.Color, 1f);
            Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
            {
                Fx.Shockwave(ecb, pf, at, 0.2f, 0.4f, 3.5f, c, 0.4f);
                Fx.Glow(ecb, pf, at, 1f, 3f, c, 0.25f);
            });
            Floaters.Add(new FloatingText
            {
                World = new Vector3(at.x, 2.6f, at.y), Vel = new Vector3(0f, 2.5f, 0f), Text = "MOM!", Color = d.Color, Size = 1.3f, Pop = 1.3f, Life = 1f,
            });
            Audio.Play(SfxPlayer.Id.Copy, 0.1f, 0.7f, 1.2f);
        }

        /// <summary>Where the Mom clone stands (the boss-form decoy closest to the hero).</summary>
        bool MomPosition(out float2 pos)
        {
            pos = default;
            using (var dp = Ecs.DecoyPositions(Allocator.Temp))
            {
                if (dp.Length == 0) return false;
                float2 pp = Ecs.PlayerPos;
                float bd = float.MaxValue;
                for (int i = 0; i < dp.Length; i++)
                {
                    float d = math.distancesq(dp[i].Value, pp);
                    if (d < bd) { bd = d; pos = dp[i].Value; }
                }
            }
            return true;
        }

        bool NearestEnemy(float2 from, float range, out float2 target)
        {
            target = from;
            float bd = range * range;
            bool found = false;
            using (var ep = Ecs.EnemyPositions(Allocator.Temp))
                for (int i = 0; i < ep.Length; i++)
                {
                    float d = math.distancesq(ep[i].Value, from);
                    if (d < bd) { bd = d; target = ep[i].Value; found = true; }
                }
            return found;
        }

        // ------------------------------------------------------------------ Dev Mode

        /// <summary>Starts a run drafted in Dev Mode (DevMode.S).</summary>
        public void StartDevRun()
        {
            var v = DevMode.S;
            var ch = DevMode.Character;
            if (ch == null) return;
            StartRun(ch, v);
        }

        /// <summary>Applies the Dev Mode draft to the new run (before its first wave starts).</summary>
        void ApplyDev(DevSettings v)
        {
            DevRun = v != null;
            devBoss = v != null ? v.Boss ?? "" : "";
            devGod = v != null && v.God;
            devFreeRolls = v != null && v.FreeRolls;
            // A drafted boss also shows up right away when the start wave has none.
            devBossPending = v != null && GameDatabase.Enemy(devBoss) != null && !GameDatabase.WaveFor(Mathf.Max(1, v.Wave)).IsBossWave;
            if (v == null) return;

            Run.Dice.Clear();
            Run.Dice.AddRange(DevMode.BuildDice(v));
            Run.CopyLevel = Mathf.Max(1, Run.MaxFaceLevel("copy"));
            var extra = GameDatabase.Weapon(v.Weapon);
            if (extra != null && Run.FindWeapon(extra.Id) == null) Run.Weapons.Add(new OwnedWeapon { Def = extra, Level = 1 });
            var mom = GameDatabase.Weapons.Find(w => w.Kind == WeaponKind.Mom);
            if (mom != null && v.MomLevel > 0) Run.Weapons.Add(new OwnedWeapon { Def = mom, Level = Mathf.Clamp(v.MomLevel, 1, mom.MaxLevel) });
            int lvl = Mathf.Clamp(v.Level, 1, 99);
            Run.Level = lvl;
            Run.XpToNext = RunState.XpForLevel(lvl);
            pendingLevelUps = lvl - 1;
            RefreshBuild();
        }

        /// <summary>Dev Mode: God mode refills HP when it gets low; free rolls keep the dice rolling.</summary>
        void UpdateDevCheats()
        {
            if (!DevRun) return;
            if (devGod)
            {
                var h = Ecs.PlayerHealth;
                if (h.Value > 0f && h.Value < h.Max * 0.35f) { h.Value = h.Max; Ecs.SetPlayerHealth(h); }
            }
            if (devFreeRolls && Run.RollsLeft < 1) Run.RollsLeft = 1;
        }

        /// <summary>The boss for a boss wave: Dev Mode's pick, else one of the wave's (Boss "a|b" = either).</summary>
        EnemyDef PickBoss(WaveDef wd)
        {
            var forced = DevRun ? GameDatabase.Enemy(devBoss) : null;
            if (forced != null) return forced;
            var ids = (wd.Boss ?? "").Split('|');
            var list = new List<EnemyDef>();
            foreach (var id in ids) { var e = GameDatabase.Enemy(id.Trim()); if (e != null) list.Add(e); }
            return list.Count == 0 ? null : list[UnityEngine.Random.Range(0, list.Count)];
        }
    }
}
