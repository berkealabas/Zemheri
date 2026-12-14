// Heykel prefab'ı (3 poz) + ağa kayıt + GameManager'a bağlama.
//   unity script run --file AgentScripts/BuildStatue.cs --entry BuildStatue.All
using System.Collections.Generic;
using ForestSurvival;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildStatue
{
    const string Models = "Assets/_Game/Models";
    const string Prefabs = "Assets/_Game/Prefabs";
    const string ScenePath = "Assets/_Game/Scenes/Prototype.unity";

    public static string All()
    {
        var root = new GameObject("Statue");
        root.AddComponent<NetworkObject>();
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
        var st = root.AddComponent<Statue>();
        var col = root.AddComponent<CapsuleCollider>();
        col.radius = 0.35f; col.height = 2.15f; col.center = new Vector3(0, 1.075f, 0);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var poses = new List<GameObject>();
        foreach (var p in new[] { "A", "B", "C" })
        {
            var holder = new GameObject("Pose" + p);
            holder.transform.SetParent(visual.transform, false);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/StatuePose{p}.fbx");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder.transform);
            inst.transform.localPosition = Vector3.zero; // dönüşü FBX'ten gelsin (Blender Z-yukarı düzeltmesi)
            // Tabanı 0'a, gövdeyi (bacak arası) ortaya getir
            var rs = inst.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, 0f);
            foreach (var r in rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            holder.SetActive(p == "A");
            poses.Add(holder);
        }
        st.visual = visual.transform;
        st.bodyRadius = 0.35f;
        st.poses = poses.ToArray();
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{Prefabs}/Statue.prefab");
        Object.DestroyImmediate(root);

        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        if (!list.Contains(prefab)) list.Add(new NetworkPrefab { Prefab = prefab });
        EditorUtility.SetDirty(list);

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var gm = Object.FindAnyObjectByType<GameManager>();
        gm.statuePrefab = prefab.GetComponent<NetworkObject>();
        EditorUtility.SetDirty(gm);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return $"Statue prefab ok, pozlar {poses.Count}, GameManager bağlandı";
    }
}
