using System;
using System.Linq;
using Games.Rebuilt.Robots;
using PiratePack.Rebuilt.Undertow;
using RobotFramework;
using RobotFramework.Components;
using UnityEditor;
using static PiratePackPaths;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class OverboardSetup
{
    const string Folder = Pack + "Overboard/";
    const string Practice = Folder + "Overboard Practice.unity";

    [MenuItem("Tools/Modding/Create Overboard %&#o")]
    static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().isDirty) return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Practice))
        {
            EditorSceneManager.OpenScene(Practice);
            return;
        }
        Generate();
    }

    internal static void Generate()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Models/Overboard.fbx");
        if (!model) throw new InvalidOperationException("Import Overboard.fbx first.");
        var scene = EditorSceneManager.OpenScene(UndertowPractice);
        // Work in a copy. Keep the source scene intact on failed imports.
        var practice = scene.GetRootGameObjects().Single(o => o.name == "Undertow Practice Robot");
        Rig(practice, model);
        practice.name = "Overboard Practice Robot";
        PiratePackPreloads.LoadPractice(practice);
        if (!EditorSceneManager.SaveScene(scene, Practice)) throw new InvalidOperationException(Practice);

        var robot = PrefabUtility.LoadPrefabContents(UndertowPrefab);
        GameObject asset;
        try
        {
            Rig(robot, model);
            robot.name = "Overboard";
            robot.tag = "BlueRobot";
            PiratePackPreloads.LoadRobot(robot);
            asset = PrefabUtility.SaveAsPrefabAsset(robot, Folder + "Overboard.prefab");
        }
        finally { PrefabUtility.UnloadPrefabContents(robot); }
        if (!asset) throw new InvalidOperationException("Failed to save Overboard");
        var menu = Visual(model, "MainMenu");
        var spawn = Visual(model, "SpawnSelect");
        foreach (var item in new[] { asset, menu, spawn })
            AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(item)).assetBundleName = "rebuilt_pirate_pack_assets";
        var team = AssetDatabase.LoadAssetAtPath<RebuiltRobotMetadataSO>(Team + ".asset");
        var data = new SerializedObject(team);
        var variants = data.FindProperty("alternateRobots");
        int index = team.AlternateRobots.ToList().FindIndex(v => v.DisplayName == "Overboard");
        if (index < 0) { index = variants.arraySize; variants.arraySize++; }
        var variant = variants.GetArrayElementAtIndex(index);
        variant.FindPropertyRelative("displayName").stringValue = "Overboard";
        variant.FindPropertyRelative("robotPrefab").objectReferenceValue = asset;
        variant.FindPropertyRelative("mainMenuPrefab").objectReferenceValue = menu;
        variant.FindPropertyRelative("spawnSelectionPrefab").objectReferenceValue = spawn;
        variant.FindPropertyRelative("preloadGamePiece").objectReferenceValue = team.RobotPreloadGamePiece;
        data.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = practice;
        SceneView.lastActiveSceneView?.FrameSelected();
        Debug.Log("Overboard registered with practice, match and selection models");
    }

    static MeshRenderer[] Fabric(GameObject visual) => visual.GetComponentsInChildren<MeshRenderer>(true)
        .Where(r => r.name.StartsWith("Fabric Left") || r.name.StartsWith("Fabric Right")).ToArray();

    // Overboard has an open hopper. The shared slide adds a ceiling only
    // when it finds Undertow's net on the copied rig.
    static void RemoveNet(Transform root)
    {
        var net = root.Find("Hopper Net");
        if (net) Object.DestroyImmediate(net.gameObject);
    }

    static GameObject Visual(GameObject model, string suffix)
    {
        var root = PrefabUtility.LoadPrefabContents(Team + suffix + ".prefab");
        try
        {
            RemoveNet(root.transform);
            Object.DestroyImmediate(root.transform.Find("Undertow Visual").gameObject);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.scene);
            visual.name = "Overboard Visual";
            visual.transform.SetParent(root.transform, false);
            if (root.TryGetComponent<SpawnpointSelectionSettings>(out var settings))
                settings.bumperMeshes = Fabric(visual);
            root.name = "Overboard" + suffix;
            return PrefabUtility.SaveAsPrefabAsset(root, Folder + root.name + ".prefab");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void Rig(GameObject robot, GameObject model)
    {
        var root = robot.transform;
        RemoveNet(root);
        var rotation = root.rotation;
        root.rotation = Quaternion.identity;
        // The V3 export lacks an RSL. Reuse the installed 1058 lamp.
        var lamp = robot.GetComponent<RobotBase>().RSLSettings.RSLMesh;
        lamp.transform.SetParent(root, true);
        Object.DestroyImmediate(root.Find("Undertow").gameObject);
        var visual = Object.Instantiate(model, root, false);
        visual.name = "Overboard";
        var parts = visual.GetComponentsInChildren<Transform>(true);
        Transform Part(string prefix) => parts.Single(t => t.name.StartsWith(prefix, StringComparison.Ordinal));
        var arm = Part("Intake V3 TLA <");
        var hopper = Part("HopperV3 <");
        var cannon = Part("Cannon V3 <");
        var indexer = Part("IndexerShaft <");
        var rollers = arm.GetComponentsInChildren<MeshRenderer>().Where(m => m.name.StartsWith("CFRoller"))
            .OrderBy(m => m.bounds.center.y).ToArray();
        var pin = Part("IntakePivotRoller <").GetComponentsInChildren<MeshRenderer>()
            .Single(m => m.name.StartsWith("CFRoller")).bounds.center;
        Debug.Log($"Overboard arm pin {root.InverseTransformPoint(pin):F3} mouth {root.InverseTransformPoint(rollers[0].bounds.center):F3}");
        if (root.InverseTransformPoint(pin).z < 0.25f) throw new InvalidOperationException("Check V3 axis conversion.");
        // The V3 export is partway down. Keep the stowed zero independent
        // of the calibrated floor pickup angle.
        arm.RotateAround(pin, root.right, -87f);
        var pivot = arm.gameObject.AddComponent<GenericJoint>();
        arm.GetComponent<Rigidbody>().mass = 3f;
        var hinge = arm.GetComponent<ConfigurableJoint>();
        hinge.connectedBody = robot.GetComponent<Rigidbody>();
        hinge.anchor = arm.InverseTransformPoint(pin);
        hinge.axis = arm.InverseTransformDirection(root.right);
        hinge.secondaryAxis = arm.InverseTransformDirection(root.up);
        hinge.xMotion = hinge.yMotion = hinge.zMotion = ConfigurableJointMotion.Locked;
        hinge.angularYMotion = hinge.angularZMotion = ConfigurableJointMotion.Locked;
        hinge.angularXMotion = ConfigurableJointMotion.Limited;
        var mech = new SerializedObject(robot.GetComponent<UndertowIntakeHopperController>());
        mech.FindProperty("robotName").stringValue = "Overboard";
        mech.FindProperty("intakePivot").objectReferenceValue = pivot;
        mech.FindProperty("startingAngle").floatValue = -18f;
        mech.FindProperty("deployedHeight").floatValue = 111f;
        // The inner V3 rollers form one continuous belt. Additional solid
        // cores across its lift path would pin fuel against the hopper.
        mech.FindProperty("intakeRollers").objectReferenceValue = UndertowFuelSetup.AddGroup(arm, rollers.Take(1).ToArray(), root, true, intake:true);
        mech.FindProperty("hopperConveyor").objectReferenceValue = UndertowFuelSetup.AddGroup(hopper,
            hopper.GetComponentsInChildren<Renderer>().Where(m => m.name.StartsWith("CFRoller")).ToArray(), root, true);
        mech.ApplyModifiedPropertiesWithoutUndo();

        var panels = cannon.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("Moving Hood")).ToArray();
        var shafts = parts.Where(t => t.name.StartsWith("FlyWheel") && t.name.Contains("Shaft") && t.name.Contains("<"))
            .Select(t => t.GetComponentsInChildren<MeshRenderer>().OrderByDescending(r => r.bounds.size.sqrMagnitude).First()).ToArray();
        if (shafts.Length != 4 || panels.Length != 4) throw new InvalidOperationException("Expected four V3 lanes");
        var hood = new GameObject("Adjustable Hood").transform;
        SceneManager.MoveGameObjectToScene(hood.gameObject, robot.scene);
        hood.SetParent(cannon, false);
        hood.rotation = root.rotation;
        hood.position = panels.Aggregate(Vector3.zero, (sum, p) => sum + p.bounds.center) / panels.Length;
        foreach (var panel in panels) panel.transform.SetParent(hood, true);
        var controls = new SerializedObject(robot.GetComponent<UndertowFuelControls>());
        controls.FindProperty("hood").objectReferenceValue = hood;
        controls.FindProperty("forwardShot").boolValue = true;
        controls.FindProperty("arcClearance").floatValue = 0.85f;
        controls.FindProperty("indexer").objectReferenceValue = UndertowFuelSetup.AddGroup(indexer,
            indexer.GetComponentsInChildren<Renderer>().Where(r => r.name.StartsWith("CFRoller")).ToArray(), root, true);
        controls.FindProperty("cannon").objectReferenceValue = UndertowFuelSetup.AddGroup(cannon, shafts, root, false, true);
        controls.ApplyModifiedPropertiesWithoutUndo();
        var drive = new SerializedObject(robot.GetComponent<UndertowDriveController>());
        drive.FindProperty("shooterYaw").floatValue = 0;
        drive.ApplyModifiedPropertiesWithoutUndo();
        var bumper = robot.GetComponent<BoxCollider>();
        bumper.size = new Vector3(0.903f, 0.215f, 0.839f);
        bumper.center = Vector3.up * 0.1675f;
        var data = new SerializedObject(robot.GetComponent<RobotBase>());
        var fabric = Fabric(visual);
        if (fabric.Length != 2) throw new InvalidOperationException("Missing V3 bumper fabric");
        for (int i = 0; i < 2; i++) data.FindProperty("bumpers.bumperMeshes").GetArrayElementAtIndex(i).objectReferenceValue = fabric[i];
        data.FindProperty("RSLSettings.RSLMesh").objectReferenceValue = lamp;
        data.ApplyModifiedPropertiesWithoutUndo();
        root.rotation = rotation;
    }
}
