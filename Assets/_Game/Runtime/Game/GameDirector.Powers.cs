using System.Collections.Generic;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Presentation;
using Unity.Mathematics;
using UnityEngine;

namespace DiceMania.Game
{
    /// <summary>
    /// Boss powers (beat a boss, pick an ability slot for its power - dice no longer change that slot), melee weapons with
    /// rarities (what the Melee face swings; reach and width grow with your level) and Duplicate upgrades (more decoys,
    /// decoys that shoot, decoys that fight like an enemy you have killed enough of).
    /// </summary>
    public partial class GameDirector
    {
        // ================================================================== boss powers

        readonly List<EnemyDef> pendingBossPowers = new List<EnemyDef>();
        FaceDef bossChoice;                 // the power being placed while the level-up panel shows the slot cards
        ActiveAbility bossAbility;          // lives in Abilities[Run.BossSlot]; kept across dice rolls (and its cooldown with it)

        /// <summary>Level-up panel heading (the boss-power slot choice reuses the panel).</summary>
        public string LevelUpHeading => bossChoice != null ? "BOSS POWER: " + bossChoice.Name.ToUpper()
            : LevelUpIsChest ? "TREASURE CHEST!" : "LEVEL UP!";

        /// <summary>True while the level-up panel is asking where to put a boss power (no reroll).</summary>
        public bool ChoosingBossSlot => bossChoice != null;

        void ResetPowers()
        {
            pendingBossPowers.Clear();
            bossChoice = null;
            bossAbility = null;
            swingsLeft = 0;
            cardStormLeft = 0f;
            houseRingTimer = -1f;
        }

        /// <summary>A boss died: its power is offered for a slot (or levels up if you already carry it).</summary>
        void QueueBossPower(EnemyDef boss)
        {
            if (Run == null || boss == null) return;
            var f = GameDatabase.BossPowerOf(boss.Id);
            if (f == null) return;
            if (Run.BossPower == f)
            {
                if (Run.BossPowerLevel < f.MaxLevel) Run.BossPowerLevel++;
                MakeBossAbility();
                ShowBanner(f.Name.ToUpper() + " Lv " + Run.BossPowerLevel, f.Color, 2.5f);
                return;
            }
            if (!pendingBossPowers.Contains(boss)) pendingBossPowers.Add(boss);
        }

        /// <summary>Test / debug hook: beat a boss's power into slot <paramref name="slot"/> straight away.</summary>
        public void DebugSetBossPower(string bossId, int slot)
        {
            var f = GameDatabase.BossPowerOf(bossId);
            if (f == null || Run == null) return;
            PlaceBossPower(f, slot);
        }

        void PlaceBossPower(FaceDef f, int slot)
        {
            if (Run.BossSlot >= 0 && Run.BossSlot != slot) Abilities[Run.BossSlot] = null;
            Run.BossPower = f;
            Run.BossPowerLevel = 1;
            Run.BossSlot = Mathf.Clamp(slot, 0, MaxAbilitySlots - 1);
            MakeBossAbility();
            SelectSlot(Run.BossSlot);
            ShowBanner($"{f.Name.ToUpper()} ON {SlotKeys[Run.BossSlot]}  -  it stays there, dice no longer change this slot", f.Color, 3f);
        }

        void MakeBossAbility()
        {
            var f = Run.BossPower;
            if (f == null || Run.BossSlot < 0) { bossAbility = null; return; }
            float left = bossAbility != null && bossAbility.Face == f ? bossAbility.CooldownLeft : 0f;
            bossAbility = new ActiveAbility
            {
                Face = f, Level = Run.BossPowerLevel, Power = Run.FacePower, UsesLeft = -1,
                Cooldown = f.CooldownAt(Run.BossPowerLevel) * Run.CooldownMult, CooldownLeft = left, ReadyPulse = 1f,
            };
            Abilities[Run.BossSlot] = bossAbility;
        }

        /// <summary>Puts the boss power back into its slot (after the dice rewrote the others).</summary>
        void RestoreBossAbility()
        {
            if (Run == null || Run.BossSlot < 0 || Run.BossPower == null) return;
            if (bossAbility == null || bossAbility.Face != Run.BossPower) MakeBossAbility();
            Abilities[Run.BossSlot] = bossAbility;
        }

