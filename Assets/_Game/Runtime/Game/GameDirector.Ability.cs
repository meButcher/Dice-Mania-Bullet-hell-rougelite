using System.Collections.Generic;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Presentation;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace DiceMania.Game
{
    /// <summary>The face a die rolled: an ability until the next roll. Used by key / button / click, with a cooldown.</summary>
    public class ActiveAbility
    {
        public FaceDef Face;
        public int Level;
        public float Power;         // combo multiplier x face power
        public bool Jackpot;
        public int UsesLeft;        // -1 = unlimited (cooldown only)
        public float Cooldown;      // seconds between uses
        public float CooldownLeft;
        public float ReadyPulse;    // UI pulse when it comes off cooldown
        public float UsedPulse;     // UI pulse on use
        public float DenyPulse;     // UI shake when clicked during the cooldown

        public bool Ready => CooldownLeft <= 0f;
        public float CooldownFrac => Cooldown > 0f ? Mathf.Clamp01(CooldownLeft / Cooldown) : 0f;
    }

    public partial class GameDirector
    {
        /// <summary>Most dice ability slots (one per die; Config MaxDice is capped to this).</summary>
        public const int MaxAbilitySlots = 3;
        /// <summary>Boss power slots, after the dice slots (they never overlap).</summary>
        public const int BossSlots = 3;
        public const int TotalSlots = MaxAbilitySlots + BossSlots;

        /// <summary>Key names per slot, for the HUD: dice Q / E / R (1 / 2 / 3), boss powers Z / X / C (4 / 5 / 6).</summary>
        public static readonly string[] SlotKeys = { "Q", "E", "R", "Z", "X", "C" };

        /// <summary>
        /// Slots 0..2: one ability per die (what die i rolled; null = nothing / used up). Slots 3..5: boss powers, which
        /// stay until replaced and are never touched by the dice.
        /// </summary>
        public readonly ActiveAbility[] Abilities = new ActiveAbility[TotalSlots];

        /// <summary>The slot a click / tap on the battlefield uses (the last one picked by key or button).</summary>
        public int SelectedSlot { get; private set; }

        /// <summary>The selected slot's ability (what a click on the battlefield uses).</summary>
        public ActiveAbility Ability => Abilities[SelectedSlot];

        /// <summary>Screen point to ability button index (set by the HUD), so a press on a button never reaches the battlefield.</summary>
        public static System.Func<Vector2, int> AbilityButtonHitTest;
        public static int AbilityButtonAt(Vector2 screen) => AbilityButtonHitTest != null ? AbilityButtonHitTest(screen) : -1;

        bool meleeFlip;
        bool pressStartedOnHud;
        static readonly float4 IdleGunColor = new float4(0.85f, 0.92f, 1f, 0.35f);

        void ClearAbilities()
        {
            for (int i = 0; i < Abilities.Length; i++) Abilities[i] = null;
            SelectedSlot = 0;
        }

        /// <summary>
        /// After the dice land every die's face becomes that slot's ability. Faces shown by several dice get the combo
        /// power (Doubles / Jackpot) in each of their slots; Snake Eyes adds levels to all of them.
        /// </summary>
        void SetAbility(RollOutcome o)
        {
            var picks = new List<(int slot, FaceActivation act, int level)>();
            if (o.Rolls.Count > 0)
            {
                foreach (var r in o.Rolls)
                {
                    if (r.DieIndex >= MaxAbilitySlots || r.DieIndex >= Run.Dice.Count) continue;
                    int slot = r.DieIndex;
                    var fs = Run.Dice[r.DieIndex].Slots[r.SlotIndex];
                    var act = o.Activations.Find(x => x.Face == fs.Face);
                    if (act == null) continue;
                    int lvl = fs.Level + (o.SnakeEyes ? Mathf.RoundToInt(GameDatabase.Cfg("SnakeEyesLevelBonus", 2)) : 0);
                    picks.Add((slot, act, Mathf.Max(lvl, 1)));
                }
            }
            else
            {
                for (int i = 0; i < o.Activations.Count && i < MaxAbilitySlots; i++)
                    picks.Add((i, o.Activations[i], o.Activations[i].Level));
            }

            for (int i = 0; i < MaxAbilitySlots; i++) Abilities[i] = null;   // boss slots (3..5) stay
            if (picks.Count == 0) { SelectFirstAbility(); UpdateGunStyle(); return; }
            var names = new List<string>();
            foreach (var p in picks)
            {
                var f = p.act.Face;
                Abilities[p.slot] = new ActiveAbility
                {
                    Face = f, Level = p.level, Power = p.act.Power * Run.FacePower, Jackpot = p.act.Jackpot,
                    UsesLeft = f.Uses > 0 ? f.Uses + (p.act.Jackpot ? 1 : 0) : -1,
                    Cooldown = AbilityCooldown(f, p.level), CooldownLeft = 0f, ReadyPulse = 1f,
                };
                if (f.Id == "copy") Run.CopyLevel = Mathf.Max(Run.CopyLevel, p.level);
                names.Add(f.Name.ToUpper());
            }
            if (Abilities[SelectedSlot] == null) SelectFirstAbility();

            float2 pp = Ecs.PlayerPos;
            Floaters.RemoveAll(x => x.AbilityName);
            Floaters.Add(new FloatingText
            {
                World = new Vector3(pp.x, 2.2f, pp.y), Vel = new Vector3(0f, 3f, 0f), Text = string.Join(" + ", names),
                Color = picks[0].act.Face.Color, Size = picks.Count > 1 ? 1.25f : 1.5f, Pop = 1.2f, Life = 1.1f, AbilityName = true,
            });
            string combo = string.IsNullOrEmpty(o.ComboText) ? "" : o.ComboText + "  ";
            var first = picks[0].act.Face;
            string hint = picks.Count > 1 ? "  -  Q / E / R, 1 / 2 / 3 or tap the buttons"
                : first.Id == "copy" ? "  -  hold on an enemy, release" : "  -  click / tap to use";
            ShowBanner(combo + string.Join(" + ", names) + (MetaProgress.Data.SeenTutorial ? "" : hint), first.Color, 1.8f);
            UpdateGunStyle();
        }

        void SelectFirstAbility()
        {
            for (int i = 0; i < Abilities.Length; i++) if (Abilities[i] != null) { SelectedSlot = i; return; }
            SelectedSlot = 0;
        }

        void SelectSlot(int i)
        {
            if (i == SelectedSlot) return;
            SelectedSlot = i;
            UpdateGunStyle();
        }

        /// <summary>The gun glows in the selected ability's colour (dim while it recharges).</summary>
        void UpdateGunStyle()
        {
            if (Ecs == null || Ecs.Player == Unity.Entities.Entity.Null) return;
            var a = Ability;
            if (a == null) Ecs.SetGunStyle(IdleGunColor, 0f);
            else if (!a.Ready && a.Cooldown > 0.2f) Ecs.SetGunStyle(F4(a.Face.Color, 0.12f), 0f);
            else Ecs.SetGunStyle(F4(a.Face.Color, 0.75f), 1f);
        }

        void SpendAbility(int slot)
        {
            if (slot >= 0 && slot < MaxAbilitySlots) Abilities[slot] = null;   // boss powers are never used up
            if (Ability == null) SelectFirstAbility();
            UpdateGunStyle();
        }

        /// <summary>Clicking / tapping the dice circles (bottom corners) rolls instead of using the ability.</summary>
        public static bool IsOverRollButton(Vector2 screen)
        {
            float s = UiScale > 0f ? UiScale : Screen.height / 720f;
            return screen.magnitude < 125f * s || Vector2.Distance(screen, new Vector2(Screen.width, 0f)) < 135f * s;
        }

        /// <summary>Any HUD control a press should not go through (roll circles, ability buttons).</summary>
        public static bool IsOverHudControl(Vector2 screen) => IsOverRollButton(screen) || AbilityButtonAt(screen) >= 0 || IsOverUiButton(screen);

        /// <summary>Set by GameUI: screen pixels per UI reference unit (the canvas scale factor).</summary>
        public static float UiScale;

        /// <summary>Set by GameUI: is a screen point over another clickable HUD button (e.g. the tutorial's Skip)?</summary>
        public static System.Func<Vector2, bool> UiButtonHitTest;
        public static bool IsOverUiButton(Vector2 screen) => UiButtonHitTest != null && UiButtonHitTest(screen);

        void UpdateAbility(float rdt, Vector3 mouseWorld)
        {
            if (GameInput.LmbDown)
            {
                int button = GameInput.PadAiming ? -1 : AbilityButtonAt(GameInput.MousePos);
                bool roll = !GameInput.PadAiming && IsOverRollButton(GameInput.MousePos);
                pressStartedOnHud = roll || button >= 0 || (!GameInput.PadAiming && IsOverUiButton(GameInput.MousePos));
                if (roll) TryRoll();
                else if (button >= 0) PressAbilitySlot(button, true, mouseWorld);
            }

            for (int i = 0; i < Abilities.Length; i++)
            {
                var s = Abilities[i];
                if (s == null) continue;
                s.ReadyPulse = Mathf.Max(0f, s.ReadyPulse - rdt * 2.5f);
                s.UsedPulse = Mathf.Max(0f, s.UsedPulse - rdt * 4f);
                s.DenyPulse = Mathf.Max(0f, s.DenyPulse - rdt * 4f);
                if (s.CooldownLeft > 0f)
                {
                    // Game time: freezes, slow motion and pauses hold the cooldown too.
                    s.CooldownLeft -= Time.deltaTime;
                    if (s.CooldownLeft <= 0f)
                    {
                        s.CooldownLeft = 0f;
                        s.ReadyPulse = 1f;
                        if (i == SelectedSlot) UpdateGunStyle();
                        Audio.Play(SfxPlayer.Id.Ready, 0.05f, 0.45f);
                    }
                }
            }
            // Keys: Q / E / R (1 / 2 / 3) and Z / X / C (4 / 5 / 6) use that slot at the cursor (Auto faces repeat while held).
            // Boss powers also work while the dice are tumbling.
            for (int i = 0; i < TotalSlots; i++)
            {
                if (RollAnimTime > 0f && i < MaxAbilitySlots) continue;
                if (GameInput.SlotDown[i]) PressAbilitySlot(i, false, mouseWorld);
                else if (GameInput.SlotHeld[i])
                {
                    var s = Abilities[i];
                    if (s != null && s.Face.Auto && s.Ready && s.Face.Id != "copy") UseAbility(i, new float2(mouseWorld.x, mouseWorld.z));
                }
            }

            if (RollAnimTime > 0f) return;

            // A click / tap on the battlefield uses the selected slot.
            var a = Ability;
            if (a == null || a.Face.Id == "copy" || pressStartedOnHud) return; // Morph is hold-to-aim, release (UpdateCopy)
            // A press always counts (a quick tap can start and end inside one frame); Auto faces also repeat while held.
            bool press = GameInput.LmbDown || (a.Face.Auto && GameInput.LmbHeld);
            if (!press) return;
            if (!a.Ready)
            {
                if (GameInput.LmbDown) { a.DenyPulse = 1f; Audio.Play(SfxPlayer.Id.Deny, 0.15f, 0.35f); }
                return;
            }
            UseAbility(SelectedSlot, new float2(mouseWorld.x, mouseWorld.z));
        }

        /// <summary>
        /// A key or HUD button for slot <paramref name="slot"/>: selects it and uses it right away - at the cursor for keys,
        /// at the nearest enemy for buttons (the finger is on the button). Morph: the key is held to aim and released to
        /// dash; its button arms it, so the next hold on the battlefield aims it.
        /// </summary>
        public void PressAbilitySlot(int slot, bool fromButton, Vector3 mouseWorld)
        {
            if (State != GameState.Playing || Run == null || slot < 0 || slot >= TotalSlots) return;
            if (RollAnimTime > 0f && slot < MaxAbilitySlots) return;   // boss powers work while the dice tumble
            var a = Abilities[slot];
            if (a == null)
            {
                if (slot < Run.Dice.Count || slot >= MaxAbilitySlots) Audio.Play(SfxPlayer.Id.Deny, 0.15f, 0.3f);
                return;
            }
            SelectSlot(slot);
            if (!a.Ready) { a.DenyPulse = 1f; Audio.Play(SfxPlayer.Id.Deny, 0.15f, 0.35f); return; }
            if (a.Face.Id == "copy")
            {
                if (fromButton) { a.ReadyPulse = 1f; ShowBanner("MORPH - hold on an enemy, release to dash", a.Face.Color, 1.4f); }
                else if (Copy == CopyPhase.None) BeginCopyAim(slot, slot);
                return;
            }
            UseAbility(slot, fromButton ? AutoAimTarget() : new float2(mouseWorld.x, mouseWorld.z));
        }

        /// <summary>Button presses aim at the nearest enemy (or straight ahead).</summary>
        float2 AutoAimTarget()
        {
            float2 pp = Ecs.PlayerPos, best = pp + Ecs.AimDir * 6f;
            float bd = 18f * 18f;
            using (var ep = Ecs.EnemyPositions(Allocator.Temp))
                for (int i = 0; i < ep.Length; i++)
                {
                    float d = math.distancesq(ep[i].Value, pp);
                    if (d < bd) { bd = d; best = ep[i].Value; }
                }
            return best;
        }

        void UseAbility(int slot, float2 aim)
        {
            var a = Abilities[slot];
            if (a == null) return;
            ActivateFace(a.Face, a.Level, a.Power, a.Jackpot, aim);
            if (UnityEngine.Random.value < Run.EchoChance)
            {
                ActivateFace(a.Face, a.Level, a.Power, false, aim);
                ShowBanner("ECHO! " + a.Face.Name, a.Face.Color, 1f);
            }
            StartAbilityCooldown(a);
            TutorialOnAbilityUsed();
            if (a.UsesLeft > 0 && --a.UsesLeft == 0) SpendAbility(slot);
        }

        void StartAbilityCooldown(ActiveAbility a)
        {
            if (a == null) return;
            a.CooldownLeft = a.Cooldown;
            a.UsedPulse = 1f;
            if (a == Ability) UpdateGunStyle();
        }

        // ------------------------------------------------------------------ extra dice

        /// <summary>Double / Triple Dice: a copy of your first die's faces (Lv 1). Each die keeps its own ability.</summary>
        void AddDie()
        {
            if (Run.Dice.Count >= Mathf.Min(MaxDice, MaxAbilitySlots)) return;
            var d = new Die();
            for (int i = 0; i < 6; i++) d.Slots[i] = new FaceSlot { Face = Run.Dice[0].Slots[i].Face, Level = 1, Weight = 1 };
            Run.Dice.Add(d);
            int n = Run.Dice.Count;
            ShowBanner((n >= 3 ? "TRIPLE DICE" : "DOUBLE DICE") + $"  -  {n} abilities at once ({string.Join(" / ", SlotKeys, 0, n)})", Color.white, 2.2f);
        }

        /// <summary>Test / debug hook: add a die (Double / Triple Dice).</summary>
        public void DebugAddDie() => AddDie();

        static string ExtraDieTitle(int diceOwned) => diceOwned >= 2 ? "Triple Dice" : "Double Dice";

        static string ExtraDieBody(int diceOwned)
        {
            int n = diceOwned + 1;
            return $"Roll {n} dice at once and keep {n} abilities - use them with {string.Join(" / ", SlotKeys, 0, n)} (or 1-{n}) or tap their buttons";
        }

        // ------------------------------------------------------------------ gun-type / melee faces

        static readonly float4 MissileColor = new float4(1f, 0.5f, 0.2f, 1f);

        /// <summary>Bullet: missiles at the cursor with the full gun treatment (kick, recoil, camera kick, shells).</summary>
        void FireBullet(float2 pp, float2 aim, float dmg, int count, bool jackpot)
        {
            float2 dir = SpawnUtil.SafeNormalize(aim - pp, Ecs.AimDir);
            int n = Mathf.Max(1, count);
            float spread = n > 1 ? 9f : 0f;
            float baseA = SpawnUtil.Angle(dir) - spread * (n - 1) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float2 d = SpawnUtil.Dir(baseA + spread * i + UnityEngine.Random.Range(-2f, 2f));
                var e = Ecs.SpawnPlayerShot(pp + d * 0.8f, d, new Projectile
                {
                    Kind = ProjKind.Normal, Damage = dmg, Life = 1.4f, Pierce = jackpot ? 3 : 1, Knockback = 1.4f,
                    Speed = 32f * Run.ProjectileSpeed, Homing = 1, TurnRate = 2.5f,
                }, RenderAssets.ModelId("Missile", ShapeId.Diamond), 0.5f, MissileColor, halo: true);
                Ecs.SetShotScale(e, new float3(0.95f, 0.36f, 0.36f));
            }
            float recoil = GameDatabase.Cfg("Recoil", 1f), kick = GameDatabase.Cfg("CameraKick", 1f);
            Ecs.KickGun(dir);
            Ecs.AddRecoil(-dir * 4.5f * recoil);
            Rig.Kick(new Vector2(dir.x, dir.y), 0.45f * kick);
            Rig.Vibrate(0.22f * GameDatabase.Cfg("ScreenShake", 1f));
            Rumble.Pulse(0.45f, 0.08f);
            float shellLife = GameDatabase.Cfg("ShellLife", 8f);
            Ecs.Fx((Unity.Entities.EntityCommandBuffer ecb, Unity.Entities.Entity pf, ref Unity.Mathematics.Random r) =>
            {
                Fx.Muzzle(ecb, pf, pp + dir * 0.85f, dir, 1.7f, MissileColor, ref r);
                Fx.Shell(ecb, pf, pp + dir * 0.3f, dir, true, shellLife, MissileColor, ref r);
            });
            Audio.Play(SfxPlayer.Id.Shoot, 0.02f, 0.9f, 0.8f);
            Audio.Play(SfxPlayer.Id.Heavy, 0.05f, 0.45f, 1.3f);
        }

        /// <summary>
        /// One melee hit: an arc of <paramref name="arcDeg"/> degrees (360 = all round) toward <paramref name="dir"/>; the hero
        /// lunges into the swing. Special: "stun" freezes what it hits, "lifesteal" heals a little per hit.
        /// </summary>
        void Slash(float2 pp, float2 dir, float dmg, float radius, float arcDeg, float knockback, string special, Color color)
        {
            dir = SpawnUtil.SafeNormalize(dir, Ecs.AimDir);
            meleeFlip = !meleeFlip;
            bool stun = special == "stun";
            byte flags = (byte)(ZoneFlags.SingleTick | ZoneFlags.Cone | (stun ? ZoneFlags.Freeze : 0));
            Ecs.SpawnZone(pp + dir * 0.2f, new DamageZone
            {
                Damage = dmg, Radius = radius, Life = 0.12f, Flags = flags, Dir = dir,
                ConeCos = arcDeg >= 359f ? -1f : Mathf.Cos(arcDeg * 0.5f * Mathf.Deg2Rad),
                Knockback = knockback, Color = F4(color, 0f), Vfx = ZoneVfx.Slash, VfxFlip = (byte)(meleeFlip ? 1 : 0),
                FreezeTime = stun ? 0.8f : 0f, Lifesteal = special == "lifesteal" ? 0.06f : 0f,
            });
            Ecs.KickGun(dir);
            Ecs.AddRecoil(dir * 5f);
            Rig.Kick(new Vector2(-dir.x, -dir.y), 0.15f * GameDatabase.Cfg("CameraKick", 1f));
            Audio.Play(SfxPlayer.Id.Swing, 0.04f, 0.8f);
        }
    }
}
