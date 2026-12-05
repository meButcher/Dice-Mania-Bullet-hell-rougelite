using System.Collections.Generic;
using System.Text;
using DiceMania.Data;
using UnityEngine;

namespace DiceMania.Game
{
    /// <summary>One row of a codex list: a section heading or an entry pointing at a data row.</summary>
    public class CodexEntry
    {
        public string Name;
        public Color Color = Color.white;
        public bool Heading;
        public object Def;
    }

    /// <summary>What the codex shows for an entry.</summary>
    public struct CodexDetail
    {
        public string Title, Tag, Body, Portrait, Glyph;
        public Color Color;
        /// <summary>Resources/CodexClips/&lt;Clip&gt;: the animated clip of it in action (null = none recorded).</summary>
        public string Clip;
    }

    /// <summary>
    /// The text of the codex pages (Heroes, Enemies &amp; Bosses, Abilities), written straight from the data sheets so it
    /// always matches the game: stats, attacks, rewards and every upgrade level.
    /// </summary>
    public static class CodexText
    {
        // ------------------------------------------------------------------ lists

        public static List<CodexEntry> Heroes()
        {
            var l = new List<CodexEntry>();
            foreach (var c in GameDatabase.Characters) l.Add(new CodexEntry { Name = c.Name, Color = c.Color, Def = c });
            return l;
        }

        public static List<CodexEntry> Bestiary()
        {
            var l = new List<CodexEntry> { new CodexEntry { Name = "ENEMIES", Heading = true } };
            foreach (var e in GameDatabase.Enemies) if (!e.IsBoss) l.Add(new CodexEntry { Name = e.Name, Color = e.Color, Def = e });
            l.Add(new CodexEntry { Name = "BOSSES", Heading = true });
            foreach (var e in GameDatabase.Enemies) if (e.IsBoss) l.Add(new CodexEntry { Name = e.Name, Color = e.Color, Def = e });
            return l;
        }

        public static List<CodexEntry> Abilities()
        {
            var l = new List<CodexEntry> { new CodexEntry { Name = "DICE FACES", Heading = true } };
            foreach (var f in GameDatabase.Faces) l.Add(new CodexEntry { Name = f.Name, Color = f.Color, Def = f });
            if (GameDatabase.BossPowers.Count > 0)
            {
                l.Add(new CodexEntry { Name = "BOSS POWERS", Heading = true });
                foreach (var f in GameDatabase.BossPowers) l.Add(new CodexEntry { Name = f.Name, Color = f.Color, Def = f });
            }
            l.Add(new CodexEntry { Name = "WEAPONS", Heading = true });
            foreach (var w in GameDatabase.Weapons) if (!w.IsEvolution) l.Add(new CodexEntry { Name = w.Name, Color = w.Color, Def = w });
            l.Add(new CodexEntry { Name = "EVOLVED WEAPONS", Heading = true });
            foreach (var w in GameDatabase.Weapons) if (w.IsEvolution) l.Add(new CodexEntry { Name = w.Name, Color = w.Color, Def = w });
            l.Add(new CodexEntry { Name = "MELEE WEAPONS", Heading = true });
            foreach (var m in GameDatabase.MeleeWeapons) l.Add(new CodexEntry { Name = m.Name, Color = m.RarityColor, Def = m });
            l.Add(new CodexEntry { Name = "PASSIVES", Heading = true });
            foreach (var p in GameDatabase.Passives) l.Add(new CodexEntry { Name = p.Name, Color = new Color(0.55f, 0.75f, 1f), Def = p });
            if (GameDatabase.Relics.Count > 0)
            {
                l.Add(new CodexEntry { Name = "RELICS (Forge)", Heading = true });
                foreach (var r in GameDatabase.Relics) l.Add(new CodexEntry { Name = r.Name, Color = new Color(1f, 0.8f, 0.4f), Def = r });
            }
            return l;
        }

        // ------------------------------------------------------------------ details

        /// <summary>The codex clip's file name for a hero, enemy / boss, dice face, boss power, weapon or melee weapon (else null).</summary>
        public static string ClipKey(object def)
        {
            switch (def)
            {
                case CharacterDef c: return "hero_" + c.Id;
                case EnemyDef d: return "enemy_" + d.Id;
                case FaceDef f: return (f.IsBossPower ? "boss_" : "face_") + f.Id;
                case WeaponDef w: return "weapon_" + w.Id;
                case MeleeWeaponDef m: return "melee_" + m.Id;
            }
            return null;
        }

