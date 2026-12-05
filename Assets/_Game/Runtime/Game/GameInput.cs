using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DiceMania.Game
{
    /// <summary>Input facade: uses the Input System package when enabled, otherwise the legacy Input Manager.</summary>
    public static class GameInput
    {
        public static Vector2 Move;
        public static Vector2 MousePos;
        public static bool LmbDown, LmbHeld, LmbUp, RmbDown, Roll, Pause, Reload, Confirm;
        public static int NumberDown; // 1..9, 0 = none

        /// <summary>
        /// Ability slot keys. Dice: Q / 1, E / 2, R / 3 (gamepad X / Y / B). Boss powers: Z / 4, X / 5, C / 6 (gamepad
        /// left shoulder, left stick press, right stick press). Down / Up are this frame's edges.
        /// </summary>
        public const int Slots = 6;
        public static readonly bool[] SlotDown = new bool[Slots], SlotHeld = new bool[Slots], SlotUp = new bool[Slots];

        /// <summary>True while a gamepad drives aiming (right trigger held): <see cref="PadAim"/> replaces the mouse.</summary>
        public static bool PadAiming;
        public static Vector2 PadAim;

        // Touch: a touch that starts on the left 40% of the screen is a virtual joystick; any other touch aims and
        // "clicks" at that spot (tapping a dice circle rolls).
        public static bool JoyActive;
        public static Vector2 JoyOrigin, JoyKnob;
        public const float JoyRadiusFrac = 0.11f; // of screen height
        static int joyId = -1, aimId = -1;

        /// <summary>
        /// Automated input (play-mode smoke tests, attract mode). When set it replaces the devices: edge flags are
        /// cleared every frame and the callback writes Move / MousePos / Roll / Lmb* itself.
        /// </summary>
        public static System.Action Bot;

        public static void Update()
        {
            NumberDown = 0;
            if (Bot != null)
            {
                Roll = Pause = Reload = Confirm = LmbDown = LmbUp = RmbDown = false;
                for (int i = 0; i < Slots; i++) SlotDown[i] = SlotUp[i] = false;
                Bot();
                if (Move.sqrMagnitude > 1f) Move.Normalize();
                return;
            }
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            var m = Mouse.current;
            Move = Vector2.zero;
            if (k != null)
            {
                if (k.wKey.isPressed || k.upArrowKey.isPressed) Move.y += 1;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) Move.y -= 1;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) Move.x += 1;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) Move.x -= 1;
                Roll = k.spaceKey.wasPressedThisFrame;
                Pause = k.escapeKey.wasPressedThisFrame || k.pKey.wasPressedThisFrame;
                Reload = k.f5Key.wasPressedThisFrame;
                Confirm = k.enterKey.wasPressedThisFrame;
                if (k.digit1Key.wasPressedThisFrame) NumberDown = 1;
                else if (k.digit2Key.wasPressedThisFrame) NumberDown = 2;
                else if (k.digit3Key.wasPressedThisFrame) NumberDown = 3;
                else if (k.digit4Key.wasPressedThisFrame) NumberDown = 4;
                else if (k.digit5Key.wasPressedThisFrame) NumberDown = 5;
            }
            else { Roll = Pause = Reload = Confirm = false; }
            ReadSlot(0, k != null ? k.qKey : null, k != null ? k.digit1Key : null);
            ReadSlot(1, k != null ? k.eKey : null, k != null ? k.digit2Key : null);
            ReadSlot(2, k != null ? k.rKey : null, k != null ? k.digit3Key : null);
            ReadSlot(3, k != null ? k.zKey : null, k != null ? k.digit4Key : null);
            ReadSlot(4, k != null ? k.xKey : null, k != null ? k.digit5Key : null);
            ReadSlot(5, k != null ? k.cKey : null, k != null ? k.digit6Key : null);
            if (m != null)
            {
                MousePos = m.position.ReadValue();
                LmbDown = m.leftButton.wasPressedThisFrame;
                LmbHeld = m.leftButton.isPressed;
                LmbUp = m.leftButton.wasReleasedThisFrame;
                RmbDown = m.rightButton.wasPressedThisFrame;
            }
            else { LmbDown = LmbHeld = LmbUp = RmbDown = false; }

            // Gamepad: left stick move, A / RB roll, Start pause, D-pad picks cards, hold RT + right stick to aim a Copy shot.
            var g = Gamepad.current;
            PadAiming = false;
            if (g != null)
            {
                Vector2 ls = g.leftStick.ReadValue();
                if (ls.sqrMagnitude > 0.04f) Move += ls;
                Roll |= g.buttonSouth.wasPressedThisFrame || g.rightShoulder.wasPressedThisFrame;
                Pause |= g.startButton.wasPressedThisFrame;
                Confirm |= g.buttonSouth.wasPressedThisFrame || g.startButton.wasPressedThisFrame;
                if (g.dpad.left.wasPressedThisFrame) NumberDown = 1;
                else if (g.dpad.up.wasPressedThisFrame) NumberDown = 2;
                else if (g.dpad.right.wasPressedThisFrame) NumberDown = 3;
                else if (g.dpad.down.wasPressedThisFrame) NumberDown = 4;
                PadSlot(0, g.buttonWest);
                PadSlot(1, g.buttonNorth);
                PadSlot(2, g.buttonEast);
                PadSlot(3, g.leftShoulder);
                PadSlot(4, g.leftStickButton);
                PadSlot(5, g.rightStickButton);
                PadAim = g.rightStick.ReadValue();
                if (g.rightTrigger.isPressed || g.rightTrigger.wasReleasedThisFrame)
                {
                    PadAiming = true;
                    LmbDown |= g.rightTrigger.wasPressedThisFrame;
                    LmbHeld |= g.rightTrigger.isPressed;
                    LmbUp |= g.rightTrigger.wasReleasedThisFrame;
                }
            }

            var ts = Touchscreen.current;
            if (ts != null)
            {
                bool joySeen = false, aimSeen = false;
                foreach (var t in ts.touches)
                {
                    bool pressed = t.press.isPressed, released = t.press.wasReleasedThisFrame;
                    if (!pressed && !released) continue;
                    int id = t.touchId.ReadValue();
                    Vector2 pos = t.position.ReadValue();
                    if (t.press.wasPressedThisFrame)
                    {
                        if (joyId < 0 && pos.x < Screen.width * 0.4f && !GameDirector.IsOverHudControl(pos)) { joyId = id; JoyOrigin = pos; }
                        else if (aimId < 0 && id != joyId) { aimId = id; LmbDown = true; }
                    }
                    if (id == joyId)
                    {
                        joySeen = pressed;
                        JoyKnob = pos;
                        Vector2 d = (pos - JoyOrigin) / (Screen.height * JoyRadiusFrac);
                        if (d.sqrMagnitude > 1f) d.Normalize();
                        if (pressed && d.sqrMagnitude > 0.02f) Move = d;
                        if (!pressed) joyId = -1;
                    }
                    else if (id == aimId)
                    {
                        aimSeen = pressed;
                        MousePos = pos;
                        if (pressed) LmbHeld = true;
                        else { LmbUp = true; aimId = -1; }
                    }
                }
                if (!joySeen) joyId = -1;
                if (!aimSeen && aimId >= 0 && !LmbUp) aimId = -1;
                JoyActive = joyId >= 0;
            }
