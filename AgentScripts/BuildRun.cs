// Kaçış turu: kapan/canavar/parça prefab'ları, sahnede kamyon, inler, sahte yaprak yığınları ve Run01 kuralı.
//   unity script run --file AgentScripts/BuildRun.cs --entry BuildRun.All
using System.Collections.Generic;
using System.Linq;
using ForestSurvival;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildRun
{
    const string Models = "Assets/_Game/Models";
    const string Prefabs = "Assets/_Game/Prefabs";
    const string ScenePath = "Assets/_Game/Scenes/Prototype.unity";
    static System.Random rng = new System.Random(77);

    public static string All()
    {
        var report = new List<string>();

        var trap = MakeTrap();
        var listener = MakeMonster<Listener>("Listener", "ListenerModel", 0.4f, 2.6f);
        var carrier = MakeMonster<Carrier>("Carrier", "CarrierModel", 0.7f, 2.2f);
        var battery = MakePart("Battery", "BatteryItem", "Akü", LogSize.Big, 70f);
        var gas = MakePart("GasCan", "GasCan", "Benzin", LogSize.Small, 12f);

        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        foreach (var go in new[] { trap, listener, carrier, battery, gas })
            if (!list.Contains(go)) list.Add(new NetworkPrefab { Prefab = go });
        EditorUtility.SetDirty(list);

        var rule = MakeRule();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var terrain = Terrain.activeTerrain;

        // Kamyon: kamptan ~70 m uzakta bir açıklık
        var truckPos = new Vector3(62f, 0f, -48f);
        Clear(truckPos, 9f);
        Flatten(terrain, truckPos, 8f, 12f);
        truckPos.y = H(truckPos);
        var oldTruck = GameObject.Find("Truck");
        if (oldTruck != null) Object.DestroyImmediate(oldTruck);
        var truckGo = new GameObject("Truck");
        truckGo.transform.SetPositionAndRotation(truckPos, Quaternion.Euler(0, 205f, 0));
        truckGo.AddComponent<NetworkObject>();
        var truck = truckGo.AddComponent<Truck>();
        var tm = PlaceModel("TruckModel", truckGo.transform);
        truck.partVisuals = new[] { tm.transform.Find("PartVisual_Aku")?.gameObject, tm.transform.Find("PartVisual_Benzin")?.gameObject };
        var tb = LocalBounds(tm);
        var bc = truckGo.AddComponent<BoxCollider>();
        bc.center = tb.center; bc.size = new Vector3(tb.size.x * 0.85f, tb.size.y * 0.8f, tb.size.z * 0.95f);
        report.Add($"truck {truckPos:F0}");

        // İnler
        foreach (var n in new[] { "Den_A", "Den_B" }) { var o = GameObject.Find(n); if (o != null) Object.DestroyImmediate(o); }
        var denPositions = new[] { new Vector3(-72f, 0f, 58f), new Vector3(-30f, 0f, -88f) };
        for (int i = 0; i < denPositions.Length; i++)
        {
            var p = denPositions[i];
            Clear(p, 5f);
            Flatten(terrain, p, 4.5f, 8f);
            p.y = H(p);
            var d = new GameObject(i == 0 ? "Den_A" : "Den_B");
            d.transform.position = p;
            d.AddComponent<Den>();
            PlaceModel("DenModel", d.transform);
        }

        // Sahte yaprak yığınları: gerçek kapanlar bunların arasında kaybolsun
        var decoys = GameObject.Find("LeafDecoys");
        if (decoys != null) Object.DestroyImmediate(decoys);
        decoys = new GameObject("LeafDecoys");
        int placed = 0;
        for (int i = 0; i < 400 && placed < 90; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = 18f + (float)rng.NextDouble() * 82f;
            var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            if (H(p) < -0.6f) continue;
            p.y = H(p);
            var g = PlaceModel("LeafPile", decoys.transform);
            g.transform.position = p;
            g.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
            placed++;
        }
        report.Add($"decoys {placed}");

        // GameManager
        var gm = Object.FindAnyObjectByType<GameManager>();
        gm.rules = new[] { rule };
        gm.bearTrapPrefab = trap.GetComponent<NetworkObject>();
        gm.listenerPrefab = listener.GetComponent<NetworkObject>();
        gm.carrierPrefab = carrier.GetComponent<NetworkObject>();
        gm.partPrefabs = new[] { battery.GetComponent<NetworkObject>(), gas.GetComponent<NetworkObject>() };
        EditorUtility.SetDirty(gm);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return string.Join(" | ", report);
    }

    // ---------- Prefab'lar ----------

    static GameObject MakeTrap()
    {
        var root = new GameObject("BearTrap");
        root.AddComponent<NetworkObject>();
        var t = root.AddComponent<BearTrap>();
        PlaceModel("LeafPile", root.transform).name = "Leaves";
        var open = PlaceModel("BearTrapOpen", root.transform); open.name = "Open";
        open.transform.localPosition += Vector3.up * 0.04f;
        var closed = PlaceModel("BearTrapClosed", root.transform); closed.name = "Closed";
        t.openVisual = open; t.closedVisual = closed;
        return Save(root, "BearTrap");
    }

    static GameObject MakeMonster<T>(string name, string model, float radius, float height) where T : Monster
    {
        var root = new GameObject(name);
        root.AddComponent<NetworkObject>();
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
        var m = root.AddComponent<T>();
        var col = root.AddComponent<CapsuleCollider>();
        col.radius = radius; col.height = height; col.center = new Vector3(0, height / 2f, 0);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        PlaceModel(model, visual.transform);
        m.visual = visual.transform;
        m.bodyRadius = radius;
        return Save(root, name);
    }

    static GameObject MakePart(string name, string model, string part, LogSize size, float mass)
    {
        var root = new GameObject(name);
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = mass; rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.angularDamping = 2f; rb.useGravity = false;
        var mdl = PlaceModel(model, root.transform);
        var b = LocalBounds(mdl);
        // Kökün merkezi modelin ortası olsun (taşırken düzgün dursun)
        mdl.transform.localPosition -= new Vector3(0, b.extents.y, 0);
        var box = root.AddComponent<BoxCollider>();
        box.center = Vector3.zero; box.size = b.size;
        var no = root.AddComponent<NetworkObject>(); no.DontDestroyWithOwner = true;
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        root.AddComponent<NetworkRigidbody>();
        var log = root.AddComponent<Log>();
        log.size = size; log.woodValue = 0; log.partName = part;
        log.holdDistance = size == LogSize.Big ? 1.9f : 1.4f;
        return Save(root, name);
    }

    static DayRule MakeRule()
    {
        const string path = "Assets/_Game/Rules/Run01_Orman.asset";
        var r = AssetDatabase.LoadAssetAtPath<DayRule>(path);
        if (r == null) { r = ScriptableObject.CreateInstance<DayRule>(); AssetDatabase.CreateAsset(r, path); }
        r.dayNumber = 1;
        r.title = "Orman: Kaçış";
        r.type = RuleType.Varlik;
        r.description = "Kamyon bozuk. Akü ve benzin bidonu ormanda bir yerde. Yapraklara dikkat: altında kapan olabilir. Koşarsan Dinleyen duyar.";
        r.questText = "Aküyü (2 kişi) ve benzini bul, kamyona getir";
        r.questType = QuestType.RepairTruck;
        r.deadline = QuestDeadline.DayEnd;
        r.dayDurationOverride = 600f;
        r.nightDurationOverride = 240f;
        r.trapCount = 18; r.listenerCount = 2; r.carrierCount = 1;
        r.nightAcidRain = false; r.noiseThreshold = 0f; r.waterSourcesDry = false; r.darknessHurts = false;
        r.thirstMultiplier = 0f; // kaçış turunda susuzluk yok
        r.gravityMultiplier = 1f;
        EditorUtility.SetDirty(r);
        return r;
    }

    // ---------- Yardımcılar ----------

    /// <summary>Modeli koyar; tabanı 0'a, ortası x/z = 0'a gelecek şekilde kaydırır.</summary>
    static GameObject PlaceModel(string model, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{model}.fbx");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        var b = LocalBounds(inst);
        inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        foreach (var r in inst.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return inst;
    }

    /// <summary>Ebeveynin yerel uzayında, modelin sınırları.</summary>
    static Bounds LocalBounds(GameObject go)
    {
        var parent = go.transform.parent;
        bool first = true; var b = new Bounds();
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = mf.sharedMesh; if (mesh == null) continue;
            foreach (var v in mesh.vertices)
            {
                var w = mf.transform.TransformPoint(v);
                var l = parent != null ? parent.InverseTransformPoint(w) : w;
                if (first) { b = new Bounds(l, Vector3.zero); first = false; } else b.Encapsulate(l);
            }
        }
        return b;
    }

    static GameObject Save(GameObject root, string name)
    {
        var p = PrefabUtility.SaveAsPrefabAsset(root, $"{Prefabs}/{name}.prefab");
        Object.DestroyImmediate(root);
        return p;
    }

    static float H(Vector3 p)
    {
        var t = Terrain.activeTerrain;
        return t.SampleHeight(p) + t.transform.position.y;
    }

    /// <summary>Kamyon/in için yer aç: yakındaki ağaç, kaya ve süsleri kaldır.</summary>
    static void Clear(Vector3 center, float radius)
    {
        foreach (var rootName in new[] { "Forest", "Decor" })
        {
            var root = GameObject.Find(rootName);
            if (root == null) continue;
            var kill = new List<GameObject>();
            foreach (Transform c in root.transform)
            {
                var d = c.position - center; d.y = 0;
                if (d.magnitude < radius) kill.Add(c.gameObject);
            }
            foreach (var k in kill) Object.DestroyImmediate(k);
        }
        // çimen/çiçek gibi küçük süsler başka köklerde olabilir: isimle değil konumla temizle
        foreach (var r in Object.FindObjectsByType<Renderer>().Where(r => r.transform.root.name == "Grass" || r.transform.root.name == "Plants" || r.transform.root.name == "Flowers").ToList())
        {
            var d = r.transform.position - center; d.y = 0;
            if (d.magnitude < radius * 0.7f) Object.DestroyImmediate(r.gameObject);
        }
    }

    /// <summary>Arazide yumuşak kenarlı düz bir alan aç.</summary>
    static void Flatten(Terrain t, Vector3 center, float inner, float outer)
    {
        var td = t.terrainData;
        int res = td.heightmapResolution;
        var tp = t.transform.position;
        float target = (t.SampleHeight(center) + tp.y - tp.y) / td.size.y;
        int cx = Mathf.RoundToInt((center.x - tp.x) / td.size.x * (res - 1));
        int cz = Mathf.RoundToInt((center.z - tp.z) / td.size.z * (res - 1));
        int rad = Mathf.CeilToInt(outer / td.size.x * (res - 1)) + 1;
        int x0 = Mathf.Clamp(cx - rad, 0, res - 1), z0 = Mathf.Clamp(cz - rad, 0, res - 1);
        int x1 = Mathf.Clamp(cx + rad, 0, res - 1), z1 = Mathf.Clamp(cz + rad, 0, res - 1);
        var h = td.GetHeights(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
        for (int z = 0; z < h.GetLength(0); z++)
            for (int x = 0; x < h.GetLength(1); x++)
            {
                float wx = tp.x + (x0 + x) / (float)(res - 1) * td.size.x;
                float wz = tp.z + (z0 + z) / (float)(res - 1) * td.size.z;
                float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(center.x, center.z));
                float k = d <= inner ? 1f : d >= outer ? 0f : 1f - Mathf.SmoothStep(0f, 1f, (d - inner) / (outer - inner));
                h[z, x] = Mathf.Lerp(h[z, x], target, k);
            }
        td.SetHeights(x0, z0, h);
    }
}
