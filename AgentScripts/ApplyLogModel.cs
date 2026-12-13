// Blender'da yapılan LogModel.fbx'i içe aktarır, malzemeleri bağlar ve SmallLog/BigLog prefab'larına takar.
//   unity script run --file AgentScripts/ApplyLogModel.cs --entry ApplyLogModel.All
using ForestSurvival;
using UnityEditor;
using UnityEngine;

public static class ApplyLogModel
{
    const string ModelPath = "Assets/_Game/Models/LogModel.fbx";
    const string MatDir = "Assets/_Game/Materials";

    public static string All()
    {
        AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceUpdate);
        var bark = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/ThirdParty/Quaternius/Materials/NormalTree_Bark.mat");
        var cut = MakeMat("LogCut", new Color(0.86f, 0.66f, 0.42f));
        var ring = MakeMat("LogRing", new Color(0.55f, 0.36f, 0.19f));

        var imp = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Bark"), bark);
        imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "CutWood"), cut);
        imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Ring"), ring);
        imp.importAnimation = false;
        imp.animationType = ModelImporterAnimationType.None;
        imp.bakeAxisConversion = true;
        imp.SaveAndReimport();

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var mesh = model.GetComponentInChildren<MeshFilter>().sharedMesh;
        var b = mesh.bounds;
        string report = $"bounds {b.size} ";

        foreach (var name in new[] { "SmallLog", "BigLog" })
        {
            var path = $"Assets/_Game/Prefabs/{name}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                var c = root.transform.GetChild(i);
                if (c.name == "Body" || c.name == "Cut" || c.name == "Model") Object.DestroyImmediate(c.gameObject);
            }
            var col = root.GetComponent<CapsuleCollider>();
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            inst.name = "Model";
            inst.transform.localPosition = Vector3.zero;
            // Modelin uzun ekseni X: boyu collider yüksekliğine, kalınlığı çapa eşitle
            float sx = col.height / b.size.x;
            float sr = col.radius * 2f / Mathf.Min(b.size.y, b.size.z) * 1.08f;
            inst.transform.localScale = new Vector3(sx, sr, sr);
            inst.transform.localRotation = Quaternion.identity;
            foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            report += $"{name} scale ({sx:F2},{sr:F2}) ";
        }
        AssetDatabase.SaveAssets();
        return report;
    }

    static Material MakeMat(string name, Color c)
    {
        var path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(m);
        return m;
    }
}
