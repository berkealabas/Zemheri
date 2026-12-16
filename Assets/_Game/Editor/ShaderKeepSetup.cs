using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestSurvival.EditorTools
{
    /// <summary>
    /// Efektler (sis, ateş böcekleri, nefes, toz, kıvılcım...) malzemelerini kodda Shader.Find ile oluşturuyor.
    /// Derlenmiş oyunda Unity, hiçbir malzemenin kullanmadığı shader çeşitlerini (ör. saydam parçacık) atar;
    /// o zaman parçacıklar beyaz kare olarak görünür. Bu script, aynı ayarlarla malzemeleri Resources altına
    /// kaydeder; böylece gereken shader çeşitleri derlemeye her zaman girer.
    /// </summary>
    [InitializeOnLoad]
    public static class ShaderKeepSetup
    {
        const string Root = "Assets/_Game/Resources";
        const string Dir = Root + "/ShaderKeep";

        static ShaderKeepSetup() => EditorApplication.delayCall += Ensure;

        [MenuItem("Zemheri/Shader çeşitlerini koru")]
        public static void Ensure()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets/_Game", "Resources");
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder(Root, "ShaderKeep");

            bool changed = false;
            changed |= Make("ParticleUnlit_Alpha", "Universal Render Pipeline/Particles/Unlit", m => Transparent(m, false, false));
            changed |= Make("ParticleUnlit_Add", "Universal Render Pipeline/Particles/Unlit", m => Transparent(m, true, true));
            changed |= Make("ParticleUnlit_AddPlain", "Universal Render Pipeline/Particles/Unlit", m => Transparent(m, true, false));
            changed |= Make("ParticleUnlit_Opaque", "Universal Render Pipeline/Particles/Unlit", null);
            changed |= Make("ParticleLit", "Universal Render Pipeline/Particles/Lit", null);
            changed |= Make("Unlit", "Universal Render Pipeline/Unlit", null);
            changed |= Make("Lit", "Universal Render Pipeline/Lit", null);
            changed |= Make("SpritesDefault", "Sprites/Default", null);
            if (changed)
            {
                AssetDatabase.SaveAssets();
                Debug.Log("[Zemheri] Efekt shader çeşitleri korunuyor (Resources/ShaderKeep).");
            }
        }

        static bool Make(string name, string shader, System.Action<Material> setup)
        {
            string path = $"{Dir}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return false;
            var s = Shader.Find(shader);
            if (s == null) { Debug.LogWarning("[Zemheri] Shader bulunamadı: " + shader); return false; }
            var m = new Material(s);
            setup?.Invoke(m);
            AssetDatabase.CreateAsset(m, path);
            return true;
        }

        static void Transparent(Material m, bool additive, bool premultiply)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (premultiply) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
        }
    }
}
