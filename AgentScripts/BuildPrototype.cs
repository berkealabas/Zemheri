// Prototip sahnesini, prefab'ları, materyalleri ve gün kurallarını kuran editör script'i.
// Çalıştırma: unity script run --file AgentScripts/BuildPrototype.cs --entry BuildPrototype.All
// Tekrar çalıştırılabilir: mevcut varlıkların üzerine yazar.
using System.Collections.Generic;
using System.IO;
using ForestSurvival;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildPrototype
{
    const string Root = "Assets/_Game";
    const string MatDir = Root + "/Materials";
    const string PrefabDir = Root + "/Prefabs";
    const string RuleDir = Root + "/Rules";
    const string SceneDir = Root + "/Scenes";
    const string ScenePath = SceneDir + "/Prototype.unity";

    static readonly Dictionary<string, Material> mats = new();

    public static string All()
    {
        foreach (var d in new[] { MatDir, PrefabDir, RuleDir, SceneDir })
            Directory.CreateDirectory(d);
        AssetDatabase.Refresh();

        BuildMaterials();
        var rules = BuildRules();
        var prefabs = BuildPrefabs();
        RegisterPrefabs(prefabs);
        BuildScene(rules, prefabs);
        AssetDatabase.SaveAssets();
        return "OK: " + ScenePath;
    }

    // ---------------- Materyaller ----------------

    static void BuildMaterials()
    {
        Mat("Ground", new Color(0.22f, 0.32f, 0.16f), 0.1f);
        Mat("Trunk", new Color(0.36f, 0.24f, 0.14f), 0.1f);
        Mat("Leaves", new Color(0.13f, 0.38f, 0.16f), 0.1f);
        Mat("Bush", new Color(0.2f, 0.45f, 0.2f), 0.1f);
        Mat("Berry", new Color(0.7f, 0.1f, 0.2f), 0.3f);
        Mat("Rock", new Color(0.45f, 0.45f, 0.47f), 0.2f);
        Mat("Water", new Color(0.15f, 0.35f, 0.55f), 0.9f);
        Mat("Wood", new Color(0.55f, 0.4f, 0.25f), 0.15f);
        Mat("Thatch", new Color(0.62f, 0.52f, 0.3f), 0.1f);
        Mat("Purifier", new Color(0.3f, 0.7f, 0.8f), 0.5f);
        Mat("Creature", new Color(0.03f, 0.03f, 0.04f), 0.6f);
        Mat("Player", new Color(0.95f, 0.55f, 0.15f), 0.3f);
        Mat("Fire", new Color(1f, 0.5f, 0.1f), 0.2f, new Color(4f, 1.6f, 0.3f));
        Mat("Stone", new Color(0.35f, 0.33f, 0.32f), 0.2f);
    }

    static Material Mat(string name, Color c, float smooth, Color? emission = null)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.color = c;
        m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(m);
        mats[name] = m;
        return m;
    }

    // ---------------- Kurallar (Gün 1–5) ----------------

    static DayRule[] BuildRules()
    {
        var list = new List<DayRule>();

        list.Add(Rule(1, "Asit Yağmuru", RuleType.Cevre,
            "Gece asit yağmuru yağacak. Güneş batmadan kampa 3 çatı kurun.",
            "3 çatı kur, gece boyunca çatı altında kal.",
            QuestType.BuildStructures, StructureType.Roof, 3, QuestDeadline.NightStart,
            r => { r.nightAcidRain = true; r.acidDamagePerSecond = 5f; }));

        list.Add(Rule(2, "Susuzluk", RuleType.Biyolojik,
            "Su kaynakları kurudu. Herkes bugün 2 su içmeli.",
            "Su arıtıcı kur; her oyuncu 2 su içsin.",
            QuestType.DrinkWaterPerPlayer, StructureType.WaterPurifier, 2, QuestDeadline.DayEnd,
            r => { r.thirstMultiplier = 2f; r.waterSourcesDry = true; }));

        list.Add(Rule(3, "Sessiz Orman", RuleType.Varlik,
            "Varlıklar sese duyarlı. Koşmayın, ağaç kesmeyin.",
            "Sessizce 20 yiyecek topla.",
            QuestType.GatherFood, StructureType.Roof, 20, QuestDeadline.DayEnd,
            r => { r.noiseThreshold = 0.5f; }));

        list.Add(Rule(4, "Bereketli Gün", RuleType.Kaynak,
            "Orman cömert: toplama %50 daha verimli.",
            "Depoya toplam 100 kaynak koy.",
            QuestType.GatherTotal, StructureType.Roof, 100, QuestDeadline.DayEnd,
            r => { r.gatherMultiplier = 1.5f; }));

        list.Add(Rule(5, "Karanlık Gece", RuleType.Cevre,
            "Ay yok. Işıksız kalan can kaybeder.",
            "4 meşale kur; gece kimse 3 sn'den uzun karanlıkta kalmasın.",
            QuestType.BuildStructures, StructureType.Torch, 4, QuestDeadline.NightStart,
            r => { r.darknessHurts = true; r.darknessDamagePerSecond = 5f; r.darknessGrace = 3f; }));

        return list.ToArray();
    }

    static DayRule Rule(int day, string title, RuleType type, string desc, string quest,
        QuestType qt, StructureType qs, int target, QuestDeadline deadline, System.Action<DayRule> extra)
    {
        string path = $"{RuleDir}/Day{day:00}.asset";
        var r = AssetDatabase.LoadAssetAtPath<DayRule>(path);
        if (r == null)
        {
            r = ScriptableObject.CreateInstance<DayRule>();
            AssetDatabase.CreateAsset(r, path);
        }
        // Varsayılanlara dön, sonra bu günün etkilerini uygula
        r.nightAcidRain = false; r.thirstMultiplier = 1f; r.waterSourcesDry = false;
        r.noiseThreshold = 0f; r.gatherMultiplier = 1f; r.darknessHurts = false;

        r.dayNumber = day; r.title = title; r.type = type; r.description = desc; r.questText = quest;
        r.questType = qt; r.questStructure = qs; r.questTarget = target; r.deadline = deadline;
        extra(r);
        EditorUtility.SetDirty(r);
        return r;
    }

    // ---------------- Prefab'lar ----------------

    class Prefabs
    {
        public GameObject player, roof, torch, purifier, creature;
    }

    static Prefabs BuildPrefabs()
    {
        var p = new Prefabs();

        // Oyuncu
        {
            var go = new GameObject("Player");
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.center = new Vector3(0, 0.9f, 0); cc.radius = 0.4f;
            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
            go.AddComponent<PlayerStats>();
            var ctrl = go.AddComponent<PlayerController>();
            go.AddComponent<PlayerInteraction>();

            var body = Prim(PrimitiveType.Capsule, "Body", go.transform, new Vector3(0, 0.9f, 0), new Vector3(0.8f, 0.9f, 0.8f), "Player", keepCollider: false);
            var hit = body.AddComponent<CapsuleCollider>();
            hit.isTrigger = true;
            var visor = Prim(PrimitiveType.Cube, "Visor", body.transform, new Vector3(0, 0.55f, 0.35f), new Vector3(0.6f, 0.15f, 0.2f), "Creature", keepCollider: false);

            var camGo = new GameObject("Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(go.transform, false);
            camGo.transform.localPosition = new Vector3(0, 1.6f, 0);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 75f;
            camGo.AddComponent<AudioListener>();

            var so = new SerializedObject(ctrl);
            so.FindProperty("playerCamera").objectReferenceValue = cam;
            var hide = so.FindProperty("hideForOwner");
            hide.arraySize = 2;
            hide.GetArrayElementAtIndex(0).objectReferenceValue = body.GetComponent<Renderer>();
            hide.GetArrayElementAtIndex(1).objectReferenceValue = visor.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();

            p.player = Save(go, "Player");
        }

        // Çatı
        {
            var go = new GameObject("Roof");
            go.AddComponent<NetworkObject>();
            var st = go.AddComponent<Structure>(); st.type = StructureType.Roof; st.workRequired = 6;
            foreach (var c in new[] { new Vector2(-1.4f, -1.4f), new Vector2(1.4f, -1.4f), new Vector2(-1.4f, 1.4f), new Vector2(1.4f, 1.4f) })
                Prim(PrimitiveType.Cylinder, "Post", go.transform, new Vector3(c.x, 1.3f, c.y), new Vector3(0.15f, 1.3f, 0.15f), "Wood");
            Prim(PrimitiveType.Cube, "Top", go.transform, new Vector3(0, 2.7f, 0), new Vector3(3.4f, 0.2f, 3.4f), "Thatch");
            p.roof = Save(go, "Roof");
        }

        // Meşale
        {
            var go = new GameObject("Torch");
            go.AddComponent<NetworkObject>();
            var st = go.AddComponent<Structure>(); st.type = StructureType.Torch; st.workRequired = 2;
            go.AddComponent<LightSource>().radius = 7f;
            Prim(PrimitiveType.Cylinder, "Stick", go.transform, new Vector3(0, 0.75f, 0), new Vector3(0.1f, 0.75f, 0.1f), "Wood");
            Prim(PrimitiveType.Sphere, "Flame", go.transform, new Vector3(0, 1.6f, 0), new Vector3(0.3f, 0.35f, 0.3f), "Fire", keepCollider: false);
            AddPointLight(go.transform, new Vector3(0, 1.9f, 0), 10f, 3f);
            p.torch = Save(go, "Torch");
        }

        // Su arıtıcı
        {
            var go = new GameObject("WaterPurifier");
            go.AddComponent<NetworkObject>();
            var st = go.AddComponent<Structure>(); st.type = StructureType.WaterPurifier; st.workRequired = 5;
            go.AddComponent<WaterPurifier>();
            Prim(PrimitiveType.Cube, "Tank", go.transform, new Vector3(0, 0.6f, 0), new Vector3(1f, 1.2f, 1f), "Purifier");
            Prim(PrimitiveType.Cylinder, "Funnel", go.transform, new Vector3(0, 1.35f, 0), new Vector3(1.2f, 0.1f, 1.2f), "Wood", keepCollider: false);
            p.purifier = Save(go, "WaterPurifier");
        }

        // Yaratık
        {
            var go = new GameObject("NoiseCreature");
            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            go.AddComponent<NoiseCreature>();
            Prim(PrimitiveType.Capsule, "Body", go.transform, new Vector3(0, 1.3f, 0), new Vector3(1.1f, 1.3f, 1.1f), "Creature", keepCollider: false);
            Prim(PrimitiveType.Sphere, "EyeL", go.transform, new Vector3(-0.22f, 2.1f, 0.45f), Vector3.one * 0.15f, "Fire", keepCollider: false);
            Prim(PrimitiveType.Sphere, "EyeR", go.transform, new Vector3(0.22f, 2.1f, 0.45f), Vector3.one * 0.15f, "Fire", keepCollider: false);
            p.creature = Save(go, "NoiseCreature");
        }

        return p;
    }

    static GameObject Save(GameObject go, string name)
    {
        var path = $"{PrefabDir}/{name}.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab;
    }

    static void RegisterPrefabs(Prefabs p)
    {
        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        if (list == null)
        {
            list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            AssetDatabase.CreateAsset(list, "Assets/DefaultNetworkPrefabs.asset");
        }
        foreach (var go in new[] { p.roof, p.torch, p.purifier, p.creature })
            if (!list.Contains(go)) list.Add(new NetworkPrefab { Prefab = go });
        EditorUtility.SetDirty(list);
    }

    // ---------------- Sahne ----------------

    static void BuildScene(DayRule[] rules, Prefabs p)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Güneş
        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.shadows = LightShadows.Soft;
        sun.intensity = 1.2f;
        sun.color = new Color(1f, 0.96f, 0.88f);
        sunGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        // Menü kamerası
        var menuCam = new GameObject("MenuCamera");
        menuCam.tag = "MainCamera";
        var mc = menuCam.AddComponent<Camera>();
        menuCam.AddComponent<AudioListener>();
        menuCam.transform.position = new Vector3(0, 22f, -32f);
        menuCam.transform.LookAt(new Vector3(0, 0, 5f));

        // Zemin
        var ground = Prim(PrimitiveType.Plane, "Ground", null, Vector3.zero, new Vector3(22f, 1f, 22f), "Ground");
        ground.isStatic = true;

        // Kamp
        var camp = new GameObject("Camp");
        var fire = new GameObject("Campfire");
        fire.transform.SetParent(camp.transform, false);
        fire.AddComponent<LightSource>().radius = 9f;
        for (int i = 0; i < 6; i++)
        {
            float a = i * 60f;
            var log = Prim(PrimitiveType.Cylinder, "Log", fire.transform, Vector3.zero, new Vector3(0.18f, 0.6f, 0.18f), "Wood", keepCollider: false);
            log.transform.localRotation = Quaternion.Euler(80f, a, 0);
            log.transform.localPosition = Quaternion.Euler(0, a, 0) * new Vector3(0, 0.15f, 0.25f);
        }
        Prim(PrimitiveType.Sphere, "Flame", fire.transform, new Vector3(0, 0.45f, 0), new Vector3(0.6f, 0.8f, 0.6f), "Fire", keepCollider: false);
        AddPointLight(fire.transform, new Vector3(0, 1.2f, 0), 14f, 4f);
        for (int i = 0; i < 8; i++)
        {
            float a = i * 45f * Mathf.Deg2Rad;
            Prim(PrimitiveType.Sphere, "FireStone", fire.transform, new Vector3(Mathf.Cos(a) * 0.9f, 0.1f, Mathf.Sin(a) * 0.9f), new Vector3(0.35f, 0.25f, 0.35f), "Stone", keepCollider: false);
        }

        var spawnRoot = new GameObject("SpawnPoints");
        spawnRoot.transform.SetParent(camp.transform, false);
        var spawns = new List<Transform>();
        for (int i = 0; i < 4; i++)
        {
            float a = (45f + i * 90f) * Mathf.Deg2Rad;
            var s = new GameObject($"Spawn{i + 1}");
            s.transform.SetParent(spawnRoot.transform, false);
            s.transform.position = new Vector3(Mathf.Cos(a) * 4f, 0.1f, Mathf.Sin(a) * 4f);
            spawns.Add(s.transform);
        }

        // Gölet
        var pond = new GameObject("Pond");
        pond.transform.position = new Vector3(26f, 0f, 18f);
        Prim(PrimitiveType.Cylinder, "Water", pond.transform, new Vector3(0, 0.02f, 0), new Vector3(9f, 0.02f, 9f), "Water", keepCollider: false);
        var pondCol = pond.AddComponent<BoxCollider>();
        pondCol.center = new Vector3(0, 0.1f, 0);
        pondCol.size = new Vector3(8f, 0.2f, 8f);
        pond.AddComponent<WaterSource>().radius = 4.5f;

        // Orman
        var forest = new GameObject("Forest");
        var rng = new System.Random(57);
        var placed = new List<Vector3>();
        PlaceMany(rng, placed, 70, 14f, 95f, 3.2f, pos => MakeTree(forest.transform, pos, rng));
        PlaceMany(rng, placed, 35, 9f, 70f, 2.5f, pos => MakeBush(forest.transform, pos, rng));
        PlaceMany(rng, placed, 22, 12f, 85f, 2.5f, pos => MakeRock(forest.transform, pos, rng));

        // Sistemler
        var net = new GameObject("NetworkManager");
        var nm = net.AddComponent<NetworkManager>();
        var utp = net.AddComponent<UnityTransport>();
        nm.NetworkConfig.NetworkTransport = utp;
        nm.NetworkConfig.PlayerPrefab = p.player;
        nm.NetworkConfig.ConnectionApproval = true;
        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        if (list != null && !nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Contains(list))
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(list);
        net.AddComponent<NetworkBootstrap>();

        var game = new GameObject("GameManager");
        game.AddComponent<NetworkObject>();
        var gm = game.AddComponent<GameManager>();
        game.AddComponent<TeamInventory>();
        gm.rules = rules;
        gm.spawnPoints = spawns.ToArray();
        gm.creaturePrefab = p.creature.GetComponent<NetworkObject>();
        gm.recipes = new[]
        {
            new BuildRecipe { type = StructureType.Roof, prefab = p.roof.GetComponent<NetworkObject>(), wood = 4, stone = 0 },
            new BuildRecipe { type = StructureType.Torch, prefab = p.torch.GetComponent<NetworkObject>(), wood = 2, stone = 0 },
            new BuildRecipe { type = StructureType.WaterPurifier, prefab = p.purifier.GetComponent<NetworkObject>(), wood = 5, stone = 3 },
        };

        var ui = new GameObject("HUD");
        ui.AddComponent<GameHUD>();
        var dn = ui.AddComponent<DayNightVisual>();
        dn.sun = sun;

        EditorSceneManager.SaveScene(scene, ScenePath);

        var buildScenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
        foreach (var s in EditorBuildSettings.scenes)
            if (s.path != ScenePath) buildScenes.Add(new EditorBuildSettingsScene(s.path, false));
        EditorBuildSettings.scenes = buildScenes.ToArray();
    }

    static void PlaceMany(System.Random rng, List<Vector3> placed, int count, float minR, float maxR, float spacing, System.Action<Vector3> make)
    {
        var pond = new Vector3(26f, 0f, 18f);
        int made = 0, tries = 0;
        while (made < count && tries++ < count * 40)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Lerp(minR, maxR, Mathf.Sqrt((float)rng.NextDouble()));
            var pos = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (Vector3.Distance(pos, pond) < 8f) continue;
            bool ok = true;
            foreach (var q in placed) if (Vector3.Distance(q, pos) < spacing) { ok = false; break; }
            if (!ok) continue;
            placed.Add(pos);
            make(pos);
            made++;
        }
    }

    static GameObject Node(Transform parent, string name, Vector3 pos, ResourceType yields, int amount, float noise)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.AddComponent<NetworkObject>();
        var n = go.AddComponent<ResourceNode>();
        n.yields = yields; n.maxAmount = amount; n.gatherNoise = noise;
        var visual = new GameObject("Visual");
        visual.transform.SetParent(go.transform, false);
        var s = new SerializedObject(n);
        s.FindProperty("visual").objectReferenceValue = visual;
        s.ApplyModifiedPropertiesWithoutUndo();
        go.isStatic = false;
        return go;
    }

    static void MakeTree(Transform parent, Vector3 pos, System.Random rng)
    {
        float h = 3.5f + (float)rng.NextDouble() * 3f;
        var go = Node(parent, "Tree", pos, ResourceType.Wood, 6, 1f);
        var v = go.transform.Find("Visual");
        Prim(PrimitiveType.Cylinder, "Trunk", v, new Vector3(0, h / 2f, 0), new Vector3(0.45f, h / 2f, 0.45f), "Trunk", keepCollider: false);
        float leaf = 2.2f + (float)rng.NextDouble() * 1.2f;
        Prim(PrimitiveType.Sphere, "Leaves", v, new Vector3(0, h + leaf * 0.3f, 0), new Vector3(leaf, leaf * 1.2f, leaf), "Leaves", keepCollider: false);
        var col = go.AddComponent<CapsuleCollider>();
        col.radius = 0.35f; col.height = h; col.center = new Vector3(0, h / 2f, 0);
        go.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
    }

    static void MakeBush(Transform parent, Vector3 pos, System.Random rng)
    {
        var go = Node(parent, "BerryBush", pos, ResourceType.Food, 4, 0.2f);
        var v = go.transform.Find("Visual");
        Prim(PrimitiveType.Sphere, "Leaves", v, new Vector3(0, 0.5f, 0), new Vector3(1.4f, 1f, 1.4f), "Bush", keepCollider: false);
        for (int i = 0; i < 5; i++)
        {
            float a = i * 72f * Mathf.Deg2Rad;
            Prim(PrimitiveType.Sphere, "Berry", v, new Vector3(Mathf.Cos(a) * 0.6f, 0.6f + (i % 2) * 0.2f, Mathf.Sin(a) * 0.6f), Vector3.one * 0.18f, "Berry", keepCollider: false);
        }
        var col = go.AddComponent<SphereCollider>();
        col.radius = 0.75f; col.center = new Vector3(0, 0.5f, 0);
    }

    static void MakeRock(Transform parent, Vector3 pos, System.Random rng)
    {
        var go = Node(parent, "Rock", pos, ResourceType.Stone, 5, 0.6f);
        var v = go.transform.Find("Visual");
        float s = 1f + (float)rng.NextDouble() * 0.8f;
        var r = Prim(PrimitiveType.Sphere, "Stone", v, new Vector3(0, 0.35f * s, 0), new Vector3(1.4f * s, 0.9f * s, 1.2f * s), "Rock", keepCollider: false);
        r.transform.localRotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 10f);
        var col = go.AddComponent<SphereCollider>();
        col.radius = 0.7f * s; col.center = new Vector3(0, 0.35f * s, 0);
    }

    // ---------------- Yardımcılar ----------------

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, string mat, bool keepCollider = true)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        if (mats.TryGetValue(mat, out var m)) go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    static void AddPointLight(Transform parent, Vector3 localPos, float range, float intensity)
    {
        var l = new GameObject("Light");
        l.transform.SetParent(parent, false);
        l.transform.localPosition = localPos;
        var light = l.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = range;
        light.intensity = intensity;
        light.color = new Color(1f, 0.6f, 0.25f);
        light.shadows = LightShadows.None;
    }
}
