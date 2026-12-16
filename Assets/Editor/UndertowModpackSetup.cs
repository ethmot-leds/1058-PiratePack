using System;
using Games.Rebuilt.GameManagement;
using Games.Rebuilt.Robots;
using GameSystems.Modding.Authoring.GameSystems.Modding.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

internal static class UndertowModpackSetup
{
    private const string Mods = "Assets/Prefabs/Games/Rebuilt/Robots/Mods/";
    private const string Source = Mods + "PiratePack/Undertow/";
    private const string Pack = Mods + "Pirate Pack/";
    private const string Metadata = Pack + "PVCPirates/PVCPirates.asset";
    private const string PackAsset = Pack + "Pirate Pack.asset";

    [MenuItem("Tools/Modding/Register Undertow %#F10")]
    private static void Register()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        var metadata = AssetDatabase.LoadAssetAtPath<RebuiltRobotMetadataSO>(Metadata);
        var pack = AssetDatabase.LoadAssetAtPath<RebuiltModpackSO>(PackAsset);
        if (!metadata || !pack || !pack.Robots.Contains(metadata))
            throw new InvalidOperationException("The generated Pirate Pack must contain the PVC Pirates metadata.");

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "Models/Undertow.fbx");
        var fuel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Games/Rebuilt/Fuel.prefab");
        var prefab = PrefabUtility.LoadPrefabContents(Source + "Undertow.prefab");
        try
        {
            prefab.SetActive(true);
            prefab.layer = LayerMask.NameToLayer("Robot");
            var body = prefab.GetComponent<Rigidbody>();
            body.mass = 55f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var bumper = prefab.GetComponent<BoxCollider>();
            bumper.center = new Vector3(0f, 0.18f, 0f);
            bumper.size = new Vector3(0.79f, 0.19f, 0.79f);
            var rebuilt = prefab.GetComponent<RebuiltRobotBase>();
            rebuilt.preloads ??= Array.Empty<GameObject>();
            PrefabUtility.SaveAsPrefabAsset(prefab, Source + "Undertow.prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefab);
        }

        var menu = AddVisual(Pack + "PVCPirates/PVCPiratesMainMenu.prefab", model);
        var spawn = AddVisual(Pack + "PVCPirates/PVCPiratesSpawnSelect.prefab", model);
        var serialized = new SerializedObject(metadata);
        var variant = serialized.FindProperty("mainRobot");
        variant.FindPropertyRelative("displayName").stringValue = "Undertow";
        variant.FindPropertyRelative("robotPrefab").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<GameObject>(Source + "Undertow.prefab");
        variant.FindPropertyRelative("mainMenuPrefab").objectReferenceValue = menu;
        variant.FindPropertyRelative("spawnSelectionPrefab").objectReferenceValue = spawn;
        variant.FindPropertyRelative("preloadGamePiece").objectReferenceValue = fuel;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();

        if (!AssetDatabase.IsValidFolder(Pack + "Undertow Scripts"))
            AssetDatabase.CreateFolder(Pack.TrimEnd('/'), "Undertow Scripts");
        foreach (string script in new[] { "UndertowDriveController.cs", "UndertowIntakeHopperController.cs", "UndertowFuelControls.cs" })
        {
            var destination = Pack + "Undertow Scripts/" + script;
            if (AssetDatabase.LoadAssetAtPath<MonoScript>(destination))
                continue;
            var error = AssetDatabase.MoveAsset(Source + "Scripts/" + script, destination);
            if (!string.IsNullOrEmpty(error))
                throw new InvalidOperationException(error);
        }

        Selection.activeObject = pack;
        Debug.Log("Undertow registered in Pirate Pack.");
    }

    [MenuItem("Tools/Modding/Build Undertow Locally %#F11")]
    private static void Build()
    {
        var pack = AssetDatabase.LoadAssetAtPath<RebuiltModpackSO>(PackAsset);
        var metadata = AssetDatabase.LoadAssetAtPath<RebuiltRobotMetadataSO>(Metadata);
        if (!pack || !metadata || metadata.RobotName != "Undertow" ||
            !AssetDatabase.LoadAssetAtPath<MonoScript>(Pack + "Undertow Scripts/UndertowDriveController.cs"))
            throw new InvalidOperationException("Run Register Undertow and allow Unity to compile before building.");
        Selection.activeObject = pack;
        if (!ModBuildUtility.TryBuildModpack(pack, true, out _))
            throw new InvalidOperationException("Unity could not build Pirate Pack.");
    }

    private static GameObject AddVisual(string path, GameObject model)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (!root.transform.Find("Undertow Visual"))
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.scene);
                instance.name = "Undertow Visual";
                instance.transform.SetParent(root.transform, false);
            }
            return PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
