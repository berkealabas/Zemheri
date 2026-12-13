// Orman görünümünü kurar: Quaternius modelleri, arazi, süs bitkileri, post-processing.
// BuildPrototype.All çalıştırıldıktan sonra çalıştırılır:
//   unity script run --file AgentScripts/BuildForest.cs --entry BuildForest.All
using System.Collections.Generic;
using System.IO;
using ForestSurvival;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class BuildForest
{
    const string Q = "Assets/_Game/ThirdParty/Quaternius";
    const string QMat = Q + "/Materials";
    const string GroundDir = "Assets/_Game/Textures";
    const string SettingsDir = "Assets/_Game/Settings";
    const string ScenePath = "Assets/_Game/Scenes/Prototype.unity";

    const float MapSize = 260f;      // arazi kenarı (m)
    const float PlayRadius = 112f;   // oynanabilir yarıçap
    static readonly Vector3 PondCenter = new(30f, 0f, 22f);
    const float PondRadius = 6.5f;
    const float WaterY = -0.45f;

    static Terrain terrain;
    static System.Random rng;

    public static string All()
    {
        Directory.CreateDirectory(QMat);
        Directory.CreateDirectory(GroundDir);
        Directory.CreateDirectory(SettingsDir);
        AssetDatabase.Refresh();

        SetupTextures();
        var qm = SetupMaterials();
        RemapModels(qm);
        var groundLayers = BuildGroundLayers();
        var profile = BuildPostProfile();
        EnablePostOnPlayer();
        TuneUrpAsset();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        string log = BuildWorld(groundLayers, profile);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return log;
    }

    // ---------------- Dokular ve materyaller ----------------

    static void SetupTextures()
    {
        foreach (var path in Directory.GetFiles(Q + "/Textures", "*.png"))
        {
            var p = path.Replace('\\', '/');
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            if (ti == null) continue;
            bool normal = p.EndsWith("_Normal.png");
            bool bark = p.Contains("_Bark") || p.Contains("_Trunk");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.alphaIsTransparency = !normal && !bark;
            ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.mipmapEnabled = true;
            ti.SaveAndReimport();
        }
    }

    static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Q}/Textures/{name}.png");

    static Dictionary<string, Material> SetupMaterials()
    {
        var d = new Dictionary<string, Material>();
        foreach (var t in new[] { "NormalTree", "MapleTree", "BirchTree", "PineTree" })
            d[$"{t}_Bark"] = MakeMat($"{t}_Bark", Tex($"{t}_Bark"), Tex($"{t}_Bark_Normal"), false, Color.white);
        // Yapraklar: beyaz dokular yaz ormanı tonlarıyla boyanır, böylece orman tutarlı görünür
        d["NormalTree_Leaves"] = MakeMat("NormalTree_Leaves", Tex("Leaves_BW"), null, true, new Color(0.33f, 0.56f, 0.17f));
        d["BirchTree_Leaves"] = MakeMat("BirchTree_Leaves", Tex("Leaves_BW"), null, true, new Color(0.52f, 0.7f, 0.22f));
        d["MapleTree_Leaves"] = MakeMat("MapleTree_Leaves", Tex("MapleTree_Leaves_BW"), null, true, new Color(0.38f, 0.58f, 0.18f));
        d["PineTree_Leaves"] = MakeMat("PineTree_Leaves", Tex("PineTree_Leaves"), null, true, new Color(0.42f, 0.72f, 0.42f));
        d["Bush_Leaves"] = MakeMat("Bush_Leaves", Tex("Bush_Leaves"), null, true, new Color(0.85f, 1f, 0.8f));
        d["Flowers"] = MakeMat("Flowers", Tex("Flowers"), null, true, Color.white);
        d["Grass"] = MakeMat("Grass", Tex("Grass"), null, true, new Color(1.15f, 1.35f, 0.95f));
        d["Lit"] = d["Grass"];
        d["Rock"] = MakeMat("Rock", Tex("Rocks"), null, false, Color.white);
        return d;
    }

    static Material MakeMat(string name, Texture2D albedo, Texture2D normal, bool cutout, Color tint)
    {
        string path = $"{QMat}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetTexture("_BaseMap", albedo);
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Smoothness", 0.08f);
        m.SetFloat("_Metallic", 0f);
        if (normal != null)
        {
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
        }
        else
        {
            m.SetTexture("_BumpMap", null);
            m.DisableKeyword("_NORMALMAP");
        }
        if (cutout)
        {
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.45f);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.doubleSidedGI = true;
        }
        else
        {
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_Cull", (float)CullMode.Back);
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)RenderQueue.Geometry;
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static void RemapModels(Dictionary<string, Material> qm)
    {
        foreach (var path in Directory.GetFiles(Q + "/FBX", "*.fbx"))
        {
            var p = path.Replace('\\', '/');
            var mi = (ModelImporter)AssetImporter.GetAtPath(p);
            if (mi == null) continue;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            var names = new HashSet<string>();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                foreach (var m in r.sharedMaterials) if (m != null) names.Add(m.name);
            foreach (var n in names)
                if (qm.TryGetValue(n, out var target))
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), n), target);
            mi.SaveAndReimport();
        }
    }

    static GameObject Model(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Q}/FBX/{name}.fbx");

    // ---------------- Zemin ----------------

    static TerrainLayer[] BuildGroundLayers()
    {
        return new[]
        {
            Layer("Ground_Grass", new Color(0.33f, 0.47f, 0.2f), new Color(0.27f, 0.4f, 0.16f), 11),
            Layer("Ground_Forest", new Color(0.26f, 0.3f, 0.15f), new Color(0.33f, 0.27f, 0.16f), 23),
            Layer("Ground_Dirt", new Color(0.45f, 0.36f, 0.24f), new Color(0.38f, 0.3f, 0.2f), 37),
            Layer("Ground_Mud", new Color(0.28f, 0.24f, 0.17f), new Color(0.22f, 0.2f, 0.15f), 51),
        };
    }

    static TerrainLayer Layer(string name, Color a, Color b, int seed)
    {
        string texPath = $"{GroundDir}/{name}.png";
        const int N = 256;
        var tex = new Texture2D(N, N, TextureFormat.RGB24, true);
        var r = new System.Random(seed);
        float ox = (float)r.NextDouble() * 100f, oy = (float)r.NextDouble() * 100f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                // Döşenebilir gürültü: iki ölçek, kenarlar sarmalanır
                float u = x / (float)N, v = y / (float)N;
                float n = Tileable(u, v, 4f, ox, oy) * 0.6f + Tileable(u, v, 16f, ox + 7, oy + 3) * 0.4f;
                var c = Color.Lerp(a, b, Mathf.SmoothStep(0.2f, 0.8f, n));
                float speck = (float)r.NextDouble();
                if (speck > 0.985f) c *= 1.15f;
                else if (speck < 0.015f) c *= 0.85f;
                tex.SetPixel(x, y, c);
            }
        tex.Apply();
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(texPath);

        string layerPath = $"{GroundDir}/{name}.terrainlayer";
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, layerPath);
        }
        layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        layer.tileSize = new Vector2(8f, 8f);
        layer.smoothness = 0f;
        EditorUtility.SetDirty(layer);
        return layer;
    }

    static float Tileable(float u, float v, float freq, float ox, float oy)
    {
        float a = Mathf.PerlinNoise(ox + u * freq, oy + v * freq);
        float b = Mathf.PerlinNoise(ox + (u - 1f) * freq, oy + v * freq);
        float c = Mathf.PerlinNoise(ox + u * freq, oy + (v - 1f) * freq);
        float d = Mathf.PerlinNoise(ox + (u - 1f) * freq, oy + (v - 1f) * freq);
        float ab = Mathf.Lerp(a, b, u), cd = Mathf.Lerp(c, d, u);
        return Mathf.Lerp(ab, cd, v);
    }

    // ---------------- Post-processing ----------------

    static VolumeProfile BuildPostProfile()
    {
        string path = $"{SettingsDir}/ForestPostFX.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.95f);
        bloom.intensity.Override(0.55f);
        bloom.scatter.Override(0.65f);

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.Neutral);

        var color = profile.Add<ColorAdjustments>(true);
        color.postExposure.Override(0.15f);
        color.contrast.Override(14f);
        color.saturation.Override(14f);

        var smh = profile.Add<ShadowsMidtonesHighlights>(true);
        smh.shadows.Override(new Vector4(0.92f, 0.98f, 1.08f, 0f));   // gölgeler hafif mavi-yeşil
        smh.highlights.Override(new Vector4(1.06f, 1.0f, 0.92f, 0f)); // ışıklar sıcak

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.28f);
        vig.smoothness.Override(0.45f);

        foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        return profile;
    }

    static void EnablePostOnPlayer()
    {
        const string path = "Assets/_Game/Prefabs/Player.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        foreach (var cam in root.GetComponentsInChildren<Camera>(true))
        {
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.farClipPlane = 250f;
        }
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
    }

    static void TuneUrpAsset()
    {
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            urp.shadowDistance = 70f;
            urp.supportsHDR = true;
            EditorUtility.SetDirty(urp);
        }
    }

    // ---------------- Dünya ----------------

    static string BuildWorld(TerrainLayer[] layers, VolumeProfile profile)
    {
        rng = new System.Random(5757);

        // Eski zemin ve ormanı kaldır
        foreach (var n in new[] { "Ground", "Forest", "Decor", "Terrain", "PostFX", "Bounds" })
        {
            var old = GameObject.Find(n);
            if (old != null) Object.DestroyImmediate(old);
        }

        BuildTerrain(layers);

        // Kamp ve doğma noktaları zemine otursun
        var spawnRoot = GameObject.Find("Camp/SpawnPoints");
        if (spawnRoot != null)
            foreach (Transform s in spawnRoot.transform)
            {
                var p = s.position; p.y = Height(p) + 0.1f; s.position = p;
            }

        // Gölet: çukura otur
        var pond = GameObject.Find("Pond");
        if (pond != null)
        {
            pond.transform.position = new Vector3(PondCenter.x, WaterY, PondCenter.z);
            var water = pond.transform.Find("Water");
            if (water != null)
            {
                water.localPosition = Vector3.zero;
                water.localScale = new Vector3(PondRadius * 2.3f, 0.02f, PondRadius * 2.3f);
            }
            var bc = pond.GetComponent<BoxCollider>();
            if (bc != null) { bc.center = new Vector3(0, 0.05f, 0); bc.size = new Vector3(PondRadius * 2f, 0.1f, PondRadius * 2f); }
            var ws = pond.GetComponent<WaterSource>();
            if (ws != null) ws.radius = PondRadius;
        }

        var forest = new GameObject("Forest");
        var decor = new GameObject("Decor");
        var placed = new List<Vector3>();

        string[] treeModels =
        {
            "NormalTree_1", "NormalTree_2", "NormalTree_3", "NormalTree_4", "NormalTree_1", "NormalTree_2",
            "PineTree_1", "PineTree_2", "PineTree_4", "PineTree_5", "PineTree_2", "PineTree_4", "PineTree_2",
            "BirchTree_1", "BirchTree_2", "BirchTree_3", "BirchTree_5",
            "MapleTree_1", "MapleTree_2", "MapleTree_5",
        };
        string[] foodBushes = { "Bush_Flowers", "Bush_Large_Flowers", "Bush_Small_Flowers" };
        string[] rocks = { "Rock_1", "Rock_2", "Rock_3", "Rock_4", "Rock_5" };

        int trees = PlaceMany(placed, 220, 16f, PlayRadius, 3.6f, pos =>
            ResourceModel(forest.transform, "Tree", pos, ResourceType.Wood, 6, 1f, Pick(treeModels), Range(0.9f, 1.35f), true));
        int bushes = PlaceMany(placed, 50, 12f, PlayRadius * 0.85f, 3f, pos =>
            ResourceModel(forest.transform, "BerryBush", pos, ResourceType.Food, 4, 0.2f, Pick(foodBushes), Range(0.8f, 1.1f), false));
        int rockCount = PlaceMany(placed, 38, 14f, PlayRadius, 3f, pos =>
            ResourceModel(forest.transform, "Rock", pos, ResourceType.Stone, 5, 0.6f, Pick(rocks), Range(1.2f, 1.9f), false));

        // Süs: kuru ağaçlar (çarpışmalı), çalılar, bitkiler, çiçekler, çimen
        int dead = PlaceMany(placed, 35, 25f, PlayRadius + 8f, 4f, pos =>
        {
            var go = Decor(decor.transform, Pick(new[] { "DeadTree_1", "DeadTree_2", "DeadTree_3", "DeadTree_5", "DeadTree_6", "DeadTree_9", "DeadTree_10" }), pos, Range(0.9f, 1.3f));
            FitCapsule(go, 0.3f, 4f);
        });
        // Ormanı sıklaştıran süs ağaçları (toplanamaz, çarpışmalı)
        int denseTrees = PlaceMany(placed, 220, 30f, PlayRadius, 3.2f, pos =>
        {
            var go = Decor(decor.transform, Pick(treeModels), pos, Range(0.9f, 1.4f));
            FitCapsule(go, 0.35f, 5f);
        });
        // Harita kenarında yoğun ağaç duvarı (sadece görsel)
        int edge = 0;
        for (int i = 0; i < 140; i++)
        {
            float a = i / 140f * Mathf.PI * 2f + Range(-0.02f, 0.02f);
            float r = PlayRadius + Range(6f, 16f);
            var pos = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            Decor(decor.transform, Pick(treeModels), pos, Range(1.1f, 1.6f));
            edge++;
        }

        int plants = Scatter(decor.transform, 140, 8f, PlayRadius, new[] { "Bush", "Bush_Small", "Bush_Large", "Plant_1", "Plant_2", "Plant_Flowers" }, 0.7f, 1.1f, 1.2f);
        int flowers = Scatter(decor.transform, 260, 6f, PlayRadius, new[] { "Flower_1_Clump", "Flower_2_Clump", "Flower_3_Clump", "Flower_4_Clump", "Flower_5_Clump", "Petals_1", "Petals_2" }, 0.8f, 1.3f, 0.4f);
        int grass = Scatter(decor.transform, 8000, 3f, PlayRadius + 4f, new[] { "Grass_Small", "Grass_Small", "Grass_Large", "Grass_Large_Extruded" }, 0.8f, 1.5f, 0f);

        foreach (Transform t in decor.transform) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);

        // Görünmez sınır duvarı
        var bounds = new GameObject("Bounds");
        for (int i = 0; i < 48; i++)
        {
            float a = i / 48f * Mathf.PI * 2f;
            var w = new GameObject("Wall");
            w.transform.SetParent(bounds.transform, false);
            w.transform.position = new Vector3(Mathf.Cos(a) * (PlayRadius + 6f), 10f, Mathf.Sin(a) * (PlayRadius + 6f));
            w.transform.rotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg + 90f, 0);
            var bc = w.AddComponent<BoxCollider>();
            bc.size = new Vector3(2f * Mathf.PI * (PlayRadius + 6f) / 48f + 2f, 30f, 2f);
        }

        // Post-processing hacmi
        var post = new GameObject("PostFX");
        var vol = post.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = profile;

        // Menü kamerası
        var menuCam = GameObject.Find("MenuCamera");
        if (menuCam != null)
        {
            var cam = menuCam.GetComponent<Camera>();
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.farClipPlane = 300f;
            menuCam.transform.position = new Vector3(-14f, 9f, -22f);
            menuCam.transform.LookAt(new Vector3(4f, 2f, 6f));
        }

        // Güneş
        var sunGo = GameObject.Find("Sun");
        if (sunGo != null)
        {
            var sun = sunGo.GetComponent<Light>();
            sun.color = new Color(1f, 0.93f, 0.8f);
            sun.intensity = 1.3f;
            sun.shadowStrength = 0.75f;
            sun.shadows = LightShadows.Soft;
        }

        var dn = Object.FindAnyObjectByType<DayNightVisual>();
        if (dn != null)
        {
            dn.dayFog = new Color(0.66f, 0.79f, 0.88f);
            dn.dayAmbient = new Color(0.7f, 0.74f, 0.78f);
            EditorUtility.SetDirty(dn);
        }

        // Kamp ateşinin ışığı biraz daha sıcak ve güçlü
        var fireLight = GameObject.Find("Camp/Campfire/Light");
        if (fireLight != null)
        {
            var l = fireLight.GetComponent<Light>();
            l.intensity = 6f; l.range = 16f; l.color = new Color(1f, 0.55f, 0.2f);
        }

        return $"OK trees={trees} denseTrees={denseTrees} bushes={bushes} rocks={rockCount} deadTrees={dead} edgeTrees={edge} plants={plants} flowers={flowers} grass={grass}";
    }

    static void BuildTerrain(TerrainLayer[] layers)
    {
        const int res = 257;
        const float baseDepth = 4f;     // arazinin 0 seviyesinin altına inebileceği miktar
        const float heightRange = 26f;

        var td = new TerrainData { heightmapResolution = res };
        AssetDatabase.DeleteAsset("Assets/_Game/Scenes/PrototypeTerrain.asset");
        AssetDatabase.CreateAsset(td, "Assets/_Game/Scenes/PrototypeTerrain.asset");
        td.size = new Vector3(MapSize, heightRange, MapSize);
        td.alphamapResolution = 256;
        td.terrainLayers = layers;

        var heights = new float[res, res];
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float wx = -MapSize / 2f + x / (float)(res - 1) * MapSize;
                float wz = -MapSize / 2f + y / (float)(res - 1) * MapSize;
                heights[y, x] = (WorldHeight(wx, wz) + baseDepth) / heightRange;
            }
        td.SetHeights(0, 0, heights);

        // Doku dağılımı
        int ar = td.alphamapResolution;
        var alpha = new float[ar, ar, layers.Length];
        for (int y = 0; y < ar; y++)
            for (int x = 0; x < ar; x++)
            {
                float wx = -MapSize / 2f + (x + 0.5f) / ar * MapSize;
                float wz = -MapSize / 2f + (y + 0.5f) / ar * MapSize;
                float d = new Vector2(wx, wz).magnitude;
                float dp = Vector2.Distance(new Vector2(wx, wz), new Vector2(PondCenter.x, PondCenter.z));

                float forestN = Mathf.PerlinNoise(wx * 0.025f + 11f, wz * 0.025f + 4f);
                float dirtN = Mathf.PerlinNoise(wx * 0.06f + 40f, wz * 0.06f + 9f);

                float wGrass = 1f;
                float wForest = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.7f, forestN)) * Mathf.InverseLerp(18f, 40f, d);
                float wDirt = Mathf.Max(1f - Mathf.InverseLerp(7f, 13f, d), Mathf.InverseLerp(0.72f, 0.85f, dirtN) * 0.8f);
                float wMud = 1f - Mathf.InverseLerp(PondRadius + 0.5f, PondRadius + 4f, dp);

                float sum = wGrass + wForest + wDirt + wMud;
                alpha[y, x, 0] = wGrass / sum;
                alpha[y, x, 1] = wForest / sum;
                alpha[y, x, 2] = wDirt / sum;
                alpha[y, x, 3] = wMud / sum;
            }
        td.SetAlphamaps(0, 0, alpha);

        EditorUtility.SetDirty(td);
        AssetDatabase.SaveAssets();
        var go = Terrain.CreateTerrainGameObject(td);
        go.name = "Terrain";
        go.transform.position = new Vector3(-MapSize / 2f, -baseDepth, -MapSize / 2f);
        terrain = go.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        terrain.basemapDistance = 200f;
        terrain.heightmapPixelError = 4f;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic);
    }

    static float WorldHeight(float x, float z)
    {
        float d = Mathf.Sqrt(x * x + z * z);
        float h = (Mathf.PerlinNoise(x * 0.018f + 3f, z * 0.018f + 8f) - 0.35f) * 5f
                + (Mathf.PerlinNoise(x * 0.07f + 20f, z * 0.07f + 1f) - 0.5f) * 1.2f;
        h = Mathf.Max(h, -0.5f);

        // Kamp düz
        h *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 30f, d));

        // Gölet çukuru
        float dp = Vector2.Distance(new Vector2(x, z), new Vector2(PondCenter.x, PondCenter.z));
        float pondT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PondRadius - 1f, PondRadius + 6f, dp));
        h = Mathf.Lerp(-1.6f, h, pondT);

        // Haritanın kenarı tepelerle kapanır
        h += Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PlayRadius + 2f, PlayRadius + 18f, d)) * 12f;
        return h;
    }

    static float Height(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0f;

    // ---------------- Yerleştirme ----------------

    static int PlaceMany(List<Vector3> placed, int count, float minR, float maxR, float spacing, System.Action<Vector3> make)
    {
        int made = 0, tries = 0;
        while (made < count && tries++ < count * 60)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Lerp(minR, maxR, Mathf.Sqrt((float)rng.NextDouble()));
            var pos = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(PondCenter.x, PondCenter.z)) < PondRadius + 5f) continue;
            bool ok = true;
            foreach (var q in placed) if ((q - pos).sqrMagnitude < spacing * spacing) { ok = false; break; }
            if (!ok) continue;
            placed.Add(pos);
            make(pos);
            made++;
        }
        return made;
    }

    static int Scatter(Transform parent, int count, float minR, float maxR, string[] models, float minS, float maxS, float avoidPond)
    {
        int made = 0;
        for (int i = 0; i < count; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Lerp(minR, maxR, Mathf.Sqrt((float)rng.NextDouble()));
            var pos = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            float dp = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(PondCenter.x, PondCenter.z));
            if (dp < PondRadius + 0.5f + avoidPond) continue;
            Decor(parent, Pick(models), pos, Range(minS, maxS));
            made++;
        }
        return made;
    }

    static GameObject Decor(Transform parent, string model, Vector3 pos, float scale)
    {
        var asset = Model(model);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.transform.SetParent(parent, false);
        pos.y = Height(pos) - 0.05f;
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0, Range(0f, 360f), 0);
        go.transform.localScale = go.transform.localScale * scale; // FBX kök ölçeğini koru
        return go;
    }

    static GameObject ResourceModel(Transform parent, string name, Vector3 pos, ResourceType yields, int amount, float noise, string model, float scale, bool isTree)
    {
        pos.y = Height(pos) - 0.05f;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0, Range(0f, 360f), 0);
        go.AddComponent<NetworkObject>();
        var n = go.AddComponent<ResourceNode>();
        n.yields = yields; n.maxAmount = amount; n.gatherNoise = noise;

        var visual = (GameObject)PrefabUtility.InstantiatePrefab(Model(model));
        visual.name = "Visual";
        visual.transform.SetParent(go.transform, false);
        visual.transform.localScale = visual.transform.localScale * scale; // FBX kök ölçeğini koru

        var s = new SerializedObject(n);
        s.FindProperty("visual").objectReferenceValue = visual;
        s.ApplyModifiedPropertiesWithoutUndo();

        var b = new Bounds(pos, Vector3.zero);
        foreach (var r in visual.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);

        if (isTree)
        {
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.35f * scale;
            col.height = Mathf.Max(2f, b.size.y);
            col.center = new Vector3(0, col.height / 2f, 0);
        }
        else
        {
            var col = go.AddComponent<SphereCollider>();
            float rad = Mathf.Max(0.4f, Mathf.Min(b.extents.x, b.extents.z) * 0.85f);
            col.radius = rad;
            col.center = new Vector3(0, Mathf.Max(rad * 0.6f, b.extents.y * 0.6f), 0);
        }
        return go;
    }

    // FBX kökleri büyük ölçekli (ör. 100) gelir: collider ölçülerini dünya metresine göre ayarla
    static void FitCapsule(GameObject go, float radius, float height)
    {
        var col = go.AddComponent<CapsuleCollider>();
        var s = go.transform.lossyScale;
        col.radius = radius / Mathf.Max(0.0001f, Mathf.Max(s.x, s.z));
        col.height = height / Mathf.Max(0.0001f, s.y);
        col.center = new Vector3(0, col.height / 2f, 0);
    }

    static float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    static string Pick(string[] arr) => arr[rng.Next(arr.Length)];
}
