// Folklor yaratıkları: Tepegöz (Taşıyıcı'nın yerine), Gulyabani (Dinleyen'in yerine), Albastı, Karakoncolos.
// Modeller Unity'de ilkel şekillerden üretilir (Blender kapalıyken). Demir çivi kutuları da yerleştirilir.
//   unity script run --file AgentScripts/BuildFolk.cs --entry BuildFolk.All
using System.Collections.Generic;
using System.Linq;
using ForestSurvival;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildFolk
{
    const string ScenePath = "Assets/_Game/Scenes/Prototype.unity";
    const string MatDir = "Assets/_Game/Materials/Folk";

    // ---------- ağ kurucu (Blender koordinatı: x sağ, y arka(-y ön), z yukarı → Unity: x, z, -y) ----------
    class Builder
    {
        public readonly Dictionary<Material, List<CombineInstance>> parts = new();
        static Mesh cone8, cone4, sphere;
        static Vector3 U(Vector3 b) => new Vector3(b.x, b.z, -b.y);
        public void Add(Material m, Mesh mesh, Matrix4x4 trs)
        {
            if (!parts.TryGetValue(m, out var l)) parts[m] = l = new List<CombineInstance>();
            l.Add(new CombineInstance { mesh = mesh, transform = trs });
        }
        public void Limb(Vector3 a, Vector3 b, float r1, float r2, Material m, int v = 8)
        {
            var ua = U(a); var ub = U(b); var d = ub - ua;
            if (d.magnitude < 0.001f) return;
            var mesh = Cone(v, r1, r2);
            Add(m, mesh, Matrix4x4.TRS(ua, Quaternion.FromToRotation(Vector3.up, d.normalized), new Vector3(1, d.magnitude, 1)));
        }
        public void Blob(Vector3 c, Vector3 scale, Material m, Vector3 rotDegB = default)
        {
            if (sphere == null) { var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); sphere = g.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(g); }
            var rot = Quaternion.Euler(-rotDegB.x, -rotDegB.z, rotDegB.y);
            Add(m, sphere, Matrix4x4.TRS(U(c), rot, new Vector3(scale.x, scale.z, scale.y) * 2f));
        }
        static readonly Dictionary<(int, float, float), Mesh> coneCache = new();
        static Mesh Cone(int v, float r1, float r2)
        {
            r1 = Mathf.Round(r1 * 1000f) / 1000f; r2 = Mathf.Round(r2 * 1000f) / 1000f;
            if (coneCache.TryGetValue((v, r1, r2), out var cached) && cached != null) return cached;
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int i = 0; i < v; i++)
            {
                float a = i / (float)v * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * r1, 0, Mathf.Sin(a) * r1));
                verts.Add(new Vector3(Mathf.Cos(a) * r2, 1, Mathf.Sin(a) * r2));
            }
            for (int i = 0; i < v; i++)
            {
                int a0 = i * 2, a1 = i * 2 + 1, b0 = ((i + 1) % v) * 2, b1 = ((i + 1) % v) * 2 + 1;
                tris.AddRange(new[] { a0, a1, b1, a0, b1, b0 });
            }
            int cb = verts.Count; verts.Add(Vector3.zero); int ct = verts.Count; verts.Add(Vector3.up);
            for (int i = 0; i < v; i++)
            {
                int a0 = i * 2, b0 = ((i + 1) % v) * 2;
                tris.AddRange(new[] { cb, a0, b0, ct, b0 + 1, a0 + 1 });
            }
            var m = new Mesh { name = $"cone{v}" }; m.SetVertices(verts); m.SetTriangles(tris, 0); m.RecalculateNormals(); m.RecalculateBounds();
            coneCache[(v, r1, r2)] = m;
            return m;
        }
        public GameObject Build(string name)
        {
            var mats = parts.Keys.ToList();
            var subs = new List<CombineInstance>();
            foreach (var mat in mats)
            {
                var sub = new Mesh(); sub.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                sub.CombineMeshes(parts[mat].ToArray(), true, true);
                subs.Add(new CombineInstance { mesh = sub, transform = Matrix4x4.identity });
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(subs.ToArray(), false, false);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var path = $"Assets/_Game/Models/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats.ToArray();
            return go;
        }
    }

    static Material Mat(string name, Color c, float smooth = 0.2f, Color? emit = null)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/_Game/Materials", "Folk");
        var path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth);
        if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

    static GameObject Tepegoz()
    {
        var b = new Builder();
        var SK = Mat("TepeSkin", new Color(0.42f, 0.30f, 0.24f)); var DK = Mat("TepeDark", new Color(0.15f, 0.10f, 0.08f));
        var SC = Mat("TepeSclera", new Color(0.92f, 0.88f, 0.78f), 0.6f); var IR = Mat("TepeIris", new Color(1f, 0.35f, 0.05f), 0.8f, new Color(4f, 1.1f, 0.15f));
        var CL = Mat("TepeCloth", new Color(0.25f, 0.2f, 0.12f));
        foreach (var s in new[] { -1f, 1f })
        {
            b.Limb(V(0.35f * s, 0, 0), V(0.38f * s, 0.05f, 0.9f), 0.16f, 0.2f, SK); b.Limb(V(0.38f * s, 0.05f, 0.9f), V(0.32f * s, 0, 1.45f), 0.2f, 0.24f, SK);
            b.Blob(V(0.36f * s, -0.12f, 0.06f), V(0.17f, 0.28f, 0.09f), DK);
            var sh = V(0.7f * s, 0.12f, 2.45f); var el = V(0.95f * s, -0.15f, 1.75f); var wr = V(0.85f * s, -0.35f, 1.1f);
            b.Limb(sh, el, 0.2f, 0.17f, SK); b.Limb(el, wr, 0.17f, 0.14f, SK); b.Blob(wr + V(0, -0.05f, -0.12f), V(0.18f, 0.16f, 0.2f), SK);
        }
        b.Blob(V(0, 0.05f, 1.75f), V(0.62f, 0.5f, 0.55f), SK);
        b.Blob(V(0, 0.12f, 2.3f), V(0.72f, 0.55f, 0.48f), SK);
        b.Blob(V(0, 0.02f, 1.45f), V(0.5f, 0.42f, 0.22f), CL);
        b.Blob(V(0, -0.12f, 2.82f), V(0.36f, 0.36f, 0.4f), SK);
        b.Blob(V(0, -0.42f, 2.9f), V(0.2f, 0.1f, 0.18f), SC);
        b.Blob(V(0, -0.5f, 2.9f), V(0.1f, 0.05f, 0.1f), IR);
        b.Blob(V(0, -0.36f, 2.66f), V(0.18f, 0.08f, 0.05f), DK);
        return b.Build("TepegozModel");
    }

    static GameObject Gulyabani()
    {
        var b = new Builder(); Random.InitState(7);
        var HR = Mat("GulHair", new Color(0.12f, 0.10f, 0.08f)); var GS = Mat("GulSkin", new Color(0.35f, 0.32f, 0.28f)); var GE = Mat("GulEye", new Color(0.85f, 0.85f, 0.6f), 0.6f, new Color(1.6f, 1.6f, 0.9f));
        foreach (var s in new[] { -1f, 1f }) { b.Limb(V(0.2f * s, 0, 0), V(0.22f * s, 0.08f, 0.9f), 0.07f, 0.09f, GS); b.Limb(V(0.22f * s, 0.08f, 0.9f), V(0.18f * s, 0.05f, 1.5f), 0.09f, 0.12f, HR); }
        b.Blob(V(0, 0.1f, 1.85f), V(0.32f, 0.28f, 0.5f), HR); b.Blob(V(0, -0.05f, 2.35f), V(0.4f, 0.32f, 0.3f), HR, V(23, 0, 0));
        b.Blob(V(0, -0.35f, 2.5f), V(0.2f, 0.22f, 0.24f), GS);
        foreach (var s in new[] { -1f, 1f }) b.Blob(V(0.07f * s, -0.53f, 2.55f), V(0.035f, 0.02f, 0.025f), GE);
        for (int i = 0; i < 70; i++)
        {
            float a = Random.Range(0, Mathf.PI * 2f), z = Random.Range(1.2f, 2.55f);
            var bs = V(Mathf.Cos(a) * 0.34f, 0.1f + Mathf.Sin(a) * 0.28f, z);
            b.Limb(bs, bs + V(Mathf.Cos(a) * 0.12f, Mathf.Sin(a) * 0.12f, -Random.Range(0.25f, 0.5f)), 0.05f, 0.005f, HR, 4);
        }
        foreach (var s in new[] { -1f, 1f })
        {
            var sh = V(0.4f * s, -0.05f, 2.35f); var el = V(0.55f * s, -0.35f, 1.6f); var wr = V(0.5f * s, -0.45f, 0.75f);
            b.Limb(sh, el, 0.09f, 0.07f, HR); b.Limb(el, wr, 0.07f, 0.05f, GS);
            for (int k = -1; k <= 1; k++) b.Limb(wr, wr + V(0.04f * k, -0.1f, -0.32f), 0.02f, 0.004f, GS, 4);
        }
        return b.Build("GulyabaniModel");
    }

    static GameObject AlbastiM()
    {
        var b = new Builder(); Random.InitState(11);
        var DR = Mat("AlbDress", new Color(0.75f, 0.72f, 0.66f)); var RH = Mat("AlbHair", new Color(0.55f, 0.08f, 0.04f), 0.4f, new Color(0.25f, 0.02f, 0.0f));
        var AS = Mat("AlbSkin", new Color(0.78f, 0.74f, 0.7f)); var AE = Mat("AlbEye", new Color(0.05f, 0.02f, 0.02f));
        b.Limb(V(0, 0, 0.02f), V(0, 0, 1.3f), 0.42f, 0.16f, DR, 12);
        b.Blob(V(0, 0, 1.45f), V(0.17f, 0.12f, 0.22f), DR);
        b.Blob(V(0, -0.02f, 1.78f), V(0.11f, 0.12f, 0.15f), AS);
        foreach (var s in new[] { -1f, 1f }) b.Blob(V(0.04f * s, -0.12f, 1.8f), V(0.025f, 0.01f, 0.03f), AE);
        for (int i = 0; i < 46; i++)
        {
            float a = i > 8 ? Random.Range(-Mathf.PI * 0.9f, Mathf.PI * 0.9f) : Random.Range(-0.6f, 0.6f) + Mathf.PI * 1.5f;
            var bs = V(Mathf.Cos(a) * 0.11f, Mathf.Sin(a) * 0.11f, 1.9f);
            b.Limb(bs, bs + V(Mathf.Cos(a) * 0.18f, Mathf.Sin(a) * 0.18f, -Random.Range(0.7f, 1.25f)), 0.035f, 0.004f, RH, 4);
        }
        foreach (var s in new[] { -1f, 1f })
        {
            var sh = V(0.18f * s, 0, 1.55f); var el = V(0.28f * s, -0.15f, 1.15f); var wr = V(0.25f * s, -0.3f, 0.8f);
            b.Limb(sh, el, 0.04f, 0.035f, AS); b.Limb(el, wr, 0.035f, 0.025f, AS);
            for (int k = -1; k <= 1; k++) b.Limb(wr, wr + V(0.02f * k, -0.06f, -0.22f), 0.01f, 0.002f, AS, 4);
        }
        return b.Build("AlbastiModel");
    }

    static GameObject KarakoncolosM()
    {
        var b = new Builder(); Random.InitState(5);
        var KH = Mat("KaraHair", new Color(0.08f, 0.07f, 0.07f)); var KS = Mat("KaraSkin", new Color(0.2f, 0.17f, 0.16f));
        var KE = Mat("KaraEye", new Color(0.6f, 0.85f, 1f), 0.8f, new Color(1.5f, 2.4f, 3f)); var KHN = Mat("KaraHorn", new Color(0.6f, 0.55f, 0.45f), 0.4f);
        foreach (var s in new[] { -1f, 1f })
        {
            b.Limb(V(0.18f * s, 0, 0), V(0.2f * s, 0.1f, 0.55f), 0.07f, 0.08f, KH); b.Limb(V(0.2f * s, 0.1f, 0.55f), V(0.17f * s, 0.05f, 0.85f), 0.08f, 0.1f, KH);
            b.Blob(V(0.19f * s, -0.1f, 0.04f), V(0.09f, 0.16f, 0.05f), KS);
        }
        b.Blob(V(0, 0.15f, 1.15f), V(0.38f, 0.34f, 0.42f), KH, V(29, 0, 0));
        b.Blob(V(0, -0.2f, 1.4f), V(0.2f, 0.2f, 0.2f), KH);
        b.Blob(V(0, -0.36f, 1.38f), V(0.12f, 0.1f, 0.09f), KS);
        foreach (var s in new[] { -1f, 1f })
        {
            b.Blob(V(0.07f * s, -0.39f, 1.46f), V(0.03f, 0.02f, 0.03f), KE);
            b.Limb(V(0.1f * s, -0.2f, 1.56f), V(0.22f * s, -0.1f, 1.85f), 0.04f, 0.008f, KHN, 6);
        }
        for (int i = 0; i < 60; i++)
        {
            float a = Random.Range(0, Mathf.PI * 2f), z = Random.Range(0.7f, 1.5f);
            var bs = V(Mathf.Cos(a) * 0.32f, 0.15f + Mathf.Sin(a) * 0.3f, z);
            b.Limb(bs, bs + V(Mathf.Cos(a) * 0.1f, Mathf.Sin(a) * 0.1f, -Random.Range(0.2f, 0.4f)), 0.045f, 0.005f, KH, 4);
        }
        foreach (var s in new[] { -1f, 1f })
        {
            var sh = V(0.32f * s, -0.05f, 1.35f); var el = V(0.45f * s, -0.3f, 0.9f); var wr = V(0.4f * s, -0.45f, 0.45f);
            b.Limb(sh, el, 0.07f, 0.05f, KH); b.Limb(el, wr, 0.05f, 0.035f, KS);
            for (int k = -1; k <= 1; k++) b.Limb(wr, wr + V(0.03f * k, -0.08f, -0.2f), 0.015f, 0.003f, KHN, 4);
        }
        return b.Build("KarakoncolosModel");
    }

    static void SetVisual(GameObject prefabRoot, GameObject model)
    {
        var vis = prefabRoot.transform.Find("Visual");
        if (vis == null) { vis = new GameObject("Visual").transform; vis.SetParent(prefabRoot.transform, false); }
        foreach (Transform c in vis.Cast<Transform>().ToList()) Object.DestroyImmediate(c.gameObject);
        model.transform.SetParent(vis, false);
        model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
        prefabRoot.GetComponent<Monster>().visual = vis;
    }

    static GameObject SwapPrefab(string path, GameObject model, System.Action<GameObject> extra)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        SetVisual(root, model);
        extra?.Invoke(root);
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    static GameObject NewMonsterPrefab<T>(string path, GameObject model, bool collider, float height) where T : Monster
    {
        var root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
        root.AddComponent<NetworkObject>();
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false; nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
        root.AddComponent<T>();
        if (collider) { var c = root.AddComponent<CapsuleCollider>(); c.radius = 0.45f; c.height = height; c.center = new Vector3(0, height / 2f, 0); }
        SetVisual(root, model);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    public static string All()
    {
        var log = new System.Text.StringBuilder();
        // Tepegöz → Taşıyıcı prefab'ı
        var tepe = Tepegoz();
        SwapPrefab("Assets/_Game/Prefabs/Carrier.prefab", tepe, root =>
        {
            var c = root.GetComponent<Carrier>(); c.eyeHeight = 2.9f; c.bodyRadius = 0.75f;
            var cap = root.GetComponent<CapsuleCollider>(); cap.radius = 0.7f; cap.height = 3.1f; cap.center = new Vector3(0, 1.55f, 0);
            var eye = new GameObject("EyeGlow"); eye.transform.SetParent(root.transform.Find("Visual"), false); eye.transform.localPosition = new Vector3(0, 2.9f, 0.55f);
            var l = eye.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.35f, 0.08f); l.range = 7f; l.intensity = 3f; l.shadows = LightShadows.None;
        });
        // Gulyabani → Dinleyen prefab'ı
        SwapPrefab("Assets/_Game/Prefabs/Listener.prefab", Gulyabani(), root =>
        {
            var cap = root.GetComponent<CapsuleCollider>(); if (cap) { cap.height = 2.7f; cap.center = new Vector3(0, 1.35f, 0); }
        });
        var alb = NewMonsterPrefab<Albasti>("Assets/_Game/Prefabs/Albasti.prefab", AlbastiM(), false, 2f);
        var kara = NewMonsterPrefab<Karakoncolos>("Assets/_Game/Prefabs/Karakoncolos.prefab", KarakoncolosM(), true, 1.8f);
        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        foreach (var p in new[] { alb, kara }) if (!list.Contains(p)) list.Add(new NetworkPrefab { Prefab = p });
        EditorUtility.SetDirty(list);

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var gm = Object.FindAnyObjectByType<GameManager>();
        gm.albastiPrefab = alb.GetComponent<NetworkObject>();
        gm.karakoncolosPrefab = kara.GetComponent<NetworkObject>();
        EditorUtility.SetDirty(gm);

        // Demir çivi kutuları: kulübenin içinde ve arabanın bagajında
        foreach (var old in Object.FindObjectsByType<IronBox>()) Object.DestroyImmediate(old.gameObject);
        var metal = Mat("IronBox", new Color(0.3f, 0.3f, 0.32f), 0.5f);
        var cabin = Object.FindObjectsByType<Landmark>().FirstOrDefault(l => l.kind == LandmarkKind.Cabin);
        var car = Object.FindObjectsByType<Landmark>().FirstOrDefault(l => l.kind == LandmarkKind.Car);
        void Box(Transform parent, Vector3 worldPos, Quaternion rot)
        {
            var bx = GameObject.CreatePrimitive(PrimitiveType.Cube); bx.name = "DemirCiviKutusu";
            bx.transform.SetParent(parent, true); bx.transform.position = worldPos; bx.transform.rotation = rot; bx.transform.localScale = new Vector3(0.5f, 0.3f, 0.35f);
            bx.GetComponent<Renderer>().sharedMaterial = metal;
            bx.AddComponent<IronBox>();
        }
        if (cabin != null && cabin.spot != null) Box(cabin.transform, cabin.spot.position + cabin.transform.right * 1.6f + Vector3.up * 0.1f, cabin.transform.rotation);
        if (car != null) Box(car.transform, car.transform.position - car.transform.forward * 2.9f + car.transform.right * 0.6f + Vector3.up * 0.15f, car.transform.rotation);
        log.Append($"kutular: kulübe {(cabin != null)}, araba {(car != null)}; ");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        log.Append("folklor yaratıkları hazır");
        return log.ToString();
    }
}