        /// <summary>Which ability slot die <paramref name="die"/> fills: slots in order, skipping the boss power's slot. -1 = none left.</summary>
        int SlotForDie(int die)
        {
            int k = 0;
            for (int s = 0; s < MaxAbilitySlots; s++)
            {
                if (s == Run.BossSlot && Run.BossPower != null) continue;
                if (k == die) return s;
                k++;
            }
            return -1;
        }

        void BuildBossSlotOffers()
        {
            var f = bossChoice;
            string desc = f.Describe(1);
            for (int s = 0; s < MaxAbilitySlots; s++)
            {
                var cur = Abilities[s];
                string now = s == Run.BossSlot && Run.BossPower != null ? $"Replaces your {Run.BossPower.Name}."
                    : cur != null ? $"Now: {cur.Face.Name} (die {DieForSlot(s) + 1}) - that die then fills the next free slot."
                    : "An empty slot.";
                LevelOffers.Add(new Offer
                {
                    Type = OfferType.BossSlot, Slot = s, Face = f, Title = $"Put it on {SlotKeys[s]}",
                    Body = desc + "\n" + now, Tag = "BOSS POWER", Color = f.Color,
                });
            }
        }

        int DieForSlot(int slot)
        {
            for (int d = 0; d < MaxAbilitySlots; d++) if (SlotForDie(d) == slot) return d;
            return slot;
        }

        // ------------------------------------------------------------------ boss power effects

        float cardStormLeft, cardStormRate, cardStormDmg, cardStormAcc, cardStormAngle;
        float houseRingTimer = -1f, houseRingDmg;
        int houseRingCount;
        static readonly float4 CardColor = new float4(1f, 0.35f, 0.75f, 1f);
        static readonly float4 ChipColor = new float4(1f, 0.82f, 0.25f, 1f);

        /// <summary>The boss powers' own effects (called from ActivateFace). Returns false if the id is not a boss power.</summary>
        bool ActivateBossPower(FaceDef f, float value, int count, float radius, float dur, float2 pp, float2 aim)
        {
            switch (f.Id)
            {
                case "cardstorm":
                    cardStormLeft = Mathf.Max(0.5f, dur);
                    cardStormRate = Mathf.Max(2f, count);
                    cardStormDmg = value * Run.Might;
                    cardStormAcc = 0f;
                    Audio.Play(SfxPlayer.Id.Transform, 0.05f, 0.6f);
                    return true;
                case "snakebite":
                {
                    float2 dir = SpawnUtil.SafeNormalize(aim - pp, Ecs.AimDir);
                    int n = Mathf.Max(1, count);
                    for (int i = 0; i < n; i++)
                    {
                        float a = SpawnUtil.Angle(dir) + (i - (n - 1) * 0.5f) * 7f;
                        var e = Ecs.SpawnPlayerShot(pp + SpawnUtil.Dir(a) * 0.7f, SpawnUtil.Dir(a), new Projectile
                        {
                            Kind = ProjKind.Normal, Damage = value * Run.Might, Life = 1.3f, Pierce = 5, Knockback = 2f,
                            Speed = 30f * Run.ProjectileSpeed, Homing = 1, TurnRate = 1.5f,
                        }, ShapeId.Diamond, 0.45f, new float4(1f, 0.2f, 0.2f, 1f), halo: true);
                        Ecs.SetShotScale(e, new float3(1f, 0.3f, 0.3f));
                    }
                    Ecs.KickGun(dir);
                    Ecs.AddRecoil(-dir * 5f);
                    Rig.Kick(new Vector2(dir.x, dir.y), 0.4f * GameDatabase.Cfg("CameraKick", 1f));
                    Audio.Play(SfxPlayer.Id.Heavy, 0.05f, 0.6f, 1.2f);
                    return true;
                }
                case "housewins":
                {
                    houseRingCount = Mathf.Max(6, count);
                    houseRingDmg = value * Run.Might;
                    ChipRing(pp, houseRingCount, houseRingDmg, 0f);
                    houseRingTimer = 0.3f;
                    var b = Ecs.Get<Buffs>(); b.GoldRush = Mathf.Max(b.GoldRush, dur); Ecs.Set(b);
                    Rig.Shake(0.25f);
                    Audio.Play(SfxPlayer.Id.Chest, 0.05f, 0.7f);
                    return true;
                }
                case "sandalthrow":
                {
                    int n = Mathf.Max(1, count);
                    float2 dir = SpawnUtil.SafeNormalize(aim - pp, Ecs.AimDir), side = new float2(-dir.y, dir.x);
                    for (int i = 0; i < n; i++)
                    {
                        float k = i == 0 ? 0f : (i % 2 == 1 ? 1f : -1f) * ((i + 1) / 2) * radius * 1.4f;
                        Ecs.ThrowSandal(pp, aim + side * k, radius, value * Run.Might, new float4(1f, 0.55f, 0.35f, 1f));
                    }
                    Audio.Play(SfxPlayer.Id.Swing, 0.05f, 0.9f, 0.7f);
                    return true;
                }
            }
            return false;
        }

