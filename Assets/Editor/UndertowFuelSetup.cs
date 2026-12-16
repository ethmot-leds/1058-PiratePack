using System;
using System.Linq;
using Games.Rebuilt.GamePieceSystem;
using PiratePack.Rebuilt.Undertow;
using RobotFramework.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

internal static class UndertowFuelSetup
{
    private const string Folder = "Assets/Prefabs/Games/Rebuilt/Robots/Mods/PiratePack/Undertow";
    private const string PrefabPath = Folder + "/Undertow.prefab";
    private const string ScenePath = Folder + "/Undertow Practice.unity";

    [MenuItem("Tools/Modding/Install Undertow Fuel Mechanisms %#F9")]
    private static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode ||
            !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        var prefab = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            WireRobot(prefab);
            if (!prefab.GetComponent<RebuiltRobotGamePieceController>())
                prefab.AddComponent<RebuiltRobotGamePieceController>();
            PrefabUtility.SaveAsPrefabAsset(prefab, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefab);
        }

        var scene = EditorSceneManager.OpenScene(ScenePath);
        var practiceRobot = scene.GetRootGameObjects().Single(root => root.name == "Undertow Practice Robot");
        var model = practiceRobot.transform.Find("V4 Top Level") ?? practiceRobot.transform
            .Cast<Transform>().Single(child => child.GetComponentInChildren<MeshRenderer>(true));
        if (PrefabUtility.IsPartOfPrefabInstance(model))
            PrefabUtility.UnpackPrefabInstance(model.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        WireRobot(practiceRobot);
        if (!scene.GetRootGameObjects().Any(root => root.name == "Practice Fuel"))
        {
            var fuelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Games/Rebuilt/Fuel.prefab");
            var pile = new GameObject("Practice Fuel").transform;
            for (int i = 0; i < 10; i++)
            {
                var fuel = (GameObject)PrefabUtility.InstantiatePrefab(fuelPrefab, scene);
                fuel.transform.SetParent(pile);
                fuel.transform.position = new Vector3((i % 5 - 2) * 0.22f, 0.12f, 1.1f + i / 5 * 0.3f);
            }
        }
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = practiceRobot;
        Debug.Log("Undertow fuel controls wired into the prefab and practice scene.");
    }

    private static void WireRobot(GameObject robot)
    {
        if (robot.GetComponent<UndertowFuelControls>())
            return;

        var parts = robot.GetComponentsInChildren<Transform>(true);
        var intakeModel = Named(parts, "Intake V4 TLA <");
        var hopper = Named(parts, "HopperV3 <");
        var indexer = Named(parts, "V4IndexerAssy <");
        var cannon = Named(parts, "Overboard - Cannon Top Level <");
        var intakeMeshes = Meshes(intakeModel, "CFRoller");
        var intakeAxis = intakeMeshes.OrderBy(mesh => mesh.bounds.center.y).First().bounds.center;
        var upperRoller = intakeMeshes.OrderByDescending(mesh => mesh.bounds.center.y).First().bounds.center;
        var chassis = robot.GetComponent<Rigidbody>();
        var intakePivot = GetOrAdd<GenericJoint>(intakeModel.gameObject);
        var hinge = intakeModel.GetComponent<ConfigurableJoint>();
        hinge.connectedBody = chassis;
        hinge.anchor = intakeModel.InverseTransformPoint(intakeAxis);
        hinge.axis = intakeModel.InverseTransformDirection(robot.transform.right);
        hinge.xMotion = hinge.yMotion = hinge.zMotion = ConfigurableJointMotion.Locked;
        hinge.angularYMotion = hinge.angularZMotion = ConfigurableJointMotion.Locked;
        hinge.angularXMotion = ConfigurableJointMotion.Limited;
        bool frontPositive = Vector3.Dot(upperRoller - intakeAxis, robot.transform.forward) >= 0f;
        float deploy = frontPositive ? 112f : -112f;
        hinge.lowAngularXLimit = new SoftJointLimit { limit = Mathf.Min(0f, -deploy) - 3f };
        hinge.highAngularXLimit = new SoftJointLimit { limit = Mathf.Max(0f, -deploy) + 3f };
        intakeModel.GetComponent<Rigidbody>().mass = 3f;
        foreach (var oldRoller in robot.GetComponentsInChildren<GenericRoller>(true))
        {
            var part = oldRoller.gameObject;
            UnityEngine.Object.DestroyImmediate(oldRoller);
            UnityEngine.Object.DestroyImmediate(part.GetComponent<HingeJoint>());
            UnityEngine.Object.DestroyImmediate(part.GetComponent<Rigidbody>());
        }
        var mechanisms = GetOrAdd<UndertowIntakeHopperController>(robot);
        var settings = new SerializedObject(mechanisms);
        settings.FindProperty("intakePivot").objectReferenceValue = intakePivot;
        settings.FindProperty("retractedHeight").floatValue = 0f;
        settings.FindProperty("middleHeight").floatValue = deploy * 0.35f;
        settings.FindProperty("deployedHeight").floatValue = deploy;
        settings.FindProperty("bumpHeight").floatValue = deploy * 0.65f;
        settings.FindProperty("intakeRollers").objectReferenceValue = AddGroup(intakeModel,
            intakeMeshes.OrderByDescending(m => m.bounds.center.y).ToArray(), robot.transform, frontPositive, intake: true);
        settings.FindProperty("hopperConveyor").objectReferenceValue = AddGroup(hopper, Meshes(hopper, "CFRoller"), robot.transform, frontPositive);
        settings.ApplyModifiedPropertiesWithoutUndo();

        var hoodPanels = Meshes(cannon, "Moving Hood");
        var hood = new GameObject("Adjustable Hood").transform;
        hood.SetParent(cannon, false);
        hood.position = hoodPanels.Select(panel => panel.bounds.center).Aggregate(Vector3.zero, (sum, point) => sum + point) / hoodPanels.Length;
        hood.rotation = robot.transform.rotation;
        foreach (var panel in hoodPanels)
            panel.transform.SetParent(hood, true);

        var indexerMeshes = Meshes(indexer, "CFRoller");
        var cannonShafts = cannon.GetComponentsInChildren<Transform>(true)
            .Where(part => part.name.StartsWith("FlyWheelOuterShaft", StringComparison.OrdinalIgnoreCase))
            .Select(part => part.GetComponentsInChildren<Renderer>(true).OrderByDescending(renderer => renderer.bounds.size.sqrMagnitude).First())
            .ToArray();
        if (cannonShafts.Length != 4)
            throw new InvalidOperationException($"Expected four cannon wheels, found {cannonShafts.Length}.");
        var indexerGroup = AddGroup(indexer, indexerMeshes, robot.transform, frontPositive);
        var cannonGroup = AddGroup(cannon, cannonShafts, robot.transform, frontPositive, true);
        var controls = new SerializedObject(robot.AddComponent<UndertowFuelControls>());
        controls.FindProperty("intake").objectReferenceValue = mechanisms;
        controls.FindProperty("indexer").objectReferenceValue = indexerGroup;
        controls.FindProperty("cannon").objectReferenceValue = cannonGroup;
        controls.FindProperty("hood").objectReferenceValue = hood;
        controls.ApplyModifiedPropertiesWithoutUndo();
    }

    private static RollerGroup AddGroup(Transform parent, Renderer[] surfaces, Transform robot, bool flip, bool shooter = false, bool intake = false)
    {
        var group = GetOrAdd<RollerGroup>(parent.gameObject);
        var data = new SerializedObject(group);
        var entries = data.FindProperty("rollers");
        entries.arraySize = surfaces.Length;
        for (int i = 0; i < surfaces.Length; i++)
        {
            var surface = surfaces[i];
            var rollerObject = new GameObject($"Fuel Roller {i + 1}");
            rollerObject.transform.SetParent(parent, false);
            rollerObject.transform.SetPositionAndRotation(surface.bounds.center, robot.rotation);
            var roller = rollerObject.AddComponent<InteractionRoller>();
            var rollerData = new SerializedObject(roller);
            rollerData.FindProperty("radius").floatValue = shooter ? 2.0f : 1.55f;
            rollerData.FindProperty("length").floatValue = shooter ? 1.5f : 19.5f;
            rollerData.FindProperty("maxSquish").floatValue = shooter ? 0.65f : 1.25f;
            rollerData.FindProperty("rpm").floatValue = 0f;
            rollerData.FindProperty("ignoreLayers").intValue = ~LayerMask.GetMask("GamePiece1");
            if (shooter)
                rollerData.FindProperty("motor").enumValueIndex = (int)InteractionRoller.RollerMotor.Shooter;
            rollerData.ApplyModifiedPropertiesWithoutUndo();
            var entry = entries.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("GenRoller").objectReferenceValue = null;
            entry.FindPropertyRelative("IntRoller").objectReferenceValue = roller;
            entry.FindPropertyRelative("Multiplier").floatValue = 1f;
            entry.FindPropertyRelative("flipped").boolValue = intake && i == 0 ? !flip : flip;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        return group;
    }

    private static Renderer[] Meshes(Transform parent, string prefix)
    {
        var meshes = parent.GetComponentsInChildren<MeshRenderer>(true)
            .Where(mesh => mesh.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
        return meshes.Length > 0 ? meshes : throw new InvalidOperationException($"No {prefix} meshes under {parent.name}.");
    }

    private static Transform Named(Transform[] parts, string prefix) =>
        parts.Single(part => part.name.StartsWith(prefix, StringComparison.Ordinal));

    private static T GetOrAdd<T>(GameObject obj) where T : Component =>
        obj.TryGetComponent<T>(out var component) ? component : obj.AddComponent<T>();
}
