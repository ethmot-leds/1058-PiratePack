using System;
using Games.Rebuilt.GamePieceSystem;
using PiratePack.Rebuilt.Undertow;
using RobotFramework;
using RobotFramework.Controllers.Drivetrain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

internal static class UndertowPracticeSetup
{
    private const string Folder = "Assets/Prefabs/Games/Rebuilt/Robots/Mods/PiratePack/Undertow";
    private const string ScenePath = Folder + "/Undertow Practice.unity";
    private const string PrefabPath = Folder + "/Undertow.prefab";
    private const float WheelOffset = 0.264f;
    private const float WheelRadius = 0.0508f;
    private const float WheelCenterHeight = 0.052f;
    private const float SuspensionTravel = 0.07f;

    [MenuItem("Tools/Modding/Open Undertow Practice %#F8")]
    private static void OpenPractice()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
        {
            EditorSceneManager.OpenScene(ScenePath);
            return;
        }

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Models/Undertow.fbx");
        if (!model || !AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath))
            throw new InvalidOperationException("The Undertow model and prefab are required.");

        var prefab = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            ConfigureSwerve(prefab.GetComponent<DriveController>());
            PrefabUtility.SaveAsPrefabAsset(prefab, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefab);
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Practice Floor";
        floor.transform.position = new Vector3(0f, -0.1f, 0f);
        floor.transform.localScale = new Vector3(15f, 0.2f, 7f);

        var robot = new GameObject("Undertow Practice Robot");
        robot.SetActive(false);
        robot.layer = LayerMask.NameToLayer("Robot");
        robot.transform.position = new Vector3(0f, 0.06f, 0f);
        var chassis = robot.AddComponent<Rigidbody>();
        chassis.mass = 55f;
        chassis.interpolation = RigidbodyInterpolation.Interpolate;
        var body = robot.AddComponent<BoxCollider>();
        body.center = new Vector3(0f, 0.18f, 0f);
        body.size = new Vector3(0.79f, 0.19f, 0.79f);
        var input = robot.AddComponent<PlayerInput>();
        input.actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Controls/Rebuilt.inputactions");
        input.defaultActionMap = "Robot";
        robot.AddComponent<EmptyRobotBase>();
        robot.AddComponent<RebuiltRobotGamePieceController>().enabled = false;
        ConfigureSwerve(robot.AddComponent<DriveController>());
        robot.AddComponent<UndertowDriveController>();

        var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
        visual.transform.SetParent(robot.transform, false);
        robot.SetActive(true);

        var practice = new GameObject("Practice Mode").AddComponent<UndertowPracticeManager>();
        var managerSettings = new SerializedObject(practice);
        managerSettings.FindProperty("robot").objectReferenceValue = chassis;
        managerSettings.ApplyModifiedPropertiesWithoutUndo();

        var cameraObject = new GameObject("Practice Camera", typeof(Camera), typeof(AudioListener));
        cameraObject.transform.position = robot.transform.position + new Vector3(0.9f, 1.55f, -2.55f);
        cameraObject.transform.LookAt(robot.transform.position + Vector3.up * 0.3f);
        cameraObject.AddComponent<UndertowPracticeCamera>().SetTarget(robot.transform);
        var camera = cameraObject.GetComponent<Camera>();
        camera.fieldOfView = 50f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.16f, 0.19f, 0.23f);

        var light = new GameObject("Directional Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
        light.intensity = 1.2f;
        RenderSettings.ambientLight = new Color(0.65f, 0.65f, 0.65f);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new InvalidOperationException("Unity could not save the Undertow practice scene.");

        Selection.activeGameObject = robot;
        SceneView.lastActiveSceneView?.FrameSelected();
    }

    private static void ConfigureSwerve(DriveController drive)
    {
        var parent = drive.transform.Find("Simulated Swerve");
        if (!parent)
        {
            parent = new GameObject("Simulated Swerve").transform;
            parent.SetParent(drive.transform, false);
            var wheels = new GameObject("Wheels").transform;
            wheels.SetParent(parent, false);
            AddWheel(wheels, "Front Left", -WheelOffset, WheelOffset);
            AddWheel(wheels, "Front Right", WheelOffset, WheelOffset);
            AddWheel(wheels, "Rear Left", -WheelOffset, -WheelOffset);
            AddWheel(wheels, "Rear Right", WheelOffset, -WheelOffset);
        }

        var settings = new SerializedObject(drive);
        settings.FindProperty("drivetrainParent").objectReferenceValue = parent.gameObject;
        settings.FindProperty("gearRatio").floatValue = 6.75f;
        settings.FindProperty("wheelDiameterInches").floatValue = 4f;
        settings.FindProperty("motor.config.K_p").floatValue = 0.5f;
        settings.FindProperty("motor.config.K_v").floatValue = 0.124f;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void AddWheel(Transform parent, string name, float x, float z)
    {
        var wheel = new GameObject(name, typeof(WheelCollider), typeof(DriveWheel));
        wheel.layer = LayerMask.NameToLayer("Robot");
        wheel.transform.SetParent(parent, false);
        wheel.transform.localPosition = new Vector3(x, WheelCenterHeight + SuspensionTravel / 2f, z);
        var collider = wheel.GetComponent<WheelCollider>();
        collider.radius = WheelRadius;
        collider.suspensionDistance = SuspensionTravel;
        collider.mass = 1f;
        var spring = collider.suspensionSpring;
        spring.spring = 20000f;
        spring.damper = 1800f;
        spring.targetPosition = 0.5f;
        collider.suspensionSpring = spring;
    }
}
