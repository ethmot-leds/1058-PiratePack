using UnityEngine;

namespace PiratePack.Rebuilt.Undertow
{
    public sealed class UndertowPracticeCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new(0.9f, 1.55f, -2.55f);
        [SerializeField, Min(0f)] private float followTime = 0.16f;
        private Vector3 velocity;

        public void SetTarget(Transform robot) => target = robot;

        private void Start()
        {
            if (target)
                SnapToTarget();
        }

        private void LateUpdate()
        {
            if (!target) return;

            Vector3 destination = target.position + offset;
            if (followTime == 0f || (transform.position - destination).sqrMagnitude > 16f)
            {
                SnapToTarget();
                return;
            }

            transform.position = Vector3.SmoothDamp(transform.position, destination, ref velocity, followTime);
            LookAtRobot();
        }

        private void SnapToTarget()
        {
            velocity = Vector3.zero;
            transform.position = target.position + offset;
            LookAtRobot();
        }

        private void LookAtRobot() => transform.LookAt(target.position + Vector3.up * 0.3f);
    }
}
