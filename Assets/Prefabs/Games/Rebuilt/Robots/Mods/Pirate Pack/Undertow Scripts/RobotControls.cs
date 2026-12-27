using MoSimCore.BaseClasses.GameManagement;
using MoSimCore.Enums;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PiratePack.Rebuilt.Undertow
{
    internal static class RobotControls
    {
        public static bool RobotEnabled => BaseGameManager.Instance != null &&
                                           BaseGameManager.Instance.RobotState == RobotState.Enabled;

        public static Keyboard PairedKeyboard(PlayerInput player)
        {
            foreach (var device in player.devices)
                if (device is Keyboard keyboard)
                    return keyboard;
            return null;
        }

        /// <summary>Intake (Shift) held while the driver is asking to move.</summary>
        public static bool HoldingIntakeOnTheMove(PlayerInput player)
        {
            if (!RobotEnabled || !player || !player.inputIsActive) return false;
            var map = player.currentActionMap;
            var keyboard = PairedKeyboard(player);
            bool held = map?.FindAction("Intake")?.IsPressed() == true ||
                        (keyboard != null && keyboard.shiftKey.isPressed);
            var move = map?.FindAction("Translate")?.ReadValue<Vector2>() ?? Vector2.zero;
            return held && move.sqrMagnitude > 0.0025f;
        }
    }
}
