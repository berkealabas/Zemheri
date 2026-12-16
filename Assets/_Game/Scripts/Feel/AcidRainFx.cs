using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Asit yağmuru gecesi: kameranın etrafında yeşilimsi yağmur çizgileri, yere düşen damla sıçramaları
    /// ve yumuşak bir yağmur uğultusu. Çatıya çarpan damlalar orada söner, yani çatı altı kuru görünür.
    /// Sadece görsel/işitsel; hasar sunucuda PlayerStats'ta hesaplanır.
    /// </summary>
    public class AcidRainFx : MonoBehaviour
    {
        static AcidRainFx instance;

        ParticleSystem rain, splash;
        AudioSource rainAudio;
        float intensity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("AcidRainFx");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<AcidRainFx>();
        }

        void Awake()
        {
            rain = MakeRain();
            splash = MakeSplash();
            splash.transform.SetParent(rain.transform, false);
            var sub = rain.subEmitters;
            sub.enabled = true;
            sub.AddSubEmitter(splash, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritNothing, 0.35f);

            rainAudio = gameObject.AddComponent<AudioSource>();
            rainAudio.clip = MakeRainNoise();
            rainAudio.loop = true;
            rainAudio.spatialBlend = 0f;
            rainAudio.volume = 0f;
        }

        public static bool AcidNow
        {
            get
            {
                var gm = GameManager.Instance;
                var r = gm != null ? gm.CurrentRule : null;
                return r != null && r.nightAcidRain && gm.IsSpawned && gm.IsNight;
            }
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            float target = AcidNow ? 1f : 0f;
            intensity = Mathf.MoveTowards(intensity, target, Time.deltaTime / 2.5f);

            if (cam != null)
            {
                var p = cam.transform.position;
                rain.transform.position = new Vector3(p.x, p.y + 14f, p.z) + Flat(cam.transform.forward) * 6f;
            }

            var em = rain.emission;
            em.rateOverTime = 2200f * intensity;
            if (intensity > 0.001f && !rain.isPlaying) rain.Play();
            if (intensity <= 0.001f && rain.isPlaying) rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            // Çatı altındaysa ses boğuklaşır
            var me = LocalStats();
            bool sheltered = me != null && me.Sheltered.Value;
            float vol = intensity * (sheltered ? 0.22f : 0.45f) * GameAudio.AmbientVolume * 2f;
            rainAudio.volume = Mathf.MoveTowards(rainAudio.volume, vol, Time.deltaTime * 0.5f);
            rainAudio.pitch = sheltered ? 0.75f : 1f;
            if (rainAudio.volume > 0.001f && !rainAudio.isPlaying) rainAudio.Play();
            if (rainAudio.volume <= 0.001f && rainAudio.isPlaying) rainAudio.Stop();
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.zero; }

        static PlayerStats LocalStats()
        {
            foreach (var p in PlayerStats.All) if (p != null && p.IsOwner) return p;
            return null;
        }

        ParticleSystem MakeRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1.4f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.012f, 0.022f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startSizeZ = 1f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 1f, 0.35f, 0.18f), new Color(0.75f, 1f, 0.55f, 0.38f));
            main.maxParticles = 6000;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.2f, -0.6f);
            vel.y = new ParticleSystem.MinMaxCurve(-20f, -16f);
            vel.z = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(46f, 0.5f, 46f);

            // Damlalar çatıya, araziye çarpınca söner (sıçrama alt yayıcısını tetikler)
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.quality = ParticleSystemCollisionQuality.Low;
            col.lifetimeLoss = 1f;
            col.bounce = 0f;
            col.radiusScale = 0.1f;
            col.collidesWith = ~0;
            col.maxCollisionShapes = 64;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.02f;
            r.lengthScale = 1f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.sharedMaterial = FxManager.FromTemplate("SpritesDefault", "Sprites/Default");
            return ps;
        }

        ParticleSystem MakeSplash()
        {
            var go = new GameObject("Splash");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
            main.startColor = new Color(0.7f, 1f, 0.5f, 0.6f);
            main.gravityModifier = 0.6f;
            main.maxParticles = 1500;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 2, 3) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.05f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.sharedMaterial = FxManager.FromTemplate("SpritesDefault", "Sprites/Default");
            return ps;
        }

        /// <summary>Yumuşak, alçak geçirgenli gürültü: uzaktan yağmur uğultusu gibi (cızırtılı değil).</summary>
        static AudioClip MakeRainNoise()
        {
            const int rate = 44100;
            int n = rate * 4;
            var data = new float[n];
            var rnd = new System.Random(11);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp1 += (w - lp1) * 0.18f;      // tıslamayı kes
                lp2 += (lp1 - lp2) * 0.35f;
                float drops = rnd.NextDouble() < 0.0009 ? (float)(rnd.NextDouble() * 0.6) : 0f;
                data[i] = lp2 * 0.9f + drops * lp1;
            }
            // Döngü yerinde tık sesi olmasın: uçları birbirine karıştır
            int fade = rate / 4;
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                data[i] = data[i] * t + data[n - fade + i] * (1f - t);
            }
            var clip = AudioClip.Create("acid_rain_loop", n - fade, 1, rate, false);
            var trimmed = new float[n - fade];
            System.Array.Copy(data, trimmed, n - fade);
            clip.SetData(trimmed, 0);
            return clip;
        }
    }
}
