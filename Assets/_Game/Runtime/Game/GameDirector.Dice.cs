using System.Collections.Generic;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Presentation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace DiceMania.Game
{
    public enum CopyPhase { None, Aiming, Flying, Dashing }

    public partial class GameDirector
    {
        // ---- Dice UI state (read by GameUI) ----
        public RollOutcome LastRoll { get; private set; }
        public float RollAnimTime { get; private set; }      // >0 while the dice tumble
        public float RollShowTime { get; private set; }      // >0 while the result is highlighted
        float rollCooldown;
        RollOutcome pendingRoll;

        // ---- Copy state ----
        public CopyPhase Copy { get; private set; }
        public Entity CopyTarget { get; private set; }
        public string CopyTargetName { get; private set; } = "";
        Entity copyShot, markerRing, markerBeam;
        int copySlot = -1;   // the ability slot whose Morph is being aimed / used
        int copyKey = -1;    // the slot key held to aim it (-1 = the mouse / touch / trigger)
        float copyFlightRealTime;
        float copyTimeScale = 1f;

        // ================================================================== rolling

        void UpdateRolling(float rdt)
        {
            if (rollCooldown > 0f) rollCooldown -= rdt;
            if (RollShowTime > 0f) RollShowTime -= rdt;

            if (RollAnimTime > 0f)
            {
                RollAnimTime -= rdt;
                if (RollAnimTime <= 0f && pendingRoll != null)
                {
                    ApplyRoll(pendingRoll);
                    pendingRoll = null;
                }
                return;
            }

            if (GameInput.Roll) TryRoll();
        }

        public void TryRoll()
        {
            if (State != GameState.Playing || RollAnimTime > 0f || rollCooldown > 0f) return;
            if (Run.RollsLeft <= 0)
            {
                Audio.Play(SfxPlayer.Id.Deny, 0.2f);
                ShowBanner("No rolls left", new Color(1f, 0.5f, 0.5f), 0.8f);
                return;
            }
            Run.RollsLeft--;
            rollCooldown = GameDatabase.Cfg("RollCooldown", 0.5f);
            var cfg = new DiceLogic.ComboConfig
            {
                DoublesMult = GameDatabase.Cfg("DoublesPowerMult", 1.75f),
                TriplesMult = GameDatabase.Cfg("TriplesPowerMult", 3f),
                TriplesBonusRolls = Mathf.RoundToInt(GameDatabase.Cfg("TriplesBonusRolls", 1)),
                StraightBonusRolls = Mathf.RoundToInt(GameDatabase.Cfg("StraightBonusRolls", 1)),
                SnakeEyesLevelBonus = Mathf.RoundToInt(GameDatabase.Cfg("SnakeEyesLevelBonus", 2)),
            };
            pendingRoll = DiceLogic.Roll(Run.Dice, rng, Run.PipHistory, cfg);
            RollAnimTime = GameDatabase.Cfg("RollAnimSeconds", 0.45f);
            Audio.Play(SfxPlayer.Id.Roll, 0.1f);
            RollPunch = 1f;
            var slots = new List<int>();
            foreach (var r in pendingRoll.Rolls) slots.Add(r.SlotIndex);
            DiceCubes.BeginRoll(slots, RollAnimTime);

            // Anticipation: pull energy out of the air into the hero while the dice tumble ("charge" before the cast).
            float2 pp = Ecs.PlayerPos;
            float t = RollAnimTime;
            Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
            {
                Fx.Converge(ecb, pf, pp, 4.5f, 16, t, new float4(0.85f, 0.9f, 1f, 0.9f), ref r);
                Fx.Glow(ecb, pf, pp, 0.6f, 1.6f, new float4(0.8f, 0.85f, 1f, 0.5f), t, 2.2f);
            });
        }

        void ApplyRoll(RollOutcome o)
        {
            LastRoll = o;
            TutorialOnRoll();
            RollShowTime = 2.5f;
            Run.RollsLeft += o.BonusRolls;
            RollPunch = 1f;
            DiceCubes.Land();

            // Burst: the charge releases in the colour of every rolled face.
            float2 pp = Ecs.PlayerPos;
            var colors = new List<float4>();
            foreach (var a in o.Activations) colors.Add(F4(a.Face.Color, 1f));
            bool combo = o.Doubles || o.Triples || o.SnakeEyes || o.Straight;
            Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
            {
                for (int i = 0; i < colors.Count; i++)
                {
                    var c = colors[i];
                    Fx.Shockwave(ecb, pf, pp, 0.2f + i * 0.05f, 0.5f, combo ? 8f : 5.5f, c, 0.4f + i * 0.08f);
                    Fx.Sparks(ecb, pf, pp, 0.7f, new float2(1f, 0f), 360f, 10, 8f, 16f, 0.45f, c, 0.35f, ref r);
                }
                Fx.Glow(ecb, pf, pp, 0.7f, combo ? 6f : 3.5f, colors.Count > 0 ? colors[0] : new float4(1f), 0.18f);
            });
            Rig.Punch(combo ? 0.14f : 0.06f);
            Rig.Shake(combo ? 0.3f : 0.12f);
            if (combo) { Flash(0.25f); Rumble.Pulse(0.5f, 0.15f); }

            if (o.SnakeEyes)
            {
                var h = Ecs.PlayerHealth;
                h.Value = Mathf.Max(1f, h.Value - h.Max * GameDatabase.Cfg("SnakeEyesHpCost", 0.15f));
                Ecs.SetPlayerHealth(h);
            }
            // The rolled face becomes the current ability: click / tap to use it, with a cooldown.
            SetAbility(o);
        }

        // ================================================================== faces

        static float4 F4(Color c, float a) => new float4(c.r, c.g, c.b, a);

        /// <summary>Test / debug hook: fire a face's effect as if it was used (aimed at the nearest enemy).</summary>
        public void DebugActivateFace(string faceId, int level = 3)
        {
            var f = GameDatabase.Face(faceId);
            if (f == null || Run == null || Ecs.Player == Entity.Null) return;
            float2 pp = Ecs.PlayerPos, aim = pp + new float2(4f, 0f);
            float bd = float.MaxValue;
            using (var ep = Ecs.EnemyPositions(Allocator.Temp))
                for (int i = 0; i < ep.Length; i++)
                {
                    float d = math.distancesq(ep[i].Value, pp);
                    if (d < bd) { bd = d; aim = ep[i].Value; }
                }
            ActivateFace(f, level, 1f, false, aim);
        }

        /// <summary>Test / debug hook: put a face in an ability slot (and select it), as if that die had just rolled it.</summary>
        public void DebugSetAbility(string faceId, int level = 1, int slot = 0)
        {
            var f = GameDatabase.Face(faceId);
            if (f == null || Run == null || slot < 0 || slot >= MaxAbilitySlots) return;
            Abilities[slot] = new ActiveAbility
            {
                Face = f, Level = level, Power = Run.FacePower, UsesLeft = f.Uses > 0 ? f.Uses : -1,
                Cooldown = AbilityCooldown(f, level), ReadyPulse = 1f,
            };
            if (f.Id == "copy") Run.CopyLevel = Mathf.Max(1, level);
            SelectedSlot = slot;
            UpdateGunStyle();
            ShowBanner(f.Name.ToUpper(), f.Color, 1.2f);
        }

        void ActivateFace(FaceDef f, int level, float power, bool jackpot, float2 aim)
        {
            float2 pp = Ecs.PlayerPos;
            float dur = f.DurationAt(level) * Run.Duration;
            float radius = f.RadiusAt(level) * Run.Area;
            float value = f.ValueAt(level) * power;
            int count = Mathf.Max(0, f.CountAt(level));
            if (jackpot) { count = Mathf.CeilToInt(count * 1.5f); radius *= 1.3f; }

            switch (f.Id)
            {
                case "bolt":
                    FireBullet(pp, aim, value * Run.Might, count, jackpot);
                    break;
                case "melee":
                    MeleeSwing(pp, aim, value * Run.Might, radius, level, f.Color);
                    break;
                case "copy":
                    // Morph is used by holding on an enemy and releasing (see UpdateCopy).
                    break;
                case "mend":
                {
                    Ecs.SpawnZone(pp, new DamageZone
                    {
                        Damage = value * 0.5f, Interval = 0.5f, Timer = 0.05f, Radius = radius, Life = dur, Follow = 1,
                        Flags = ZoneFlags.Heal, Color = F4(f.Color, 0.35f), Vfx = ZoneVfx.Mend,
                    });
                    Audio.Play(SfxPlayer.Id.LevelUp, 0.1f, 0.5f);
                    break;
                }
                case "twin":
                    DropDecoy(f, level, power, value, radius, dur, count);
                    break;
                case "devour":
                {
                    var h = Ecs.PlayerHealth;
                    h.Value = Mathf.Max(1f, h.Value - f.HpCost);
                    Ecs.SetPlayerHealth(h);
                    Ecs.SpawnZone(pp, new DamageZone
                    {
                        Damage = value * Run.Might, Interval = 0.25f, Timer = 0.05f, Radius = 0.8f, MaxRadius = radius, GrowRate = radius * 2.2f,
                        Life = dur, Follow = 1, Flags = (byte)(ZoneFlags.Grow | ZoneFlags.ConsumeBullets | ZoneFlags.ConsumeEnemies),
                        Lifesteal = 0.05f, Knockback = 0f, Color = F4(f.Color, 0.6f), Vfx = ZoneVfx.Devour,
                    });
                    Rig.Shake(0.3f);
                    Audio.Play(SfxPlayer.Id.Explode, 0.05f);
                    break;
                }
                case "reroll":
                {
                    // Refresh: the roll count is refilled to full (Count = extra rolls on top, for upgraded faces).
                    Run.RollsLeft = Mathf.Max(Run.RollsLeft, Run.RollsPerWave) + count;
                    Run.RollRechargeTimer = 0f;
                    slowTimer = Mathf.Max(slowTimer, dur);
                    // Time ripple: a slow ring washing over the screen.
                    var cc = F4(f.Color, 1f);
                    Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
                    {
                        Fx.Shockwave(ecb, pf, pp, 0.2f, 1f, 30f, cc, 0.9f);
                        Fx.Shockwave(ecb, pf, pp, 0.25f, 0.5f, 18f, new float4(1f, 1f, 1f, 0.6f), 0.7f);
                        Fx.Sparkles(ecb, pf, pp, 14, 2f, cc, ref r);
                    });
                    Flash(0.15f);
                    break;
                }
                case "meteor":
                {
                    // Meteors land on enemies near the cursor (or around it if nobody is there).
                    var near = new List<float2>();
                    using (var all = Ecs.EnemyPositions(Allocator.Temp))
                        for (int i = 0; i < all.Length; i++)
                            if (math.distancesq(all[i].Value, aim) < 49f) near.Add(all[i].Value);
                    {
                        int n = Mathf.Max(1, count);
                        for (int i = 0; i < n; i++)
                        {
                            float2 target = near.Count > 0 ? near[UnityEngine.Random.Range(0, near.Count)]
                                : aim + (float2)(UnityEngine.Random.insideUnitCircle * 3f);
                            Ecs.SpawnZone(target, new DamageZone
                            {
                                Damage = value * Run.Might, Radius = radius, Life = 1.1f + i * 0.12f, Delay = 0.7f + i * 0.12f,
                                Flags = ZoneFlags.SingleTick, Knockback = 6f, Color = F4(f.Color, 0.7f), Vfx = ZoneVfx.Meteor,
                            });
                        }
                    }
                    break;
                }
                case "frost":
                {
                    Ecs.SpawnZone(pp, new DamageZone
                    {
                        Damage = value * Run.Might, Radius = radius, Life = 0.5f, Flags = (byte)(ZoneFlags.SingleTick | ZoneFlags.Freeze),
                        FreezeTime = dur, Color = F4(f.Color, 0.35f), Vfx = ZoneVfx.Frost,
                    });
                    break;
                }
                case "magnet":
                {
                    Ecs.MagnetAllPickups();
                    var cc = F4(f.Color, 0.9f);
                    Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
                    {
                        Fx.Shockwave(ecb, pf, pp, 0.2f, 1f, 24f, cc, 0.6f);
                        Fx.Converge(ecb, pf, pp, 6f, 20, 0.4f, cc, ref r);
                    });
                    break;
                }
                case "aegis":
                {
                    var b = Ecs.Get<Buffs>(); b.Invuln = Mathf.Max(b.Invuln, dur); Ecs.Set(b);
                    Ecs.SpawnZone(pp, new DamageZone
                    {
                        Damage = value * Run.Might, Interval = 0.3f, Timer = 0.05f, Radius = radius, Life = dur, Follow = 1,
                        Flags = ZoneFlags.Aura, Knockback = 2f, Color = F4(f.Color, 0.5f), Vfx = ZoneVfx.Aegis,
                    });
                    break;
                }
                case "goldrush":
                {
                    var b = Ecs.Get<Buffs>(); b.GoldRush = Mathf.Max(b.GoldRush, dur); Ecs.Set(b);
                    Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
                    {
                        Fx.Debris(ecb, pf, pp, 0.8f, 16, new float4(1f, 0.8f, 0.15f, 0.8f), 5f, 0.3f, 1.2f, ref r);
                        Fx.Glow(ecb, pf, pp, 0.7f, 4f, new float4(1f, 0.8f, 0.2f, 0.9f), 0.25f);
                    });
                    break;
                }
                default:
                    if (f.IsBossPower && ActivateBossPower(f, value, count, radius, dur, pp, aim)) break;
                    Debug.LogWarning($"[DiceMania] Face '{f.Id}' has no effect implementation yet.");
                    break;
            }
        }

        // ================================================================== decoys (Duplicate face)

        int decoyDrops;

        /// <summary>The strongest boss you have ever beaten (boss-form decoys), or null.</summary>
        static EnemyDef BestBeatenBoss()
        {
            EnemyDef best = null;
            foreach (var e in GameDatabase.Enemies)
                if (e.IsBoss && MetaProgress.HasBeatenBoss(e.Id) && (best == null || e.HP > best.HP)) best = e;
            return best;
        }

        /// <summary>
        /// Duplicate: a decoy of you stays where you dropped it, pulls nearby enemies and slashes them.
        /// Levels 1-4 = up to 1-4 decoys standing; each level past that turns one more of them into a boss you have beaten.
        /// </summary>
        void DropDecoy(FaceDef f, int level, float power, float value, float radius, float dur, int count)
        {
            const int baseCap = 4;   // face levels 1-4 = 1-4 decoys; each level past that = one more boss-form decoy
            int cap = Mathf.Max(1, Mathf.RoundToInt(GameDatabase.Cfg("DecoyMaxCount", 8)));
            int maxCount = Mathf.Clamp(count + Run.DecoyBonus, 1, cap);
            int bossSlots = Mathf.Clamp(level - baseCap, 0, maxCount);
            var boss = bossSlots > 0 ? BestBeatenBoss() : null;
            bool asBoss = boss != null && decoyDrops % maxCount < bossSlots;
            decoyDrops++;
            float2 pp = Ecs.PlayerPos;
            float life = GameDatabase.Cfg("DecoyLife", 10) * (dur > 0f ? dur / Mathf.Max(0.01f, f.Duration) : 1f);
            float hp = GameDatabase.Cfg("DecoyHp", 60) * (1f + 0.15f * (level - 1)) * (asBoss ? 6f : 1f);
            var heroCol = Run.Character.Color;
            var col = asBoss ? new float4(boss.Color.r, boss.Color.g, boss.Color.b, 0.6f) : new float4(heroCol.r, heroCol.g, heroCol.b, 0.6f);
            var d = new Decoy
            {
                Life = life, MaxLife = life, Hp = hp, MaxHp = hp,
                Taunt = GameDatabase.Cfg("DecoyTaunt", 6) * (asBoss ? 1.5f : 1f),
                Reach = radius * (asBoss ? 1.6f : 1f), Damage = value * (asBoss ? 3f : 1f),
                Interval = GameDatabase.Cfg("DecoyInterval", 0.6f), Timer = 0.25f,
                Boss = (byte)(asBoss ? 1 : 0), Color = col,
            };
            if (asBoss)
            {
                var g = EcsBridge.MakeShooter(boss, boss.CopyPattern ?? boss.Pattern, 1f);
                if (g.Pattern == (byte)PatternType.Summon || g.Pattern == (byte)PatternType.None) { g.Pattern = (byte)PatternType.Ring; g.Count = 16; }
                g.Damage = Mathf.Max(1f, boss.BulletDamage) * boss.CopyDamageMult * power * Run.Might;
                g.BulletSpeed = Mathf.Max(12f, boss.BulletSpeed * 1.3f);
                g.Range = 999f;
                g.Timer = 0.5f;
                d.Gun = g;
            }
            byte mesh = asBoss ? EcsBridge.EnemyModel(boss) : (Ecs.HeroMesh != 0 ? Ecs.HeroMesh : RenderAssets.ModelId("Decoy", ShapeId.Sphere));
            float size = asBoss ? Mathf.Clamp(boss.Size * 0.55f, 1.6f, 2.6f) : 0.95f;
            var form = !asBoss && Run.DecoyForm >= 0 && Run.DecoyForm < GameDatabase.Enemies.Count ? GameDatabase.Enemies[Run.DecoyForm] : null;
            if (form != null)
            {
                // Enemy form (level-up card, from your kill count): its look, and its attack - or its melee, harder and longer.
                mesh = EcsBridge.EnemyModel(form);
                size = Mathf.Clamp(form.Size, 0.8f, 1.9f);
                d.Color = new float4(form.Color.r, form.Color.g, form.Color.b, 0.6f);
                if (EnemyHasGun(form))
                {
                    var g = EcsBridge.MakeShooter(form, form.CopyPattern ?? form.Pattern, 1f);
                    g.Damage = Mathf.Max(4f, form.BulletDamage) * Mathf.Max(1f, form.CopyDamageMult) * 0.6f * power * Run.Might;
                    g.BulletSpeed = Mathf.Max(14f, form.BulletSpeed * 1.4f);
                    g.Range = 999f;
                    g.Timer = 0.4f;
                    d.Gun = g;
                }
                else
                {
                    d.Reach *= 1.3f;
                    d.Damage *= Mathf.Clamp(form.CopyContactMult, 1.2f, 3f);
                }
            }
            else if (!asBoss && Run.DecoyRanged)
            {
                // Ranged decoys: a short burst of homing missiles at the nearest enemy.
                d.Gun = new Shooter
                {
                    Pattern = (byte)PatternType.Aimed, Count = 1, Bursts = 2, BurstInterval = 0.12f, Cooldown = 0.9f, Timer = 0.3f,
                    BulletSpeed = 24f, Range = 999f, Damage = value * GameDatabase.Cfg("DecoyShotDamageMult", 0.8f) * Run.Might,
                };
            }
            Ecs.SpawnDecoy(pp, d, mesh, size, maxCount);
            var cc = new float4(col.xyz, 0.9f);
            Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
            {
                Fx.Shockwave(ecb, pf, pp, 0.2f, 0.4f, d.Taunt, cc, 0.35f);
                SpawnUtil.Burst(ecb, pf, pp, 12, cc, 6f, 0.25f, 0.5f, ref r);
            });
            if (asBoss) ShowBanner("BOSS DECOY: " + boss.Name.ToUpper(), boss.Color, 1.4f);
            Audio.Play(SfxPlayer.Id.Transform, 0.1f, 0.6f);
        }

        // ================================================================== copy

        float CopyTimeScale() => Copy == CopyPhase.None ? 1f : copyTimeScale;

        bool CanCopy(EnemyDef def, bool elite)
        {
            if (def.IsBoss) return Run.CopyLevel >= GameDatabase.Cfg("CopyBossLevel", 5);
            if (elite) return Run.CopyLevel >= GameDatabase.Cfg("CopyEliteLevel", 3);
            return true;
        }

        void UpdateCopy(float rdt, Vector3 mouseWorld)
        {
            switch (Copy)
            {
                case CopyPhase.None:
                    if (Ability != null && Ability.Face.Id == "copy" && Ability.Ready && GameInput.LmbDown && RollAnimTime <= 0f
                        && !pressStartedOnHud && !IsOverHudControl(GameInput.MousePos))
                        BeginCopyAim(SelectedSlot, -1);
                    break;

                case CopyPhase.Aiming:
                {
                    var face = GameDatabase.Face("copy");
                    float snap = face != null ? face.RadiusAt(Run.CopyLevel) : 5f;
                    CopyTarget = FindCopyTarget(new float2(mouseWorld.x, mouseWorld.z), snap);
                    UpdateCopyMarkers();
                    bool held = copyKey >= 0 ? GameInput.SlotHeld[copyKey] : GameInput.LmbHeld;
                    bool up = copyKey >= 0 ? GameInput.SlotUp[copyKey] : GameInput.LmbUp;
                    if (!held || up)
                    {
                        if (CopyTarget != Entity.Null) StartMorphDash();
                        else CancelCopyAim();
                    }
                    break;
                }

                case CopyPhase.Dashing:
                {
                    copyFlightRealTime += rdt;
                    var em = Ecs.Em;
                    bool alive = CopyTarget != Entity.Null && em.Exists(CopyTarget) && em.HasComponent<Pos>(CopyTarget)
                                 && em.GetComponentData<Health>(CopyTarget).Value > 0f;
                    if (!alive || copyFlightRealTime > 1.5f) { OnCopyMiss(); break; }
                    float2 tp = em.GetComponentData<Pos>(CopyTarget).Value;
                    Ecs.SetDashTarget(tp);
                    UpdateCopyMarkers();
                    float reach = GameDatabase.Cfg("PlayerRadius", 0.5f) + em.GetComponentData<Radius>(CopyTarget).Value + 0.35f;
                    if (math.distance(Ecs.PlayerPos, tp) <= reach) ConsumeMorphTarget();
                    break;
                }

                case CopyPhase.Flying:
                {
                    copyFlightRealTime += rdt;
                    UpdateCopyMarkers();
                    if (copyFlightRealTime > 6f) OnCopyMiss();
                    break;
                }
            }
        }

        /// <summary>Morph aim starts: slow motion and the target markers (held with the mouse / touch, or a slot key).</summary>
        void BeginCopyAim(int slot, int key)
        {
            if (Copy != CopyPhase.None) return;
            Copy = CopyPhase.Aiming;
            copySlot = slot;
            copyKey = key;
            copyTimeScale = GameDatabase.Cfg("CopyAimTimeScale", 0.3f);
            markerRing = Ecs.MakeMarker(ShapeId.Ring, new float4(1f, 0.3f, 0.45f, 0.9f));
            markerBeam = Ecs.MakeMarker(ShapeId.Cube, new float4(1f, 0.3f, 0.45f, 0.9f));
        }

        /// <summary>The Morph ability being used (for its cooldown and refunds).</summary>
        ActiveAbility CopyAbility()
        {
            var a = copySlot >= 0 && copySlot < Abilities.Length ? Abilities[copySlot] : null;
            return a != null && a.Face.Id == "copy" ? a : null;
        }

        void RefundCopy() { var a = CopyAbility(); if (a != null) a.CooldownLeft = 0f; }

        Entity FindCopyTarget(float2 mouse, float snap)
        {
            var em = Ecs.Em;
            Entity best = Entity.Null;
            float bd = snap * snap;
            using (var ents = Ecs.EnemyEntities(Allocator.Temp))
            using (var pos = Ecs.EnemyPositions(Allocator.Temp))
            {
                for (int i = 0; i < ents.Length; i++)
                {
                    float d = math.distancesq(pos[i].Value, mouse);
                    if (d >= bd) continue;
                    var en = em.GetComponentData<Enemy>(ents[i]);
                    if (em.GetComponentData<Health>(ents[i]).Value <= 0f) continue;
                    if (en.Def < 0 || en.Def >= GameDatabase.Enemies.Count) continue;
                    if (!CanCopy(GameDatabase.Enemies[en.Def], en.Elite != 0)) continue;
                    bd = d;
                    best = ents[i];
                }
            }
            if (best != Entity.Null)
            {
                var en = em.GetComponentData<Enemy>(best);
                CopyTargetName = GameDatabase.Enemies[en.Def].Name + (en.Elite != 0 ? " (Elite)" : "");
            }
            else CopyTargetName = "";
            return best;
        }

        void UpdateCopyMarkers()
        {
            var em = Ecs.Em;
            if (markerRing == Entity.Null || !em.Exists(markerRing)) return;
            bool hasTarget = CopyTarget != Entity.Null && em.Exists(CopyTarget) && em.HasComponent<Pos>(CopyTarget);
            float2 pp = Ecs.PlayerPos;
            float2 tp = hasTarget ? em.GetComponentData<Pos>(CopyTarget).Value : pp;
            float tr = hasTarget ? em.GetComponentData<Radius>(CopyTarget).Value : 0.5f;
            float pulse = 1f + 0.15f * Mathf.Sin(Time.unscaledTime * 12f);

            var rv = em.GetComponentData<Visual>(markerRing);
            rv.Scale = hasTarget ? new float3(tr * 2.8f * pulse, 1f, tr * 2.8f * pulse) : float3.zero;
            rv.Y = 0.1f;
            em.SetComponentData(markerRing, rv);
            em.SetComponentData(markerRing, new Pos { Value = tp });

            var bv = em.GetComponentData<Visual>(markerBeam);
            float2 d = tp - pp;
            float len = math.length(d);
            bool showBeam = hasTarget && Copy == CopyPhase.Aiming && len > 0.1f;
            bv.Scale = showBeam ? new float3(len, 0.05f, 0.08f) : float3.zero;
            bv.RotY = showBeam ? -math.atan2(d.y, d.x) : 0f;
            bv.Y = 0.6f;
            em.SetComponentData(markerBeam, bv);
            em.SetComponentData(markerBeam, new Pos { Value = (pp + tp) * 0.5f });
        }

        /// <summary>Target locked: the hero flashes white and dashes into the enemy (see PlayerSystem's dash).</summary>
        void StartMorphDash()
        {
            StartAbilityCooldown(CopyAbility());
            float2 pp = Ecs.PlayerPos;
            var tp = Ecs.Em.GetComponentData<Pos>(CopyTarget).Value;
            float2 d = SpawnUtil.SafeNormalize(tp - pp, new float2(1, 0));
            float speed = GameDatabase.Cfg("MorphDashSpeed", 70);
            Ecs.StartDash(tp, speed, math.distance(pp, tp) / speed + 0.5f);
            Copy = CopyPhase.Dashing;
            copyFlightRealTime = 0f;
            copyTimeScale = GameDatabase.Cfg("MorphDashTimeScale", 0.7f);
            Rig.ZoomTarget = 0.85f;
            Rig.Kick(new Vector2(d.x, d.y), 0.5f);
            Rig.Vibrate(0.25f);
            Rumble.Pulse(0.5f, 0.1f);
            Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
            {
                Fx.Glow(ecb, pf, pp, 0.6f, 3f, new float4(1f, 1f, 1f, 1f), 0.12f);
                Fx.Sparks(ecb, pf, pp, 0.6f, -d, 70f, 10, 8f, 16f, 0.4f, new float4(1f, 0.6f, 0.8f, 1f), 0.25f, ref r);
            });
            Audio.Play(SfxPlayer.Id.Copy, 0.1f);
        }

        /// <summary>The hero reaches the target: it is eaten (XP, score, kill tally) and the morph begins.</summary>
        void ConsumeMorphTarget()
        {
            int def = Ecs.ConsumeEnemy(CopyTarget, out int xp, out int score);
            Ecs.EndDash();
            if (def < 0) { OnCopyMiss(); return; }
            Run.Kills++;
            Run.Score += score;
            AddXp(xp * Run.Growth);
            MetaProgress.AddKills(GameDatabase.Enemies[def].Id, 1);
            OnCopyHit(def);
        }

        void OnCopyHit(int enemyDef)
        {
            if (enemyDef < 0 || enemyDef >= GameDatabase.Enemies.Count) { OnCopyMiss(); return; }
            var def = GameDatabase.Enemies[enemyDef];
            var face = GameDatabase.Face("copy");
            int level = Run.CopyLevel;
            float duration = (face != null ? face.DurationAt(level) : 15f) * Run.Duration;
            float mult = (face != null ? face.ValueAt(level) : 1f) * Run.FacePower;

            var gun = EcsBridge.MakeShooter(def, def.CopyPattern ?? def.Pattern, 1f);
            gun.Cooldown *= GameDatabase.Cfg("CopyFireCooldownMult", 0.6f);
            gun.Timer = 0.1f;
            gun.Range = 999f;
            if (gun.Pattern == (byte)PatternType.Summon) gun.Pattern = (byte)PatternType.Ring;

            var form = new CopyForm
            {
                Time = duration, TotalTime = duration, EnemyDef = enemyDef,
                Mesh = (byte)def.Shape, Size = Mathf.Clamp(def.Size, 0.8f, 2.2f),
                Color = new float4(def.Color.r, def.Color.g, def.Color.b, 0.7f),
                SpeedMult = def.CopySpeedMult, Armor = def.CopyArmor,
                ContactDps = def.ContactDamage * def.CopyContactMult * 3f * mult,
                Gun = gun,
                BulletDamage = math.max(1f, def.BulletDamage) * def.CopyDamageMult * mult,
                BulletSpeed = math.max(12f, def.BulletSpeed * GameDatabase.Cfg("CopyBulletSpeedMult", 1.4f)),
            };
            Ecs.Em.SetComponentData(Ecs.Player, form);
            ShowBanner("YOU ARE NOW: " + def.Name.ToUpper(), new Color(1f, 0.4f, 0.55f), 2.2f);
            Audio.Play(SfxPlayer.Id.Transform);
            // Anime hit: freeze, white flash, burst lines, punch in, snap back.
            RequestHitStop(0.12f, true);
            Flash(0.6f);
            Lines();
            Rig.Punch(0.25f);
            Rig.Shake(0.5f);
            Rumble.Pulse(0.9f, 0.25f);
            float2 pp = Ecs.PlayerPos;
            var col = F4(def.Color, 1f);
            Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
            {
                Fx.Shockwave(ecb, pf, pp, 0.3f, 0.5f, 5f, col, 0.4f);
                SpawnUtil.Burst(ecb, pf, pp, 14, col, 8f, 0.3f, 0.6f, ref r);
            });
            var pv = Ecs.Em.GetComponentData<Visual>(Ecs.Player);
            pv.SquashAmp = 1f; pv.SquashT = 0f; pv.Flash = 1f;
            Ecs.Em.SetComponentData(Ecs.Player, pv);
            EndCopy();
        }

        void OnCopyMiss()
        {
            if (Copy == CopyPhase.None) return;
            RefundCopy();
            ShowBanner("Morph missed - refunded", new Color(1f, 0.6f, 0.6f), 1.5f);
            Ecs.EndDash();
            if (copyShot != Entity.Null && Ecs.Em.Exists(copyShot)) Ecs.Em.DestroyEntity(copyShot);
            EndCopy();
        }

        void CancelCopyAim()
        {
            if (Copy == CopyPhase.Dashing)
            {
                Ecs.EndDash();
                RefundCopy();
            }
            if (Copy == CopyPhase.Flying && copyShot != Entity.Null && Ecs.Em.Exists(copyShot))
            {
                Ecs.Em.DestroyEntity(copyShot);
                RefundCopy();
            }
            EndCopy();
        }

        void EndCopy()
        {
            Copy = CopyPhase.None;
            copySlot = copyKey = -1;
            CopyTarget = Entity.Null;
            copyShot = Entity.Null;
            copyTimeScale = 1f;
            Rig.ZoomTarget = 1f;
            ClearCopyVisuals();
        }

        void ClearCopyVisuals()
        {
            if (Ecs == null || !Ecs.Ready) return;
            var em = Ecs.Em;
            if (markerRing != Entity.Null && em.Exists(markerRing)) em.DestroyEntity(markerRing);
            if (markerBeam != Entity.Null && em.Exists(markerBeam)) em.DestroyEntity(markerBeam);
            markerRing = markerBeam = Entity.Null;
        }
    }
}
