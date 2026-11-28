using System;
using System.Collections.Generic;
using DiceMania.Data;
using UnityEngine;

namespace DiceMania.Game
{
    /// <summary>Dev Mode settings: draft a run (hero, dice, faces, wave, boss, level, weapons) to playtest without playing up to it.</summary>
    [Serializable]
    public class DevSettings
    {
        public string Character = "";
        public int Dice = 1;            // 1 - 3
        public int FaceLevel = 1;       // level of every face on the dice
        public int Wave = 1;            // wave the run starts at
        public string Boss = "";        // "" = the wave's own boss; else this boss on every boss wave
        public int Level = 1;           // player level (enemy scaling); you get Level - 1 level-up picks at the start
        public string Weapon = "";      // extra starting weapon ("" = none)
        public int MomLevel;            // Call Mom (the Sandal Mom's reward) at this level, 0 = no
        public bool God;                // HP refills whenever it drops low
        public bool FreeRolls;          // rolls never run out
        public string[] Faces = new string[GameDirector.MaxAbilitySlots * 6]; // die d, slot s = d * 6 + s ("" = the hero's own)
    }

    public static class DevMode
    {
        const string Key = "DiceMania.DevSettings";
        static DevSettings s;

        public static DevSettings S
        {
            get
            {
                if (s != null) return s;
                try { s = JsonUtility.FromJson<DevSettings>(PlayerPrefs.GetString(Key, "")); } catch { s = null; }
                if (s == null) s = new DevSettings();
                if (s.Faces == null || s.Faces.Length != GameDirector.MaxAbilitySlots * 6) s.Faces = new string[GameDirector.MaxAbilitySlots * 6];
                return s;
            }
        }

        public static void Save() => PlayerPrefs.SetString(Key, JsonUtility.ToJson(S));

        public static void Reset()
        {
            s = new DevSettings();
            Save();
        }

        // ------------------------------------------------------------------ rows (label / value / cycle)

        public static readonly string[] RowNames =
            { "Hero", "Dice", "Face level", "Start wave", "Boss", "Player level", "Extra weapon", "Call Mom", "God mode", "Free rolls" };

        public static int RowCount => RowNames.Length;

        public static CharacterDef Character => CharacterOf(S);

        public static CharacterDef CharacterOf(DevSettings v) =>
            GameDatabase.Characters.Find(c => c.Id == v.Character) ?? (GameDatabase.Characters.Count > 0 ? GameDatabase.Characters[0] : null);

        static List<EnemyDef> Bosses => GameDatabase.Enemies.FindAll(e => e.IsBoss);
        static List<WeaponDef> Weapons => GameDatabase.Weapons.FindAll(w => !w.IsEvolution && w.Kind != WeaponKind.Mom);
        static WeaponDef MomWeapon => GameDatabase.Weapons.Find(w => w.Kind == WeaponKind.Mom);

        public static string RowValue(int row)
        {
            var v = S;
            switch (row)
            {
                case 0: return Character != null ? Character.Name : "-";
                case 1: return v.Dice + (v.Dice == 1 ? " die" : " dice");
                case 2: return "Lv " + v.FaceLevel;
                case 3: return "Wave " + v.Wave + (GameDatabase.WaveFor(v.Wave).IsBossWave ? " (boss)" : "");
                case 4: { var b = GameDatabase.Enemy(v.Boss); return b != null ? b.Name : "Wave's own"; }
                case 5: return "Lv " + v.Level + (v.Level > 1 ? $"  (+{v.Level - 1} picks)" : "");
                case 6: { var w = GameDatabase.Weapon(v.Weapon); return w != null ? w.Name : "None"; }
                case 7: return MomWeapon == null ? "-" : v.MomLevel > 0 ? "Lv " + v.MomLevel : "Off";
                case 8: return v.God ? "ON" : "Off";
                case 9: return v.FreeRolls ? "ON" : "Off";
            }
            return "";
        }