        public static CodexDetail Detail(CodexEntry e)
        {
            var d = DetailText(e);
            d.Clip = ClipKey(e.Def);
            return d;
        }

        static CodexDetail DetailText(CodexEntry e)
        {
            switch (e.Def)
            {
                case CharacterDef c: return Hero(c);
                case EnemyDef d: return Enemy(d);
                case FaceDef f: return Face(f);
                case WeaponDef w: return Weapon(w);
                case MeleeWeaponDef m: return Melee(m);
                case PassiveDef p: return Passive(p);
                case RelicDef r: return Relic(r);
            }
            return new CodexDetail { Title = e.Name, Tag = "", Body = "", Color = e.Color, Glyph = Initial(e.Name) };
        }

        static CodexDetail Hero(CharacterDef c)
        {
            var sb = new StringBuilder();
            sb.AppendLine(c.Description).AppendLine();
            sb.AppendLine(H("Stats"));
            sb.AppendLine($"HP {c.MaxHP:0}   Speed {c.MoveSpeed:0.#}   Pickup reach {c.PickupRadius:0.#}   Rolls per wave {c.StartRolls}");
            sb.AppendLine($"Might x{c.Might:0.##}   Armor {c.Armor:0.#}   Luck {c.Luck * 100f:0}%");
            var w = GameDatabase.Weapon(c.StartWeapon);
            sb.AppendLine().AppendLine(H("Starting weapon"));
            sb.AppendLine(w != null ? $"{Col(w.Name, w.Color)} - {w.Description}" : c.StartWeapon);
            sb.AppendLine().AppendLine(H(c.Dice.Count == 1 ? "Die" : $"Dice ({c.Dice.Count})"));
            for (int d = 0; d < c.Dice.Count; d++)
            {
                var parts = new List<string>();
                for (int s = 0; s < c.Dice[d].Length; s++)
                {
                    var f = GameDatabase.Face(c.Dice[d][s]);
                    parts.Add($"{s + 1} {(f != null ? Col(f.Name, f.Color) : c.Dice[d][s])}");
                }
                sb.AppendLine($"Die {d + 1} [{GameDirector.SlotKeys[Mathf.Min(d, 2)]}]:  " + string.Join("   ", parts));
            }
            sb.AppendLine().AppendLine(H("What the faces do (Lv 1)"));
            var seen = new HashSet<string>();
            foreach (var die in c.Dice)
                foreach (var id in die)
                {
                    if (!seen.Add(id)) continue;
                    var f = GameDatabase.Face(id);
                    if (f != null) sb.AppendLine($"{Col(f.Name, f.Color)}: {f.Describe(1)}");
                }
            return new CodexDetail
            {
                Title = c.Name, Color = c.Color, Portrait = "hero_" + c.Id, Glyph = Initial(c.Name),
                Tag = c.UnlockCost > 0 ? $"Hero - unlock for {c.UnlockCost} chips" : "Hero - unlocked from the start",
                Body = sb.ToString(),
            };
        }

        static readonly Dictionary<EnemyBehaviour, string> Roles = new Dictionary<EnemyBehaviour, string>
        {
            { EnemyBehaviour.Chaser, "Walks straight at you and hurts on contact." },
            { EnemyBehaviour.Keeper, "Keeps its distance and shoots from range, backing off when you close in." },
            { EnemyBehaviour.Turret, "Plants itself at range and sprays bullet patterns." },
            { EnemyBehaviour.Rusher, "Chases you and every few seconds dashes at triple speed (it glows yellow)." },
            { EnemyBehaviour.Swarm, "Comes in weaving packs." },
            { EnemyBehaviour.Bruiser, "Heavy melee: plods up, glows and slams the ground. A red ring shows where it lands - step out of it!" },
            { EnemyBehaviour.Flanker, "Sneaks round behind you (opposite the way you face), flashes, then lunges. Keep turning to face it." },
            { EnemyBehaviour.Boss, "A boss: cycles through attack phases and gets faster when its health drops below half." },
        };

        static readonly Dictionary<EnemyBehaviour, string> RoleNames = new Dictionary<EnemyBehaviour, string>
        {
            { EnemyBehaviour.Chaser, "Melee chaser" }, { EnemyBehaviour.Keeper, "Ranged" }, { EnemyBehaviour.Turret, "Ranged turret" },
            { EnemyBehaviour.Rusher, "Melee rusher" }, { EnemyBehaviour.Swarm, "Swarm" }, { EnemyBehaviour.Bruiser, "Heavy melee" },
            { EnemyBehaviour.Flanker, "Flanker" }, { EnemyBehaviour.Boss, "Boss" },
        };

