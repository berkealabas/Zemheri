using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Yerel görsel geri bildirimler: parçacıklar, uçan "+1 Odun" yazıları, sarsılma ve ağacın devrilmesi.
    /// Her istemcide kendi başına çalışır; ağ üzerinden sadece "şu kaynağa vuruldu" bilgisi gelir.
    /// </summary>
    public class FxManager : MonoBehaviour
    {
        public static FxManager Instance { get; private set; }

        public enum Burst { WoodChips, StoneSparks, Leaves, Dust }

        public struct FloatingText
        {
            public Vector3 position;
            public string text;
            public Color color;
            public float born;
        }

        public const float FloatDuration = 1.2f;
        public readonly List<FloatingText> floating = new();

        readonly Dictionary<Burst, ParticleSystem> systems = new();
        readonly Dictionary<Transform, Coroutine> shaking = new();
        readonly Dictionary<Transform, Quaternion> baseRot = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("FxManager");
            DontDestroyOnLoad(go);
            go.AddComponent<FxManager>();
        }

        void Awake()
        {
            Instance = this;
            systems[Burst.WoodChips] = MakeSystem("WoodChips", new Color(0.62f, 0.45f, 0.26f), new Color(0.85f, 0.7f, 0.45f), 0.09f, 3.5f, 1.4f, 0.7f);
            systems[Burst.StoneSparks] = MakeSystem("StoneSparks", new Color(0.55f, 0.55f, 0.58f), new Color(1f, 0.85f, 0.45f), 0.06f, 4.5f, 1.2f, 0.45f);
            systems[Burst.Leaves] = MakeSystem("Leaves", new Color(0.3f, 0.55f, 0.18f), new Color(0.55f, 0.75f, 0.25f), 0.12f, 1.8f, 0.25f, 1.1f, SoftDot());
            systems[Burst.Dust] = MakeSystem("Dust", new Color(0.6f, 0.55f, 0.45f, 0.45f), new Color(0.75f, 0.7f, 0.6f, 0.3f), 1.1f, 1.6f, -0.03f, 1.4f, SoftDot());
        }

        ParticleSystem MakeSystem(string name, Color a, Color b, float size, float speed, float gravity, float life, Texture2D tex = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = gravity;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.maxParticles = 400;

            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.15f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-4f, 4f);

            var r = go.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(Shader.Find("Sprites/Default"));
            if (tex != null) mat.mainTexture = tex;
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        static Texture2D softDot;

        /// <summary>Ortası dolu, kenarı yumuşak daire: toz ve yaprak parçacıkları için.</summary>
        static Texture2D SoftDot()
        {
            if (softDot != null) return softDot;
            const int N = 64;
            softDot = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                    float a = Mathf.Clamp01(1f - d);
                    softDot.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            softDot.Apply();
            return softDot;
        }

        // ---------------- Genel API ----------------

        public static void Emit(Burst kind, Vector3 position, int count, Vector3 push = default)
        {
            if (Instance == null || !Instance.systems.TryGetValue(kind, out var ps)) return;
            var p = new ParticleSystem.EmitParams { position = position, applyShapeToPosition = true };
            for (int i = 0; i < count; i++)
            {
                var dir = (Random.onUnitSphere + Vector3.up * 0.8f + push).normalized;
                p.velocity = dir * Random.Range(ps.main.startSpeed.constantMin, ps.main.startSpeed.constantMax);
                ps.Emit(p, 1);
            }
        }

        public static void Float(Vector3 position, string text, Color color)
        {
            if (Instance == null) return;
            Instance.floating.Add(new FloatingText { position = position, text = text, color = color, born = Time.time });
            if (Instance.floating.Count > 12) Instance.floating.RemoveAt(0);
        }

        /// <summary>Bir nesneyi kısa süre sallar (vuruş tepkisi).</summary>
        public static void Shake(Transform target, float angle = 5f, float duration = 0.3f)
        {
            if (Instance == null || target == null) return;
            if (!Instance.baseRot.ContainsKey(target)) Instance.baseRot[target] = target.localRotation;
            if (Instance.shaking.TryGetValue(target, out var running) && running != null) Instance.StopCoroutine(running);
            Instance.shaking[target] = Instance.StartCoroutine(Instance.ShakeRoutine(target, angle, duration));
        }

        IEnumerator ShakeRoutine(Transform target, float angle, float duration)
        {
            var b = baseRot[target];
            var axis = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized;
            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                if (target == null) yield break;
                float a = Mathf.Sin(t * Mathf.PI * 5f) * angle * (1f - t);
                target.localRotation = b * Quaternion.AngleAxis(a, axis);
                yield return null;
            }
            if (target != null) target.localRotation = b;
            shaking.Remove(target);
        }

        /// <summary>Ağacın kopyasını devirir: yavaş başlar, hızlanır, yere çarpar, toz kalkar, sonra toprağa gömülür.</summary>
        public static void FellTree(Transform visual, Vector3 awayFrom)
        {
            if (Instance == null || visual == null) return;
            Instance.StartCoroutine(Instance.FellRoutine(visual, awayFrom));
        }

        IEnumerator FellRoutine(Transform visual, Vector3 awayFrom)
        {
            var basePos = visual.parent != null ? visual.parent.position : visual.position;
            var pivot = new GameObject("FallingTree").transform;
            pivot.position = basePos;

            var copy = Instantiate(visual.gameObject, visual.position, visual.rotation);
            copy.SetActive(true);
            foreach (var c in copy.GetComponentsInChildren<Collider>()) Destroy(c);
            copy.transform.localScale = visual.lossyScale;
            copy.transform.SetParent(pivot, true);

            var dir = basePos - awayFrom; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Random.insideUnitSphere;
            dir.y = 0f; dir.Normalize();
            var axis = Vector3.Cross(Vector3.up, dir);

            GameAudio.Play("creak", basePos, 0.9f);
            Emit(Burst.Leaves, basePos + Vector3.up * 4f, 18);

            // Devrilme: yavaş başla, hızlan
            const float fall = 1.1f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / fall)
            {
                pivot.rotation = Quaternion.AngleAxis(Ease.InCubic(t) * 88f, axis);
                yield return null;
            }
            pivot.rotation = Quaternion.AngleAxis(88f, axis);

            // Çarpma
            var impact = basePos + dir * 3f + Vector3.up * 0.3f;
            GameAudio.Play("thud", impact, 1f, 0.05f);
            Emit(Burst.Dust, impact, 22);
            Emit(Burst.Dust, basePos + dir * 1.5f, 10);
            Emit(Burst.Leaves, basePos + dir * 5f + Vector3.up * 0.5f, 25);
            var local = Unity.Netcode.NetworkManager.Singleton?.LocalClient?.PlayerObject;
            if (local != null)
            {
                float dist = Vector3.Distance(local.transform.position, impact);
                if (dist < 14f) local.GetComponent<PlayerController>()?.AddShake(0.25f * (1f - dist / 14f));
            }

            // Küçük sekme
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f)
            {
                pivot.rotation = Quaternion.AngleAxis(88f - Mathf.Sin(t * Mathf.PI) * 4f, axis);
                yield return null;
            }

            yield return new WaitForSeconds(0.1f);

            // Gövde kütüklere ayrılıyor: yaprak ve toz patlaması, kopya hızla kaybolur
            Emit(Burst.Leaves, basePos + dir * 4f + Vector3.up * 1f, 30);
            Emit(Burst.Dust, basePos + dir * 3f, 12);
            var start = pivot.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
            {
                pivot.position = start + Vector3.down * Ease.InQuad(t) * 1.5f;
                yield return null;
            }
            Destroy(pivot.gameObject);
        }
    }
}
