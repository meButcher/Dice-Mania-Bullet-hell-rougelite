using System;
using UnityEngine;
using UnityEngine.UI;

namespace DiceMania.Game
{
    /// <summary>
    /// Sits on the root of the UI prefab (Resources/UI/GameCanvas) and points at every element the game updates.
    /// Move, restyle or resize anything in the prefab freely: the game only writes text, colours, fill amounts and
    /// on/off states through these references. Built once by Dice Mania > Setup > Create UI Prefab.
    /// </summary>
    public class UiRefs : MonoBehaviour
    {
        [Header("Screen effects (Panel_ScreenFx)")]
        public Image Vignette;
        public Image Flash;
        public Image BurstLines;

        [Header("World-space text (Panel_Floaters)")]
        public RectTransform FloaterLayer;
        public Text[] Floaters;
        public Text Banner;

        [Header("HUD (Panel_HUD)")]
        public GameObject Hud;
        public Image[] Cross;
        public Image HpGhost, HpFill;
        public Text HpText;
        public Image XpFill;
        public Text LevelText;
        public Image[] WeaponIcons;
        public Text[] WeaponLevels;
        public Image[] PassiveIcons;
        public Text[] PassiveLevels;
        public Text RelicsText;
        public Text WaveText, TimerText, BossName;
        public GameObject BossBar;
        public Image BossFill;
        public Text ScoreText, GoldText, KillsText;
        [Tooltip("Bottom left: rolls left (pops when you roll) and the roll recharge arc")]
        public RectTransform RollsPop;
        public Text RollsText;
        public Image RechargeRing;
        [Tooltip("Bottom right: the six face rings of die 1, the 3D dice and the cooldown ring")]
        public Image[] FaceRings;
        public Image[] FaceDiscs;
        public Text[] FaceNumbers;
        public RawImage DieImage;
        public RawImage[] ExtraDice;
        public Image CooldownFill;
        public Text CooldownText, AbilityName, AbilityHint, RollPrompt, ComboText;
        public Text StatusMorph, StatusAegis, StatusGoldRush;
        public GameObject MorphBar;
        public Image MorphFill;
        public Text TutorialHint, MorphHint;
        public Image JoystickBase, JoystickKnob;

        [Header("Ability bar (Panel_HUD/BottomCenter): one button per die, used by tap or Q/E/R, 1/2/3")]
        public RectTransform AbilityBar;
        public AbilitySlotUi[] AbilitySlots;
        public Text AbilityBarHint;

        [Header("Main menu (Panel_Menu)")]
        public GameObject Menu;
        public Text MenuChips, MenuBest, DataWarning;
        public GameObject PageHome, PageCharacters, PageUpgrades, PageUnlocks, PageHowTo;
        public ButtonUi Play, Characters, Upgrades, Unlocks, HowTo, Sound, Shake;
        public Text PlayAs;
        public CardSlot[] CharacterCards;
        public RowSlot[] MetaRows;
        public RowSlot[] FaceRows;
        public Text HowToText;
        public ButtonUi[] BackButtons;
        public ButtonUi ResetSave;

        [Header("Dev Mode (Panel_Menu/Page_Dev)")]
        public ButtonUi DevModeButton;
        public GameObject PageDev;
        public RowSlot[] DevRows;           // label + value button (click = next, SHIFT+click = previous)
        public ButtonUi[] DevFaces;         // die d, slot s = d * 6 + s
        public Text[] DevDieLabels;
        public ButtonUi DevStart, DevReset, DevClearFaces;
        public Text DevHint;

        [Header("Level up (Panel_LevelUp)")]
        public GameObject LevelUp;
        public Text LevelUpTitle;
        public CardSlot[] OfferCards;
        public ButtonUi LevelUpReroll;

        [Header("Dice Forge (Panel_Forge)")]
        public GameObject Forge;
        public Text ForgeSubtitle, ForgeGold, ForgeHp;
        public ShopSlot[] ShopRows;
        public ButtonUi ShopReroll, ForgeCancel, ForgeContinue;
        public Text DiceHint, ForgeTooltip, BuildText, NextWaveText;
        public DieRowUi[] DieRows;

        [Header("Pause (Panel_Pause)")]
        public GameObject Pause;
        public ButtonUi Resume, PauseSound, PauseMusic, PauseShake, PauseRumble, QuitToMenu;

        [Header("End of run (Panel_End)")]
        public GameObject End;
        public Image EndTint;
        public Text EndTitle, EndStats;
        public ButtonUi EndContinue, EndRestart, EndExit;
    }

    [Serializable]
    public class ButtonUi
    {
        public Button Button;
        public Image Background;
        public Text Label;
    }

    /// <summary>A card: level-up offers, character select.</summary>
    [Serializable]
    public class CardSlot
    {
        public GameObject Root;
        public Image Background, Accent;
        public Text Tag, Title, Body, Footer;
        public ButtonUi Action;
    }

    /// <summary>A row with a buy button: permanent upgrades, face unlocks.</summary>
    [Serializable]
    public class RowSlot
    {
        public GameObject Root;
        public Image Accent;
        public Text Title, Body, Status;
        public ButtonUi Action;
    }

    [Serializable]
    public class ShopSlot
    {
        public GameObject Root;
        public Image Background, Accent;
        public Text Title, Body, Sold;
        public ButtonUi Buy, Lock;
    }

    [Serializable]
    public class DieSlotUi
    {
        public Button Button;
        public Image Background, Face, Highlight;
        public Text Name, Pip, Level, Weight;
    }

    [Serializable]
    public class DieRowUi
    {
        public GameObject Root;
        public Text Label;
        public DieSlotUi[] Slots;
    }

    /// <summary>One ability button in the bottom-centre bar.</summary>
    [Serializable]
    public class AbilitySlotUi
    {
        public RectTransform Root;
        [Tooltip("The button's hit area (taps / clicks inside it use this slot)")]
        public Image Background;
        public Image FaceDisc;
        public Image CooldownFill;
        public Image Selected;
        public Text Name, Key, CooldownText, Info;
    }
}