        static CodexDetail Enemy(EnemyDef e)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Roles.TryGetValue(e.Behaviour, out var role) ? role : "").AppendLine();
            sb.AppendLine(H("Stats"));
            sb.AppendLine($"HP {e.HP:0}   Speed {e.Speed:0.#}   Contact damage {e.ContactDamage:0}   Size {e.Size:0.#}");
            sb.AppendLine($"Drops {e.XP} XP   Gold {e.GoldChance * 100f:0}% ({e.Gold})   Score {e.Score}");
            sb.AppendLine().AppendLine(H("Attack"));
            if (e.Behaviour == EnemyBehaviour.Bruiser)
                sb.AppendLine($"Ground slam for {e.BulletDamage:0} damage, radius {Mathf.Max(1.5f, e.PreferredRange):0.#}, every {Mathf.Max(0.8f, e.FireCooldown):0.#}s.");
            else if (e.Behaviour == EnemyBehaviour.Flanker)
                sb.AppendLine($"A lunge from behind every {Mathf.Max(0.8f, e.FireCooldown):0.#}s, plus contact damage.");
            if (e.IsBoss && e.BossPhases.Count > 0)
            {
                sb.AppendLine("Phases (in turn):");
                foreach (var ph in e.BossPhases)
                    sb.AppendLine($"  - {Pattern(ph.Pattern, e)} for {ph.Duration:0}s");
            }
            else if (e.Pattern != null && e.Pattern.Type != PatternType.None)
                sb.AppendLine($"{Pattern(e.Pattern, e)}, every {e.FireCooldown:0.#}s ({e.BulletDamage:0} damage, range {e.Range:0}).");
            else if (e.Behaviour != EnemyBehaviour.Bruiser && e.Behaviour != EnemyBehaviour.Flanker)
                sb.AppendLine("No ranged attack - it has to touch you.");
            if (!string.IsNullOrEmpty(e.SplitInto) && e.SplitCount > 0)
            {
                var into = GameDatabase.Enemy(e.SplitInto);
                sb.AppendLine($"Splits into {e.SplitCount} {(into != null ? into.Name : e.SplitInto)} when it dies.");
            }

            sb.AppendLine().AppendLine(H("Where you meet it"));
            var waves = new List<int>();
            foreach (var w in GameDatabase.Waves)
                if ((e.IsBoss && System.Array.Exists((w.Boss ?? "").Split('|'), b => b.Trim() == e.Id)) || w.Mix.Exists(m => m.id == e.Id)) waves.Add(w.Wave);
            if (waves.Count > 0) sb.AppendLine((e.IsBoss ? (waves.Count > 1 ? "Boss of waves " : "Boss of wave ") : "Waves ") + string.Join(", ", waves) +
                                               (e.IsBoss ? " (when a wave lists more than one boss, one of them comes)" : ""));
            if (e.MinLevel > 0) sb.AppendLine($"Joins every wave once your hero reaches level {e.MinLevel}.");
            if (waves.Count == 0 && e.MinLevel <= 0) sb.AppendLine(e.IsBoss ? "A boss of the later waves." : "Summoned or spawned by events.");

