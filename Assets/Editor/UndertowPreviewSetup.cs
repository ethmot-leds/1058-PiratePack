using System;
using System.Linq;
using Games.Rebuilt.Components;
using Games.Rebuilt.Robots;
using PiratePack.Rebuilt.Undertow;
using RobotFramework.Components;
using RobotFramework.Controllers.Drivetrain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

internal static class UndertowPreviewSetup
{
    private const string Folder = "Assets/Prefabs/Games/Rebuilt/Robots/Mods/PiratePack/Undertow";
    private const string PrefabPath = Folder + "/Undertow.prefab";
    private const string ScenePath = Folder + "/Undertow Preview.unity";

    [MenuItem("Tools/Modding/Open Undertow Preview")]
    private static void OpenPreview()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
        {
            EditorSceneManager.OpenScene(ScenePath);
            FrameRobot();
            return;
        }

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Models/Undertow.fbx");
        if (!model)
            throw new InvalidOperationException("Import Undertow.fbx before creating the preview.");

        var preview = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var robot = new GameObject("Undertow");
        // The Rebuilt components expect a live match. The preview is for inspecting
        // the model and serialized component references in the Unity editor.
        robot.SetActive(false);
        var chassis = robot.AddComponent<Rigidbody>();
        var input = robot.AddComponent<PlayerInput>();
        input.actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Controls/Rebuilt.inputactions");
        input.defaultActionMap = "Robot";
        robot.AddComponent<RebuiltRobotBase>();
        robot.AddComponent<BoxCollider>();
        var drive = robot.AddComponent<DriveController>();
        var aim = robot.AddComponent<RebuiltAutoAimController>();
        var controls = robot.AddComponent<UndertowDriveController>();
        var mechanisms = robot.AddComponent<UndertowIntakeHopperController>();
        SetReference(controls, "autoAim", aim);

        var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, preview);
        PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        visual.transform.SetParent(robot.transform, false);
        var parts = visual.GetComponentsInChildren<Transform>(true);
        var intake = parts.Single(part => part.name.StartsWith("Intake V4 TLA <", StringComparison.Ordinal));
        var hopper = parts.Single(part => part.name.StartsWith("HopperV3 <", StringComparison.Ordinal));
        var drivetrain = parts.Single(part => part.name.StartsWith("OverBoard Drivetrain TLA <", StringComparison.Ordinal));
        SetReference(drive, "drivetrainParent", drivetrain.gameObject);
        var pivot = intake.gameObject.AddComponent<GenericJoint>();
        intake.GetComponent<ConfigurableJoint>().connectedBody = chassis;
        SetReference(mechanisms, "intakePivot", pivot);
        SetReference(mechanisms, "intakeRollers", AddRollers(intake));
        SetReference(mechanisms, "hopperConveyor", AddRollers(hopper));

        var prefab = PrefabUtility.SaveAsPrefabAsset(robot, PrefabPath);
        if (!prefab)
            throw new InvalidOperationException("Unity could not save the Undertow prefab.");
        // Keep a visible model instance in the preview and the component rig
        // beside it for inspection without running match-dependent physics.
        UnityEngine.Object.DestroyImmediate(robot);
        var previewModel = (GameObject)PrefabUtility.InstantiatePrefab(model, preview);
        previewModel.name = "Undertow Visual";
        PrefabUtility.InstantiatePrefab(prefab, preview);

        var bounds = previewModel.GetComponentsInChildren<Renderer>()
            .Select(renderer => renderer.bounds)
            .Aggregate((combined, next) => { combined.Encapsulate(next); return combined; });
        var camera = preview.GetRootGameObjects().Select(root => root.GetComponent<Camera>()).FirstOrDefault(item => item);
        if (camera)
        {
            camera.transform.position = bounds.center + new Vector3(1.6f, 1.15f, -1.8f);
            camera.transform.LookAt(bounds.center);
        }
        EditorSceneManager.SaveScene(preview, ScenePath);
        FrameRobot();
    }

    private static RollerGroup AddRollers(Transform assembly)
    {
        var group = assembly.gameObject.AddComponent<RollerGroup>();
        var rollers = assembly.GetComponentsInChildren<MeshFilter>(true)
            .Where(mesh => mesh.name.StartsWith("CFRoller", StringComparison.OrdinalIgnoreCase))
            .Select(mesh => mesh.gameObject.AddComponent<GenericRoller>())
            .ToArray();
        var serialized = new SerializedObject(group);
        var entries = serialized.FindProperty("rollers");
        entries.arraySize = rollers.Length;
        for (int index = 0; index < rollers.Length; index++)
        {
            var entry = entries.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("GenRoller").objectReferenceValue = rollers[index];
            entry.FindPropertyRelative("Multiplier").floatValue = 1f;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return group;
    }

    private static void SetReference(Component component, string property, UnityEngine.Object value)
    {
        var serialized = new SerializedObject(component);
        serialized.FindProperty(property).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void FrameRobot()
    {
        var robot = GameObject.Find("Undertow Visual");
        if (!robot)
            return;
        Selection.activeGameObject = robot;
        SceneView.lastActiveSceneView?.FrameSelected();
    }
}
