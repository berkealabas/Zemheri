// Kaçış haritası: sık orman + belirgin yerler (kulübe, kaza yapmış araba, avcı kulesi) + anahtar prefab'ı.
//   unity script run --file AgentScripts/BuildRunWorld.cs --entry BuildRunWorld.All
using System.Collections.Generic;
using System.Linq;
using ForestSurvival;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildRunWorld
{
    const string ScenePath = "Assets/_Game/Scenes/Prototype.unity";
    static Terrain T;
    static float G(Vector3 p) => T.SampleHeight(p) + T.transform.position.y;

    public static string All()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        T = Terrain.activeTerrain;
        var log = new System.Text.StringBuilder();
        Random.InitState(1234);

        // ---------- Belirgin yerler ----------
        var old = GameObject.Find("Landmarks"); if (old) Object.DestroyImmediate(old);
        var root = new GameObject("Landmarks");
        var camp = Vector3.zero;
        var cabinPos = new Vector3(-58, 0, -15); cabinPos.y = G(cabinPos);
        var carPos = new Vector3(40, 0, 64); carPos.y = G(carPos);
        var towerPos = new Vector3(-10, 0, 80); towerPos.y = G(towerPos);
        ClearAround(cabinPos, 8.5f); ClearAround(carPos, 6f); ClearAround(towerPos, 5f);

        var woodMat = MakeMat("Assets/_Game/Materials/DoorWood.mat", new Color(0.2f, 0.12f, 0.06f), Color.black);

        // Kulübe: kapı kampa bakar
        var cabin = Place(root, "Landmark_Cabin", "HunterCabin", cabinPos, Quaternion.LookRotation(Flat(camp - cabinPos)));
        var lmC = cabin.AddComponent<Landmark>(); lmC.kind = LandmarkKind.Cabin;
        var mt = cabin.GetComponentInChildren<MeshFilter>().transform; // Blender koordinatları burada
        Vector3 B(float x, float y, float z) => mt.TransformPoint(new Vector3(x, y, z));
        var outward = (B(0, -3, 0.3f) - B(0, -2, 0.3f)).normalized; outward.y = 0; outward.Normalize();
        var h1 = B(-0.55f, -2.05f, 0.32f); var h2 = B(0.55f, -2.05f, 0.32f);
        var doorRoot = new GameObject("Door"); doorRoot.transform.SetParent(cabin.transform, true);
        doorRoot.transform.position = h1; doorRoot.transform.rotation = Quaternion.LookRotation(outward, Vector3.up);
        var pivot = new GameObject("Pivot"); pivot.transform.SetParent(doorRoot.transform, false);
        float side = Mathf.Sign(Vector3.Dot(doorRoot.transform.right, (h2 - h1).normalized));
        var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube); leaf.name = "Leaf";
        leaf.transform.SetParent(pivot.transform, false);
        leaf.transform.localPosition = new Vector3(side * 0.55f, 1.05f, 0f);
        leaf.transform.localScale = new Vector3(1.12f, 2.1f, 0.12f);
        leaf.GetComponent<Renderer>().sharedMaterial = woodMat;
        var door = doorRoot.AddComponent<CabinDoor>(); door.blocker = leaf.GetComponent<Collider>(); door.leaf = pivot.transform;
        var dp = new GameObject("DoorPoint"); dp.transform.SetParent(cabin.transform, true); dp.transform.position = (h1 + h2) / 2f + outward * 1.3f;
        lmC.doorPoint = dp.transform;
        var bs = new GameObject("BatterySpot"); bs.transform.SetParent(cabin.transform, true); bs.transform.position = B(0.9f, 0.9f, 0.45f);
        lmC.spot = bs.transform;
        log.Append($"kulübe {cabinPos} kapı {(h1 + h2) / 2f}; ");

        // Kaza yapmış araba
        var car = Place(root, "Landmark_Car", "WreckedCar", carPos, Quaternion.Euler(0, 35f, 0));
        var lmA = car.AddComponent<Landmark>(); lmA.kind = LandmarkKind.Car;
        car.AddComponent<SiphonPoint>();
        var gs = new GameObject("GasSpot"); gs.transform.SetParent(car.transform, false); gs.transform.localPosition = new Vector3(2.4f, 0.2f, 0.6f);
        lmA.spot = gs.transform;

        // Avcı kulesi
        var tower = Place(root, "Landmark_Tower", "HuntingTower", towerPos, Quaternion.Euler(0, 200f, 0));
        tower.AddComponent<Landmark>().kind = LandmarkKind.Tower;

        // ---------- Anahtar prefab'ı ----------
        var keyPrefab = BuildKey();
        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        if (!list.Contains(keyPrefab)) list.Add(new NetworkPrefab { Prefab = keyPrefab });
        EditorUtility.SetDirty(list);
        var gm = Object.FindAnyObjectByType<GameManager>();
        gm.keyPrefab = keyPrefab.GetComponent<NetworkObject>();
        EditorUtility.SetDirty(gm);

        // ---------- Sık orman ----------
        var oldD = GameObject.Find("DecorDense"); if (oldD) Object.DestroyImmediate(oldD);
        var dense = new GameObject("DecorDense");
        var decor = GameObject.Find("Decor").transform.Cast<Transform>().ToList();
        List<GameObject> Pick(params string[] pre) => decor.Where(t => pre.Any(p => t.name.StartsWith(p))).Select(t => t.gameObject).ToList();
        var trees = Pick("DeadTree", "PineTree", "NormalTree", "MapleTree", "BirchTree");
        var bushes = Pick("Bush");
        var plants = Pick("Plant");
        var avoid = new List<(Vector3, float)> { (camp, 18f), (cabinPos, 9f), (carPos, 7f), (towerPos, 6f) };
        var truck = GameObject.Find("Truck"); if (truck) avoid.Add((truck.transform.position, 12f));
        foreach (var d in Object.FindObjectsByType<Den>()) avoid.Add((d.transform.position, 8f));
        int nt = Scatter(dense.transform, trees, 280, 2.6f, avoid, 0.85f, 1.25f);
        int nb = Scatter(dense.transform, bushes, 170, 1.2f, avoid, 0.9f, 1.4f);
        int np = Scatter(dense.transform, plants, 70, 1.0f, avoid, 0.9f, 1.3f);

        // Kayalar (Forest/Rock görselinden, ağsız kopya) ve devrilmiş kütükler
        var rockSrc = GameObject.Find("Forest").transform.Cast<Transform>().First(t => t.name.StartsWith("Rock"));
        var rv = rockSrc.Find("Visual"); var rsc = rockSrc.GetComponent<SphereCollider>();
        int nr = 0;
        for (int i = 0; i < 400 && nr < 40; i++)
        {
            var p = RandomPos(avoid, 2.5f); if (!p.HasValue) continue;
            var go = new GameObject("RockDecor");
            go.transform.SetParent(dense.transform, false);
            float s = Random.Range(0.7f, 1.6f);
            go.transform.position = p.Value + Vector3.down * 0.3f * s; go.transform.rotation = Quaternion.Euler(0, Random.Range(0, 360f), 0); go.transform.localScale = Vector3.one * s;
            var v = new GameObject("Visual"); v.transform.SetParent(go.transform, false); v.transform.localScale = rv.localScale; v.transform.localRotation = rv.localRotation;
            v.AddComponent<MeshFilter>().sharedMesh = rv.GetComponent<MeshFilter>().sharedMesh;
            v.AddComponent<MeshRenderer>().sharedMaterials = rv.GetComponent<MeshRenderer>().sharedMaterials;
            var c = go.AddComponent<SphereCollider>(); c.radius = rsc.radius; c.center = rsc.center;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            nr++;
        }
        var logAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Models/LogModel.fbx");
        int nl = 0;
        for (int i = 0; i < 300 && nl < 30 && logAsset != null; i++)
        {
            var p = RandomPos(avoid, 3f); if (!p.HasValue) continue;
            var go = new GameObject("FallenLog");
            go.transform.SetParent(dense.transform, false);
            go.transform.position = p.Value; go.transform.rotation = Quaternion.Euler(0, Random.Range(0, 360f), 0);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(logAsset, go.transform);
            var rs = inst.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float len = Mathf.Max(b.size.x, b.size.y, b.size.z);
            float k = Random.Range(3.5f, 5.5f) / Mathf.Max(0.01f, len);
            inst.transform.localScale *= k;
            rs = inst.GetComponentsInChildren<Renderer>(); b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            inst.transform.position += new Vector3(p.Value.x - b.center.x, p.Value.y - b.min.y - 0.12f, p.Value.z - b.center.z);
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>()) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; }
            nl++;
        }
        log.Append($"ağaç +{nt}, çalı +{nb}, bitki +{np}, kaya +{nr}, kütük +{nl}; ");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 0.001f ? Vector3.forward : v.normalized; }

    static GameObject Place(GameObject root, string name, string model, Vector3 pos, Quaternion rot)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(root.transform, false);
        holder.transform.position = pos; holder.transform.rotation = rot;
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Models/{model}.fbx");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder.transform);
        inst.transform.localPosition = Vector3.zero; // dönüş FBX'ten (Z-yukarı düzeltmesi)
        var rs = inst.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        inst.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y - 0.15f, pos.z - b.center.z);
        foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
        {
            var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh;
            mf.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        GameObjectUtility.SetStaticEditorFlags(inst, StaticEditorFlags.BatchingStatic);
        return holder;
    }

    static void ClearAround(Vector3 c, float r)
    {
        foreach (var rootName in new[] { "Decor", "Forest", "LeafDecoys", "DecorDense" })
        {
            var g = GameObject.Find(rootName); if (!g) continue;
            foreach (var t in g.transform.Cast<Transform>().ToList())
            {
                var d = t.position - c; d.y = 0;
                if (d.magnitude < r) Object.DestroyImmediate(t.gameObject);
            }
        }
    }

    static Vector3? RandomPos(List<(Vector3, float)> avoid, float spacing)
    {
        for (int k = 0; k < 20; k++)
        {
            var c = Random.insideUnitCircle * 112f;
            var p = new Vector3(c.x, 0, c.y);
            bool ok = true;
            foreach (var (a, r) in avoid) { var d = p - a; d.y = 0; if (d.magnitude < r) { ok = false; break; } }
            if (!ok) continue;
            bool blocked = false;
            foreach (var col in Physics.OverlapSphere(new Vector3(p.x, G(p) + 1.2f, p.z), spacing * 0.5f))
                if (!(col is TerrainCollider)) { blocked = true; break; }
            if (blocked) continue;
            p.y = G(p);
            return p;
        }
        return null;
    }

    static int Scatter(Transform parent, List<GameObject> sources, int count, float spacing, List<(Vector3, float)> avoid, float sMin, float sMax)
    {
        if (sources.Count == 0) return 0;
        int n = 0;
        for (int i = 0; i < count * 6 && n < count; i++)
        {
            var p = RandomPos(avoid, spacing); if (!p.HasValue) continue;
            var src = sources[Random.Range(0, sources.Count)];
            var go = Object.Instantiate(src, parent);
            go.name = src.name;
            go.transform.position = p.Value + (src.transform.position.y - G(src.transform.position)) * Vector3.up;
            go.transform.rotation = Quaternion.Euler(0, Random.Range(0, 360f), 0) * Quaternion.Euler(src.transform.eulerAngles.x, 0, src.transform.eulerAngles.z);
            go.transform.localScale = src.transform.localScale * Random.Range(sMin, sMax);
            Physics.SyncTransforms();
            n++;
        }
        return n;
    }

    static Material MakeMat(string path, Color col, Color emission)
    {
        var dir = System.IO.Path.GetDirectoryName(path);
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/_Game", "Materials");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", col);
        m.SetFloat("_Smoothness", 0.35f);
        if (emission.maxColorComponent > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject BuildKey()
    {
        const string path = "Assets/_Game/Prefabs/KeyItem.prefab";
        if (!AssetDatabase.LoadAssetAtPath<GameObject>(path)) AssetDatabase.CopyAsset("Assets/_Game/Prefabs/GasCan.prefab", path);
        var gold = MakeMat("Assets/_Game/Materials/KeyGold.mat", new Color(0.95f, 0.75f, 0.25f), new Color(0.55f, 0.4f, 0.08f));
        // Anahtar ağı: halka + gövde + dişler (büyükçe ki gece bulunabilsin)
        var parts = new List<CombineInstance>();
        void Add(PrimitiveType t, Vector3 pos, Vector3 scale, Vector3 rot)
        {
            var g = GameObject.CreatePrimitive(t);
            var mesh = g.GetComponent<MeshFilter>().sharedMesh;
            parts.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, Quaternion.Euler(rot), scale) });
            Object.DestroyImmediate(g);
        }
        Add(PrimitiveType.Cylinder, new Vector3(-0.2f, 0, 0), new Vector3(0.18f, 0.02f, 0.18f), Vector3.zero);
        Add(PrimitiveType.Cube, new Vector3(0.05f, 0, 0), new Vector3(0.36f, 0.035f, 0.05f), Vector3.zero);
        Add(PrimitiveType.Cube, new Vector3(0.17f, 0, -0.05f), new Vector3(0.04f, 0.035f, 0.08f), Vector3.zero);
        Add(PrimitiveType.Cube, new Vector3(0.09f, 0, -0.045f), new Vector3(0.035f, 0.035f, 0.06f), Vector3.zero);
        var keyMesh = new Mesh { name = "KeyMesh" };
        keyMesh.CombineMeshes(parts.ToArray(), true, true);
        var meshPath = "Assets/_Game/Models/KeyMesh.asset";
        var oldMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath); if (oldMesh) AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(keyMesh, meshPath);

        var root = PrefabUtility.LoadPrefabContents(path);
        root.name = "KeyItem";
        var lg = root.GetComponent<Log>(); lg.partName = "Anahtar";
        var rb = root.GetComponent<Rigidbody>(); rb.mass = 1f;
        var col = root.GetComponent<BoxCollider>(); col.size = new Vector3(0.6f, 0.25f, 0.4f); col.center = Vector3.zero;
        foreach (Transform c in root.transform.Cast<Transform>().ToList()) Object.DestroyImmediate(c.gameObject);
        var vis = new GameObject("Key"); vis.transform.SetParent(root.transform, false);
        vis.transform.localScale = Vector3.one * 1.4f;
        vis.AddComponent<MeshFilter>().sharedMesh = keyMesh;
        vis.AddComponent<MeshRenderer>().sharedMaterial = gold;
        // Gece bulunabilsin diye küçük sıcak ışık
        var lightGo = new GameObject("Glint"); lightGo.transform.SetParent(root.transform, false); lightGo.transform.localPosition = Vector3.up * 0.3f;
        var l = lightGo.AddComponent<Light>(); l.type = LightType.Point; l.range = 3f; l.intensity = 1.5f; l.color = new Color(1f, 0.8f, 0.4f); l.shadows = LightShadows.None;
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }
}
