using DiceMania.Data;
using DiceMania.Presentation;
using Unity.Mathematics;
using UnityEngine;

namespace DiceMania.Game
{
    /// <summary>What the tutorial card points at (GameUI rings that part of the HUD).</summary>
    public enum TutorialTarget { None, Hero, Die, AbilityBar, XpBar, Rolls, Timer, Cards, Forge }

    /// <summary>
    /// The guided first run: a short card at the top of the screen walks a new player through moving, auto-fire, rolling,
    /// using the rolled ability, gems and levelling up, rolls, the wave timer and the Dice Forge. Each step waits for the
    /// player to actually do it (with a time-out so nobody gets stuck). Until the player has used an ability, enemies come
    /// in slowly and the wave clock waits. Runs on the first run (until finished or skipped) and from the menu's Tutorial button.
    /// </summary>
    public partial class GameDirector
    {
        /// <summary>Test / recording hook: no enemies spawn on their own and the wave clock waits.</summary>
        public bool DebugNoSpawns;

        public bool TutorialActive { get; private set; }
        /// <summary>The current main step (0 .. TutorialSteps-1).</summary>
        public int TutorialStep { get; private set; }
        public const int TutorialSteps = 8;
        public string TutorialTitle { get; private set; } = "";
        public string TutorialText { get; private set; } = "";
        public TutorialTarget TutorialPoint { get; private set; }
        /// <summary>0..1 through the current step (movement covered, time waited...), for the card's progress bar.</summary>
        public float TutorialProgress { get; private set; }

        bool tutorialRequested, tutLevelTipDone, tutUsed, tutRolled, tutInForge;
        float tutStepTime, tutMoved;
        float2 tutLastPos;
        int tutKills0;
        float tutXp0;
        int tutLevel0;

        /// <summary>Early steps: the wave clock waits and enemies trickle in, so a new player can learn in peace.</summary>
        bool TutorialCalm => TutorialActive && TutorialStep <= 3 && Run != null && Run.Wave == 1;
        float TutorialSpawnScale => TutorialCalm ? 0.3f : 1f;

        /// <summary>Main menu: play the tutorial run again (with the selected hero).</summary>
        public void StartTutorialRun()
        {
            tutorialRequested = true;
            StartRun(SelectedCharacter() ?? GameDatabase.Characters[0]);
        }

        public void SkipTutorial()
        {
            if (!TutorialActive) return;
            FinishTutorial(false);
        }

        void BeginTutorial(DevSettings dev)
        {
            TutorialActive = dev == null && (tutorialRequested || !MetaProgress.Data.SeenTutorial);
            tutorialRequested = false;
            TutorialStep = 0;
            tutStepTime = 0f;
            tutMoved = 0f;
            tutLastPos = Ecs.PlayerPos;
            tutLevelTipDone = tutUsed = tutRolled = tutInForge = false;
            TutorialProgress = 0f;
            TutorialPoint = TutorialTarget.None;
            TutorialTitle = TutorialText = "";
        }

        void FinishTutorial(bool completed)
        {
            TutorialActive = false;
            TutorialPoint = TutorialTarget.None;
            MetaProgress.Data.SeenTutorial = true;
            MetaProgress.Save();
            if (completed) ShowBanner("TUTORIAL COMPLETE - good luck!", new Color(0.5f, 1f, 0.6f), 2.5f);
        }

        void TutorialOnRoll() { if (TutorialActive) tutRolled = true; }
        void TutorialOnAbilityUsed() { if (TutorialActive) tutUsed = true; }

        void NextTutorialStep()
        {
            TutorialStep++;
            tutStepTime = 0f;
            tutKills0 = Run.Kills;
            tutXp0 = Run.Xp;
            tutLevel0 = Run.Level;
            Audio.Play(SfxPlayer.Id.Ready, 0.05f, 0.5f);
        }

