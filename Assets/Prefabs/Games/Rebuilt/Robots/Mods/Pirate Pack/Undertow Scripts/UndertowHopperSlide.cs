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
        public UndertowNet Net { get; }
        public bool ClearedIntake { get; private set; }

        private static bool RidesOnExtension(Transform root, MeshRenderer mesh)
        {
            string part = mesh.name;
            if (part.StartsWith("Extendable Hopper ", System.StringComparison.Ordinal) ||
                part.StartsWith("Sliding Hook ", System.StringComparison.Ordinal) ||
                part.StartsWith("IntaketoHopper Guide", System.StringComparison.Ordinal))
                return true;

            // Front and rear anchors share a CAD name. Only the front pair
            // are mounted on the moving panel, 8 mm behind its face.
            return part.StartsWith("Surgical Tubing Ziptie Mounts", System.StringComparison.Ordinal) &&
                   Mathf.Abs(root.InverseTransformPoint(mesh.bounds.center).z - Front) < 0.03f;
        }

        // Robot-local height of the front hopper plate's top edge.
        private static float PlateTop(Transform root)
        {
            float top = 0f;
            foreach (var mesh in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mesh.name.StartsWith("Extendable Hopper Front", System.StringComparison.Ordinal)) continue;
                var box = mesh.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = box.center + Vector3.Scale(box.extents,
                        new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    top = Mathf.Max(top, root.InverseTransformPoint(mesh.transform.TransformPoint(corner)).y);
                }
            }
            return top;
        }

        public UndertowHopperSlide(Rigidbody chassis, Transform intake, Transform mouth)
        {
            var root = chassis.transform;
            var net = root.Find("Hopper Net");
            if (net)
            {
                Net = new UndertowNet(net);
                // A continuous backstop limits stretch under a full load. Never
                // let the net collide with the intake, chassis, or field.
                net.gameObject.layer = root.gameObject.layer;
                var cover = net.gameObject.AddComponent<BoxCollider>();
                cover.center = new Vector3(0f, 0.061f, 0.5f);
                cover.size = new Vector3(0.707f, 0.012f, 1f);
                cover.excludeLayers = ~LayerMask.GetMask("GamePiece1", "GamePieceAlt");
                cover.sharedMaterial = ContactMaterial;
            }
            intakeAssembly = intake;
            var carriage = new GameObject("Hopper Extension");
            carriage.layer = root.gameObject.layer;
            var frame = carriage.transform;
            frame.SetParent(root, false);
            frame.localPosition = Vector3.forward * Front;
            // Attach at full extension before retracting. The pins and rear
            // tubing anchors stay on the fixed frame while the hooks ride the rails.
            foreach (var part in root.GetComponentsInChildren<Transform>(true))
            {
                if (part.name.StartsWith("Overboard Decal <", System.StringComparison.Ordinal) ||
                    (part.TryGetComponent<MeshRenderer>(out var mesh) && RidesOnExtension(root, mesh)))
                    part.SetParent(frame, true);
            }
            frame.localPosition -= Vector3.forward * Travel;
            Net?.BeginStep(frame.localPosition.z);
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
            const float panelTop = 0.56f;
            Panel(new Vector3(0, 0.38f, 0), new Vector3(0.735f, 0.36f, 0.025f));
            // A taller front plate has to hit the trench. Fuel ignores the added
            // height so shots over the plate are unchanged.
            float plateTop = PlateTop(root);
            if (plateTop > panelTop)
            {
                var upper = carriage.AddComponent<BoxCollider>();
                upper.center = new Vector3(0f, (panelTop + plateTop) / 2f, 0f);
                upper.size = new Vector3(0.735f, plateTop - panelTop, 0.025f);
                upper.excludeLayers = LayerMask.GetMask("GamePiece1", "GamePieceAlt");
            }
            // The deployed roller drops below the front panel. Continue its
            // contact face down the rail so the carriage cannot cross the roller
            // and trap it outside. Leave the opening clear for fuel and the field.
            var stop = carriage.AddComponent<BoxCollider>();
            stop.center = new Vector3(0f, 0.12f, 0f);
            stop.size = new Vector3(0.48f, 0.20f, 0.025f);
            stop.excludeLayers = ~(1 << carriage.layer);
            stop.sharedMaterial = ContactMaterial;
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

        public float FrontPosition => Mathf.Clamp(slide.transform.localPosition.z, Front - Travel, Front);

        public void Update()
        {
            Net?.BeginStep(FrontPosition);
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
