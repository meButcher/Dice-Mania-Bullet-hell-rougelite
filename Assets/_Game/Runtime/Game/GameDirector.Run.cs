using System.Collections.Generic;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Presentation;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace DiceMania.Game
{
    public partial class GameDirector
    {
        public WaveDef CurrentWave { get; private set; }
        public float WaveTimeLeft { get; private set; }
        public float WaveElapsed { get; private set; }
        public bool BossAlive { get; private set; }
        public float BossHpFrac { get; private set; }
        public string BossName { get; private set; } = "";
        public int ChipsEarnedLastRun { get; private set; }
        public bool LastRunWon { get; private set; }

        int pendingLevelUps, pendingChests;
        float spawnAcc, eventTimer, waveClearTimer;
        int maxEnemies = 900;
        float waveHpMult = 1, waveDmgMult = 1, waveSpeedMult = 1;
        int bossesAliveCount;

        public int FinalWave => Mathf.RoundToInt(GameDatabase.Cfg("FinalWave", 15));

        // ------------------------------------------------------------------ run start / end

        public void StartRun(CharacterDef ch) => StartRun(ch, null);

        /// <summary>Starts a run; <paramref name="dev"/> (Dev Mode) drafts the dice, wave, boss, level and weapons.</summary>
        public void StartRun(CharacterDef ch, DevSettings dev)
        {
            if (ch == null) ch = GameDatabase.Characters[0];
            Ecs.ClearRun();
            EndCopy();
            Ecs.ApplyConfig(false);

            Run = new RunState { Character = ch, MetaLevels = MetaProgress.MetaLevelsDict() };
            Run.Melee = GameDatabase.Melee("ruler") ?? (GameDatabase.MeleeWeapons.Count > 0 ? GameDatabase.MeleeWeapons[0] : null);
            foreach (var faces in ch.Dice) Run.Dice.Add(Die.FromIds(faces));
            var w = GameDatabase.Weapon(ch.StartWeapon) ?? GameDatabase.Weapons[0];
            Run.Weapons.Add(new OwnedWeapon { Def = w, Level = 1 });
            Run.RecalculateStats();
            Run.XpToNext = RunState.XpForLevel(1);
            Run.RevivalsLeft = Run.Revivals;
            Run.CopyLevel = Mathf.Max(1, Run.MaxFaceLevel("copy"));

            Ecs.SpawnPlayer(ch, Run.MaxHP);
            ClearAbilities();
            LastRoll = null;
            DiceCubes.Show(null);
            RefreshBuild();
            var h = Ecs.PlayerHealth; h.Value = h.Max; Ecs.SetPlayerHealth(h);

            maxEnemies = Mathf.RoundToInt(GameDatabase.Cfg("MaxEnemies", 900));
            pendingLevelUps = pendingChests = 0;
            ResetBossRewards();
            ResetPowers();
            ApplyDev(dev);
            BeginTutorial(dev);
            slowTimer = 0f;
            Floaters.Clear();
            Rig.Snap(Vector3.zero);
            MetaProgress.Data.SelectedCharacter = ch.Id;
            MetaProgress.Data.TotalRuns++;
            MetaProgress.Save();

            StartWave(dev != null ? Mathf.Max(1, dev.Wave) : 1);
        }

        void StartWave(int wave)
        {
            Run.Wave = wave;
            CurrentWave = GameDatabase.WaveFor(wave);
            var wd = CurrentWave;
            float endless = wave > FinalWave ? 1f + GameDatabase.Cfg("EndlessHpGrowth", 0.25f) * (wave - FinalWave) : 1f;
            waveHpMult = wd.HpMult * endless;
            waveDmgMult = wd.DamageMult * (wave > FinalWave ? 1f + 0.05f * (wave - FinalWave) : 1f);
            waveSpeedMult = wd.SpeedMult;
            WaveTimeLeft = wd.Duration;
            WaveElapsed = 0f;
            spawnAcc = 0f;
            eventTimer = wd.EventEvery;
            Run.RollsLeft = Run.RollsPerWave;
            Run.RollRechargeTimer = 0f;
            BossAlive = false;
            bossesAliveCount = 0;

            bool devBossNow = devBossPending;
            devBossPending = false;
            if ((wd.IsBossWave && (wave <= FinalWave || wave % 5 == 0)) || devBossNow)
            {
                var bd = PickBoss(wd);
                if (bd != null)
                {
                    float2 pp = Ecs.PlayerPos;
                    float2 bp = math.clamp(pp + new float2(0, 14f), -GameDatabase.Cfg("ArenaHalfSize", 55) + 6, GameDatabase.Cfg("ArenaHalfSize", 55) - 6);
                    Ecs.SpawnEnemy(bd, bp, false, waveHpMult * LevelHpMult, waveDmgMult * LevelDmgMult, 1f);
                    BossAlive = true;
                    bossesAliveCount = 1;
                    ShowBanner("BOSS: " + bd.Name.ToUpper(), new Color(1f, 0.3f, 0.6f), 3f);
                    Audio.Play(SfxPlayer.Id.Boss);
                    Rig.Shake(0.6f);
                    Rig.Punch(0.15f);
                    var bc = new float4(bd.Color.r, bd.Color.g, bd.Color.b, 1f);
                    float bsize = bd.Size;
                    Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
                    {
                        Fx.Shockwave(ecb, pf, bp, 0.2f, bsize * 0.5f, bsize * 4f, bc, 0.7f);
                        Fx.Glow(ecb, pf, bp, 1f, bsize * 3f, bc, 0.4f);
                        Fx.Splat(ecb, pf, bp, bsize * 1.6f, new float4(0.05f, 0.03f, 0.05f, 0.1f), 20f, ref r);
                    });
                }
            }
            else ShowBanner("WAVE " + wave, Color.white, 2f);

            SetState(GameState.Playing);
        }

        void UpdateWave(float dt)
        {
            var wd = CurrentWave;
            WaveElapsed += dt;
            if (BossAlive && Ecs.FindBoss(out var bossHp, out int bossDef))
            {
                BossHpFrac = bossHp.Value / Mathf.Max(1f, bossHp.Max);
                BossName = bossDef >= 0 && bossDef < GameDatabase.Enemies.Count ? GameDatabase.Enemies[bossDef].Name : "Boss";
            }
            bool bossWave = BossAlive || (wd.IsBossWave && wd.Duration <= 0f);
            if (!bossWave)
            {
                if (!TutorialCalm && !DebugNoSpawns) WaveTimeLeft -= dt;   // the tutorial's first lessons hold the clock
                if (WaveTimeLeft <= 0f) { WaveCleared(); return; }
            }

            // Steady spawning: a calm start, then it climbs with the wave and with your level.
            bool grace = Run.Wave == 1 && WaveElapsed < GameDatabase.Cfg("FirstWaveGrace", 5);
            int lv = ScaledLevels;
            float progress = wd.Duration > 0f ? Mathf.Clamp01(WaveElapsed / wd.Duration) : Mathf.Clamp01(WaveElapsed / 90f);
            float rate = Mathf.Lerp(wd.SpawnRateStart, wd.SpawnRateEnd, progress) * (1f + GameDatabase.Cfg("LevelSpawnGrowth", 0.03f) * lv)
                         * TutorialSpawnScale;
            if (!grace && !DebugNoSpawns) spawnAcc += rate * dt;
            int alive = Ecs.EnemyCount;
            int cap = Mathf.Min(Mathf.RoundToInt(wd.MaxAlive * (1f + GameDatabase.Cfg("LevelMaxAliveGrowth", 0.025f) * lv)), maxEnemies);
            float eliteChance = wd.EliteChance + (Run.Wave > 1 ? GameDatabase.Cfg("LevelEliteGrowth", 0.004f) * lv : 0f);
            while (spawnAcc >= 1f)
            {
                spawnAcc -= 1f;
                if (alive >= cap || wd.Mix.Count == 0) { spawnAcc = 0f; break; }
                var def = PickFromMix(wd);
                if (def == null) break;
                SpawnScaled(def, SpawnPoint(), UnityEngine.Random.value < eliteChance);
                alive++;
            }

            // Spawn events: a pack that walks in together from off screen.
            if (wd.EventEvery > 0f && wd.EventCount > 0)
            {
                eventTimer -= dt;
                if (eventTimer <= 0f)
                {
                    eventTimer = wd.EventEvery;
                    var ed = GameDatabase.Enemy(wd.EventEnemy);
                    if (ed != null) SpawnEvent(ed, wd.EventCount, wd.EventShape);
                }
            }

            // Roll recharge.
            float recharge = GameDatabase.Cfg("RollRechargeSeconds", 25);
            if (recharge > 0f)
            {
                Run.RollRechargeTimer += dt * Run.RollRechargeMult;
                if (Run.RollRechargeTimer >= recharge)
                {
                    Run.RollRechargeTimer = 0f;
                    if (Run.RollsLeft < Run.RollsPerWave) Run.RollsLeft++;
                }
            }
        }

        // ---- Escalation with the player's level (Config: Level*Growth) ----
        /// <summary>Levels that count toward enemy scaling: none until Config LevelScaleStart, then one per level.</summary>
        int ScaledLevels => Mathf.Max(0, Run.Level - Mathf.Max(1, Mathf.RoundToInt(GameDatabase.Cfg("LevelScaleStart", 5))));
        float LevelHpMult => Mathf.Pow(1f + GameDatabase.Cfg("LevelHpGrowth", 0.03f), ScaledLevels);
        float LevelDmgMult => Mathf.Pow(1f + GameDatabase.Cfg("LevelDamageGrowth", 0.01f), ScaledLevels);
        float LevelSpeedMult => Mathf.Min(1.25f, 1f + GameDatabase.Cfg("LevelSpeedGrowth", 0.003f) * ScaledLevels);

        /// <summary>Every regular spawn goes through here: wave multipliers x level multipliers.</summary>
        Unity.Entities.Entity SpawnScaled(EnemyDef def, float2 pos, bool elite) =>
            Ecs.SpawnEnemy(def, pos, elite, waveHpMult * LevelHpMult, waveDmgMult * LevelDmgMult, waveSpeedMult * LevelSpeedMult);

        readonly List<(EnemyDef def, float w)> mixScratch = new List<(EnemyDef, float)>();

        /// <summary>The wave's mix plus every enemy your level has unlocked (Enemies: MinLevel / LevelWeight).</summary>
        EnemyDef PickFromMix(WaveDef wd)
        {
            mixScratch.Clear();
            float total = 0f;
            foreach (var m in wd.Mix)
            {
                var d = GameDatabase.Enemy(m.id);
                if (d == null || m.weight <= 0f) continue;
                mixScratch.Add((d, m.weight));
                total += m.weight;
            }
            float growth = GameDatabase.Cfg("LevelEnemyWeightGrowth", 0.12f);
            foreach (var d in GameDatabase.Enemies)
            {
                if (d.IsBoss || d.LevelWeight <= 0f || Run.Level < d.MinLevel) continue;
                float w = d.LevelWeight * (1f + growth * (Run.Level - d.MinLevel));
                mixScratch.Add((d, w));
                total += w;
            }
            if (mixScratch.Count == 0) return null;
            float r = UnityEngine.Random.value * total;
            foreach (var e in mixScratch) { r -= e.w; if (r <= 0f) return e.def; }
            return mixScratch[mixScratch.Count - 1].def;
        }

        static readonly Vector2[] screenCorners = new Vector2[4];

        /// <summary>A point just beyond the edge of the screen (inside the arena): enemies always walk in from off screen.</summary>
        float2 SpawnPoint()
        {
            float half = GameDatabase.Cfg("ArenaHalfSize", 55) - 2f;
            float2 pp = Ecs.PlayerPos;
            if (Rig == null || Rig.Cam == null)
            {
                float ang = UnityEngine.Random.value * Mathf.PI * 2f;
                return math.clamp(pp + new float2(Mathf.Cos(ang), Mathf.Sin(ang)) * GameDatabase.Cfg("SpawnRadiusMin", 19), -half, half);
            }
            // The visible ground: bounds of the four screen corners projected onto the floor.
            screenCorners[0] = Vector2.zero;
            screenCorners[1] = new Vector2(Screen.width, 0f);
            screenCorners[2] = new Vector2(0f, Screen.height);
            screenCorners[3] = new Vector2(Screen.width, Screen.height);
            float2 lo = new float2(float.MaxValue), hi = new float2(float.MinValue);
            foreach (var c in screenCorners)
            {
                var w = Rig.MouseWorld(c);
                lo = math.min(lo, new float2(w.x, w.z));
                hi = math.max(hi, new float2(w.x, w.z));
            }
            float m = GameDatabase.Cfg("SpawnViewMargin", 3);
            lo -= m;
            hi += m;
            for (int tries = 0; tries < 12; tries++)
            {
                // A random spot on the ring just outside the view rectangle (sides weighted by their length).
                float wdt = hi.x - lo.x, hgt = hi.y - lo.y, t = UnityEngine.Random.value * 2f * (wdt + hgt);
                float2 p;
                if (t < wdt) p = new float2(lo.x + t, lo.y);
                else if (t < 2f * wdt) p = new float2(lo.x + t - wdt, hi.y);
                else if (t < 2f * wdt + hgt) p = new float2(lo.x, lo.y + t - 2f * wdt);
                else p = new float2(hi.x, lo.y + t - 2f * wdt - hgt);
                if (math.all(math.abs(p) <= half)) return p;
            }
            // Pinned against the arena wall: use the arena corner farthest from the hero.
            return new float2(pp.x > 0f ? -half : half, pp.y > 0f ? -half : half);
        }

        void SpawnEvent(EnemyDef def, int count, string shape)
        {
            float half = GameDatabase.Cfg("ArenaHalfSize", 55) - 2f;
            int room = maxEnemies - Ecs.EnemyCount;
            count = Mathf.Min(count, room);
            if (count <= 0) return;
            // Always a pack walking in from off screen (no more rings closing in around the hero).
            float2 c = SpawnPoint();
            for (int i = 0; i < count; i++)
                SpawnScaled(def, math.clamp(c + (float2)(UnityEngine.Random.insideUnitCircle * 2.5f), -half, half), false);
        }

        void OnBossKilled(int count)
        {
            Run.BossesKilled += count;
            bossesAliveCount -= count;
            if (bossesAliveCount <= 0 && BossAlive)
            {
                BossAlive = false;
                ShowBanner("BOSS DEFEATED!", new Color(1f, 0.85f, 0.3f), 3f);
                SlowMo(0.3f, 1.4f);   // after the freeze, let the finish breathe
                WaveCleared();
            }
        }

        void WaveCleared()
        {
            Ecs.KillAllEnemies(true);
            Ecs.MagnetAllPickups();
            waveClearTimer = 2.2f;
            Audio.Play(SfxPlayer.Id.WaveClear);
            if (!BossAlive) ShowBanner("WAVE " + Run.Wave + " CLEARED", new Color(0.5f, 1f, 0.6f), 2.2f);
            MetaProgress.Save(); // keeps the lifetime kill tallies even if the run is quit later
            CancelCopyAim();
            SetState(GameState.WaveClear);
        }

        void UpdateWaveClear(float rdt)
        {
            Vector3 mw = Rig.MouseWorld(GameInput.MousePos);
            Ecs.SetPlayerInput(new float2(GameInput.Move.x, GameInput.Move.y), new float2(mw.x, mw.z));
            ProcessEcsEvents();
            waveClearTimer -= rdt;
            if (waveClearTimer > 0f) return;
            if (pendingLevelUps > 0 || pendingChests > 0 || pendingBossPowers.Count > 0) { OpenLevelUp(); return; }

            if (Run.Wave >= FinalWave && !Run.Endless)
            {
                LastRunWon = true;
                SetState(GameState.Victory);
                ChipsEarnedLastRun = AwardChips(true);
                return;
            }
            OpenForge();
        }

        public void ContinueEndless()
        {
            Run.Endless = true;
            OpenForge();
        }

        void OnPlayerDied()
        {
            if (Run.RevivalsLeft > 0)
            {
                Run.RevivalsLeft--;
                var h = Ecs.PlayerHealth;
                h.Value = h.Max * 0.5f;
                Ecs.SetPlayerHealth(h);
                var b = Ecs.Get<Buffs>(); b.Invuln = 3f; Ecs.Set(b);
                Ecs.Em.DestroyEntity(Ecs.Em.CreateEntityQuery(typeof(EnemyShot)));
                Pool.ClearFree();
                ShowBanner("SECOND CHANCE!", new Color(1f, 0.9f, 0.4f), 2f);
                Rig.Shake(0.7f);
                Flash(0.5f);
                var rp = Ecs.PlayerPos;
                Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
                {
                    Fx.Shockwave(ecb, pf, rp, 0.3f, 0.5f, 12f, new float4(1f, 0.85f, 0.4f, 1f), 0.6f);
                    Fx.Sparkles(ecb, pf, rp, 20, 1.5f, new float4(1f, 0.85f, 0.4f, 1f), ref r);
                });
                return;
            }
            var p = Ecs.PlayerPos;
            var vis = Ecs.Em.GetComponentData<Visual>(Ecs.Player);
            var blue = new float4(0.25f, 0.6f, 1f, 0.8f);
            // Shatter into blue chunks (the original's death), with a freeze, flash and punch-in.
            Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
            {
                SpawnUtil.Burst(ecb, pf, p, 40, blue, 14f, 0.55f, 1.6f, ref r);
                Fx.Debris(ecb, pf, p, 0.6f, 24, blue, 10f, 0.35f, 2f, ref r, (byte)ShapeId.Diamond);
                Fx.Shockwave(ecb, pf, p, 0.3f, 0.5f, 10f, new float4(0.4f, 0.7f, 1f, 1f), 0.8f);
                Fx.Glow(ecb, pf, p, 0.8f, 8f, new float4(0.6f, 0.8f, 1f, 1f), 0.4f);
            });
            vis.Scale = 0f;
            Ecs.Em.SetComponentData(Ecs.Player, vis);
            Ecs.HideGun();
            CancelCopyAim();
            Rig.Shake(1f);
            Rig.Punch(0.3f);
            Flash(0.45f);
            RequestHitStop(0.2f, true);
            Rumble.Pulse(1f, 0.5f);
            Audio.Play(SfxPlayer.Id.Hurt);
            dyingTimer = 1.8f;
            SetState(GameState.Dying);
        }

        /// <summary>Test hook: clear the field and jump straight to a wave (e.g. a boss wave).</summary>
        public void DebugStartWave(int wave)
        {
            if (Run == null) return;
            Ecs.KillAllEnemies(false);
            CancelCopyAim();
            StartWave(wave);
        }

        /// <summary>Test hook: kill the player right now (revivals still apply).</summary>
        public void DebugKillPlayer()
        {
            if (State != GameState.Playing || Ecs.Player == Unity.Entities.Entity.Null) return;
            var h = Ecs.PlayerHealth; h.Value = 0f; Ecs.SetPlayerHealth(h);
            OnPlayerDied();
        }

        void EndRun(bool won)
        {
            LastRunWon = won;
            ChipsEarnedLastRun = AwardChips(won);
            SetState(GameState.GameOver);
        }

        int AwardChips(bool won)
        {
            if (DevRun) return 0; // Dev Mode runs earn nothing and set no records
            int cleared = Mathf.Max(0, Run.Wave - (won ? 0 : 1));
            float chips = cleared * GameDatabase.Cfg("ChipsPerWave", 4) + Run.BossesKilled * GameDatabase.Cfg("ChipsPerBoss", 20)
                          + Run.Kills * GameDatabase.Cfg("ChipsPerKill", 0.05f);
            int c = Mathf.RoundToInt(chips);
            var d = MetaProgress.Data;
            d.Chips += c;
            d.BestWave = Mathf.Max(d.BestWave, Run.Wave);
            d.BestScore = Mathf.Max(d.BestScore, Run.Score);
            MetaProgress.Save();
            return c;
        }

        public void QuitToMenu()
        {
            if (Run != null && (State == GameState.Paused || State == GameState.Playing)) AwardChips(false);
            Ecs.ClearRun();
            EndCopy();
            Run = null;
            TutorialActive = false;
            ClearAbilities();
            Floaters.Clear();
            Rig.Snap(Vector3.zero);
            SetState(GameState.MainMenu);
        }
    }
}