            if (e.IsBoss)
            {
                sb.AppendLine().AppendLine(H("Reward"));
                var power = GameDatabase.BossPowerOf(e.Id);
                if (power != null) sb.AppendLine($"Its power {Col(power.Name, power.Color)} goes into one of your ability slots: {power.Describe(1)}");
                var rw = GameDatabase.Weapon(e.Reward);
                if (rw != null) sb.AppendLine($"Weapon: {Col(rw.Name, rw.Color)} - {rw.Description}");
                if (power == null && rw == null) sb.AppendLine("Beat it to win the run (then keep going in Endless).");
            }
            else
            {
                sb.AppendLine().AppendLine(H("Morph into it"));
                string pat = e.CopyPattern != null && e.CopyPattern.Type != PatternType.None ? Pattern(e.CopyPattern, e).ToLower() : "contact hits";
                sb.AppendLine($"Become it with Morph: you attack with {pat}, damage x{e.CopyDamageMult:0.#}, speed x{e.CopySpeedMult:0.#}" +
                              (e.CopyArmor > 0f ? $", armor +{e.CopyArmor:0}" : "") + ". Its kind stops shooting at you meanwhile.");
            }
            return new CodexDetail
            {
                Title = e.Name, Color = e.Color, Portrait = "enemy_" + e.Id, Glyph = Initial(e.Name),
                Tag = (RoleNames.TryGetValue(e.Behaviour, out var rn) ? rn : "Enemy") + (e.IsBoss ? "" : $"   -   {e.HP:0} HP"),
                Body = sb.ToString(),
            };
        }

        static string Pattern(PatternDef p, EnemyDef e)
        {
            if (p == null) return "Nothing";
            switch (p.Type)
            {
                case PatternType.Aimed: return p.Bursts > 1 ? $"Bursts of {p.Bursts} aimed shots" : p.Count > 1 ? $"{p.Count} aimed shots" : "Aimed shots";
                case PatternType.Spread: return $"A fan of {p.Count} bullets";
                case PatternType.Ring: return $"A ring of {p.Count} bullets";
                case PatternType.Spiral: return $"A spinning spiral of bullets ({p.Count} arms)";
                case PatternType.Random: return $"A random spray of {p.Count} bullets";
                case PatternType.Summon:
                    var s = GameDatabase.Enemy(p.SummonEnemy);
                    return $"Calls in {p.Count} {(s != null ? s.Name : p.SummonEnemy)}";
                case PatternType.Stream: return "A sweeping scream - a stream of bullets that tracks you";
                case PatternType.Sandal: return p.Count > 1 ? $"Throws {p.Count} giant sandals that land with a shockwave" : "Throws a giant sandal that lands with a shockwave";
            }
            return "Nothing";
        }

        static CodexDetail Face(FaceDef f)
        {
            var sb = new StringBuilder();
            var boss = f.IsBossPower ? GameDatabase.Enemy(f.Boss) : null;
            sb.AppendLine(f.Describe(1)).AppendLine();
            var facts = new List<string>();
            if (f.Cooldown > 0f) facts.Add($"cooldown {f.CooldownAt(1):0.##}s");
            if (f.Uses > 0) facts.Add(f.Uses == 1 ? "one use per roll" : $"{f.Uses} uses per roll");
            if (f.Auto) facts.Add("hold to keep using");
            if (f.HpCost > 0f) facts.Add($"costs {f.HpCost:0} HP");
            if (!f.IsBossPower && f.UnlockCost > 0) facts.Add($"unlock for {f.UnlockCost} chips");
            if (facts.Count > 0) sb.AppendLine(Cap(string.Join(", ", facts)) + ".").AppendLine();
            sb.AppendLine(H(f.IsBossPower ? "Levels (beat the boss again or upgrade it)" : "Levels (upgrade in the Forge or roll doubles)"));
            for (int l = 1; l <= Mathf.Max(1, f.MaxLevel); l++)
                sb.AppendLine($"<b>Lv {l}</b>  {f.Describe(l)}" + (f.Cooldown > 0f ? $"  <color=#FFFFFF88>({f.CooldownAt(l):0.##}s)</color>" : ""));
            return new CodexDetail
            {
                Title = f.Name, Color = f.Color, Glyph = Initial(f.Name),
                Tag = f.IsBossPower ? $"Boss power - beat {(boss != null ? boss.Name : f.Boss)} to get it" : $"Dice face - up to Lv {f.MaxLevel}",
                Body = sb.ToString(),
            };
        }

        static CodexDetail Weapon(WeaponDef w)
        {
            var sb = new StringBuilder();
            sb.AppendLine(w.Description).AppendLine();
            if (w.IsEvolution)
            {
                var from = GameDatabase.Weapon(w.EvolvesFrom);
                var need = GameDatabase.Passive(w.EvolveRequires);
                sb.AppendLine($"Evolves from {(from != null ? Col(from.Name, from.Color) : w.EvolvesFrom)} at max level while you own " +
                              $"{(need != null ? need.Name : w.EvolveRequires)}.").AppendLine();
            }
            else sb.AppendLine("Fires on its own. Offered on level-up cards and in the Forge.").AppendLine();
            sb.AppendLine(H("Levels"));
            for (int l = 1; l <= Mathf.Max(1, w.MaxLevel); l++)
            {
                float dmg = Lvl.At(w.Damage, w.DamagePerLevel, l);
                float cd = w.Cooldown * Mathf.Max(0.2f, 1f - w.CooldownReductionPerLevel * (l - 1));
                int count = Lvl.AtInt(w.Count, w.CountPerLevel, l);
                int pierce = Lvl.AtInt(w.Pierce, w.PiercePerLevel, l);
                float area = Lvl.At(w.Area, w.AreaPerLevel, l);
                var parts = new List<string> { $"damage {dmg:0.#}" };
                if (cd > 0f) parts.Add($"every {cd:0.##}s");
                if (count > 0) parts.Add($"x{count}");
                if (pierce > 0 && pierce < 900) parts.Add($"pierce {pierce}");
                if (area > 0f) parts.Add($"area {area:0.##}");
                sb.AppendLine($"<b>Lv {l}</b>  " + string.Join("   ", parts));
            }
            return new CodexDetail
            {
                Title = w.Name, Color = w.Color, Glyph = Initial(w.Name),
                Tag = w.IsEvolution ? "Evolved weapon" : $"Weapon - up to Lv {w.MaxLevel}",
                Body = sb.ToString(),
            };
        }

        static CodexDetail Melee(MeleeWeaponDef m)
        {
            var sb = new StringBuilder();
            sb.AppendLine(m.Description).AppendLine();
            sb.AppendLine("What the Melee face swings. These multiply the face's own damage, reach and cooldown, and the swing still grows with the face's level.").AppendLine();
            sb.AppendLine(H("Stats"));
            sb.AppendLine($"Damage x{m.Damage:0.##}   Reach x{m.Reach:0.##}   Arc {m.Arc:0}°   Cooldown x{m.Cooldown:0.##}");
            sb.AppendLine($"Knockback {m.Knockback:0}   Hits per click {m.Swings}" + (m.Special != "none" && !string.IsNullOrEmpty(m.Special) ? $"   Special: {m.Special}" : ""));
            return new CodexDetail
            {
                Title = m.Name, Color = m.RarityColor, Glyph = Initial(m.Name),
                Tag = $"{m.Rarity} melee weapon", Body = sb.ToString(),
            };
        }

        static CodexDetail Passive(PassiveDef p)
        {
            var sb = new StringBuilder();
            sb.AppendLine(p.Description).AppendLine();
            sb.AppendLine("Offered on level-up cards. Some passives evolve a weapon at max level.").AppendLine();
            foreach (var w in GameDatabase.Weapons)
                if (w.IsEvolution && w.EvolveRequires == p.Id)
                {
                    var from = GameDatabase.Weapon(w.EvolvesFrom);
                    sb.AppendLine($"Evolves {(from != null ? from.Name : w.EvolvesFrom)} into {Col(w.Name, w.Color)}.").AppendLine();
                }
            sb.AppendLine(H("Levels"));
            bool pct = p.ValuePerLevel < 1f;
            for (int l = 1; l <= Mathf.Max(1, p.MaxLevel); l++)
                sb.AppendLine($"<b>Lv {l}</b>  {Stat(p.Stat)} " + (pct ? $"+{p.ValuePerLevel * l * 100f:0}%" : $"+{p.ValuePerLevel * l:0.#}"));
            return new CodexDetail { Title = p.Name, Color = new Color(0.55f, 0.75f, 1f), Glyph = Initial(p.Name), Tag = $"Passive - up to Lv {p.MaxLevel}", Body = sb.ToString() };
        }

        static CodexDetail Relic(RelicDef r)
        {
            string body = r.Description + "\n\nBought in the Dice Forge" + (r.Cost > 0 ? $" for about {r.Cost} gold." : ".");
            return new CodexDetail { Title = r.Name, Color = new Color(1f, 0.8f, 0.4f), Glyph = Initial(r.Name), Tag = "Relic", Body = body };
        }

        // ------------------------------------------------------------------ helpers

        static string Stat(StatType s)
        {
            switch (s)
            {
                case StatType.MaxHP: return "Max HP";
                case StatType.MoveSpeed: return "Move speed";
                case StatType.ProjectileCount: return "Projectiles";
                case StatType.ProjectileSpeed: return "Projectile speed";
                case StatType.PickupRadius: return "Pickup reach";
                case StatType.RollCharges: return "Rolls";
                case StatType.RollRecharge: return "Roll recharge";
                case StatType.FacePower: return "Face power";
                case StatType.DoublesChance: return "Doubles chance";
                default: return s.ToString();
            }
        }

        static string H(string s) => $"<b><color=#FFD86B>{s.ToUpper()}</color></b>";
        static string Col(string s, Color c) => $"<color=#{ColorUtility.ToHtmlStringRGB(Color.Lerp(c, Color.white, 0.25f))}>{s}</color>";
        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        static string Initial(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            var words = name.Replace("The ", "").Split(' ');
            return words.Length > 1 && words[1].Length > 0 ? "" + char.ToUpper(words[0][0]) + char.ToUpper(words[1][0]) : char.ToUpper(words[0][0]).ToString();
        }
    }
}
