using GameSystems.Management;
using GameSystems.Settings;
using UnityEngine;

namespace PiratePack.Rebuilt.Undertow
{
    /// <summary>
    /// Shows the vanity bumpers on the robot select model. The game only swaps them on the match robot.
    /// </summary>
    public class VanityPreview : MonoBehaviour
    {
        [SerializeField] private GameObject[] normalBumpers;
        [SerializeField] private GameObject[] vanityBumpers;

        private void OnEnable() => Apply();

        // The checkbox can change while the model is on screen.
        private void Update() => Apply();

        private void Apply()
        {
            var settings = MatchManager.Instance?.MatchSettings;
            // Matches the spawner, which ignores vanity outside singleplayer.
            var show = settings is { gameMode: GameMode.Singleplayer } &&
                       settings.playerSettings is { Count: > 0 } && settings.playerSettings[0].useVanity;
            foreach (var bumper in normalBumpers)
                if (bumper.activeSelf == show) bumper.SetActive(!show);
            foreach (var bumper in vanityBumpers)
                if (bumper.activeSelf != show) bumper.SetActive(show);
        }
    }
}
