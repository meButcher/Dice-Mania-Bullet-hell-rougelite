using System.Collections.Generic;
using DiceMania.Data;
using DiceMania.ECS;
using DiceMania.Presentation;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DiceMania.Game
{
    /// <summary>
    /// Drives the authored UI prefab (Resources/UI/GameCanvas, a Canvas scaled to the screen with one panel per screen).
    /// No UI is built here: it instantiates the prefab, hooks its buttons up to the GameDirector and, every frame,
    /// writes texts, colours, fill amounts and on/off states through <see cref="UiRefs"/>.
    /// Layout, fonts and colours live in the prefab - edit it there.
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        enum MenuPage { Home, Characters, Upgrades, Unlocks, HowTo, Dev, Heroes, Bestiary, Abilities }

        GameDirector D => GameDirector.Instance;
        UiRefs ui;
        Canvas canvas;
        MenuPage page = MenuPage.Home;
        float hpGhost = 1f, lastHpFrac = 1f, lastHpDrop;
        RectTransform topLeft, dieRt;
        Vector2 topLeftPos, diePos;
        Vector2[] slotPos;
        bool hasBar, hasBossBar;
        float hintY0 = -1f, tutHintY0 = -1f;
        readonly Dictionary<Graphic, Color> baseColors = new Dictionary<Graphic, Color>();
        // Codex pages (0 heroes, 1 enemies & bosses, 2 abilities): their lists, the picked row and what is shown.
        readonly List<CodexEntry>[] codex = new List<CodexEntry>[3];
        readonly int[] codexVersion = { -1, -1, -1 }, codexPick = { -1, -1, -1 }, codexShown = { -2, -2, -2 };
        readonly Dictionary<string, Sprite> portraits = new Dictionary<string, Sprite>();

        const string HowTo =
            "<b>Move</b>  WASD / arrows (touch: left thumb).  Your weapons fire automatically at nearby enemies.\n" +
            "<b>Roll</b>  SPACE (or click / tap the die) rolls. Each wave gives you a stack of rolls (they slowly recharge).\n" +
            "<b>Use</b>  The rolled face is your ability until you roll again - press Q (or 1), CLICK / TAP or tap its button\n" +
            "  (bottom centre), then wait for its cooldown ring. 1 Bullet (missiles, hold to keep firing), 2 Duplicate (drop a decoy that pulls enemies\n" +
            "  and slashes them), 3 Melee (slash, hold to keep swinging), 4 Heal (ring), 5 Devour (dome that eats enemies AND\n" +
            "  bullets, costs HP), 6 Refresh (refill rolls) - or Morph: HOLD on an enemy (slow motion), RELEASE to dash into it,\n" +
            "  eat it and BECOME it for a while. Enemies of that type stop shooting at you.\n" +
            "<b>Shadow Clones</b>  A passive (level-up cards or the Forge): clones that follow you and shoot, up to 5. At max level they\n" +
            "  can take the form of any enemy you have killed 100 of.\n" +
            "<b>Double / Triple Dice</b>  Level-up cards (from level 6) and the Forge add a 2nd and 3rd die: each die keeps its own\n" +
            "  ability - Q / E / R or 1 / 2 / 3, or tap its button. A click on the battlefield uses the ringed one.\n" +
            "<b>Combos</b>  Same face on two dice = DOUBLES (x1.75), three = JACKPOT. Two pip-1s = SNAKE EYES. 2-3-4 in a row = STRAIGHT.\n" +
            "<b>Level up</b>  Collect gems, pick 1 of 3 cards. From level 5 the enemies grow with your level and stronger types join.\n" +
            "<b>Dice Forge</b>  Between waves: upgrade faces, buy and place new faces, load slots, buy relics, clones or a new die.\n" +
            "<b>Bosses</b>  Waves 5, 10 and 15. Beat The House on wave 15 to win, then keep going in Endless.\n\n" +
            "<i>Designers: every number lives in DiceMania_Data.xlsx (Dice Mania > Data > Open Spreadsheet).</i>";

        // ================================================================== setup

        void Awake()
        {
            var prefab = Resources.Load<GameObject>("UI/GameCanvas");
            if (prefab == null)
            {
                Debug.LogError("[DiceMania] The UI prefab Resources/UI/GameCanvas is missing - run Dice Mania > Setup > Create UI Prefab.");
                enabled = false;
                return;
            }
            var go = Instantiate(prefab, transform);
            go.name = "GameCanvas";
            ui = go.GetComponent<UiRefs>();
            canvas = go.GetComponent<Canvas>();
            // One EventSystem only (a scene may bring its own).
            var systems = FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None);
            if (systems.Length > 1)
                foreach (var es in systems)
                    if (es.transform.IsChildOf(go.transform)) { Destroy(es.gameObject); break; }
            topLeft = ui.Cross[0].rectTransform.parent as RectTransform;
            topLeftPos = topLeft.anchoredPosition;
            dieRt = ui.DieImage.rectTransform;
            diePos = dieRt.anchoredPosition;
            hasBar = ui.AbilityBar != null && ui.AbilitySlots != null && ui.AbilitySlots.Length > 0;
            hasBossBar = ui.BossPowerBar != null && ui.BossSlots != null && ui.BossSlots.Length > 0;
            if (ui.AbilityBarHint != null) hintY0 = ui.AbilityBarHint.rectTransform.anchoredPosition.y;
            if (ui.TutorialHint != null) tutHintY0 = ui.TutorialHint.rectTransform.anchoredPosition.y;
            if (hasBar)
            {
                slotPos = new Vector2[ui.AbilitySlots.Length];
                for (int i = 0; i < slotPos.Length; i++) slotPos[i] = ui.AbilitySlots[i].Root.anchoredPosition;
                GameDirector.AbilityButtonHitTest = HitAbilityButton;
            }
            else Debug.LogWarning("[DiceMania] The UI prefab has no ability bar - run Dice Mania > Setup > Add Missing UI to Prefab.");
            GameDirector.UiButtonHitTest = HitUiButton;
            Wire();
        }

        void OnDestroy()
        {
            if (GameDirector.AbilityButtonHitTest == (System.Func<Vector2, int>)HitAbilityButton) GameDirector.AbilityButtonHitTest = null;
            if (GameDirector.UiButtonHitTest == (System.Func<Vector2, bool>)HitUiButton) GameDirector.UiButtonHitTest = null;
        }

        /// <summary>Which ability button (round, in the bottom-centre bar) is under a screen point, or -1.</summary>
        int HitAbilityButton(Vector2 screen)
        {
            if (!hasBar || ui.Hud == null || !ui.Hud.activeInHierarchy) return -1;
            for (int i = 0; i < ui.AbilitySlots.Length; i++)
                if (OverSlot(ui.AbilitySlots[i], screen)) return i;
            if (hasBossBar)
                for (int i = 0; i < ui.BossSlots.Length; i++)
                    if (OverSlot(ui.BossSlots[i], screen)) return GameDirector.BossAbilitySlot(i);
            return -1;
        }

        static bool OverSlot(AbilitySlotUi sl, Vector2 screen)
        {
            if (sl.Root == null || !sl.Root.gameObject.activeInHierarchy || sl.Background == null) return false;
            var rt = sl.Background.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, null, out var local)) return false;
            var r = rt.rect;
            return (local - r.center).magnitude <= Mathf.Min(r.width, r.height) * 0.5f;
        }

        /// <summary>Is a screen point over a clickable in-run button other than the ability bar (the tutorial's Skip)?</summary>
        bool HitUiButton(Vector2 screen)
        {
            var t = ui.Tutorial;
            if (t == null || t.Root == null || !t.Root.activeInHierarchy || t.Skip == null || t.Skip.Button == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)t.Skip.Button.transform, screen, null);
        }

        void Wire()
        {
            On(ui.Play, () => { var ch = D.SelectedCharacter(); if (ch != null) D.StartRun(ch); });
            On(ui.Characters, () => page = MenuPage.Characters);
            On(ui.Upgrades, () => page = MenuPage.Upgrades);
            On(ui.Unlocks, () => page = MenuPage.Unlocks);
            On(ui.HowTo, () => page = MenuPage.HowTo);
            On(ui.Sound, ToggleSound);
            On(ui.Shake, ToggleShake);
            foreach (var b in ui.BackButtons)
                On(b, () =>
                {
                    page = MenuPage.Home;
                });
            On(ui.ResetSave, () => { if (ShiftHeld()) MetaProgress.ResetAll(); });
            On(ui.DevModeButton, () => page = MenuPage.Dev);
            On(ui.HeroesButton, () => page = MenuPage.Heroes);
            On(ui.BestiaryButton, () => page = MenuPage.Bestiary);
            On(ui.AbilitiesButton, () => page = MenuPage.Abilities);
            On(ui.TutorialButton, () => D.StartTutorialRun());
            var pages = new[] { ui.CodexHeroes, ui.CodexBestiary, ui.CodexAbilities };
            for (int k = 0; k < pages.Length; k++)
            {
                var cp = pages[k];
                if (cp == null || cp.Entries == null) continue;
                for (int i = 0; i < cp.Entries.Length; i++) { int kk = k, ii = i; On(cp.Entries[i].Button, () => codexPick[kk] = ii); }
            }
            On(ui.CodexHeroes?.Action, () =>
            {
                var l = codex[0];
                int i = codexPick[0];
                if (l != null && i >= 0 && i < l.Count && l[i].Def is CharacterDef c) ClickCharacter(GameDatabase.Characters.IndexOf(c));
            });
            if (ui.Tutorial != null) On(ui.Tutorial.Skip, () => D.SkipTutorial());
            if (ui.DevRows != null)
                for (int i = 0; i < ui.DevRows.Length; i++) { int k = i; On(ui.DevRows[i].Action, () => DevMode.Cycle(k, ShiftHeld() ? -1 : 1)); }
            if (ui.DevFaces != null)
                for (int i = 0; i < ui.DevFaces.Length; i++) { int k = i; On(ui.DevFaces[i], () => DevMode.CycleFace(k / 6, k % 6, ShiftHeld() ? -1 : 1)); }
            On(ui.DevStart, () => D.StartDevRun());
            On(ui.DevReset, DevMode.Reset);
            On(ui.DevClearFaces, DevMode.ClearFaces);
            for (int i = 0; i < ui.CharacterCards.Length; i++) { int k = i; On(ui.CharacterCards[i].Action, () => ClickCharacter(k)); }
            for (int i = 0; i < ui.MetaRows.Length; i++)
            {
                int k = i;
                On(ui.MetaRows[i].Action, () => { if (k < GameDatabase.Meta.Count && MetaProgress.TryBuyMeta(GameDatabase.Meta[k])) D.Audio.Play(SfxPlayer.Id.Buy); });
            }
            for (int i = 0; i < ui.FaceRows.Length; i++)
            {
                int k = i;
                On(ui.FaceRows[i].Action, () => { if (k < GameDatabase.Faces.Count && MetaProgress.TryUnlockFace(GameDatabase.Faces[k])) D.Audio.Play(SfxPlayer.Id.Buy); });
            }
            for (int i = 0; i < ui.OfferCards.Length; i++) { int k = i; On(ui.OfferCards[i].Action, () => D.PickOffer(k)); }
            On(ui.LevelUpReroll, () => D.RerollLevelUp());
            for (int i = 0; i < ui.ShopRows.Length; i++)
            {
                int k = i;
                On(ui.ShopRows[i].Buy, () => { if (k < D.ShopOffers.Count) D.BuyShopOffer(D.ShopOffers[k]); });
                On(ui.ShopRows[i].Lock, () => { if (k < D.ShopOffers.Count) D.ToggleLock(D.ShopOffers[k]); });
            }
            On(ui.ShopReroll, () => D.RerollShop());
            On(ui.ForgeCancel, () => D.CancelPlacing());
            On(ui.ForgeContinue, () => D.LeaveForge());
            for (int d = 0; d < ui.DieRows.Length; d++)
                for (int s = 0; s < ui.DieRows[d].Slots.Length; s++)
                {
                    int dd = d, ss = s;
                    ui.DieRows[d].Slots[s].Button.onClick.AddListener(() => { if (dd < D.Run.Dice.Count) D.ClickDieSlot(dd, ss); });
                }
            On(ui.Resume, () => D.Resume());
            On(ui.PauseSound, ToggleSound);
            On(ui.PauseMusic, ToggleMusic);
            On(ui.PauseShake, ToggleShake);
            On(ui.PauseRumble, ToggleRumble);
            On(ui.QuitToMenu, () => D.QuitToMenu());
            On(ui.EndContinue, () => D.ContinueEndless());
            On(ui.EndRestart, () => { if (D.DevRun) D.StartDevRun(); else D.StartRun(D.Run != null ? D.Run.Character : D.SelectedCharacter()); });
            On(ui.EndExit, () => D.QuitToMenu());
        }

        static void On(ButtonUi b, UnityEngine.Events.UnityAction a)
        {
            if (b != null && b.Button != null) b.Button.onClick.AddListener(a);
        }

        static bool ShiftHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
