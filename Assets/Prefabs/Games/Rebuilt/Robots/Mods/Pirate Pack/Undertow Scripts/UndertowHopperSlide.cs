using UnityEngine;

namespace PiratePack.Rebuilt.Undertow
{
    // Runtime assembly keeps the practice robot and the packaged robot identical.
    internal sealed class UndertowHopperSlide
    {
        private const float Travel = 0.265f;
        private const float Half = Travel / 2f;
        private const float Front = 0.630f;
        private readonly ConfigurableJoint slide;
        private readonly Transform intakeAssembly;
        private bool contactsConfigured;
        private readonly CapsuleCollider pusher;
        public bool ClearedIntake { get; private set; }

        public UndertowHopperSlide(Rigidbody chassis, Transform intake, Transform mouth)
        {
            var root = chassis.transform;
            intakeAssembly = intake;
            var carriage = new GameObject("Hopper Extension");
            carriage.layer = root.gameObject.layer;
            var frame = carriage.transform;
            frame.SetParent(root, false);
            frame.localPosition = Vector3.forward * Front;
            foreach (var mesh in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                // Four of the crown sections belong to the fixed inner box.
                if (mesh.name.StartsWith("Extendable Hopper ") ||
                    (mesh.name.StartsWith("Hopper Extension Crown") &&
                     root.InverseTransformPoint(mesh.bounds.center).z > 0.30f))
                    mesh.transform.SetParent(frame, true);
            }
            frame.localPosition -= Vector3.forward * Travel;
            var body = carriage.AddComponent<Rigidbody>();
            body.mass = 2.5f;
            body.interpolation = chassis.interpolation;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.solverIterations = 16;
            body.solverVelocityIterations = 6;
            body.velocity = chassis.GetPointVelocity(body.position);
            body.angularVelocity = chassis.angularVelocity;

            void Panel(Vector3 center, Vector3 size)
            {
                var panel = carriage.AddComponent<BoxCollider>();
                panel.center = center;
                panel.size = size;
            }
            Panel(new Vector3(0, 0.38f, 0), new Vector3(0.735f, 0.36f, 0.025f));
            foreach (float x in new[] { -0.36f, 0.36f })
                Panel(new Vector3(x, 0.39f, -0.275f), new Vector3(0.018f, 0.34f, 0.56f));

            slide = carriage.AddComponent<ConfigurableJoint>();
            slide.connectedBody = chassis;
            slide.autoConfigureConnectedAnchor = false;
            slide.anchor = Vector3.up * 0.38f;
            slide.connectedAnchor = new Vector3(0, 0.38f, Front - Half);
            slide.axis = Vector3.forward;
            slide.secondaryAxis = Vector3.up;
            slide.xMotion = ConfigurableJointMotion.Limited;
            slide.yMotion = slide.zMotion = ConfigurableJointMotion.Locked;
            slide.angularXMotion = slide.angularYMotion = slide.angularZMotion = ConfigurableJointMotion.Locked;
            slide.linearLimit = new SoftJointLimit { limit = Half };
            slide.enableCollision = false;
            // Passive rail resistance only. No position spring or commanded travel.
            slide.xDrive = new JointDrive { positionDamper = 900f, maximumForce = 55f };

            // The roller's squishable fuel core is much smaller than its outside
            // diameter. Give the roller a separate rigid contact for the carriage.
            var contact = new GameObject("Hopper contact");
            contact.layer = carriage.layer;
            contact.transform.SetParent(mouth, false);
            pusher = contact.AddComponent<CapsuleCollider>();
            pusher.direction = 0;
            pusher.height = 0.495f;
            pusher.radius = 0.029f;
            pusher.excludeLayers = ~(1 << carriage.layer);
            pusher.sharedMaterial = ContactMaterial;
            intake.GetComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        private static readonly PhysicMaterial ContactMaterial = new PhysicMaterial("Hopper contact")
        {
            dynamicFriction = 0f, staticFriction = 0f,
            frictionCombine = PhysicMaterialCombine.Minimum
        };

        public void Update()
        {
            // InteractionRoller adds its solid cores in Start. Wait until all
            // Start callbacks have run before filtering internal contacts.
            if (!contactsConfigured)
            {
                var rollers = intakeAssembly.GetComponentsInChildren<Collider>();
                foreach (var panel in slide.GetComponents<BoxCollider>())
                    foreach (var other in rollers)
                        if (other != pusher) Physics.IgnoreCollision(panel, other);
                contactsConfigured = true;
            }
            if (slide.transform.localPosition.z >= Front - 0.01f)
                ClearedIntake = true;
        }
    }
}
