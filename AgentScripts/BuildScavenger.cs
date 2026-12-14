// Leşçi prefab'ı + ağa kayıt + GameManager'a bağlama; Dinleyen'in vazgeçme mesafesi.
//   unity script run --file AgentScripts/BuildScavenger.cs --entry BuildScavenger.All
using ForestSurvival;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildScavenger
{
    const string ScenePath = "Assets/_Game/Scenes/Prototype.unity";

    public static string All()
    {
        var root = new GameObject("Scavenger");
        root.AddComponent<NetworkObject>();
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
        var sc = root.AddComponent<Scavenger>();
        var col = root.AddComponent<CapsuleCollider>();
        col.direction = 2; col.radius = 0.5f; col.height = 2.0f; col.center = new Vector3(0, 0.8f, 0);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Models/ScavengerModel.fbx");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, visual.transform);
        inst.transform.localPosition = Vector3.zero; // dönüş FBX'ten gelsin
        var rs = inst.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        foreach (var r in rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        sc.visual = visual.transform;
        sc.bodyRadius = 0.5f;
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/_Game/Prefabs/Scavenger.prefab");
        Object.DestroyImmediate(root);

        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        if (!list.Contains(prefab)) list.Add(new NetworkPrefab { Prefab = prefab });
        EditorUtility.SetDirty(list);

        var lis = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Listener.prefab");
        if (lis != null) { var l = lis.GetComponent<Listener>(); l.giveUpDistance = 55f; EditorUtility.SetDirty(lis); }

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var gm = Object.FindAnyObjectByType<GameManager>();
        gm.scavengerPrefab = prefab.GetComponent<NetworkObject>();
        EditorUtility.SetDirty(gm);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return "Leşçi hazır";
    }
}