#else
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
        }

        void ClickCharacter(int i)
        {
            if (i >= GameDatabase.Characters.Count) return;
            var c = GameDatabase.Characters[i];
            if (MetaProgress.IsCharacterUnlocked(c)) { MetaProgress.Data.SelectedCharacter = c.Id; MetaProgress.Save(); }
            else if (MetaProgress.TryUnlockCharacter(c)) D.Audio.Play(SfxPlayer.Id.Buy);
        }

        void ToggleMusic() { MetaProgress.Data.MusicOn = !MetaProgress.Data.MusicOn; D.Music.SetEnabled(MetaProgress.Data.MusicOn); MetaProgress.Save(); }
        void ToggleSound() { MetaProgress.Data.SfxOn = !MetaProgress.Data.SfxOn; D.Audio.Enabled = MetaProgress.Data.SfxOn; MetaProgress.Save(); }
        void ToggleShake() { MetaProgress.Data.ShakeOn = !MetaProgress.Data.ShakeOn; D.ApplyFeelSettings(); MetaProgress.Save(); }
        void ToggleRumble() { MetaProgress.Data.RumbleOn = !MetaProgress.Data.RumbleOn; D.ApplyFeelSettings(); MetaProgress.Save(); }

        // ================================================================== small helpers

        static void Show(GameObject go, bool on) { if (go != null && go.activeSelf != on) go.SetActive(on); }
        static void Show(Component c, bool on) { if (c != null) Show(c.gameObject, on); }
        static void Set(Text t, string s) { if (t != null && t.text != s) t.text = s; }

        static void Set(Text t, string s, Color c)
        {
            if (t == null) return;
            if (t.text != s) t.text = s;
            t.color = c;
        }

        /// <summary>The colour authored in the prefab (so tints made in the editor are kept as the base).</summary>
        Color Base(Graphic g)
        {
            if (!baseColors.TryGetValue(g, out var c)) baseColors[g] = c = g.color;
            return c;
        }

        static void SetX(RectTransform rt, float x) { var p = rt.anchoredPosition; if (Mathf.Abs(p.x - x) > 0.01f) rt.anchoredPosition = new Vector2(x, p.y); }
        static void SetY(RectTransform rt, float y) { var p = rt.anchoredPosition; if (Mathf.Abs(p.y - y) > 0.01f) rt.anchoredPosition = new Vector2(p.x, y); }
        static Color A(Color c, float a) => new Color(c.r, c.g, c.b, a);

        float S => canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : Screen.height / 720f;

        CanvasScaler scaler;
        int fitW, fitH;

        /// <summary>
        /// The layout is drawn for 1280x720. On 16:9 or wider screens the canvas keeps 720 units of height (wider screens get
        /// more room at the sides); on narrower ones (16:10, 4:3, portrait) it keeps 1280 units of width instead, so nothing
        /// runs off the right edge and the extra room goes top and bottom.
        /// </summary>
        void FitCanvas()
        {
            GameDirector.UiScale = S;
            if (Screen.width == fitW && Screen.height == fitH) return;
            fitW = Screen.width; fitH = Screen.height;
            if (scaler == null && canvas != null) scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.matchWidthOrHeight = (float)fitW / Mathf.Max(1, fitH) < 16f / 9f - 0.01f ? 0f : 1f;
            Canvas.ForceUpdateCanvases();
            GameDirector.UiScale = S;
        }

        /// <summary>Canvas height in reference units (720 on 16:9; more on narrower screens).</summary>
        float CanvasH => canvas != null ? ((RectTransform)canvas.transform).rect.height : 720f;

        // ================================================================== per frame

        void LateUpdate()
        {
            if (ui == null || D == null) return;
            FitCanvas();
            var st = D.State;
            bool runStates = st == GameState.Playing || st == GameState.WaveClear || st == GameState.Dying || st == GameState.LevelUp
                             || st == GameState.Paused || st == GameState.GameOver || st == GameState.Victory;
            bool hud = runStates && D.Run != null && D.Ecs != null && D.Ecs.Player != Unity.Entities.Entity.Null;
            Show(ui.Menu, st == GameState.MainMenu);
            Show(ui.Hud, hud);
            Show(ui.LevelUp, st == GameState.LevelUp);
            Show(ui.Forge, st == GameState.Forge);
            Show(ui.Pause, st == GameState.Paused);
            Show(ui.End, st == GameState.GameOver || st == GameState.Victory);

            UpdateScreenFx(runStates);
            UpdateFloaters();
            float ba = D.BannerTime > 0f && st != GameState.MainMenu ? Mathf.Clamp01(D.BannerTime * 2f) : 0f;
            Show(ui.Banner, ba > 0f);
            if (ba > 0f) Set(ui.Banner, D.Banner, A(D.BannerColor, ba));

            UpdateTutorial();
            if (st == GameState.MainMenu) UpdateMenu();
            if (hud) UpdateHud();
            if (st == GameState.LevelUp) UpdateLevelUp();
            if (st == GameState.Forge) UpdateForge();
            if (st == GameState.Paused) UpdatePause();
            if (st == GameState.GameOver || st == GameState.Victory) UpdateEnd(st == GameState.Victory);
        }

        void UpdateScreenFx(bool inRun)
        {
            float hurt = D.HurtFlash;
            if (inRun && D.Run != null && D.Ecs != null && D.Ecs.Player != Unity.Entities.Entity.Null)
            {
                var hp = D.Ecs.PlayerHealth;
                float frac = hp.Value / Mathf.Max(1f, hp.Max);
                if (frac < 0.3f) hurt = Mathf.Max(hurt, (0.3f - frac) / 0.3f * (0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f)));
            }
            ui.Vignette.color = A(Base(ui.Vignette), Mathf.Clamp01(hurt) * 0.55f);
            ui.Flash.color = A(Base(ui.Flash), Mathf.Clamp01(D.ScreenFlash) * 0.8f);
            ui.BurstLines.color = A(Base(ui.BurstLines), Mathf.Clamp01(D.BurstLines) * 0.75f);
            if (D.BurstLines > 0.01f) ui.BurstLines.rectTransform.localRotation = Quaternion.Euler(0, 0, (Time.frameCount * 37) % 360);
        }

        void UpdateFloaters()
        {
            var cam = D.Rig != null ? D.Rig.Cam : null;
            int used = 0;
            if (cam != null && D.State != GameState.MainMenu && D.State != GameState.Forge)
            {
                int start = Mathf.Max(0, D.Floaters.Count - ui.Floaters.Length);
                for (int i = start; i < D.Floaters.Count && used < ui.Floaters.Length; i++)
                {
                    var f = D.Floaters[i];
                    var sp = cam.WorldToScreenPoint(f.World);
                    if (sp.z < 0) continue;
                    var t = ui.Floaters[used++];
                    Show(t, true);
                    float life = f.Life > 0f ? f.Life : 0.8f;
                    var c = f.Color;
                    c.a = 1f;
                    t.fontSize = Mathf.RoundToInt(15 * f.Size);
                    Set(t, f.Text, c);
                    // Fade on the CanvasRenderer: changing the colour would re-mesh the text every frame.
                    t.canvasRenderer.SetAlpha(1f - Mathf.Clamp01((f.Age - life * 0.6f) / (life * 0.4f)));
                    float pop = 1f + f.Pop * Mathf.Max(0f, 1f - f.Age / 0.12f);
                    t.rectTransform.position = new Vector3(sp.x, sp.y, 0f);
                    t.rectTransform.localScale = new Vector3(pop, pop, 1f);
                }
            }
            for (int i = used; i < ui.Floaters.Length; i++) Show(ui.Floaters[i], false);
        }

        // ================================================================== HUD

        void UpdateHud()
        {
            var run = D.Run;
            var hp = D.Ecs.PlayerHealth;

            // Top left: the white "+" and HP bar; a red ghost drains behind it when hit; the block jolts on hits.
            float hpFrac = Mathf.Clamp01(hp.Value / Mathf.Max(1f, hp.Max));
            if (hpFrac < lastHpFrac - 0.0005f) lastHpDrop = Time.unscaledTime;
            if (hpFrac >= hpGhost) hpGhost = hpFrac;
            else if (Time.unscaledTime - lastHpDrop > 0.35f) hpGhost = Mathf.MoveTowards(hpGhost, hpFrac, Time.unscaledDeltaTime * 0.7f);
            lastHpFrac = hpFrac;
            float jolt = D.HurtFlash * 5f;
            topLeft.anchoredPosition = topLeftPos + (jolt > 0.05f ? new Vector2(Random.Range(-jolt, jolt), Random.Range(-jolt, jolt)) : Vector2.zero);
            foreach (var c in ui.Cross) c.color = Color.Lerp(Base(c), new Color(1f, 0.35f, 0.35f), D.HurtFlash);
            ui.HpGhost.fillAmount = hpGhost;
            ui.HpFill.fillAmount = hpFrac;
            ui.HpFill.color = hpFrac < 0.3f ? Color.Lerp(Base(ui.HpFill), new Color(1f, 0.45f, 0.45f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f)) : Base(ui.HpFill);
            Set(ui.HpText, $"{Mathf.CeilToInt(hp.Value)}/{Mathf.CeilToInt(hp.Max)}");
            ui.XpFill.fillAmount = Mathf.Clamp01(run.Xp / Mathf.Max(1f, run.XpToNext));
            Set(ui.LevelText, "LV " + run.Level);
            for (int i = 0; i < ui.WeaponIcons.Length; i++)
            {
                bool on = i < run.Weapons.Count;
                Show(ui.WeaponIcons[i], on);
                if (!on) continue;
                var w = run.Weapons[i];
                ui.WeaponIcons[i].color = w.Def.Color * 0.85f;
                Set(ui.WeaponLevels[i], w.Def.IsEvolution ? "*" : w.Level.ToString());
            }
            for (int i = 0; i < ui.PassiveIcons.Length; i++)
            {
                bool on = i < run.Passives.Count;
                Show(ui.PassiveIcons[i], on);
                if (on) Set(ui.PassiveLevels[i], run.Passives[i].Level.ToString());
            }
            Set(ui.RelicsText, run.Relics.Count > 0 ? "Relics: " + run.Relics.Count : "");

            // Top centre.
            Set(ui.WaveText, "Wave: " + run.Wave.ToString("00") + (run.Wave > D.FinalWave ? "  (endless)" : ""));
            Show(ui.BossName, D.BossAlive);
            Show(ui.BossBar, D.BossAlive);
            Show(ui.TimerText, !D.BossAlive);
            if (D.BossAlive) { Set(ui.BossName, D.BossName); ui.BossFill.fillAmount = D.BossHpFrac; }
            else Set(ui.TimerText, D.State == GameState.WaveClear ? "Break" : Mathf.CeilToInt(Mathf.Max(0, D.WaveTimeLeft)) + "s");

            // Top right.
            Set(ui.ScoreText, "Score: " + run.Score);
            Set(ui.GoldText, "Gold: " + run.Gold);
            Set(ui.KillsText, "Kills: " + run.Kills);

            // Bottom left: rolls (pop when you roll) and the recharge arc along the glass rim.
            float pop = 1f + 0.35f * D.RollPunch;
            ui.RollsPop.localScale = new Vector3(pop, pop, 1f);
            Set(ui.RollsText, run.RollsLeft.ToString(), run.RollsLeft > 0 ? Base(ui.RollsText) : new Color(1, 0.45f, 0.45f));
            float recharge = GameDatabase.Cfg("RollRechargeSeconds", 25);
            ui.RechargeRing.fillAmount = recharge > 0 && run.RollsLeft < run.RollsPerWave ? 0.25f * Mathf.Clamp01(run.RollRechargeTimer / recharge) : 0f;

            UpdateDieCorner(run);
            if (hasBar) UpdateAbilityBar(run);
            if (hasBossBar) UpdateBossBar(run);
            UpdateStatus();

            Show(ui.TutorialHint, D.State == GameState.Playing && run.Wave == 1 && D.WaveElapsed < 14f && !MetaProgress.Data.SeenTutorial && !D.TutorialActive);
            UpdateMorphHint();
            UpdateJoystick();
        }

        void UpdateDieCorner(RunState run)
        {
            var die0 = run.Dice.Count > 0 ? run.Dice[0] : null;
            var a = D.Ability;
            bool rolling = D.RollAnimTime > 0f;
            int shownSlot = D.LastRoll != null && D.LastRoll.Rolls.Count > 0 ? D.LastRoll.Rolls[0].SlotIndex : -1;
            for (int s = 0; s < ui.FaceRings.Length; s++)
            {
                bool on = die0 != null;
                Show(ui.FaceRings[s].transform.parent.gameObject, on);
                if (!on) continue;
                var col = die0.Slots[s].Face.Color;
                bool hot = !rolling && s == shownSlot;
                float k = hot ? 36f / 28f * (1f + 0.3f * D.RollPunch) : 1f;
                ui.FaceRings[s].transform.parent.localScale = new Vector3(k, k, 1f);
                ui.FaceRings[s].color = A(col, hot ? 1f : 0.85f);
                Show(ui.FaceDiscs[s], hot);
                Show(ui.FaceNumbers[s], hot);
                if (hot) ui.FaceDiscs[s].color = A(col, 0.95f);
            }

            float shake = a != null && a.DenyPulse > 0f ? Mathf.Sin(Time.unscaledTime * 70f) * 5f * a.DenyPulse : 0f;
            var dv = D.DiceCubes;
            bool dice = dv != null && dv.Count > 0 && dv.Texture != null;
            Show(ui.DieImage, dice);
            if (dice)
            {
                ui.DieImage.texture = dv.Texture;
                ui.DieImage.uvRect = dv.DieUv(0);
                ui.DieImage.color = a != null && !a.Ready ? new Color(0.5f, 0.5f, 0.56f, 1f) : Color.white; // dimmed while recharging
                dieRt.anchoredPosition = diePos + new Vector2(shake, 0f);
            }
            for (int i = 0; i < ui.ExtraDice.Length; i++)
            {
                bool on = dice && i + 1 < dv.Count;
                Show(ui.ExtraDice[i], on);
                if (on) { ui.ExtraDice[i].texture = dv.Texture; ui.ExtraDice[i].uvRect = dv.DieUv(i + 1); }
            }

            bool combo = D.LastRoll != null && D.RollShowTime > 0f && !string.IsNullOrEmpty(D.LastRoll.ComboText);
            Show(ui.ComboText, combo);
            if (combo) Set(ui.ComboText, D.LastRoll.ComboText);
            if (hasBar)
            {
                // The abilities live in the bottom-centre bar; the die corner is the roll button.
                Show(ui.CooldownFill, false);
                Show(ui.CooldownText, false);
                Show(ui.AbilityName, false);
                Show(ui.AbilityHint, false);
                Show(ui.RollPrompt, false);
                if (dice) ui.DieImage.color = run.RollsLeft > 0 || rolling ? Color.white : new Color(0.5f, 0.5f, 0.56f, 1f);
                return;
            }

            // (Prefabs without the ability bar) the cooldown ring fills back up clockwise in the face colour.
            Show(ui.CooldownFill, a != null);
            Show(ui.CooldownText, a != null && !a.Ready);
            Show(ui.AbilityName, a != null);
            Show(ui.AbilityHint, a != null);
            Show(ui.RollPrompt, a == null);
            if (a != null)
            {
                var fc = a.Face.Color;
                ui.CooldownFill.fillAmount = 1f - a.CooldownFrac;
                ui.CooldownFill.color = A(fc, a.Ready ? 0.95f : 0.75f);
                float p = 1f + a.ReadyPulse * 0.08f;
                ui.CooldownFill.rectTransform.localScale = new Vector3(p, p, 1f);
                if (!a.Ready) Set(ui.CooldownText, a.CooldownLeft < 10f ? a.CooldownLeft.ToString("0.0") : Mathf.CeilToInt(a.CooldownLeft).ToString());
                string uses = a.UsesLeft > 0 ? $"   x{a.UsesLeft}" : "";
                Set(ui.AbilityName, a.Face.Name.ToUpper() + (a.Level > 1 ? $"  Lv{a.Level}" : "") + uses, fc);
                Set(ui.AbilityHint, a.Face.Id == "copy" ? "hold on an enemy, release to morph"
                    : !a.Ready ? "recharging..." : a.Face.Auto ? "click / tap  (hold to keep using)" : "click / tap to use");
            }
            else Set(ui.RollPrompt, rolling ? "rolling..." : run.RollsLeft > 0 ? "ROLL!  [SPACE] or click the die" : "no rolls left");
        }

        /// <summary>
        /// Bottom centre: one button per die with the ability it rolled. Tap / click a button (or press Q / E / R, 1 / 2 / 3)
        /// to use it; a click on the battlefield uses the ringed (selected) one.
        /// </summary>
        void UpdateAbilityBar(RunState run)
        {
            int n = Mathf.Clamp(run.Dice.Count, 1, Mathf.Min(ui.AbilitySlots.Length, GameDirector.MaxAbilitySlots));
            float spacing = slotPos.Length > 1 ? slotPos[1].x - slotPos[0].x : 112f;
            float mid = slotPos.Length >= 3 ? (slotPos[0].x + slotPos[2].x) * 0.5f : slotPos[0].x;
            bool rolling = D.RollAnimTime > 0f;
            bool any = false;
            for (int i = 0; i < ui.AbilitySlots.Length; i++)
            {
                var sl = ui.AbilitySlots[i];
                bool on = i < n;
                Show(sl.Root, on);
                if (!on) continue;
                var a = i < GameDirector.MaxAbilitySlots ? D.Abilities[i] : null;
                any |= a != null;
                float shake = a != null && a.DenyPulse > 0f ? Mathf.Sin(Time.unscaledTime * 70f) * 5f * a.DenyPulse : 0f;
                sl.Root.anchoredPosition = new Vector2(mid + (i - (n - 1) * 0.5f) * spacing + shake, slotPos[i].y);
                bool selected = a != null && n > 1 && i == D.SelectedSlot;
                float pop = a == null ? 1f : (selected ? 1.08f : 1f) + 0.12f * a.ReadyPulse - 0.08f * a.UsedPulse;
                sl.Root.localScale = new Vector3(pop, pop, 1f);
                Set(sl.Key, i < GameDirector.SlotKeys.Length ? GameDirector.SlotKeys[i] : (i + 1).ToString());
                Show(sl.Selected, selected);
                if (a == null)
                {
                    sl.FaceDisc.color = new Color(1f, 1f, 1f, 0.12f);
                    sl.CooldownFill.fillAmount = 0f;
                    DrawEmptySlot(sl, rolling ? "..." : "-");
                    continue;
                }
                DrawSlot(sl, a);
            }

            string hint;
            var sel = D.Ability;
            if (!any) hint = rolling ? "rolling..." : run.RollsLeft > 0 ? "ROLL!  [SPACE] or click the die" : "no rolls left";
            else if (D.Copy != CopyPhase.None) hint = "";
            else if (n == 1)
                hint = sel != null && sel.Face.Id == "copy" ? "Q / 1 or hold on an enemy - release to morph"
                    : sel != null && sel.Face.Auto ? "Q / 1 or click / tap  (hold to keep using)" : "Q / 1 or click / tap to use";
            else
                hint = string.Join(" / ", GameDirector.SlotKeys, 0, n) + "  or  1-" + n + "  -  tap a button  -  a click uses the ringed one";
            Set(ui.AbilityBarHint, hint);
        }

        /// <summary>Status lines above the die (Morph form, buffs), stacked upwards.</summary>
        /// <summary>
        /// Boss powers: their own row (Z / X / C) above the dice bar, shown once the first boss power is won. When it is up,
        /// the bar's hint line (and the old tutorial line) move above it.
        /// </summary>
        void UpdateBossBar(RunState run)
        {
            bool on = run.BossPowerCount > 0;
            Show(ui.BossPowerBar.gameObject, on);
            float lift = on ? 84f : 0f;
            if (ui.AbilityBarHint != null && hintY0 >= 0f) SetY(ui.AbilityBarHint.rectTransform, hintY0 + lift);
            if (ui.TutorialHint != null && tutHintY0 >= 0f) SetY(ui.TutorialHint.rectTransform, tutHintY0 + lift);
            if (!on) return;
            for (int i = 0; i < ui.BossSlots.Length; i++)
            {
                var sl = ui.BossSlots[i];
                int slot = GameDirector.BossAbilitySlot(i);
                var a = slot < D.Abilities.Length ? D.Abilities[slot] : null;
                float shake = a != null && a.DenyPulse > 0f ? Mathf.Sin(Time.unscaledTime * 70f) * 5f * a.DenyPulse : 0f;
                sl.Root.anchoredPosition = new Vector2((i - 1) * 88f + shake, sl.Root.anchoredPosition.y);
                bool selected = a != null && slot == D.SelectedSlot;
                float pop = a == null ? 1f : (selected ? 1.08f : 1f) + 0.12f * a.ReadyPulse - 0.08f * a.UsedPulse;
                sl.Root.localScale = new Vector3(pop, pop, 1f);
                Show(sl.Selected, selected);
                if (a == null) { DrawEmptySlot(sl, "-"); continue; }
                DrawSlot(sl, a);
            }
        }

        void DrawEmptySlot(AbilitySlotUi sl, string label)
        {
            sl.FaceDisc.color = new Color(1f, 1f, 1f, 0.12f);
            sl.CooldownFill.fillAmount = 0f;
            Set(sl.Name, label, new Color(1f, 1f, 1f, 0.6f));
            if (sl.NameOutline != null) sl.NameOutline.enabled = true;
            Show(sl.CooldownText, false);
            Show(sl.Info, false);
        }

        /// <summary>
        /// One ability button. The name sits on the face-coloured disc: dark ink on light faces, white with an ink outline
        /// on dark ones (red Snake Bite, purple Morph...), so it always reads.
        /// </summary>
        void DrawSlot(AbilitySlotUi sl, ActiveAbility a)
        {
            var fc = a.Face.Color;
            sl.FaceDisc.color = A(fc, a.Ready ? 0.95f : 0.35f);
            sl.CooldownFill.fillAmount = 1f - a.CooldownFrac;
            sl.CooldownFill.color = A(fc, a.Ready ? 0.95f : 0.75f);
            if (sl.Selected != null) sl.Selected.color = A(Base(sl.Selected), 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f));
            bool light = Luma(fc) > 0.55f;
            bool darkInk = a.Ready && light;
            Color ink = new Color(0.06f, 0.07f, 0.13f, 1f);
            Set(sl.Name, a.Face.Name.ToUpper(), darkInk ? ink : Color.white);
            if (sl.NameOutline != null) sl.NameOutline.enabled = !darkInk;
            Show(sl.CooldownText, !a.Ready);
            Show(sl.Info, a.Ready);
            if (sl.Info != null) sl.Info.color = darkInk ? A(ink, 0.8f) : new Color(1f, 1f, 1f, 0.9f);
            if (!a.Ready) Set(sl.CooldownText, a.CooldownLeft < 10f ? a.CooldownLeft.ToString("0.0") : Mathf.CeilToInt(a.CooldownLeft).ToString());
            else Set(sl.Info, (a.Level > 1 ? "Lv" + a.Level : "") + (a.UsesLeft > 0 ? (a.Level > 1 ? "  " : "") + "x" + a.UsesLeft : ""));
        }

        static float Luma(Color c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;

        void UpdateStatus()
        {
            float y = ui.StatusMorph.rectTransform.anchoredPosition.y;
            var copy = D.Ecs.PlayerCopy;
            bool morphed = copy.Time > 0f && copy.EnemyDef >= 0 && copy.EnemyDef < GameDatabase.Enemies.Count;
            Show(ui.StatusMorph, morphed);
            Show(ui.MorphBar, morphed);
            if (morphed)
            {
                var def = GameDatabase.Enemies[copy.EnemyDef];
                Set(ui.StatusMorph, "Morphed into: " + def.Name, def.Color);
                ui.MorphFill.color = def.Color;
                ui.MorphFill.fillAmount = copy.Time / Mathf.Max(0.01f, copy.TotalTime);
                y += 34f;
            }
            var buffs = D.Ecs.Get<Buffs>();
            Show(ui.StatusAegis, buffs.Invuln > 0f);
            if (buffs.Invuln > 0f) { SetY(ui.StatusAegis.rectTransform, y); Set(ui.StatusAegis, $"Aegis {buffs.Invuln:0.0}s"); y += 22f; }
            Show(ui.StatusGoldRush, buffs.GoldRush > 0f);
            if (buffs.GoldRush > 0f) { SetY(ui.StatusGoldRush.rectTransform, y); Set(ui.StatusGoldRush, $"Gold Rush {buffs.GoldRush:0.0}s"); }
        }

        /// <summary>Morph aim: a label next to the marked enemy, kept on screen and clear of the HUD corners.</summary>
        void UpdateMorphHint()
        {
            bool aiming = D.Copy == CopyPhase.Aiming;
            Show(ui.MorphHint, aiming);
            if (!aiming) return;
            float s = S, W = Screen.width / s, H = Screen.height / s;
            Vector2 m = GameInput.MousePos / s; // reference units, y up
            var em = D.Ecs.Em;
            bool target = D.CopyTarget != Unity.Entities.Entity.Null && em.Exists(D.CopyTarget) && em.HasComponent<Pos>(D.CopyTarget);
            if (target && D.Rig != null && D.Rig.Cam != null)
            {
                var tp = em.GetComponentData<Pos>(D.CopyTarget).Value;
                var sp = D.Rig.Cam.WorldToScreenPoint(new Vector3(tp.x, 0f, tp.y));
                if (sp.z > 0f) m = new Vector2(sp.x / s + 14f, sp.y / s + 26f);
            }
            string t = target ? "Release to MORPH: " + D.CopyTargetName : "Move over an enemy...";
            Set(ui.MorphHint, t);
            float tw = ui.MorphHint.preferredWidth + 6f;
            float x = m.x + 16f + tw > W - 12f ? m.x - 16f - tw : m.x + 16f;
            x = Mathf.Max(8f, x);
            float y = Mathf.Clamp(m.y, 30f, H - 96f);
            if (x + tw > W - 220f && y < 210f) y = 214f;       // clear of the die corner
            if (x + tw > W - 445f && y > 192f && y < 256f) y = 260f; // and the ability name above it
            if (x < 310f && y < 140f) y = 144f;                // and the rolls corner
            if (x + tw > W * 0.5f - 200f && x < W * 0.5f + 200f && y < 150f) y = 154f; // and the ability bar
            ui.MorphHint.rectTransform.position = new Vector3(x * s, y * s, 0f);
        }

        void UpdateJoystick()
        {
            bool on = GameInput.JoyActive;
            Show(ui.JoystickBase, on);
            Show(ui.JoystickKnob, on);
            if (!on) return;
            float radius = GameInput.JoyRadiusFrac * Screen.height;
            Vector2 o = GameInput.JoyOrigin, d = GameInput.JoyKnob - o;
            if (d.magnitude > radius) d = d.normalized * radius;
            ui.JoystickBase.rectTransform.position = o;
            ui.JoystickBase.rectTransform.sizeDelta = Vector2.one * (radius * 2f / S);
            ui.JoystickKnob.rectTransform.position = o + d;
        }

        // ================================================================== menu

        void UpdateMenu()
        {
            Set(ui.MenuChips, "Chips: " + MetaProgress.Data.Chips);
            Set(ui.MenuBest, $"Best wave {MetaProgress.Data.BestWave}   Best score {MetaProgress.Data.BestScore}");
            Set(ui.DataWarning, CsvTable.Warnings.Count > 0 ? $"Data warnings: {CsvTable.Warnings.Count} (see Console). First: {CsvTable.Warnings[0]}" : "");
            Show(ui.PageHome, page == MenuPage.Home);
            Show(ui.PageCharacters, page == MenuPage.Characters);
            Show(ui.PageUpgrades, page == MenuPage.Upgrades);
            Show(ui.PageUnlocks, page == MenuPage.Unlocks);
            Show(ui.PageHowTo, page == MenuPage.HowTo);
            Show(ui.PageDev, page == MenuPage.Dev);
            Show(ui.CodexHeroes?.Root, page == MenuPage.Heroes);
            Show(ui.CodexBestiary?.Root, page == MenuPage.Bestiary);
            Show(ui.CodexAbilities?.Root, page == MenuPage.Abilities);
            switch (page)
            {
                case MenuPage.Home:
                {
                    var ch = D.SelectedCharacter();
                    ui.Play.Button.interactable = ch != null;
                    Set(ui.PlayAs, ch != null ? "as " + ch.Name : "");
                    Set(ui.Sound.Label, MetaProgress.Data.SfxOn ? "Sound: ON" : "Sound: OFF");
                    Set(ui.Shake.Label, MetaProgress.Data.ShakeOn ? "Shake: ON" : "Shake: OFF");
                    break;
                }
                case MenuPage.Characters: UpdateCharacters(); break;
                case MenuPage.Upgrades: UpdateUpgrades(); break;
                case MenuPage.Unlocks: UpdateUnlocks(); break;
                case MenuPage.HowTo: Set(ui.HowToText, HowTo); break;
                case MenuPage.Dev: UpdateDev(); break;
                case MenuPage.Heroes: UpdateCodex(0, ui.CodexHeroes, "Every hero, their starting weapon and dice - click a name. Select one to play as them."); break;
                case MenuPage.Bestiary: UpdateCodex(1, ui.CodexBestiary, "Who is out to get you, how they attack, and what bosses drop."); break;
                case MenuPage.Abilities: UpdateCodex(2, ui.CodexAbilities, "Every dice face, boss power, weapon and passive - and what each upgrade level does."); break;
            }
        }

        // ================================================================== codex

        void UpdateCodex(int k, CodexPageUi c, string subheader)
        {
            if (c == null || c.Root == null || c.Entries == null) return;
            if (k != lastCodexPage) { codexShown[k] = -2; lastCodexPage = k; }   // the clip is shared between pages
            if (codex[k] == null || codexVersion[k] != GameDatabase.Version)
            {
                codex[k] = k == 0 ? CodexText.Heroes() : k == 1 ? CodexText.Bestiary() : CodexText.Abilities();
                codexVersion[k] = GameDatabase.Version;
                codexShown[k] = -2;
                if (k == 0) codexPick[k] = Mathf.Max(0, codex[k].FindIndex(e => e.Def is CharacterDef ch && ch.Id == MetaProgress.Data.SelectedCharacter));
            }
            var list = codex[k];
            if (codexPick[k] < 0 || codexPick[k] >= list.Count || list[codexPick[k]].Heading) codexPick[k] = list.FindIndex(e => !e.Heading);
            Set(c.Subheader, subheader);

            int n = Mathf.Min(list.Count, c.Entries.Length);
            float rowH = c.Entries.Length > 1 ? Mathf.Abs(c.Entries[1].Root.anchoredPosition.y - c.Entries[0].Root.anchoredPosition.y) : 34f;
            for (int i = 0; i < c.Entries.Length; i++)
            {
                var row = c.Entries[i];
                Show(row.Root, i < n);
                if (i >= n) continue;
                var e = list[i];
                var b = row.Button;
                b.Button.interactable = !e.Heading;
                bool picked = i == codexPick[k];
                if (b.Background != null)
                    b.Background.color = e.Heading ? new Color(0, 0, 0, 0) : picked ? Color.Lerp(Base(b.Background), e.Color, 0.45f) : Base(b.Background);
                Set(b.Label, e.Heading ? "<b>" + e.Name + "</b>" : e.Name, e.Heading ? new Color(1f, 0.85f, 0.42f) : Color.white);
                if (row.Swatch != null) { Show(row.Swatch, !e.Heading); row.Swatch.color = e.Color; }
            }
            if (c.ListContent != null && Mathf.Abs(c.ListContent.sizeDelta.y - n * rowH) > 0.5f)
                c.ListContent.sizeDelta = new Vector2(c.ListContent.sizeDelta.x, n * rowH);

            int pick = codexPick[k];
            if (pick != codexShown[k] && pick >= 0)
            {
                codexShown[k] = pick;
                var d = CodexText.Detail(list[pick]);
                Set(c.Title, d.Title);
                Set(c.Tag, d.Tag);
                Set(c.Body, d.Body);
                if (c.Accent != null) c.Accent.color = d.Color;
                var sprite = Portrait(d.Portrait);
                if (c.Portrait != null) { c.Portrait.sprite = sprite; Show(c.Portrait, sprite != null); }
                Show(c.PortraitGlyph, sprite == null);
                Set(c.PortraitGlyph, d.Glyph);
                if (c.PortraitBack != null) c.PortraitBack.color = sprite != null ? Base(c.PortraitBack) : Color.Lerp(d.Color, Color.white, 0.35f);
                if (c.BodyScroll != null) c.BodyScroll.verticalNormalizedPosition = 1f;
                ShowClip(c, d.Clip);
            }
            PlayClip(c);

            // Heroes: select / unlock the hero on show.
            if (c.Action != null && c.Action.Button != null)
            {
                var ch = pick >= 0 && pick < list.Count ? list[pick].Def as CharacterDef : null;
                Show(c.Action.Button, ch != null);
                if (ch != null)
                {
                    bool unlocked = MetaProgress.IsCharacterUnlocked(ch), selected = MetaProgress.Data.SelectedCharacter == ch.Id;
                    Set(c.Action.Label, !unlocked ? $"Unlock {ch.UnlockCost} chips" : selected ? "Selected" : "Select");
                    c.Action.Button.interactable = unlocked ? !selected : MetaProgress.Data.Chips >= ch.UnlockCost;
                    if (c.Action.Background != null) c.Action.Background.color = unlocked ? Base(c.Action.Background) : new Color(0.6f, 0.45f, 0.1f);
                }
            }
        }

        // ------------------------------------------------------------------ codex clips

        Texture2D clipTex;
        int lastCodexPage = -1;
        string clipKey;
        const int ClipCols = 5, ClipRows = 4, ClipFrames = ClipCols * ClipRows;

        /// <summary>
        /// Loads the entry's clip (a 5 x 4 sheet of frames) into the codex's picture; without one the description takes
        /// the clip's place. Only one clip is kept in memory at a time.
        /// </summary>
        void ShowClip(CodexPageUi c, string key)
        {
            if (c.Clip == null) return;
            if (key != clipKey)
            {
                if (clipTex != null) Resources.UnloadAsset(clipTex);
                clipTex = string.IsNullOrEmpty(key) ? null : Resources.Load<Texture2D>("CodexClips/" + key);
                clipKey = key;
            }
            bool on = clipTex != null;
            c.Clip.texture = clipTex;
            Show(c.Clip, on);
            Show(c.ClipFrame, on);
            Show(c.ClipCaption, on);
            // The description sits beside the clip, or takes its place when there is none.
            if (c.BodyScroll != null && c.ClipFrame != null)
            {
                var body = (RectTransform)c.BodyScroll.transform;
                var fr = c.ClipFrame.rectTransform;
                float left = on ? fr.anchoredPosition.x + fr.sizeDelta.x + 16f : fr.anchoredPosition.x;
                float right = body.anchoredPosition.x + body.sizeDelta.x;
                body.anchoredPosition = new Vector2(left, body.anchoredPosition.y);
                body.sizeDelta = new Vector2(right - left, body.sizeDelta.y);
            }
        }

        void PlayClip(CodexPageUi c)
        {
            if (c.Clip == null || clipTex == null || !c.Clip.gameObject.activeSelf) return;
            int f = (int)(Time.unscaledTime * 10f) % ClipFrames;
            int col = f % ClipCols, row = f / ClipCols;
            c.Clip.uvRect = new Rect(col / (float)ClipCols, 1f - (row + 1) / (float)ClipRows, 1f / ClipCols, 1f / ClipRows);
        }

        Sprite Portrait(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!portraits.TryGetValue(key, out var s)) portraits[key] = s = Resources.Load<Sprite>("Portraits/" + key);
            return s;
        }

        // ================================================================== guided tutorial

        void UpdateTutorial()
        {
            var t = ui.Tutorial;
            if (t == null || t.Root == null) return;
            var st = D.State;
            bool on = D.TutorialActive && D.Run != null && !string.IsNullOrEmpty(D.TutorialText)
                      && (st == GameState.Playing || st == GameState.LevelUp || st == GameState.Forge || st == GameState.WaveClear);
            Show(t.Root, on);
            if (!on) return;
            Set(t.Title, D.TutorialTitle);
            Set(t.Body, D.TutorialText);
            if (t.ProgressFill != null) t.ProgressFill.fillAmount = D.TutorialProgress;
            // Over the level-up cards and the Forge the card moves to the bottom of the screen.
            if (t.Card != null) SetY(t.Card, st == GameState.LevelUp || st == GameState.Forge ? -(CanvasH - t.Card.sizeDelta.y - 24f) : -96f);

            if (t.Pointer == null) return;
            RectTransform target = null;
            Vector2 screen = Vector2.zero;
            float size = 120f;
            switch (D.TutorialPoint)
            {
                case TutorialTarget.Die: target = ui.DieImage != null ? ui.DieImage.rectTransform : null; break;
                case TutorialTarget.AbilityBar:
                    if (hasBar) foreach (var sl in ui.AbilitySlots) if (sl.Root != null && sl.Root.gameObject.activeInHierarchy) { target = sl.Root; break; }
                    break;
                case TutorialTarget.XpBar: target = ui.XpFill != null ? ui.XpFill.rectTransform : null; break;
                case TutorialTarget.Rolls: target = ui.RollsPop; break;
                case TutorialTarget.Timer: target = ui.TimerText != null ? ui.TimerText.rectTransform : null; break;
                case TutorialTarget.Hero:
                    if (D.Ecs != null && D.Ecs.Player != Unity.Entities.Entity.Null && Camera.main != null)
                    {
                        var pp = D.Ecs.PlayerPos;
                        screen = Camera.main.WorldToScreenPoint(new Vector3(pp.x, 0.6f, pp.y));
                        size = 150f;
                    }
                    break;
            }
            bool point = target != null || screen != Vector2.zero;
            Show(t.Pointer, point && st == GameState.Playing);
            if (!point) return;
            if (target != null)
            {
                var corners = new Vector3[4];
                target.GetWorldCorners(corners);
                screen = (corners[0] + corners[2]) * 0.5f;
                var r = target.rect;
                size = Mathf.Clamp(Mathf.Max(r.width, r.height) * 1.25f, 70f, 260f);
                if (D.TutorialPoint == TutorialTarget.XpBar) size = 90f;
                if (D.TutorialPoint == TutorialTarget.XpBar) screen = corners[0] + (corners[3] - corners[0]) * 0.12f + (corners[1] - corners[0]) * 0.5f;
            }
            float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 6f);
            t.Pointer.position = screen;
            t.Pointer.sizeDelta = Vector2.one * size * pulse;
        }

        /// <summary>Dev Mode page: each row's value, and the drafted faces of every die.</summary>
        void UpdateDev()
        {
            var v = DevMode.S;
            if (ui.DevRows != null)
                for (int i = 0; i < ui.DevRows.Length; i++)
                {
                    var r = ui.DevRows[i];
                    bool on = i < DevMode.RowCount;
                    Show(r.Root, on);
                    if (!on) continue;
                    Set(r.Title, DevMode.RowNames[i]);
                    if (r.Action != null) Set(r.Action.Label, DevMode.RowValue(i));
                }
            int dice = Mathf.Clamp(v.Dice, 1, 3);
            if (ui.DevFaces != null)
                for (int i = 0; i < ui.DevFaces.Length; i++)
                {
                    var b = ui.DevFaces[i];
                    bool on = i / 6 < dice;
                    if (b == null || b.Button == null) continue;
                    Show(b.Button.gameObject, on);
                    if (!on) continue;
                    var f = DevMode.FaceAt(i / 6, i % 6);
                    if (f == null) continue;
                    Set(b.Label, (i % 6 + 1) + " " + f.Name);
                    if (b.Background != null) b.Background.color = Color.Lerp(f.Color, new Color(0.1f, 0.1f, 0.16f), 0.45f);
                }
            if (ui.DevDieLabels != null)
                for (int k = 0; k < ui.DevDieLabels.Length; k++)
                {
                    Show(ui.DevDieLabels[k], k < dice);
                    Set(ui.DevDieLabels[k], $"Die {k + 1}  [{GameDirector.SlotKeys[Mathf.Min(k, 2)]} / {k + 1}]  - click a face to change it");
                }
            var ch = DevMode.Character;
            Set(ui.DevHint, (ch != null ? ch.Name + ": " + ch.Description : "") +
                "\nThe Boss row also brings that boss in at the start wave. Call Mom = the Sandal Mom's reward.");
        }

        void UpdateCharacters()
        {
            var list = GameDatabase.Characters;
            int n = Mathf.Min(list.Count, ui.CharacterCards.Length);
            float cw = ui.CharacterCards[0].Root.GetComponent<RectTransform>().sizeDelta.x, gap = 16f;
            for (int i = 0; i < ui.CharacterCards.Length; i++)
            {
                var card = ui.CharacterCards[i];
                Show(card.Root, i < n);
                if (i >= n) continue;
                var c = list[i];
                SetX((RectTransform)card.Root.transform, -(n * cw + (n - 1) * gap) / 2f + cw / 2f + i * (cw + gap));
                bool unlocked = MetaProgress.IsCharacterUnlocked(c), selected = MetaProgress.Data.SelectedCharacter == c.Id;
                card.Background.color = selected ? new Color(0.12f, 0.14f, 0.26f, 0.95f) : Base(card.Background);
                card.Accent.color = c.Color;
                Set(card.Title, c.Name);
                Set(card.Body, c.Description);
                var sw = GameDatabase.Weapon(c.StartWeapon);
                Set(card.Footer, $"HP {c.MaxHP}   Speed {c.MoveSpeed}\nStart: {(sw != null ? sw.Name : c.StartWeapon)}\nRolls/wave {c.StartRolls}   Dice {c.Dice.Count}\n" +
                                 string.Join("\n", c.Dice.ConvertAll(d => string.Join(" ", d))));
                if (unlocked)
                {
                    Set(card.Action.Label, selected ? "Selected" : "Select");
                    card.Action.Button.interactable = !selected;
                    card.Action.Background.color = Base(card.Action.Background);
                }
                else
                {
                    Set(card.Action.Label, $"Unlock {c.UnlockCost} chips");
                    card.Action.Button.interactable = MetaProgress.Data.Chips >= c.UnlockCost;
                    card.Action.Background.color = new Color(0.6f, 0.45f, 0.1f);
                }
            }
        }

        void UpdateUpgrades()
        {
            var list = GameDatabase.Meta;
            for (int i = 0; i < ui.MetaRows.Length; i++)
            {
                var row = ui.MetaRows[i];
                Show(row.Root, i < list.Count);
                if (i >= list.Count) continue;
                var m = list[i];
                int lv = MetaProgress.MetaLevel(m.Id);
                Set(row.Title, $"{m.Name}  {lv}/{m.MaxLevel}");
                Set(row.Body, m.Description);
                bool max = lv >= m.MaxLevel;
                Show(row.Action.Button, !max);
                Show(row.Status, max);
                if (!max)
                {
                    int cost = m.CostAt(lv);
                    Set(row.Action.Label, cost + " chips");
                    row.Action.Button.interactable = MetaProgress.Data.Chips >= cost;
                }
            }
        }

        void UpdateUnlocks()
        {
            var list = GameDatabase.Faces;
            for (int i = 0; i < ui.FaceRows.Length; i++)
            {
                var row = ui.FaceRows[i];
                Show(row.Root, i < list.Count);
                if (i >= list.Count) continue;
                var f = list[i];
                row.Accent.color = f.Color;
                Set(row.Title, f.Name, f.Color);
                Set(row.Body, f.Describe(1));
                bool unlocked = MetaProgress.IsFaceUnlocked(f);
                Show(row.Action.Button, !unlocked);
                Show(row.Status, unlocked);
                if (!unlocked)
                {
                    Set(row.Action.Label, f.UnlockCost + " chips");
                    row.Action.Button.interactable = MetaProgress.Data.Chips >= f.UnlockCost;
                }
            }
        }

        // ================================================================== level up

        void UpdateLevelUp()
        {
            Set(ui.LevelUpTitle, D.LevelUpHeading);
            int n = Mathf.Min(D.LevelOffers.Count, ui.OfferCards.Length);
            float cw = ui.OfferCards[0].Root.GetComponent<RectTransform>().sizeDelta.x, gap = 20f;
            for (int i = 0; i < ui.OfferCards.Length; i++)
            {
                var card = ui.OfferCards[i];
                Show(card.Root, i < n);
                if (i >= n) continue;
                var o = D.LevelOffers[i];
                SetX((RectTransform)card.Root.transform, -(n * cw + (n - 1) * gap) / 2f + cw / 2f + i * (cw + gap));
                card.Accent.color = o.Color;
                Set(card.Tag, o.Tag, o.Color);
                Set(card.Title, o.Title);
                Set(card.Body, o.Body);
                Set(card.Footer, $"[{i + 1}]");
            }
            int cost = Mathf.RoundToInt(GameDatabase.Cfg("LevelUpRerollRollCost", 1));
            Show(ui.LevelUpReroll.Button.gameObject, !D.ChoosingBossSlot);
            Set(ui.LevelUpReroll.Label, $"Reroll ({cost} dice roll, {D.Run.RollsLeft} left)");
            ui.LevelUpReroll.Button.interactable = D.CanRerollLevelUp;
        }

        // ================================================================== forge

        void UpdateForge()
        {
            var run = D.Run;
            Set(ui.ForgeSubtitle, $"Wave {run.Wave} cleared - +{D.LastWaveGold} gold, +{D.LastInterest} interest");
            Set(ui.ForgeGold, "Gold: " + run.Gold);
            var hp = D.Ecs.PlayerHealth;
            Set(ui.ForgeHp, $"HP {Mathf.CeilToInt(hp.Value)}/{Mathf.CeilToInt(hp.Max)}");
            bool placingNone = D.Placing == PlaceMode.None;

            int shown = Mathf.Min(D.ShopOffers.Count, ui.ShopRows.Length);
            for (int i = 0; i < ui.ShopRows.Length; i++)
            {
                var row = ui.ShopRows[i];
                Show(row.Root, i < shown);
                if (i >= shown) continue;
                var o = D.ShopOffers[i];
                row.Background.color = o.Sold ? new Color(0.08f, 0.08f, 0.1f, 0.9f) : Base(row.Background);
                row.Accent.color = o.Color;
                Set(row.Title, o.Title, o.Sold ? Color.gray : Color.white);
                Set(row.Body, o.Body, new Color(1, 1, 1, o.Sold ? 0.4f : 0.75f));
                Show(row.Sold, o.Sold);
                Show(row.Buy.Button, !o.Sold);
                Show(row.Lock.Button, !o.Sold);
                if (!o.Sold)
                {
                    Set(row.Buy.Label, $"Buy {o.Cost}g");
                    row.Buy.Button.interactable = run.Gold >= o.Cost && placingNone;
                    Set(row.Lock.Label, o.Locked ? "Locked" : "Lock");
                    row.Lock.Background.color = o.Locked ? new Color(0.7f, 0.5f, 0.15f) : Base(row.Lock.Background);
                }
            }
            var rr = ui.ShopReroll.Button.GetComponent<RectTransform>();
            SetY(rr, -(26f + shown * 84f + 4f));
            Set(ui.ShopReroll.Label, $"Reroll shop ({D.ShopRerollCost}g)");
            ui.ShopReroll.Button.interactable = run.Gold >= D.ShopRerollCost && placingNone;

            bool picking = !placingNone || D.SwapDie >= 0;
            Set(ui.DiceHint, D.Placing == PlaceMode.NewFace ? $"Click a slot to place {D.PlacingOffer.Face.Name} ({D.PlacingOffer.Cost}g)"
                : D.Placing == PlaceMode.LoadFace ? $"Click a slot to add +1 weight ({D.PlacingOffer.Cost}g)"
                : D.SwapDie >= 0 ? "Click another slot to swap faces" : "YOUR DICE - click two slots to swap faces",
                picking ? new Color(1f, 0.85f, 0.3f) : Base(ui.DiceHint));
            Show(ui.ForgeCancel.Button, picking);

            string tip = "";
            Vector2 mouse = GameInput.MousePos;
            for (int d = 0; d < ui.DieRows.Length; d++)
            {
                var dr = ui.DieRows[d];
                Show(dr.Root, d < run.Dice.Count);
                if (d >= run.Dice.Count) continue;
                var die = run.Dice[d];
                for (int s = 0; s < dr.Slots.Length; s++)
                {
                    var su = dr.Slots[s];
                    var slot = die.Slots[s];
                    su.Face.color = slot.Face.Color;
                    Set(su.Name, slot.Face.Name);
                    Set(su.Level, $"Lv {slot.Level}/{slot.Face.MaxLevel}");
                    Set(su.Weight, $"w{slot.Weight}  {die.Chance(s) * 100f:0}%");
                    Show(su.Highlight, D.SwapDie == d && D.SwapSlot == s);
                    if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)su.Button.transform, mouse, null))
                        tip = slot.Face.Name + ": " + slot.Face.Describe(slot.Level);
                }
            }
            float below = 30f + run.Dice.Count * 124f;
            SetY(ui.ForgeTooltip.rectTransform, -below);
            SetY(ui.BuildText.rectTransform, -(below + 48f));
            Set(ui.ForgeTooltip, tip);
            string weapons = string.Join(", ", run.Weapons.ConvertAll(w => $"{w.Def.Name} {(w.Def.IsEvolution ? "*" : "Lv" + w.Level)}"));
            string passives = string.Join(", ", run.Passives.ConvertAll(p => $"{p.Def.Name} {p.Level}"));
            string relics = string.Join(", ", run.Relics.ConvertAll(r => r.Name));
            string clones = run.CloneForm >= 0 && run.CloneForm < GameDatabase.Enemies.Count ? $"   Clone form: {GameDatabase.Enemies[run.CloneForm].Name}" : "";
            Set(ui.BuildText, $"BUILD\nWeapons: {weapons}{clones}\nPassives: {(passives.Length > 0 ? passives : "-")}\nRelics: {(relics.Length > 0 ? relics : "-")}\n" +
                              $"Rolls/wave {run.RollsPerWave}  Might x{run.Might:0.00}  Area x{run.Area:0.00}  Armor {run.Armor:0}  Luck {run.Luck * 100:0}%");

            string next = run.Wave + 1 > D.FinalWave ? $"Wave {run.Wave + 1} (Endless)" : $"Start Wave {run.Wave + 1}";
            var nw = GameDatabase.WaveFor(run.Wave + 1);
            if (nw != null && nw.IsBossWave) next += "  - BOSS!";
            string preview = "";
            if (nw != null)
            {
                var names = new List<string>();
                if (nw.IsBossWave) { var b = GameDatabase.Enemy(nw.Boss); if (b != null) names.Add("<b>" + b.Name + "</b>"); }
                foreach (var m in nw.Mix) { var e = GameDatabase.Enemy(m.id); if (e != null && !names.Contains(e.Name)) names.Add(e.Name); }
                foreach (var e in GameDatabase.Enemies)
                    if (!e.IsBoss && e.LevelWeight > 0f && run.Level >= e.MinLevel && !names.Contains(e.Name)) names.Add("<color=#FFB0B0>" + e.Name + "</color>");
                preview = "Next: " + string.Join(", ", names);
            }
            Set(ui.NextWaveText, preview, nw != null && nw.IsBossWave ? new Color(1f, 0.55f, 0.75f) : Base(ui.NextWaveText));
            Set(ui.ForgeContinue.Label, next + "  >");
            ui.ForgeContinue.Button.interactable = placingNone;
        }

        // ================================================================== pause / end

        void UpdatePause()
        {
            Set(ui.PauseSound.Label, MetaProgress.Data.SfxOn ? "Sound: ON" : "Sound: OFF");
            Set(ui.PauseMusic.Label, MetaProgress.Data.MusicOn ? "Music: ON" : "Music: OFF");
            Set(ui.PauseShake.Label, MetaProgress.Data.ShakeOn ? "Screen shake: ON" : "Screen shake: OFF");
            Set(ui.PauseRumble.Label, MetaProgress.Data.RumbleOn ? "Rumble: ON" : "Rumble: OFF");
        }

        void UpdateEnd(bool victory)
        {
            var run = D.Run;
            ui.EndTint.color = victory ? new Color(0.04f, 0.08f, 0.03f, 0.7f) : Base(ui.EndTint);
            Set(ui.EndTitle, victory ? "You Beat The House!!" : "You Died!!", victory ? new Color(1f, 0.9f, 0.4f) : Base(ui.EndTitle));
            if (run != null)
            {
                int mins = (int)(run.RunTime / 60f), secs = (int)(run.RunTime % 60f);
                Set(ui.EndStats, $"Wave {run.Wave}   Score {run.Score}   Kills {run.Kills}   Level {run.Level}   Time {mins}:{secs:00}\n+{D.ChipsEarnedLastRun} chips  (total {MetaProgress.Data.Chips})");
            }
            Show(ui.EndContinue.Button, victory);
            SetY(ui.EndRestart.Button.GetComponent<RectTransform>(), victory ? -77f : 7f);
            SetY(ui.EndExit.Button.GetComponent<RectTransform>(), victory ? -169f : -85f);
        }
    }
}
