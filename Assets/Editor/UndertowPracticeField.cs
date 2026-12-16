using PiratePack.Rebuilt.Undertow;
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
        var fuel = GameObject.Find("Practice Fuel").transform;
        var floor = GameObject.Find("Practice Floor");
        if (GameObject.Find("Practice Arena")) return;

        var arena = new GameObject("Practice Arena").transform;
        var bounds = floor.GetComponent<Collider>().bounds;
        float x = bounds.extents.x, z = bounds.extents.z;
        void Rail(string name, Vector3 position, Vector3 size, string material)
        {
            var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.name = name;
            rail.layer = LayerMask.NameToLayer("Field");
            rail.transform.SetParent(arena, false);
            rail.transform.position = position;
            rail.transform.localScale = size;
            rail.GetComponent<Renderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/" + material + ".mat");
        }
        foreach (int side in new[]{-1,1})
        {
            Rail("End wall",new Vector3(side*x,0.33f,0),new Vector3(0.12f,0.66f,2*z),"Polycarb");
            Rail("Side wall",new Vector3(0,0.33f,side*z),new Vector3(2*x,0.66f,0.12f),"Polycarb");
            foreach (float y in new[]{0.06f,0.66f})
            {
                Rail("End rail",new Vector3(side*x,y,0),new Vector3(0.13f,0.075f,2*z),"Aluminum");
                Rail("Side rail",new Vector3(0,y,side*z),new Vector3(2*x,0.075f,0.13f),"Aluminum");
            }
        }

        // Reuse the field's model and collision geometry without scoring or match scripts.
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Games/Rebuilt/Field/Red/RedHub.prefab");
        var hub = new GameObject("Mock Hub").transform;
        hub.SetParent(arena,false);
        // Face the open side toward the practice spawn.
        hub.rotation = Quaternion.Euler(0f, 180f, 0f) * source.transform.rotation;
        foreach(string part in new[]{"Model","Colliders","RedHub"})
        {
            var child = Object.Instantiate(source.transform.Find(part),hub,false);
            child.name = part;
            foreach(var behaviour in child.GetComponentsInChildren<MonoBehaviour>(true))
                Object.DestroyImmediate(behaviour);
        }
        var target = hub.Find("RedHub");
        hub.position += new Vector3(-4.6f, target.position.y, 1.25f) - target.position;
        var drive = new SerializedObject(robot);
        drive.FindProperty("practiceHub").objectReferenceValue = target;
        drive.ApplyModifiedPropertiesWithoutUndo();
        var camera = Object.FindFirstObjectByType<UndertowPracticeCamera>();
        var follow = new SerializedObject(camera);
        follow.FindProperty("offset").vector3Value = new Vector3(1.4f, 4.5f, -6.4f);
        follow.ApplyModifiedPropertiesWithoutUndo();
        camera.GetComponent<Camera>().fieldOfView = 58f;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Games/Rebuilt/Fuel.prefab");
        foreach (int side in new[]{-1,1})
        for (int row=0;row<4;row++)
        for (int col=0;col<6;col++)
        {
            var ball = (GameObject)PrefabUtility.InstantiatePrefab(prefab, fuel);
            ball.transform.position = new Vector3(side*(1.9f+0.31f*col),0.12f,-1.85f+0.32f*row);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"Practice arena saved. Hub {target.position}, floor {bounds}, fuel {fuel.childCount}");
    }
}
