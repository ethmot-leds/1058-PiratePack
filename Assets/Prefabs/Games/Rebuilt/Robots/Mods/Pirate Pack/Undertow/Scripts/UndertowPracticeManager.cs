using System.Collections;
using Games.Rebuilt.GameManagement;
using MoSimCore.BaseClasses.GameManagement;
using MoSimCore.Enums;
using UnityEngine;

namespace PiratePack.Rebuilt.Undertow
{
    [DefaultExecutionOrder(-200)]
    [RequireComponent(typeof(RebuiltTimerManager))]
    public sealed class UndertowPracticeManager : BaseGameManager
    {
        [SerializeField] private Rigidbody robot;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;

        protected override void Awake()
        {
            spawnPosition = robot.position;
            spawnRotation = robot.rotation;
            base.Awake();
            TimerManager.PauseTimer();
        }

        protected override void InitializeComponents()
        {
            TimerManager = GetComponent<RebuiltTimerManager>();
        }

        protected override void OnGameStateChanged(GameState gameState) { }

        public override IEnumerator ResetMatch()
        {
            robot.position = spawnPosition;
            robot.rotation = spawnRotation;
            robot.velocity = Vector3.zero;
            robot.angularVelocity = Vector3.zero;
            yield break;
        }

        protected override IEnumerator PerformGameSpecificReset() => ResetMatch();
    }
}
