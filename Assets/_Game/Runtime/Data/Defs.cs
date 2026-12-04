using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceMania.Data
{
    public enum StatType
    {
        None, MaxHP, MoveSpeed, Might, Cooldown, Area, ProjectileCount, ProjectileSpeed, Duration,
        PickupRadius, Armor, Regen, Luck, Growth, Greed, RollCharges, RollRecharge, FacePower,
        Thorns, Revival, Interest, DoublesChance,
        Count
    }

    public enum WeaponKind { PipShot = 0, Orbit = 1, Cannon = 2, CardFan = 3, ChipRing = 4, Aura = 5, Clones = 6, Mom = 7 }
    /// <summary>
    /// Bruiser = heavy melee: walks up and, in reach, winds up and slams the ground (a telegraphed ring that hurts the hero).
    /// Flanker = the betrayer: circles round behind the hero (away from where they look), flashes, then lunges.
    /// </summary>
    public enum EnemyBehaviour { Chaser = 0, Keeper = 1, Turret = 2, Rusher = 3, Swarm = 4, Boss = 5, Bruiser = 6, Flanker = 7 }
    /// <summary>Stream = a tracking cone of bullets (the scream); Sandal = a huge thrown sandal that lands with a shockwave.</summary>
    public enum PatternType { None = 0, Aimed = 1, Spread = 2, Ring = 3, Spiral = 4, Random = 5, Summon = 6, Stream = 7, Sandal = 8 }
    public enum ShopType { FaceUpgrade, NewFace, LoadFace, WeaponUpgrade, Relic, Heal, RollCharge, ExtraDie, Clones }

    /// <summary>
    /// Mesh ids used by the instanced renderer. Keep in sync with RenderAssets.Init.
    /// Glow = soft additive blob (flashes, halos, mist), Streak = soft additive line (trails, sparks, cracks),
    /// Splat = opaque floor blob (blood, scorch marks).
    /// </summary>
    public enum ShapeId : byte { Sphere = 0, Cube = 1, Diamond = 2, Disc = 3, Ring = 4, Glow = 5, Streak = 6, Splat = 7 }

    public static class Lvl
    {
        /// <summary>base + perLevel * (level - 1)</summary>
        public static float At(float b, float per, int level) => b + per * Mathf.Max(0, level - 1);
        public static int AtInt(float b, float per, int level) => Mathf.FloorToInt(At(b, per, level) + 0.0001f);
    }

    public class CharacterDef
    {
        public string Id, Name, Description, StartWeapon;
        public float MaxHP, MoveSpeed, PickupRadius, Might, Armor, Luck;
        public int StartRolls, UnlockCost;
        public List<string[]> Dice = new List<string[]>();
        public Color Color;
    }

    public class FaceDef
    {
        public string Id, Name, Description;
        public string Boss;         // BossAbilities sheet: the boss whose power this is ("" for dice faces)
        public bool IsBossPower => !string.IsNullOrEmpty(Boss);
        public Color Color;
        public int MaxLevel, UnlockCost, ShopWeight;
        public float Value, ValuePerLevel, Count, CountPerLevel, Radius, RadiusPerLevel, Duration, DurationPerLevel, HpCost;
        // Rolled face = current ability, used by clicking / tapping. Cooldown between uses; Uses > 0 = spent after N uses;
        // Auto = holding the button keeps using it whenever the cooldown is ready.
        public float Cooldown, CooldownPerLevel;
        public int Uses;
        public bool Auto;

        public float ValueAt(int l) => Lvl.At(Value, ValuePerLevel, l);
        public int CountAt(int l) => Lvl.AtInt(Count, CountPerLevel, l);
        public float RadiusAt(int l) => Lvl.At(Radius, RadiusPerLevel, l);
        public float DurationAt(int l) => Lvl.At(Duration, DurationPerLevel, l);
        public float CooldownAt(int l) => Mathf.Max(0f, Lvl.At(Cooldown, CooldownPerLevel, l));

        public string Describe(int level)
        {
            return Description
                .Replace("{value}", ValueAt(level).ToString("0.##"))
                .Replace("{count}", CountAt(level).ToString())
                .Replace("{radius}", RadiusAt(level).ToString("0.#"))
                .Replace("{duration}", DurationAt(level).ToString("0.#"))
                .Replace("{hpcost}", HpCost.ToString("0"))
                .Replace("{cooldown}", CooldownAt(level).ToString("0.##"));
        }
    }

    public class WeaponDef
    {
        public string Id, Name, Description, EvolvesFrom, EvolveRequires;
        public WeaponKind Kind;
        public int MaxLevel, Weight;
        public float Damage, DamagePerLevel, Cooldown, CooldownReductionPerLevel, Count, CountPerLevel, Speed,
            Pierce, PiercePerLevel, Area, AreaPerLevel, Life, Knockback;
        // Feel: how hard the shot pushes the hero back, kicks the camera, shakes the screen, and which shell it ejects.
        public float Recoil, Kick, Shake;
        public int Shell;
        public Color Color;
        public bool IsEvolution => !string.IsNullOrEmpty(EvolvesFrom);
    }

    public enum Rarity { Common = 0, Uncommon = 1, Rare = 2, Epic = 3, Legendary = 4 }

    /// <summary>
    /// A melee weapon (MeleeWeapons sheet): what the Melee face swings. Damage / Reach / Cooldown multiply the face's own
    /// numbers; Arc is the swing width in degrees at Lv 1 (360 = all round); Swings = hits per click; Special = none / stun / lifesteal.
    /// </summary>
    public class MeleeWeaponDef
    {
        public string Id, Name, Description, Special;
        public Rarity Rarity;
        public float Damage, Reach, Arc, Cooldown, Knockback;
        public int Swings, Weight;
        public Color Color;

        public static readonly Color[] RarityColors =
        {
            new Color(0.72f, 0.72f, 0.72f), new Color(0.36f, 0.84f, 0.36f), new Color(0.31f, 0.64f, 1f),
            new Color(0.71f, 0.36f, 1f), new Color(1f, 0.71f, 0.24f),
        };
        public Color RarityColor => RarityColors[(int)Rarity];
    }

    public class PassiveDef
    {
        public string Id, Name, Description;
        public StatType Stat;
        public float ValuePerLevel;
        public int MaxLevel, Weight;
    }

    public class RelicDef
    {
        public string Id, Name, Description;
        public StatType Stat;
        public float Value;
        public int Cost;
    }

    public class ShopDef
    {
        public ShopType Type;
        public int Weight, BaseCost, CostPerWave, MinWave;
        public string Description;
    }

    public class PatternDef
    {
        public string Id, SummonEnemy;
        public PatternType Type;
        public int Count, Bursts;
        public float Spread, Spin, BurstInterval, Cooldown, SpeedMult;
    }

    public class BossPhaseDef
    {
        public PatternDef Pattern;
        public float Duration;
    }

    public class EnemyDef
    {
        public int Index;
        public string Id, Name, SplitInto;
        public EnemyBehaviour Behaviour;
        public ShapeId Shape;
        public Color Color;
        public float Size, HP, Speed, ContactDamage, FireCooldown, BulletSpeed, BulletDamage, Range, PreferredRange, GoldChance;
        public int XP, Gold, Score, SplitCount;
        public PatternDef Pattern, CopyPattern;
        public List<BossPhaseDef> BossPhases = new List<BossPhaseDef>();
        public float CopyDamageMult, CopyContactMult, CopySpeedMult, CopyArmor;
        // Escalation: from player level MinLevel on, the enemy joins every wave's mix with LevelWeight (growing with level).
        public int MinLevel;
        public float LevelWeight;
        public string Model;        // prefab in Resources/Models (default "Enemy_<Id>", falling back to the Shape)
        public string Reward;       // weapon id granted (or levelled up) when you kill it (bosses)
        public bool IsBoss => Behaviour == EnemyBehaviour.Boss;
    }

    public class WaveDef
    {
        public int Wave, MaxAlive, EventCount;
        public float Duration, SpawnRateStart, SpawnRateEnd, EliteChance, HpMult, DamageMult, SpeedMult, EventEvery;
        public string Boss, EventEnemy, EventShape;
        public List<(string id, float weight)> Mix = new List<(string, float)>();
        public bool IsBossWave => !string.IsNullOrEmpty(Boss);
    }

    public class MetaDef
    {
        public string Id, Name, Description;
        public StatType Stat;
        public float ValuePerLevel, CostGrowth;
        public int MaxLevel, BaseCost;
        public int CostAt(int currentLevel) => Mathf.RoundToInt(BaseCost * Mathf.Pow(CostGrowth, currentLevel));
    }
}