        void ChipRing(float2 pp, int n, float dmg, float offsetDeg)
        {
            for (int i = 0; i < n; i++)
            {
                float a = offsetDeg + i * 360f / n;
                var e = Ecs.SpawnPlayerShot(pp + SpawnUtil.Dir(a) * 0.6f, SpawnUtil.Dir(a), new Projectile
                {
                    Kind = ProjKind.Normal, Damage = dmg, Life = 1.4f, Pierce = 2, Knockback = 1.5f, Speed = 15f * Run.ProjectileSpeed,
                }, ShapeId.Cube, 0.4f, ChipColor);
                Ecs.SetShotScale(e, new float3(0.42f, 0.1f, 0.42f));
            }
        }

        // ================================================================== melee weapons

        int swingsLeft;
        float swingTimer, swingDmg, swingReach, swingArc;
        float2 swingDir;

        /// <summary>The Melee face's cooldown is scaled by the weapon (a frying pan is slower than a ruler).</summary>
        float AbilityCooldown(FaceDef f, int level)
        {
            float cd = f.CooldownAt(level);
            if (f.Id == "melee" && Run?.Melee != null) cd *= Mathf.Max(0.2f, Run.Melee.Cooldown);
            return cd;
        }

        /// <summary>Swing width in degrees: the weapon's arc, wider with every Melee face level and player level (360 = all round).</summary>
        float MeleeArc(int faceLevel)
        {
            float arc = Run.Melee != null ? Run.Melee.Arc : 100f;
            arc += GameDatabase.Cfg("MeleeArcPerFaceLevel", 8f) * Mathf.Max(0, faceLevel - 1);
            arc += GameDatabase.Cfg("MeleeArcPerLevel", 1.5f) * Mathf.Max(0, Run.Level - 1);
            return Mathf.Min(360f, arc);
        }

        /// <summary>Reach: the face radius x the weapon's reach, longer with every player level.</summary>
        float MeleeReach(float faceRadius) =>
            faceRadius * (Run.Melee != null ? Run.Melee.Reach : 1f) * (1f + GameDatabase.Cfg("MeleeReachPerLevel", 0.02f) * Mathf.Max(0, Run.Level - 1));

        Color MeleeColor(Color faceColor) => Run.Melee != null ? Color.Lerp(Run.Melee.Color, Run.Melee.RarityColor, 0.55f) : faceColor;

        /// <summary>The Melee face: swing the current weapon (multi-swing weapons queue the rest a beat apart).</summary>
        void MeleeSwing(float2 pp, float2 aim, float dmg, float faceRadius, int faceLevel, Color faceColor)
        {
            var w = Run.Melee;
            float reach = MeleeReach(faceRadius), arc = MeleeArc(faceLevel);
            float d = dmg * (w != null ? w.Damage : 1f);
            float2 dir = SpawnUtil.SafeNormalize(aim - pp, Ecs.AimDir);
            Slash(pp, dir, d, reach, arc, w != null ? w.Knockback : 7f, w != null ? w.Special : "none", MeleeColor(faceColor));
            int extra = (w != null ? w.Swings : 1) - 1;
            if (extra > 0)
            {
                swingsLeft = extra;
                swingTimer = 0.13f;
                swingDmg = d; swingReach = reach; swingArc = arc; swingDir = dir;
            }
        }

        /// <summary>Text for a melee weapon card: what it does and how it compares to the one in your hands.</summary>
        string MeleeCardBody(MeleeWeaponDef w)
        {
            var cur = Run.Melee;
            string arc = w.Arc >= 359f ? "all round" : $"{w.Arc:0} deg";
            string s = $"{w.Description}\nDamage x{w.Damage:0.##}, reach x{w.Reach:0.##}, {arc}";
            if (w.Swings > 1) s += $", {w.Swings} hits";
            if (cur != null) s += $"\n(now: {cur.Name})";
            return s;
        }

