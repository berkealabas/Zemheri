// Ölen oyuncunun ruhu: parlayan, taşınabilir küre. Kamyona götürülünce oyuncu dirilir.
//   unity script run --file AgentScripts/BuildSoul.cs --entry BuildSoul.All
using ForestSurvival;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildSoul
{
    public static string All()
    {
        var matPath = "Assets/_Game/Materials/Soul.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetColor("_BaseColor", new Color(0.55f, 0.95f, 1f));
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", new Color(0.3f, 1.4f, 1.8f));
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(mat);

        var root = new GameObject("Soul");
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 4f; rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearDamping = 1.5f; rb.angularDamping = 2f; rb.useGravity = false;
        var col = root.AddComponent<SphereCollider>(); col.radius = 0.28f;

        var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(core.GetComponent<Collider>());
        core.name = "Core"; core.transform.SetParent(root.transform, false);
        core.transform.localScale = Vector3.one * 0.45f;
        core.GetComponent<Renderer>().sharedMaterial = mat;
        core.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var lightGo = new GameObject("Glow"); lightGo.transform.SetParent(root.transform, false);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point; light.color = new Color(0.5f, 0.95f, 1f); light.range = 6f; light.intensity = 2.5f;
        light.shadows = LightShadows.None;

        var no = root.AddComponent<NetworkObject>(); no.DontDestroyWithOwner = true;
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        root.AddComponent<NetworkRigidbody>();
        var log = root.AddComponent<Log>();
        log.size = LogSize.Small; log.woodValue = 0; log.holdDistance = 1.3f;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/_Game/Prefabs/Soul.prefab");
        Object.DestroyImmediate(root);

        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        if (!list.Contains(prefab)) list.Add(new NetworkPrefab { Prefab = prefab });
        EditorUtility.SetDirty(list);

        var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/Prototype.unity", OpenSceneMode.Single);
        var gm = Object.FindAnyObjectByType<GameManager>();
        gm.soulPrefab = prefab.GetComponent<NetworkObject>();
        EditorUtility.SetDirty(gm);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return "soul ok";
    }
}
