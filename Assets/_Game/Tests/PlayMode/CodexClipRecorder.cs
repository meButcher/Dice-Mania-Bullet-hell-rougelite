using System.Collections;
using System.Collections.Generic;
using System.IO;
using DiceMania.Data;
using DiceMania.Game;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiceMania.Tests
{
    /// <summary>
    /// Records the codex's animated clips: every hero walking and fighting, every enemy and boss attacking the hero, and
    /// every dice face, boss power, weapon and melee weapon in action. Each clip is 20 frames (10 fps) of 192x120 from a
    /// close camera, packed 5 x 4 into Resources/CodexClips/&lt;key&gt;.png (see CodexText.ClipKey). Not part of the normal
    /// test pass - run it on its own when the cast or abilities change:
    ///   -runTests -testPlatform PlayMode -testFilter DiceMania.Tests.CodexClipRecorder
    /// </summary>
    [Explicit, Category("Recorder")]
    public class CodexClipRecorder
    {
        public const int FrameW = 192, FrameH = 120, Cols = 5, Rows = 4, Frames = Cols * Rows;
        const float Fps = 10f;
        const string SaveKey = "dicemania_save_cliprecorder";
        static string OutDir => Path.Combine(Application.dataPath, "_Game/Resources/CodexClips");

        GameDirector d;
        Camera cam;
        RenderTexture rt;
        Texture2D frame, sheet;
        float2 aimAt;
        Vector2 move;
        int slotDown = -1;
        bool lmbDown, lmbHeld, lmbUp;

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator RecordAllClips()
        {
            float t0 = Time.realtimeSinceStartup;
            while ((GameDirector.Instance == null || GameDirector.Instance.State != GameState.MainMenu) && Time.realtimeSinceStartup - t0 < 30f)
                yield return null;
            d = GameDirector.Instance;
            MetaProgress.Key = SaveKey;
            PlayerPrefs.DeleteKey(SaveKey);
            MetaProgress.Load();
            MetaProgress.Data.SeenTutorial = true;
            Directory.CreateDirectory(OutDir);
            Setup();
            int made = 0;
            try
            {
                GameInput.Bot = Bot;
                foreach (var ch in GameDatabase.Characters) { yield return HeroClip(ch); made++; }
                yield return NewRun(GameDatabase.Characters[0]);
                foreach (var e in GameDatabase.Enemies) { yield return EnemyClip(e); made++; }
                foreach (var f in GameDatabase.Faces) { yield return FaceClip(f); made++; }
                foreach (var f in GameDatabase.BossPowers) { yield return BossPowerClip(f); made++; }
                foreach (var w in GameDatabase.Weapons) { yield return WeaponClip(w); made++; }
                foreach (var m in GameDatabase.MeleeWeapons) { yield return MeleeClip(m); made++; }
            }
            finally
            {
                GameInput.Bot = null;
                DiceMania.Presentation.InstancedRenderSystem.AfterDraw -= OnAfterDraw;
                d.DebugNoSpawns = false;
                if (d.State != GameState.MainMenu) d.QuitToMenu();
                Object.Destroy(cam.gameObject);
                rt.Release();
                Object.Destroy(rt);
            }
            Debug.Log($"[Codex] recorded {made} clips into {OutDir}");
            Assert.Greater(made, 40);
        }

        void Setup()
        {
            rt = new RenderTexture(FrameW * 2, FrameH * 2, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            frame = new Texture2D(FrameW * 2, FrameH * 2, TextureFormat.RGB24, false);
            sheet = new Texture2D(FrameW * Cols, FrameH * Rows, TextureFormat.RGB24, false);
            var go = new GameObject("CodexClipCamera");
            cam = go.AddComponent<Camera>();
            var main = d.Rig.Cam;
            cam.CopyFrom(main);
            cam.targetTexture = rt;
            cam.depth = main.depth - 1;
            cam.fieldOfView = 34f;
            cam.enabled = false;   // rendered by hand in OnAfterDraw
            DiceMania.Presentation.InstancedRenderSystem.AfterDraw += OnAfterDraw;
        }

        void Bot()
        {
            GameInput.Move = move;
            var sp = d.Rig.Cam.WorldToScreenPoint(new Vector3(aimAt.x, 0f, aimAt.y));
            GameInput.MousePos = new Vector2(sp.x, sp.y);
            GameInput.Roll = false; GameInput.Pause = false;
            GameInput.LmbDown = lmbDown; lmbDown = false;
            GameInput.LmbUp = lmbUp; lmbUp = false;
            GameInput.LmbHeld = lmbHeld;
            for (int i = 0; i < GameInput.Slots; i++) { GameInput.SlotDown[i] = i == slotDown; GameInput.SlotHeld[i] = i == slotDown; GameInput.SlotUp[i] = false; }
            slotDown = -1;
        }

        IEnumerator NewRun(CharacterDef ch)
        {
            if (d.State != GameState.MainMenu) { d.QuitToMenu(); yield return null; }
            d.StartRun(ch);
            d.DebugNoSpawns = true;
            yield return null;
            yield return null;
        }

        IEnumerator Clear()
        {
            d.Ecs.KillAllEnemies(false);
            move = Vector2.zero;
            lmbHeld = false;
            Time.timeScale = 1f;
            if (d.State == GameState.LevelUp) d.PickOffer(0);
            yield return new WaitForSeconds(0.6f);
            d.Ecs.KillAllEnemies(false);
            yield return null;
        }

        void Keep()
        {
            if (d.State == GameState.LevelUp) d.PickOffer(0);
            if (d.Ecs.Player == Unity.Entities.Entity.Null) return;
            var h = d.Ecs.PlayerHealth; h.Value = h.Max; d.Ecs.SetPlayerHealth(h);
        }

        float2 P => d.Ecs.PlayerPos;

        void Spawn(string id, float2 at, float hp = 25f, float speed = 0.6f)
        {
            var e = GameDatabase.Enemy(id);
            if (e != null) d.Ecs.SpawnEnemy(e, at, false, hp, 0f, speed);
        }

        /// <summary>A loose arc of zombies in front of the hero (+x) to show an ability on.</summary>
        void Crowd(int n = 6, float r = 5.5f, string id = "grunt")
        {
            for (int i = 0; i < n; i++)
            {
                float a = math.radians(-50f + 100f * i / math.max(1, n - 1));
                Spawn(id, P + new float2(math.cos(a), math.sin(a)) * (r + (i % 2) * 1.2f));
            }
            aimAt = P + new float2(r, 0f);
        }

        /// <summary>Records <see cref="Frames"/> frames looking at <paramref name="focus"/>; <paramref name="act"/> runs before each frame.</summary>
        IEnumerator Record(string key, System.Func<float2> focus, float dist, System.Action<int> act)
        {
            float next = Time.time;
            for (int f = 0; f < Frames; f++)
            {
                act?.Invoke(f);
                while (Time.time < next) { Keep(); yield return null; }
                next += 1f / Fps;
                float2 fc = focus();
                var target = new Vector3(fc.x, 0.6f, fc.y);
                cam.transform.rotation = d.Rig.Cam.transform.rotation;
                cam.transform.position = target - cam.transform.forward * dist;
                Keep();
                // Rendered right after the frame's instanced draws are submitted (WaitForEndOfFrame never comes in batch mode).
                captured = false;
                wantCapture = true;
                float wait = Time.realtimeSinceStartup;
                while (!captured && Time.realtimeSinceStartup - wait < 2f) yield return null;
                wantCapture = false;
                Downsample(f);
            }
            sheet.Apply(false);
            File.WriteAllBytes(Path.Combine(OutDir, key + ".png"), sheet.EncodeToPNG());
        }

        bool wantCapture, captured;

        void OnAfterDraw()
        {
            if (!wantCapture || cam == null) return;
            wantCapture = false;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            frame.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            RenderTexture.active = prev;
            captured = true;
        }

        /// <summary>2x2 box filter of the captured frame into its cell of the sheet (row 0 at the top).</summary>
        void Downsample(int f)
        {
            var src = frame.GetPixels32();
            int sw = FrameW * 2;
            var dst = new Color32[FrameW * FrameH];
            for (int y = 0; y < FrameH; y++)
                for (int x = 0; x < FrameW; x++)
                {
                    int i = (y * 2) * sw + x * 2;
                    Color32 a = src[i], b = src[i + 1], c = src[i + sw], e = src[i + sw + 1];
                    dst[y * FrameW + x] = new Color32((byte)((a.r + b.r + c.r + e.r) >> 2), (byte)((a.g + b.g + c.g + e.g) >> 2),
                        (byte)((a.b + b.b + c.b + e.b) >> 2), 255);
                }
            int col = f % Cols, row = f / Cols;
            sheet.SetPixels32(col * FrameW, (Rows - 1 - row) * FrameH, FrameW, FrameH, dst);
        }

        // ------------------------------------------------------------------ clips

        IEnumerator HeroClip(CharacterDef ch)
        {
            yield return NewRun(ch);
            Crowd(5, 7f);
            yield return new WaitForSeconds(0.3f);
            float2 c0 = P;
            string face = ch.Dice.Count > 0 ? ch.Dice[0][5] : null;
            yield return Record("hero_" + ch.Id, () => P, 4.8f, f =>
            {
                float a = f * 0.3f;
                move = new Vector2(Mathf.Cos(a), Mathf.Sin(a));      // walk a loop, firing
                aimAt = c0 + new float2(6f, 0f);
                if (f == 9 && face != null) d.DebugActivateFace(face, 3);
            });
            yield return Clear();
        }

        IEnumerator EnemyClip(EnemyDef e)
        {
            yield return Clear();
            float range = e.IsBoss ? 9f : e.Pattern != null && e.Pattern.Type != PatternType.None ? Mathf.Clamp(e.PreferredRange, 5f, 8f) : 4.5f;
            float2 at = P + new float2(range, 0f);
            d.Ecs.SpawnEnemy(e, at, false, 40f, 0f, 1f);
            aimAt = at;
            float2 p0 = P;
            yield return new WaitForSeconds(e.IsBoss ? 0.8f : 0.4f);
            yield return Record("enemy_" + e.Id, () => p0 + new float2(range * 0.5f, 0f), e.IsBoss ? 8.5f : 5.5f, f =>
            {
                move = new Vector2(0f, Mathf.Sin(f * 0.35f) * 0.6f);   // the hero sidesteps
                aimAt = at;
            });
        }

        IEnumerator FaceClip(FaceDef f)
        {
            yield return Clear();
            Crowd();
            yield return new WaitForSeconds(0.25f);
            float2 p0 = P;
            if (f.Id == "copy")
            {
                // Morph: hold on the nearest enemy, release to dash into it and become it.
                d.DebugSetAbility("copy", 3, 0);
                yield return Record("face_copy", () => p0 + new float2(2.5f, 0f), 6f, k =>
                {
                    if (k == 2) { lmbDown = true; lmbHeld = true; }
                    if (k == 7) { lmbHeld = false; lmbUp = true; }
                });
                yield return NewRun(GameDatabase.Characters[0]);   // back to the hero's own form
                yield break;
            }
            yield return Record("face_" + f.Id, () => p0 + new float2(2.5f, 0f), 6.5f, k =>
            {
                if (k == 1 || k == 11) d.DebugActivateFace(f.Id, 3);
            });
        }

        IEnumerator BossPowerClip(FaceDef f)
        {
            yield return Clear();
            Crowd();
            d.DebugSetBossPower(f.Boss, 0);
            yield return new WaitForSeconds(0.25f);
            float2 p0 = P;
            int slot = GameDirector.BossAbilitySlot(0);
            yield return Record("boss_" + f.Id, () => p0 + new float2(2.5f, 0f), 7f, k =>
            {
                if (k == 1 || k == 11) { var a = d.Abilities[slot]; if (a != null) a.CooldownLeft = 0f; slotDown = slot; }
            });
        }

        IEnumerator WeaponClip(WeaponDef w)
        {
            yield return Clear();
            d.Run.Weapons.Clear();
            d.Run.Weapons.Add(new OwnedWeapon { Def = w, Level = Mathf.Min(3, w.MaxLevel) });
            d.Ecs.SetWeapons(d.Run);
            Crowd(7, 6f);
            yield return new WaitForSeconds(0.2f);
            float2 p0 = P;
            yield return Record("weapon_" + w.Id, () => p0 + new float2(2f, 0f), 6.5f, null);
            d.Run.Weapons.Clear();
            d.Run.Weapons.Add(new OwnedWeapon { Def = GameDatabase.Weapon(d.Run.Character.StartWeapon), Level = 1 });
            d.Ecs.SetWeapons(d.Run);
        }

        IEnumerator MeleeClip(MeleeWeaponDef m)
        {
            yield return Clear();
            d.DebugSetMelee(m.Id);
            d.DebugSetAbility("melee", 3, 0);
            Crowd(5, 3.2f);
            yield return new WaitForSeconds(0.2f);
            float2 p0 = P;
            yield return Record("melee_" + m.Id, () => p0 + new float2(1.5f, 0f), 4.5f, k =>
            {
                if (k % 6 == 1) { var a = d.Abilities[0]; if (a != null) a.CooldownLeft = 0f; slotDown = 0; }
            });
        }
    }
}
