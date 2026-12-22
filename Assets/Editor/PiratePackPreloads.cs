using System;
using System.Linq;
using GameSystems.Management;
using Games.Rebuilt.Robots;
using PiratePack.Rebuilt.Undertow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class PiratePackPreloads
{
    const int Lanes = 4;
    const int Count = Lanes * 2;

    [MenuItem("Tools/Modding/Set Pirate Pack starting fuel")]
    static void Install()
    {
        var original = SceneManager.GetActiveScene();
        if (Application.isPlaying || SceneManager.sceneCount != 1 || original.isDirty || original.path == "")
            throw new InvalidOperationException("Save the open scene before setting starting fuel.");

        string originalPath = original.path;
        try
        {
            foreach (var name in new[] { "Undertow", "Overboard" })
            {
                var path = PiratePackPaths.Pack + name + "/" + name;
                using (var scope = new PrefabUtility.EditPrefabContentsScope(path + ".prefab"))
                    LoadRobot(scope.prefabContentsRoot);

                var scene = EditorSceneManager.OpenScene(path + " Practice.unity");
                var robot = scene.GetRootGameObjects().Single(o => o.name == name + " Practice Robot");
                LoadPractice(robot);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException(scene.path);
            }
        }
        finally
        {
            var current = SceneManager.GetActiveScene();
            if (!current.isDirty && current.path != originalPath) EditorSceneManager.OpenScene(originalPath);
        }
    }

    internal static void LoadRobot(GameObject robot)
    {
        var chassis = robot.GetComponent<RebuiltRobotBase>();
        var fuel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Games/Rebuilt/Fuel.prefab");
        var balls = chassis.preloads ?? Array.Empty<GameObject>();
        Array.Resize(ref balls, Count);
        for (int i = 0; i < Count; i++)
        {
            if (!balls[i])
                balls[i] = (GameObject)PrefabUtility.InstantiatePrefab(fuel, robot.transform);
            balls[i].name = $"Fuel {i % Lanes + 1}-{i / Lanes + 1}";
        }
        Layout(robot, balls);
        chassis.preloads = balls;
    }

    internal static void LoadPractice(GameObject robot)
    {
        // Practice skips RebuiltSpawnInitializer. Move the same center fuel it would remove.
        var manager = robot.scene.GetRootGameObjects()
            .SelectMany(o => o.GetComponentsInChildren<RebuiltFuelPreloadManager>(true)).Single();
        var removable = new SerializedObject(manager).FindProperty("removableFuel");
        var balls = Enumerable.Range(0, Count)
            .Select(i => (GameObject)removable.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
        Layout(robot, balls);
    }

    static void Layout(GameObject robot, GameObject[] balls)
    {
        var bumper = robot.GetComponent<BoxCollider>();
        float floor = bumper.center.y + bumper.size.y * 0.5f;
        // Four 150 mm balls fit side by side between the hopper walls.
        // Both rows must start on the hopper side of Undertow's sealed indexer.
        bool underfeed = robot.transform.Find("Hopper Net");
        for (int i = 0; i < Count; i++)
        {
            float x = (i % Lanes - 1.5f) * 0.15f;
            bool atGate = i < Lanes;
            float height = floor + (atGate ? 0.129f : 0.076f);
            float z = atGate ? UndertowIntakeHopperController.FeedGateFace + 0.077f : 0.056f;
            if (underfeed)
            {
                height = floor + 0.076f;
                z = UndertowIntakeHopperController.NetGateFace + 0.077f + (i / Lanes) * 0.152f;
            }
            var ball = balls[i].transform;
            ball.position = robot.transform.TransformPoint(x, height, z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(ball);
        }
    }
}
