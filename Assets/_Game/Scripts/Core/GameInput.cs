using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ForestSurvival
{
    /// <summary>Yeni ve eski Input sistemleriyle çalışan küçük bir giriş katmanı.</summary>
    public static class GameInput
    {
#if ENABLE_INPUT_SYSTEM
        static Keyboard K => Keyboard.current;
        static Mouse M => Mouse.current;

        public static Vector2 Move()
        {
            if (K == null) return Vector2.zero;
            float x = (K.dKey.isPressed ? 1 : 0) - (K.aKey.isPressed ? 1 : 0);
            float y = (K.wKey.isPressed ? 1 : 0) - (K.sKey.isPressed ? 1 : 0);
            return new Vector2(x, y);
        }

        public static Vector2 Look() => M == null ? Vector2.zero : M.delta.ReadValue() * 0.1f;
        public static bool Sprint() => K != null && K.leftShiftKey.isPressed;
        public static bool InteractHeld() => K != null && K.eKey.isPressed;
        public static bool InteractDown() => K != null && K.eKey.wasPressedThisFrame;
        public static bool DrinkDown() => K != null && K.fKey.wasPressedThisFrame;
        public static bool FlashlightDown() => K != null && K.fKey.wasPressedThisFrame;
        public static bool EatDown() => K != null && K.gKey.wasPressedThisFrame;
        public static bool PrimaryDown() => M != null && M.leftButton.wasPressedThisFrame;
        public static bool PrimaryHeld() => M != null && M.leftButton.isPressed;
        public static bool SecondaryDown() => M != null && M.rightButton.wasPressedThisFrame;
        /// <summary>Yandan bakma: Q sola, E sağa (basılıyken). -1..1</summary>
        public static float Lean() => 0f; // yandan bakma kapalı (E = al/bırak)
        public static bool CancelDown() => K != null && (K.escapeKey.wasPressedThisFrame);
        public static bool BuildCancelDown() => K != null && (K.digit0Key.wasPressedThisFrame || (M != null && M.rightButton.wasPressedThisFrame));
        public static bool RotateDown() => K != null && K.rKey.wasPressedThisFrame;
        public static bool DebugSkipDown() => K != null && K.f8Key.wasPressedThisFrame;
        public static bool JumpDown() => K != null && K.spaceKey.wasPressedThisFrame;
        public static bool JournalDown() => K != null && K.jKey.wasPressedThisFrame;
        public static bool CrouchHeld() => K != null && (K.leftCtrlKey.isPressed || K.cKey.isPressed);
        /// <summary>Arkaya bak: V ya da farenin orta tuşu basılıyken.</summary>
        public static bool LookBackHeld() => (K != null && K.vKey.isPressed) || (M != null && M.middleButton.isPressed);

        public static int BuildSlotDown()
        {
            if (K == null) return 0;
            if (K.digit1Key.wasPressedThisFrame) return 1;
            if (K.digit2Key.wasPressedThisFrame) return 2;
            if (K.digit3Key.wasPressedThisFrame) return 3;
            return 0;
        }
#else
        public static Vector2 Move() => new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        public static Vector2 Look() => new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 2f;
        public static bool Sprint() => Input.GetKey(KeyCode.LeftShift);
        public static bool InteractHeld() => Input.GetKey(KeyCode.E);
        public static bool InteractDown() => Input.GetKeyDown(KeyCode.E);
        public static bool DrinkDown() => Input.GetKeyDown(KeyCode.F);
        public static bool FlashlightDown() => Input.GetKeyDown(KeyCode.F);
        public static bool EatDown() => Input.GetKeyDown(KeyCode.G);
        public static bool PrimaryDown() => Input.GetMouseButtonDown(0);
        public static bool PrimaryHeld() => Input.GetMouseButton(0);
        public static bool SecondaryDown() => Input.GetMouseButtonDown(1);
        public static float Lean() => 0f;
        public static bool CancelDown() => Input.GetKeyDown(KeyCode.Escape);
        public static bool BuildCancelDown() => Input.GetKeyDown(KeyCode.Alpha0) || Input.GetMouseButtonDown(1);
        public static bool RotateDown() => Input.GetKeyDown(KeyCode.R);
        public static bool DebugSkipDown() => Input.GetKeyDown(KeyCode.F8);
        public static bool JumpDown() => Input.GetKeyDown(KeyCode.Space);
        public static bool JournalDown() => Input.GetKeyDown(KeyCode.J);
        public static bool CrouchHeld() => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        public static bool LookBackHeld() => Input.GetKey(KeyCode.V) || Input.GetMouseButton(2);

        public static int BuildSlotDown()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) return 1;
            if (Input.GetKeyDown(KeyCode.Alpha2)) return 2;
            if (Input.GetKeyDown(KeyCode.Alpha3)) return 3;
            return 0;
        }
#endif
    }
}
