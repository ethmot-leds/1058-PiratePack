using MoSimCore.BaseClasses.GameManagement;
using MoSimCore.Enums;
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
    }
}
