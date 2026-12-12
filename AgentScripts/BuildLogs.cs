// Fizikli kütük prefab'larını, odun yığınını ve 4. günün "Hafif Gün" kuralını kurar.
//   unity script run --file AgentScripts/BuildLogs.cs --entry BuildLogs.All
using ForestSurvival;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildLogs
{
    const string PrefabDir = "Assets/_Game/Prefabs";
    const string ScenePath = "Assets/_Game/Scenes/Prototype.unity";

    public static string All()
    {
        var bark = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/ThirdParty/Quaternius/Materials/NormalTree_Bark.mat");
        var small = MakeLog("SmallLog", LogSize.Small, 2.0f, 0.18f, 25f, 2, bark);
        var big = MakeLog("BigLog", LogSize.Big, 3.3f, 0.3f, 80f, 5, bark);

        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        foreach (var go in new[] { small, big })
            if (!list.Contains(go)) list.Add(new NetworkPrefab { Prefab = go });
        EditorUtility.SetDirty(list);

        // 4. gün: Hafif Gün
        var day4 = AssetDatabase.LoadAssetAtPath<DayRule>("Assets/_Game/Rules/Day04.asset");
        if (day4 != null)
        {
            day4.title = "Hafif Gün";
            day4.description = "Yerçekimi zayıfladı! Uzun zıplayın, kütükler uçuşuyor. Toplama %50 daha verimli.";
            day4.gravityMultiplier = 0.35f;
            EditorUtility.SetDirty(day4);
        }

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var gm = Object.FindAnyObjectByType<GameManager>();
        gm.smallLogPrefab = small.GetComponent<NetworkObject>();
        gm.bigLogPrefab = big.GetComponent<NetworkObject>();
        EditorUtility.SetDirty(gm);

        // Odun yığını: kampın yanında, üst üste dizili birkaç kütük ve yerde bir halka
        var old = GameObject.Find("Camp/WoodPile");
        if (old != null) Object.DestroyImmediate(old);
        var camp = GameObject.Find("Camp");
        var pile = new GameObject("WoodPile");
        pile.transform.SetParent(camp.transform, false);
        pile.transform.position = new Vector3(-5.5f, 0f, -1.5f);
        pile.AddComponent<WoodPile>().radius = 2.8f;
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 3 - row; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(c.GetComponent<Collider>());
                c.name = "PileLog";
                c.transform.SetParent(pile.transform, false);
                c.transform.localPosition = new Vector3(-0.35f * (2 - row) + i * 0.7f, 0.2f + row * 0.36f, 0f);
                c.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                c.transform.localScale = new Vector3(0.36f, 0.9f, 0.36f);
                c.GetComponent<Renderer>().sharedMaterial = bark;
            }
        // Bırakma alanını gösteren yerdeki halka (taşlardan)
        var stone = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Stone.mat");
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2f;
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(s.GetComponent<Collider>());
            s.name = "RingStone";
            s.transform.SetParent(pile.transform, false);
            s.transform.localPosition = new Vector3(Mathf.Cos(a) * 2.6f, 0.05f, Mathf.Sin(a) * 2.6f);
            s.transform.localScale = new Vector3(0.35f, 0.18f, 0.35f);
            s.GetComponent<Renderer>().sharedMaterial = stone;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return "OK logs + pile + day4";
    }

    static GameObject MakeLog(string name, LogSize size, float length, float radius, float mass, int wood, Material bark)
    {
        var go = new GameObject(name);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearDamping = 0.2f;
        rb.angularDamping = 1.5f;
        rb.useGravity = false;

        var col = go.AddComponent<CapsuleCollider>();
        col.direction = 0; // X ekseni boyunca
        col.radius = radius;
        col.height = length;

        var no = go.AddComponent<NetworkObject>();
        no.DontDestroyWithOwner = true;
        var nt = go.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        go.AddComponent<NetworkRigidbody>();

        var log = go.AddComponent<Log>();
        log.size = size;
        log.woodValue = wood;
        log.holdDistance = size == LogSize.Big ? 2.4f : 1.8f;

        var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(body.GetComponent<Collider>());
        body.name = "Body";
        body.transform.SetParent(go.transform, false);
        body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        body.transform.localScale = new Vector3(radius * 2f, length / 2f, radius * 2f);
        body.GetComponent<Renderer>().sharedMaterial = bark;

        // Uçlarda açık renk kesik yüzeyler
        var cutMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Wood.mat");
        foreach (float side in new[] { -1f, 1f })
        {
            var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(cap.GetComponent<Collider>());
            cap.name = "Cut";
            cap.transform.SetParent(go.transform, false);
            cap.transform.localPosition = new Vector3(side * (length / 2f), 0f, 0f);
            cap.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            cap.transform.localScale = new Vector3(radius * 1.9f, 0.01f, radius * 1.9f);
            cap.GetComponent<Renderer>().sharedMaterial = cutMat;
        }

        var path = $"{PrefabDir}/{name}.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab;
    }
}
