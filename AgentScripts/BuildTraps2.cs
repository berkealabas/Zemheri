// İp tuzağı ve çukur prefab'ları; Taşıyıcı ve oyuncu ayarları.
//   unity script run --file AgentScripts/BuildTraps2.cs --entry BuildTraps2.All
using ForestSurvival;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildTraps2
{
    const string Models = "Assets/_Game/Models";

    public static string All()
    {
        // İp tuzağı
        var snare = new GameObject("SnareTrap");
        snare.AddComponent<NetworkObject>();
        var st = snare.AddComponent<BearTrap>();
        st.kind = TrapKind.Snare; st.triggerRadius = 0.55f;
        Place("LeafPile", snare.transform, true).name = "Leaves";
        var loop = Place("RopeLoop", snare.transform, true); loop.name = "Open";
        loop.transform.localPosition += Vector3.up * 0.03f;
        var hang = Place("RopeHang", snare.transform, false); hang.name = "Closed";
        hang.transform.localPosition = new Vector3(0, st.hangHeight + 0.65f, 0); // halka oyuncunun başının hizasında, ip yukarı dala çıkar
        st.openVisual = loop; st.closedVisual = hang;
        var snarePrefab = PrefabUtility.SaveAsPrefabAsset(snare, "Assets/_Game/Prefabs/SnareTrap.prefab");
        Object.DestroyImmediate(snare);

        // Çukur
        var pit = new GameObject("PitTrap");
        pit.AddComponent<NetworkObject>();
        var pt = pit.AddComponent<BearTrap>();
        pt.kind = TrapKind.Pit; pt.pitRadius = 0.8f; pt.pitDepth = 1.9f;
        var cover = new GameObject("Cover"); cover.transform.SetParent(pit.transform, false);
        for (int i = 0; i < 3; i++)
        {
            var l = Place("LeafPile", cover.transform, true);
            l.transform.localPosition += new Vector3(Mathf.Cos(i * 2.1f) * 0.45f, 0.01f * i, Mathf.Sin(i * 2.1f) * 0.45f);
            l.transform.localRotation = Quaternion.Euler(0, i * 70f, 0);
        }
        var sticks = Place("PitSticks", pit.transform, true); sticks.name = "Open";
        var hole = Place("PitHole", pit.transform, false); hole.name = "Closed";
        pt.openVisual = sticks; pt.closedVisual = hole; pt.hideWhenSprung = cover;
        var pitPrefab = PrefabUtility.SaveAsPrefabAsset(pit, "Assets/_Game/Prefabs/PitTrap.prefab");
        Object.DestroyImmediate(pit);

        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        foreach (var go in new[] { snarePrefab, pitPrefab })
            if (!list.Contains(go)) list.Add(new NetworkPrefab { Prefab = go });
        EditorUtility.SetDirty(list);

        // Taşıyıcı: yeni varsayılanlar (prefab'daki eski değerleri ez)
        var carrierPath = "Assets/_Game/Prefabs/Carrier.prefab";
        var croot = PrefabUtility.LoadPrefabContents(carrierPath);
        var c = croot.GetComponent<Carrier>();
        c.roamSpeed = 2.6f; c.chaseSpeed = 4.8f; c.carrySpeed = 1.6f; c.hitsToDrop = 2; c.stunSeconds = 8f;
        c.sightRange = 22f; c.sightAngle = 65f; c.closeSense = 2.5f; c.spotPause = 0.5f; c.loseAfter = 1.5f; c.escapeAt = 14f;
        PrefabUtility.SaveAsPrefabAsset(croot, carrierPath);
        PrefabUtility.UnloadPrefabContents(croot);

        var lpath = "Assets/_Game/Prefabs/Listener.prefab";
        var lroot = PrefabUtility.LoadPrefabContents(lpath);
        var li = lroot.GetComponent<Listener>();
        li.wanderSpeed = 1.4f; li.investigateSpeed = 3f; li.lungeSpeed = 7.5f; li.lungeDistance = 9f;
        li.lungeDuration = 1.3f; li.windup = 0.9f; li.lungeCooldown = 4f; li.killRange = 1.3f; li.touchRange = 1.2f; li.huntGrab = 2.8f;
        PrefabUtility.SaveAsPrefabAsset(lroot, lpath);
        PrefabUtility.UnloadPrefabContents(lroot);

        // Oyuncu: dayanıklılık daha yavaş biter
        var ppath = "Assets/_Game/Prefabs/Player.prefab";
        var proot = PrefabUtility.LoadPrefabContents(ppath);
        var pc = proot.GetComponent<PlayerController>();
        pc.sprintCostPerSecond = 9f; pc.staminaRegenPerSecond = 16f; pc.jumpStaminaCost = 8f;
        PrefabUtility.SaveAsPrefabAsset(proot, ppath);
        PrefabUtility.UnloadPrefabContents(proot);

        var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/Prototype.unity", OpenSceneMode.Single);
        var gm = Object.FindAnyObjectByType<GameManager>();
        gm.snarePrefab = snarePrefab.GetComponent<NetworkObject>();
        gm.pitPrefab = pitPrefab.GetComponent<NetworkObject>();
        EditorUtility.SetDirty(gm);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return "snare + pit + tuning ok";
    }

    /// <summary>Modeli yerleştirir. groundIt: tabanı 0'a oturt; değilse modelin kendi orijini korunur.</summary>
    static GameObject Place(string model, Transform parent, bool groundIt)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{model}.fbx");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        if (groundIt)
        {
            bool first = true; var b = new Bounds();
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var l = parent.InverseTransformPoint(mf.transform.TransformPoint(v));
                    if (first) { b = new Bounds(l, Vector3.zero); first = false; } else b.Encapsulate(l);
                }
            inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        }
        foreach (var col in inst.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
        return inst;
    }
}