        /// <summary>Next (dir 1) or previous (dir -1) value of a row.</summary>
        public static void Cycle(int row, int dir)
        {
            var v = S;
            switch (row)
            {
                case 0:
                {
                    var list = GameDatabase.Characters;
                    int i = list.FindIndex(c => c.Id == v.Character);
                    v.Character = list.Count > 0 ? list[Wrap(Mathf.Max(0, i) + dir, list.Count)].Id : "";
                    break;
                }
                case 1: v.Dice = Wrap(v.Dice - 1 + dir, GameDirector.MaxAbilitySlots) + 1; break;
                case 2: v.FaceLevel = Wrap(v.FaceLevel - 1 + dir, 8) + 1; break;
                case 3: v.Wave = Wrap(v.Wave - 1 + dir, Mathf.Max(1, GameDatabase.Waves.Count + 5)) + 1; break;
                case 4: v.Boss = CycleId(Bosses.ConvertAll(b => b.Id), v.Boss, dir); break;
                case 5: v.Level = Wrap(v.Level - 1 + dir, 40) + 1; break;
                case 6: v.Weapon = CycleId(Weapons.ConvertAll(w => w.Id), v.Weapon, dir); break;
                case 7: { int max = MomWeapon != null ? MomWeapon.MaxLevel : 0; v.MomLevel = Wrap(v.MomLevel + dir, max + 1); break; }
                case 8: v.God = !v.God; break;
                case 9: v.FreeRolls = !v.FreeRolls; break;
            }
            Save();
        }

        /// <summary>Cycles through "" (none) and the ids.</summary>
        static string CycleId(List<string> ids, string cur, int dir)
        {
            int i = ids.IndexOf(cur); // -1 = none
            int n = ids.Count + 1;
            int next = Wrap(i + 1 + dir, n) - 1;
            return next < 0 ? "" : ids[next];
        }

        static int Wrap(int i, int n) => n <= 0 ? 0 : ((i % n) + n) % n;

        // ------------------------------------------------------------------ faces

        /// <summary>The face on die <paramref name="die"/>, slot <paramref name="slot"/>: the drafted one, else the hero's own.</summary>
        public static FaceDef FaceAt(int die, int slot) => FaceAt(S, die, slot);

        public static FaceDef FaceAt(DevSettings v, int die, int slot)
        {
            int i = die * 6 + slot;
            string id = v.Faces != null && i < v.Faces.Length ? v.Faces[i] : null;
            var f = string.IsNullOrEmpty(id) ? null : GameDatabase.Face(id);
            if (f != null) return f;
            var ch = CharacterOf(v);
            if (ch != null && ch.Dice.Count > 0)
            {
                var ids = ch.Dice[Mathf.Min(die, ch.Dice.Count - 1)];
                if (ids != null && ids.Length > 0) f = GameDatabase.Face(ids[slot % ids.Length]);
            }
            return f ?? (GameDatabase.Faces.Count > 0 ? GameDatabase.Faces[0] : null);
        }

        public static void CycleFace(int die, int slot, int dir)
        {
            var faces = GameDatabase.Faces;
            if (faces.Count == 0) return;
            var cur = FaceAt(die, slot);
            int i = Mathf.Max(0, faces.IndexOf(cur));
            S.Faces[die * 6 + slot] = faces[Wrap(i + dir, faces.Count)].Id;
            Save();
        }

        public static void ClearFaces()
        {
            for (int i = 0; i < S.Faces.Length; i++) S.Faces[i] = "";
            Save();
        }

        /// <summary>The drafted dice (v.Dice of them, faces at v.FaceLevel).</summary>
        public static List<Die> BuildDice(DevSettings v)
        {
            var list = new List<Die>();
            for (int d = 0; d < Mathf.Clamp(v.Dice, 1, GameDirector.MaxAbilitySlots); d++)
            {
                var die = new Die();
                for (int k = 0; k < 6; k++) die.Slots[k] = new FaceSlot { Face = FaceAt(v, d, k), Level = Mathf.Max(1, v.FaceLevel), Weight = 1 };
                list.Add(die);
            }
            return list;
        }
    }
}
