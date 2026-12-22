using System.Linq;
using Games.Rebuilt.Components;
using MoSimCore.Enums;
using PiratePack.Rebuilt.Undertow;
using RobotFramework;
using RobotFramework.Components;
using RobotFramework.Controllers.Drivetrain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class UndertowPracticeField
{
    [MenuItem("Tools/Modding/Equip Undertow Practice %&#u")]
    static void Equip()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.name != "Undertow Practice" || scene.isDirty)
        {
            Debug.LogWarning("Open the saved Undertow Practice scene in Edit mode first.");
            return;
        }

        var robot = Object.FindFirstObjectByType<UndertowDriveController>();
        var camera = Object.FindFirstObjectByType<UndertowPracticeCamera>();
        if (!robot || !camera || GameObject.Find("RebuiltField")) return;
        GameObject Add(string name)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Games/Rebuilt/Field/" + name + ".prefab");
            return (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
        }

        var field = Add("RebuiltField");
        // Keep the real geometry and hub rollers. Match scoring, shifts and
        // outpost controllers depend on the multiplayer game manager.
        foreach (var script in field.GetComponentsInChildren<MonoBehaviour>(true))
            if (script && !(script is InteractionRoller))
                Object.DestroyImmediate(script);
        var fuel = Add("RebuiltGamePieceWorld");
        foreach (string name in new[] { "Practice Floor", "Practice Fuel", "Practice Arena" })
        {
            var legacy = GameObject.Find(name);
            if (legacy) Object.DestroyImmediate(legacy);
        }

        robot.transform.SetPositionAndRotation(new Vector3(5.4f, 0.055f, 1.75f), Quaternion.Euler(0,-90f,0));
        var team = new SerializedObject(robot.GetComponent<RobotBase>());
        team.FindProperty("alliance").intValue = (int)Alliance.Blue;
        team.ApplyModifiedPropertiesWithoutUndo();
        var aim = robot.GetComponent<RebuiltAutoAimController>();
        if (!aim) aim = robot.gameObject.AddComponent<RebuiltAutoAimController>();
        var drive = new SerializedObject(robot);
        drive.FindProperty("practiceHub").objectReferenceValue = null;
        drive.FindProperty("autoAim").objectReferenceValue = aim;
        drive.ApplyModifiedPropertiesWithoutUndo();
        var offset = new Vector3(5.5f, 5.1f, 0);
        var follow = new SerializedObject(camera);
        follow.FindProperty("offset").vector3Value = offset;
        follow.ApplyModifiedPropertiesWithoutUndo();
        camera.transform.position = robot.transform.position + offset;
        camera.transform.LookAt(robot.transform.position + Vector3.up * 0.3f);
        camera.GetComponent<Camera>().fieldOfView = 60f;
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new System.InvalidOperationException("Practice save failed");
        SceneView.lastActiveSceneView?.LookAt(new Vector3(1,0,0),Quaternion.Euler(52,-90,0),10f,false,true);
        Debug.Log($"BLUEFIELD saved {robot.GetComponent<RobotBase>().Alliance} fuel={fuel.GetComponentsInChildren<Rigidbody>().Length} markers={field.GetComponentsInChildren<Transform>().Count(t=>t.gameObject.layer==14)}");
    }
}
