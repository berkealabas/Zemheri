using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Ormana hayat: kameranın çevresinde yavaşça süzülen yapraklar ve havada asılı toz zerreleri (gündüz),
    /// yerin yakınında yanıp sönen ateş böcekleri (gece). Sadece görsel, her istemcide yerel.
    /// </summary>
    public class AmbientFx : MonoBehaviour
    {
        static AmbientFx instance;
        ParticleSystem leaves, motes, fireflies, mist;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("AmbientFx");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<AmbientFx>();
        }

        static Material Mat(bool additive)
        {
            var t = Dot();
            var tmpl = Resources.Load<Material>("ShaderKeep/" + (additive ? "ParticleUnlit_AddPlain" : "ParticleUnlit_Alpha"));
            if (tmpl != null)
            {
                var c = new Material(tmpl);
                c.mainTexture = t; if (c.HasProperty("_BaseMap")) c.SetTexture("_BaseMap", t);
                return c;
            }
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default"));
            m.mainTexture = t; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", additive ? 2f : 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", additive ? (int)UnityEngine.Rendering.BlendMode.One : (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
            }
            return m;
        }

        static Texture2D dot;
        static Texture2D Dot()
        {
            if (dot != null) return dot;
            const int N = 32;
            dot = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                    float a = Mathf.Clamp01(1f - d);
                    dot.SetPixel(x, y, new Color(1, 1, 1, a * a));
                }
            dot.Apply();
            return dot;
        }

        ParticleSystem Make(string name, int max, float rate, Vector3 box, float life, float size, Color a, Color b, bool additive)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startSpeed = 0f;
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.maxParticles = max;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = box;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mat(additive);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        void Awake()
        {
            // Süzülen yapraklar
            leaves = Make("FallingLeaves", 120, 6f, new Vector3(30f, 2f, 30f), 9f, 0.16f,
                new Color(0.55f, 0.4f, 0.12f), new Color(0.4f, 0.5f, 0.15f), false);
            var lv = leaves.velocityOverLifetime; lv.enabled = true; lv.space = ParticleSystemSimulationSpace.World;
            lv.x = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f); lv.y = new ParticleSystem.MinMaxCurve(-0.9f, -0.5f); lv.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var ln = leaves.noise; ln.enabled = true; ln.strength = 0.8f; ln.frequency = 0.4f;
            var lr = leaves.rotationOverLifetime; lr.enabled = true; lr.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
            var lm = leaves.main; lm.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);

            // Havada asılı toz zerreleri (ışıkta parlar)
            motes = Make("DustMotes", 200, 14f, new Vector3(18f, 6f, 18f), 7f, 0.035f,
                new Color(1f, 0.95f, 0.8f, 0.5f), new Color(1f, 1f, 0.9f, 0.3f), true);
            var mn = motes.noise; mn.enabled = true; mn.strength = 0.15f; mn.frequency = 0.3f;

            // Yere yakın sis (gece kaçışı): büyük, çok soluk, yavaş süzülen bulutlar
            mist = Make("GroundMist", 90, 9f, new Vector3(46f, 0.6f, 46f), 14f, 7f,
                new Color(0.55f, 0.62f, 0.72f, 0.10f), new Color(0.45f, 0.52f, 0.62f, 0.07f), false);
            var mv = mist.velocityOverLifetime; mv.enabled = true; mv.space = ParticleSystemSimulationSpace.World;
            mv.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f); mv.y = new ParticleSystem.MinMaxCurve(0f, 0.02f); mv.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            var mr = mist.main; mr.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);

            // Ateş böcekleri (gece)
            fireflies = Make("Fireflies", 150, 8f, new Vector3(28f, 2.5f, 28f), 6f, 0.09f,
                new Color(1.6f, 2.2f, 0.4f), new Color(1.2f, 2f, 0.6f), true);
            var fn = fireflies.noise; fn.enabled = true; fn.strength = 0.6f; fn.frequency = 0.6f;
            var fs = fireflies.sizeOverLifetime; fs.enabled = true;
            fs.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.25f, 1f), new Keyframe(0.5f, 0.2f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0.3f)));
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            var gm = GameManager.Instance;
            bool playing = cam != null && gm != null && gm.IsSpawned && gm.IsPlaying;
            bool run = playing && gm.IsRun;
            bool night = playing && (gm.IsNight || run); // kaçış turu gece geçer
            bool acid = AcidRainFx.AcidNow;

            if (cam != null)
            {
                var p = cam.transform.position;
                leaves.transform.position = p + Vector3.up * 7f;
                motes.transform.position = p + Vector3.up * 1f;
                var g = p; var t = Terrain.activeTerrain;
                if (t != null) g.y = t.SampleHeight(p) + t.transform.position.y + 1.2f;
                fireflies.transform.position = g;
                mist.transform.position = g + Vector3.down * 0.7f;
            }
            Toggle(leaves, playing && !night && !acid);
            Toggle(motes, playing && !night && !acid);
            Toggle(fireflies, playing && night && !acid);
            Toggle(mist, run);
        }

        static void Toggle(ParticleSystem ps, bool on)
        {
            if (on && !ps.isPlaying) ps.Play();
            else if (!on && ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
