using System.Collections;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Birinci şahıs kamerada görünen balta. Sadece sahibin ekranında var.
    /// Yürürken hafifçe sallanır, toplama vuruşunda savrulur.
    /// </summary>
    public class ToolViewModel : MonoBehaviour
    {
        Transform root;
        Vector3 basePos = new(0.36f, -0.42f, 0.62f);
        Quaternion baseRot = Quaternion.Euler(0f, -25f, 28f);
        Coroutine swing;
        float bobT;
        PlayerController controller;

        public static ToolViewModel Create(Camera cam, PlayerController controller)
        {
            var go = new GameObject("ToolViewModel");
            go.transform.SetParent(cam.transform, false);
            var vm = go.AddComponent<ToolViewModel>();
            vm.controller = controller;
            vm.Build();
            return vm;
        }

        void Build()
        {
            root = new GameObject("Axe").transform;
            root.SetParent(transform, false);
            root.localPosition = basePos;
            root.localRotation = baseRot;
            root.localScale = Vector3.one * 0.85f;

            var wood = Mat(new Color(0.5f, 0.33f, 0.18f), 0.15f);
            var metal = Mat(new Color(0.62f, 0.64f, 0.68f), 0.65f, 0.6f);
            var wrap = Mat(new Color(0.75f, 0.2f, 0.12f), 0.1f);

            Part(PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), Vector3.zero, new Vector3(0.035f, 0.26f, 0.035f), wood);
            Part(PrimitiveType.Cylinder, new Vector3(0f, -0.14f, 0f), Vector3.zero, new Vector3(0.042f, 0.05f, 0.042f), wrap);
            Part(PrimitiveType.Cube, new Vector3(0.07f, 0.27f, 0f), new Vector3(0f, 0f, 0f), new Vector3(0.13f, 0.09f, 0.025f), metal);
            Part(PrimitiveType.Cube, new Vector3(0.135f, 0.27f, 0f), new Vector3(0f, 0f, 0f), new Vector3(0.025f, 0.14f, 0.02f), metal);
        }

        static Material Mat(Color c, float smooth, float metallic = 0f)
        {
            var m = FxManager.FromTemplate("Lit", "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metallic);
            return m;
        }

        void Part(PrimitiveType type, Vector3 pos, Vector3 rot, Vector3 scale, Material m)
        {
            var p = GameObject.CreatePrimitive(type);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(root, false);
            p.transform.localPosition = pos;
            p.transform.localRotation = Quaternion.Euler(rot);
            p.transform.localScale = scale;
            var r = p.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void SetVisible(bool visible)
        {
            if (root != null && root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
        }

        public void Swing()
        {
            if (swing != null) StopCoroutine(swing);
            swing = StartCoroutine(SwingRoutine());
        }

        IEnumerator SwingRoutine()
        {
            var up = baseRot * Quaternion.Euler(-35f, 10f, -10f);
            var down = baseRot * Quaternion.Euler(55f, -5f, 15f);
            // Kaldır
            yield return Ease.Tween(0.07f, t => root.localRotation = Quaternion.Slerp(baseRot, up, t), Ease.OutCubic);
            // Vur
            yield return Ease.Tween(0.08f, t =>
            {
                root.localRotation = Quaternion.Slerp(up, down, t);
                root.localPosition = basePos + new Vector3(-0.05f, -0.06f, 0.08f) * t;
            }, Ease.InQuad);
            // Geri dön
            yield return Ease.Tween(0.22f, t =>
            {
                root.localRotation = Quaternion.Slerp(down, baseRot, t);
                root.localPosition = Vector3.Lerp(basePos + new Vector3(-0.05f, -0.06f, 0.08f), basePos, t);
            }, Ease.OutBack);
            swing = null;
        }

        void Update()
        {
            if (swing != null || root == null || controller == null) return;
            // Yürürken sallanma
            float speed = controller.MoveSpeedNormalized;
            bobT += Time.deltaTime * Mathf.Lerp(1.5f, 9f, speed);
            float amp = Mathf.Lerp(0.004f, 0.02f, speed);
            root.localPosition = basePos + new Vector3(Mathf.Cos(bobT) * amp, Mathf.Abs(Mathf.Sin(bobT)) * amp, 0f);
        }
    }
}