#else
            Move = Vector2.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) Move.y += 1;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) Move.y -= 1;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) Move.x += 1;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) Move.x -= 1;
            Roll = Input.GetKeyDown(KeyCode.Space);
            Pause = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
            Reload = Input.GetKeyDown(KeyCode.F5);
            Confirm = Input.GetKeyDown(KeyCode.Return);
            for (int i = 1; i <= 5; i++) if (Input.GetKeyDown(KeyCode.Alpha0 + i)) NumberDown = i;
            KeyCode[] slotKeys = { KeyCode.Q, KeyCode.E, KeyCode.R, KeyCode.Z, KeyCode.X, KeyCode.C };
            for (int i = 0; i < Slots; i++)
            {
                KeyCode num = KeyCode.Alpha1 + i;
                SlotDown[i] = Input.GetKeyDown(slotKeys[i]) || Input.GetKeyDown(num);
                SlotHeld[i] = Input.GetKey(slotKeys[i]) || Input.GetKey(num);
                SlotUp[i] = Input.GetKeyUp(slotKeys[i]) || Input.GetKeyUp(num);
            }
            MousePos = Input.mousePosition;
            LmbDown = Input.GetMouseButtonDown(0);
            LmbHeld = Input.GetMouseButton(0);
            LmbUp = Input.GetMouseButtonUp(0);
            RmbDown = Input.GetMouseButtonDown(1);
#endif
            if (Move.sqrMagnitude > 1f) Move.Normalize();
        }

#if ENABLE_INPUT_SYSTEM
        static void ReadSlot(int i, UnityEngine.InputSystem.Controls.KeyControl a, UnityEngine.InputSystem.Controls.KeyControl b)
        {
            SlotDown[i] = (a != null && a.wasPressedThisFrame) || (b != null && b.wasPressedThisFrame);
            SlotHeld[i] = (a != null && a.isPressed) || (b != null && b.isPressed);
            SlotUp[i] = (a != null && a.wasReleasedThisFrame) || (b != null && b.wasReleasedThisFrame);
        }

        static void PadSlot(int i, UnityEngine.InputSystem.Controls.ButtonControl b)
        {
            SlotDown[i] |= b.wasPressedThisFrame;
            SlotHeld[i] |= b.isPressed;
            SlotUp[i] |= b.wasReleasedThisFrame;
        }
#endif
    }
}
