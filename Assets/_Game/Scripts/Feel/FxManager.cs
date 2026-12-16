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

        public enum Burst { WoodChips, StoneSparks, Leaves, Dust, Sparks, Blood, Bark, Smoke, RingGround, RingAir, Wisp, Sawdust }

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
            BuildExtraSystems();
        }

        // ---------------- Gelişmiş efektler ----------------

        static Shader ParticleShader => Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");

        /// <summary>Derlenmiş oyunda shader çeşidi eksik kalmasın diye Resources/ShaderKeep'teki hazır malzemeden kopyalar.</summary>
        public static Material FromTemplate(string name, string fallbackShader)
        {
            var t = Resources.Load<Material>("ShaderKeep/" + name);
            if (t != null) return new Material(t);
            var sh = Shader.Find(fallbackShader) ?? Shader.Find("Sprites/Default");
            return new Material(sh);
        }

        static Material ParticleMat(Texture2D tex, bool additive)
        {
            var tmpl = Resources.Load<Material>("ShaderKeep/" + (additive ? "ParticleUnlit_Add" : "ParticleUnlit_Alpha"));
            if (tmpl != null)
            {
                var t = new Material(tmpl);
                if (tex != null) { t.mainTexture = tex; if (t.HasProperty("_BaseMap")) t.SetTexture("_BaseMap", tex); }
                return t;
            }
            var m = new Material(ParticleShader);
            if (tex != null) { m.mainTexture = tex; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex); }
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);           // saydam
                m.SetFloat("_Blend", additive ? 2f : 0f); // 2 = toplamalı, 0 = alfa
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", additive ? (int)UnityEngine.Rendering.BlendMode.One : (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (additive) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                m.renderQueue = 3000;
            }
            return m;
        }

        static Mesh cube;
        static Mesh CubeMesh()
        {
            if (cube != null) return cube;
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = g.GetComponent<MeshFilter>().sharedMesh;
            Destroy(g);
            return cube;
        }

        ParticleSystem Base(string name, int max, float lifeMin, float lifeMax, float sizeMin, float sizeMax, float speedMin, float speedMax, float gravity, Color a, Color b)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.gravityModifier = gravity;
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.maxParticles = max;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.1f;
            go.GetComponent<ParticleSystemRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        static AnimationCurve FadeOut => AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

        void AlphaFade(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        void BuildExtraSystems()
        {
            // Kıvılcım: parlak, uzayan çizgiler (bloom ile parlar)
            var sp = Base("Sparks", 300, 0.15f, 0.45f, 0.025f, 0.05f, 4f, 9f, 1.2f, new Color(4f, 2.4f, 0.8f), new Color(3f, 1.2f, 0.3f));
            var r = sp.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1.5f;
            r.sharedMaterial = ParticleMat(SoftDot(), true);
            AlphaFade(sp);
            systems[Burst.Sparks] = sp;

            // Kan damlası: koyu kırmızı, yere düşer
            var bl = Base("Blood", 200, 0.5f, 0.9f, 0.04f, 0.09f, 1.5f, 4f, 2.2f, new Color(0.45f, 0.02f, 0.02f), new Color(0.25f, 0f, 0f));
            bl.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMat(SoftDot(), false);
            var blc = bl.collision; blc.enabled = true; blc.type = ParticleSystemCollisionType.World; blc.quality = ParticleSystemCollisionQuality.Low; blc.bounce = 0f; blc.lifetimeLoss = 0.6f; blc.dampen = 1f;
            systems[Burst.Blood] = bl;

            // Kabuk parçaları: küçük dönen küpler, yerde seker
            var bk = Base("Bark", 200, 1.8f, 3f, 0.04f, 0.11f, 2.5f, 5f, 1.6f, new Color(0.35f, 0.22f, 0.12f), new Color(0.82f, 0.64f, 0.4f));
            var main = bk.main; main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 6.28f); main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 6.28f); main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            var bkr = bk.GetComponent<ParticleSystemRenderer>();
            bkr.renderMode = ParticleSystemRenderMode.Mesh; bkr.mesh = CubeMesh();
            var lit = FromTemplate("ParticleLit", "Universal Render Pipeline/Lit");
            bkr.sharedMaterial = lit;
            var rot = bk.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f); rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f); rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            var bkc = bk.collision; bkc.enabled = true; bkc.type = ParticleSystemCollisionType.World; bkc.quality = ParticleSystemCollisionQuality.Low; bkc.bounce = 0.35f; bkc.dampen = 0.4f;
            var bks = bk.sizeOverLifetime; bks.enabled = true; bks.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.8f, 1), new Keyframe(1, 0)));
            systems[Burst.Bark] = bk;

            // Talaş: ince açık renkli toz
            var sd = Base("Sawdust", 300, 0.6f, 1.2f, 0.02f, 0.05f, 1f, 3f, 0.5f, new Color(0.9f, 0.78f, 0.55f, 0.9f), new Color(0.75f, 0.6f, 0.4f, 0.8f));
            sd.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMat(SoftDot(), false);
            AlphaFade(sd);
            systems[Burst.Sawdust] = sd;

            // Duman: büyüyen, yükselen, solan
            var sm = Base("Smoke", 150, 1.6f, 2.8f, 0.5f, 0.9f, 0.3f, 0.9f, -0.05f, new Color(0.45f, 0.45f, 0.45f, 0.5f), new Color(0.3f, 0.3f, 0.32f, 0.4f));
            sm.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMat(SoftDot(), false);
            var sms = sm.sizeOverLifetime; sms.enabled = true; sms.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.5f));
            AlphaFade(sm);
            systems[Burst.Smoke] = sm;

            // Şok halkası (yerde): tuzak tetiklenince
            var rg = Base("RingGround", 20, 0.45f, 0.45f, 0.3f, 0.3f, 0f, 0f, 0f, new Color(1f, 1f, 1f, 0.55f), new Color(1f, 1f, 1f, 0.55f));
            var rgr = rg.GetComponent<ParticleSystemRenderer>(); rgr.renderMode = ParticleSystemRenderMode.HorizontalBillboard; rgr.sharedMaterial = ParticleMat(RingTex(), false);
            var rgs = rg.sizeOverLifetime; rgs.enabled = true; rgs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.3f, 1f, 12f));
            AlphaFade(rg);
            systems[Burst.RingGround] = rg;

            // Ses dalgası (havada): Dinleyen çığlık atınca
            var ra = Base("RingAir", 20, 0.6f, 0.6f, 0.5f, 0.5f, 0f, 0f, 0f, new Color(0.8f, 0.9f, 1f, 0.5f), new Color(0.8f, 0.9f, 1f, 0.5f));
            var rar = ra.GetComponent<ParticleSystemRenderer>(); rar.sharedMaterial = ParticleMat(RingTex(), true);
            var ras = ra.sizeOverLifetime; ras.enabled = true; ras.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 16f));
            AlphaFade(ra);
            systems[Burst.RingAir] = ra;

            // Parlayan zerre: ruh izi, ateş böceği
            var w = Base("Wisp", 400, 0.8f, 1.6f, 0.05f, 0.12f, 0.1f, 0.6f, -0.02f, new Color(0.5f, 2f, 2.4f), new Color(0.4f, 1.4f, 2f));
            w.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMat(SoftDot(), true);
            AlphaFade(w);
            systems[Burst.Wisp] = w;
        }

        static Texture2D ringTex;
        static Texture2D RingTex()
        {
            if (ringTex != null) return ringTex;
            const int N = 128;
            ringTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) / 0.12f);
                    ringTex.SetPixel(x, y, new Color(1, 1, 1, a * a));
                }
            ringTex.Apply();
            return ringTex;
        }

        /// <summary>Tek parçacık (halka gibi) tam bu noktada.</summary>
        public static void EmitAt(Burst kind, Vector3 position, int count = 1)
        {
            if (Instance == null || !Instance.systems.TryGetValue(kind, out var ps)) return;
            var p = new ParticleSystem.EmitParams { position = position, applyShapeToPosition = false, velocity = Vector3.zero };
            ps.Emit(p, count);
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
            var mat = FromTemplate("SpritesDefault", "Sprites/Default");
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