        /// <summary>Every frame of a run (any state): advances the steps and writes the card's text.</summary>
        void TickTutorial(float rdt)
        {
            if (!TutorialActive || Run == null) return;
            bool playing = State == GameState.Playing;

            // Interruptions: the first level-up and the first Forge get their own tip, whatever the step.
            if (State == GameState.LevelUp && !tutLevelTipDone)
            {
                TutorialCard(TutorialStep, "LEVEL UP!", "Pick one card (click it, or press 1-3): a new weapon, a stronger one, or a passive bonus. " +
                     "Weapons fire on their own.", TutorialTarget.Cards, 0f);
                return;
            }
            if (State != GameState.LevelUp && Run.Level > 1) tutLevelTipDone = true;
            if (State == GameState.Forge)
            {
                tutInForge = true;
                TutorialCard(TutorialSteps - 1, "THE DICE FORGE",
                    "Between waves: spend gold on the left (face upgrades, new faces, relics, extra dice). Click two die slots on the right to swap faces. " +
                    "Press \"Start Wave\" when you are ready.", TutorialTarget.Forge, 0f);
                return;
            }
            if (tutInForge)   // just left the Forge: that was the last lesson
            {
                FinishTutorial(true);
                return;
            }
            if (!playing) return;

            tutStepTime += rdt;
            float2 pos = Ecs.PlayerPos;
            tutMoved += math.min(1f, math.distance(pos, tutLastPos));
            tutLastPos = pos;
            var a = Ability;
            switch (TutorialStep)
            {
                case 0:
                    TutorialCard(0, "MOVE", "Move with WASD or the arrow keys (touch: drag your left thumb anywhere on the screen).",
                        TutorialTarget.Hero, tutMoved / 6f);
                    if (tutMoved >= 6f || tutStepTime > 15f) NextTutorialStep();
                    break;
                case 1:
                    TutorialCard(1, "AUTO-FIRE", "Your weapon shoots the nearest enemy by itself - you only steer. Keep moving and let them come to you.",
                        TutorialTarget.Hero, tutStepTime / 5f);
                    if (tutStepTime > 5f || (Run.Kills - tutKills0 >= 2 && tutStepTime > 2.5f)) NextTutorialStep();
                    break;
                case 2:
                    TutorialCard(2, "ROLL THE DIE", "Press SPACE, or click / tap the die (bottom right), to roll it. The face you roll becomes your ability.",
                        TutorialTarget.Die, 0f);
                    if (tutRolled && RollAnimTime <= 0f) { tutUsed = false; NextTutorialStep(); }
                    else if (tutStepTime > 20f) NextTutorialStep();
                    break;
                case 3:
                {
                    string face = a != null ? a.Face.Name.ToUpper() : "AN ABILITY";
                    string how = a != null && a.Face.Id == "copy"
                        ? "HOLD the mouse on an enemy, then RELEASE to dash into it and become it."
                        : "press Q, CLICK the battlefield, or tap its round button (bottom centre). Then wait for its cooldown ring.";
                    TutorialCard(3, "YOU ROLLED " + face, "Use it: " + how, TutorialTarget.AbilityBar, 0f);
                    if (tutUsed || tutStepTime > 18f) NextTutorialStep();
                    break;
                }
                case 4:
                    TutorialCard(4, "GEMS & LEVELS", "Enemies drop blue gems. Walk over them to fill the XP bar (top left) - a full bar is a LEVEL UP.",
                        TutorialTarget.XpBar, Run.Level > tutLevel0 ? 1f : Mathf.Clamp01((Run.Xp - tutXp0) / Mathf.Max(1f, Run.XpToNext * 0.5f)));
                    if (Run.Level > tutLevel0 || Run.Xp - tutXp0 >= Run.XpToNext * 0.5f || tutStepTime > 14f) NextTutorialStep();
                    break;
                case 5:
                    TutorialCard(5, "ROLL AGAIN", "Roll any time for a new ability. The big number bottom left is how many rolls you have left - they slowly recharge.",
                        TutorialTarget.Rolls, tutStepTime / 7f);
                    if (tutStepTime > 7f) NextTutorialStep();
                    break;
                case 6:
                    TutorialCard(6, "SURVIVE THE WAVE", "Stay alive until the timer at the top runs out. Bosses come on waves 5, 10 and 15. ESC pauses.",
                        TutorialTarget.Timer, tutStepTime / 7f);
                    if (tutStepTime > 7f) NextTutorialStep();
                    break;
                default:
                    // Waiting for the wave to end and the Forge to open (shown as a small reminder).
                    TutorialCard(TutorialSteps - 1, "NEARLY THERE", "Survive this wave - the Dice Forge opens after it.", TutorialTarget.Timer,
                        CurrentWave != null && CurrentWave.Duration > 0f ? 1f - WaveTimeLeft / CurrentWave.Duration : 0f);
                    break;
            }
        }

        void TutorialCard(int step, string title, string text, TutorialTarget target, float progress)
        {
            TutorialTitle = $"TUTORIAL {Mathf.Min(step + 1, TutorialSteps)}/{TutorialSteps} - {title}";
            TutorialText = text;
            TutorialPoint = target;
            TutorialProgress = Mathf.Clamp01(progress);
        }
    }
}