        /// <summary>Roll a weapon rarity (Config RarityWeight...); Luck pushes the odds toward the rare end.</summary>
        MeleeWeaponDef RollMeleeWeapon()
        {
            if (GameDatabase.MeleeWeapons.Count == 0) return null;
            string[] keys = { "RarityWeightCommon", "RarityWeightUncommon", "RarityWeightRare", "RarityWeightEpic", "RarityWeightLegendary" };
            float[] defs = { 40, 28, 18, 10, 4 };
            float luck = Run.Luck;
            var weights = new float[5];
            float total = 0f;
            for (int i = 0; i < 5; i++)
            {
                bool any = GameDatabase.MeleeWeapons.Exists(m => (int)m.Rarity == i && m != Run.Melee);
                weights[i] = any ? GameDatabase.Cfg(keys[i], defs[i]) * (1f + luck * 2f * i / 4f) * (1f + 0.15f * Run.BossesKilled * i / 4f) : 0f;
                total += weights[i];
            }
            if (total <= 0f) return null;
            float r = (float)rng.NextDouble() * total;
            int rarity = 0;
            for (int i = 0; i < 5; i++) { r -= weights[i]; if (r <= 0f) { rarity = i; break; } }
            var list = GameDatabase.MeleeWeapons.FindAll(m => (int)m.Rarity == rarity && m != Run.Melee);
            if (list.Count == 0) return null;
            int tw = 0;
            foreach (var m in list) tw += Mathf.Max(1, m.Weight);
            int pick = rng.Next(tw);
            foreach (var m in list) { pick -= Mathf.Max(1, m.Weight); if (pick < 0) return m; }
            return list[0];
        }

        void EquipMelee(MeleeWeaponDef w)
        {
            if (w == null) return;
            Run.Melee = w;
            // The Melee slots pick up the new weapon's cooldown right away.
            foreach (var a in Abilities)
                if (a != null && a.Face.Id == "melee") a.Cooldown = AbilityCooldown(a.Face, a.Level);
            ShowBanner($"{w.Rarity.ToString().ToUpper()} MELEE: {w.Name.ToUpper()}", w.RarityColor, 2.4f);
        }

        /// <summary>Test / debug hook: hold this melee weapon.</summary>
        public void DebugSetMelee(string id) { var w = GameDatabase.Melee(id); if (w != null && Run != null) EquipMelee(w); }

        // ================================================================== duplicate (decoy) upgrades

        /// <summary>Enemy types your decoys could learn to fight like: killed DecoyFormKills times (lifetime).</summary>
        List<EnemyDef> DecoyFormChoices()
        {
            var list = new List<EnemyDef>();
            int need = Mathf.RoundToInt(GameDatabase.Cfg("DecoyFormKills", 30));
            foreach (var e in GameDatabase.Enemies)
                if (!e.IsBoss && e.Index != Run.DecoyForm && MetaProgress.Kills(e.Id) >= need) list.Add(e);
            return list;
        }

        static bool EnemyHasGun(EnemyDef e)
        {
            var p = e.CopyPattern ?? e.Pattern;
            return p != null && p.Type != PatternType.None && p.Type != PatternType.Summon;
        }

