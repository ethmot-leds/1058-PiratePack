using System.Collections.Generic;
using System.Linq;
using PiratePack.Rebuilt.Undertow;
using UnityEditor;
using static PiratePackPaths;
using UnityEditor.SceneManagement;
using UnityEngine;

internal static class UndertowNetSetup
{
    const string Asset = Undertow + "Models/Hopper Net.asset";
    const float Rear = 0.04f, Span = 0.63f - Rear;

    // One mesh of round cords. Local Z runs from 0 to 1 for the sliding rail.
    static Mesh MakeNet()
    {
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        Vector3 Point(float x, float z)
        {
            float u = x / 0.354f, v = 2f * z / Span - 1f;
            return new Vector3(x, 0.074f * (1f - u*u) * (1f - v*v), z);
        }
        void Cord(Vector3 start, Vector3 end, float radius)
        {
            var axis = (end - start).normalized;
            var side = Vector3.Cross(axis, Vector3.up).normalized;
            var up = Vector3.Cross(axis, side);
            int first = vertices.Count;
            for(int i=0;i<6;i++)
            {
                float a = i * Mathf.PI / 3;
                var offset = radius * (side * Mathf.Cos(a) + up * Mathf.Sin(a));
                vertices.Add(start + offset);
                vertices.Add(end + offset);
                int j = first + 2*i, k = first + 2*((i+1)%6);
                indices.AddRange(new[]{j,k,j+1,k,k+1,j+1});
            }
        }
        // Diagonal lacing with a heavier perimeter binding.
        const int columns=24, rows=20;
        Vector3 Node(int x,int z) => Point((x-12)*0.0295f,z*Span/rows);
        for(int z=0;z<rows;z++)
        for(int x=0;x<columns;x++)
        {
            if((x+z)%2==0) Cord(Node(x,z),Node(x+1,z+1),0.0017f);
            else Cord(Node(x+1,z),Node(x,z+1),0.0017f);
        }
        foreach(int x in new[]{0,columns}) Cord(Node(x,0),Node(x,rows),0.0045f);
        foreach(int z in new[]{0,rows}) Cord(Node(0,z),Node(columns,z),0.0045f);
        var mesh = new Mesh { name="Undertow diamond net" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals();
        mesh.SetVertices(vertices.Select(p=>new Vector3(p.x,p.y,p.z/Span)).ToList());
        mesh.RecalculateBounds();
        return mesh;
    }

    static void Equip(GameObject root, Mesh mesh)
    {
        var crown = root.GetComponentsInChildren<MeshRenderer>(true)
            .Where(m=>m.name.StartsWith("Hopper Extension Crown")).ToArray();
        if(crown.Length!=12 && crown.Length!=0) throw new System.InvalidOperationException(root.name+" unexpected crown count "+crown.Length);
        foreach(var m in crown)
        {
            m.enabled=false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
        }
        var net = root.transform.Find("Hopper Net");
        if(!net)
        {
            net = new GameObject("Hopper Net",typeof(MeshFilter),typeof(MeshRenderer)).transform;
            net.SetParent(root.transform,false);
        }
        net.localPosition=new Vector3(0f,0.538f,Rear);
        net.localScale=new Vector3(1f,1f,Span);
        net.GetComponent<MeshFilter>().sharedMesh=mesh;
        net.GetComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LightBlack.mat");
        Debug.Log("NET installed "+root.name+" spikes hidden="+crown.Length);
    }

    [MenuItem("Tools/Modding/Install Undertow net %&#j")]
    static void Install()
    {
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(scene.name!="Undertow Practice" || scene.isDirty || EditorApplication.isPlayingOrWillChangePlaymode)return;
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(Asset);
        if(!mesh){mesh=MakeNet();AssetDatabase.CreateAsset(mesh,Asset);}
        foreach(string file in new[]{"Undertow/Undertow.prefab","PVCPirates/PVCPiratesSpawnSelect.prefab","PVCPirates/PVCPiratesMainMenu.prefab"})
        {
            var root=PrefabUtility.LoadPrefabContents(Pack+file);
            try{
                Equip(root,mesh);
                PrefabUtility.SaveAsPrefabAsset(root,Pack+file);
            }finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        Equip(Object.FindFirstObjectByType<UndertowDriveController>().gameObject,mesh);
        EditorSceneManager.MarkSceneDirty(scene);
        if(EditorSceneManager.SaveScene(scene))Debug.Log("NET saved");
    }
}