        /// <summary>Level-up cards for the Melee weapon and the Duplicate face (only while those faces are on your dice).</summary>
        void AddPowerOffers(List<(Offer o, float w)> pool)
        {
            if (Run.MaxFaceLevel("melee") > 0)
            {
                var w = RollMeleeWeapon();
                if (w != null)
                    pool.Add((new Offer
                    {
                        Type = OfferType.MeleeWeapon, Melee = w, Title = w.Name, Body = MeleeCardBody(w),
                        Tag = w.Rarity.ToString().ToUpper() + " MELEE", Color = w.RarityColor,
                    }, GameDatabase.Cfg("MeleeWeaponCardWeight", 4f)));
            }

            int twin = Run.MaxFaceLevel("twin");
            if (twin <= 0) return;
            float dw = GameDatabase.Cfg("DecoyUpgradeCardWeight", 5f);
            if (Run.DecoyBonus < 4)
                pool.Add((new Offer
                {
                    Type = OfferType.DecoyExtra, Title = "Extra Decoy", Tag = "DUPLICATE", Color = new Color(0.95f, 0.76f, 0.24f),
                    Body = $"Duplicate: one more decoy can stand at once ({Run.DecoyBonus + 1} extra)",
                }, dw));
            if (!Run.DecoyRanged && (twin >= GameDatabase.Cfg("DecoyRangedLevel", 2) || Run.Level >= 8))
                pool.Add((new Offer
                {
                    Type = OfferType.DecoyRanged, Title = "Ranged Decoys", Tag = "DUPLICATE", Color = new Color(0.95f, 0.76f, 0.24f),
                    Body = "Your decoys also shoot homing missiles at enemies near them (replaces an enemy form)",
                }, dw));
            var forms = DecoyFormChoices();
            if (forms.Count > 0)
            {
                // One form card at a time (the type you have killed most of that the decoys don't already use, with a little luck).
                forms.Sort((a, b) => MetaProgress.Kills(b.Id).CompareTo(MetaProgress.Kills(a.Id)));
                var f = forms[rng.Next(Mathf.Min(3, forms.Count))];
                string how = EnemyHasGun(f) ? "and fire its attack" : "and hit like it (harder, longer reach)";
                pool.Add((new Offer
                {
                    Type = OfferType.DecoyForm, Enemy = f, Title = "Decoys: " + f.Name, Tag = "DECOY FORM", Color = f.Color,
                    Body = $"Your decoys take the form of the {f.Name} {how} ({MetaProgress.Kills(f.Id)} killed)",
                }, dw));
            }
        }

        bool PickPowerOffer(Offer o)
        {
            switch (o.Type)
            {
                case OfferType.MeleeWeapon: EquipMelee(o.Melee); return true;
                case OfferType.DecoyExtra:
                    Run.DecoyBonus++;
                    ShowBanner($"DUPLICATE: +1 DECOY ({Run.DecoyBonus} extra)", o.Color, 2f);
                    return true;
                case OfferType.DecoyRanged:
                    Run.DecoyRanged = true;
                    Run.DecoyForm = -1;
                    ShowBanner("DECOYS NOW SHOOT", o.Color, 2f);
                    return true;
                case OfferType.DecoyForm:
                    Run.DecoyForm = o.Enemy.Index;
                    Run.DecoyRanged = false;
                    ShowBanner("DECOYS ARE NOW: " + o.Enemy.Name.ToUpper(), o.Enemy.Color, 2f);
                    return true;
                case OfferType.BossSlot:
                    PlaceBossPower(o.Face, o.Slot);
                    return true;
            }
            return false;
        }

        // ================================================================== per frame

        void UpdatePowers(float dt)
        {
            if (Run == null || Ecs == null) return;
            float2 pp = Ecs.PlayerPos;

            // The rest of a multi-swing weapon's hits, a beat apart (they follow the hero, alternating direction).
            if (swingsLeft > 0)
            {
                swingTimer -= dt;
                if (swingTimer <= 0f)
                {
                    swingsLeft--;
                    swingTimer = 0.13f;
                    var w = Run.Melee;
                    Slash(pp, swingDir, swingDmg, swingReach, swingArc, w != null ? w.Knockback : 7f, w != null ? w.Special : "none",
                        MeleeColor(Color.white));
                }
            }

            if (cardStormLeft > 0f)
            {
                cardStormLeft -= dt;
                cardStormAcc += dt * cardStormRate;
                while (cardStormAcc >= 1f)
                {
                    cardStormAcc -= 1f;
                    cardStormAngle += 29f;
                    for (int k = 0; k < 2; k++)
                    {
                        float a = cardStormAngle + k * 180f;
                        var e = Ecs.SpawnPlayerShot(pp + SpawnUtil.Dir(a) * 0.8f, SpawnUtil.Dir(a), new Projectile
                        {
                            Kind = ProjKind.Normal, Damage = cardStormDmg, Life = 1.2f, Pierce = 2, Knockback = 1f, Speed = 17f * Run.ProjectileSpeed,
                        }, ShapeId.Cube, 0.45f, CardColor);
                        Ecs.SetShotScale(e, new float3(0.5f, 0.06f, 0.34f));
                    }
                }
            }

            if (houseRingTimer > 0f)
            {
                houseRingTimer -= dt;
                if (houseRingTimer <= 0f)
                {
                    houseRingTimer = -1f;
                    ChipRing(pp, houseRingCount, houseRingDmg, 180f / houseRingCount);
                }
            }
        }
    }
}
