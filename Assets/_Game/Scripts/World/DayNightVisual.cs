using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Her istemcide yerel çalışır: güneşi, ortam ışığını ve sisi gün evresine göre ayarlar.
    /// Asit yağmuru gecesinde yeşilimsi sis, karanlık gecede neredeyse siyah.
    /// </summary>
    public class DayNightVisual : MonoBehaviour
    {
        public Light sun;
        public Color dayAmbient = new(0.7f, 0.74f, 0.78f);
        public Color nightAmbient = new(0.08f, 0.09f, 0.14f);
        public Color darkNightAmbient = new(0.01f, 0.01f, 0.015f);
        public Color dayFog = new(0.66f, 0.79f, 0.88f);
        public Color nightFog = new(0.04f, 0.05f, 0.08f);
        public Color acidFog = new(0.18f, 0.28f, 0.08f);

        float blend; // 0 = gündüz, 1 = gece
        float runBlend;
        public Color moonAmbient = new(0.075f, 0.09f, 0.14f);
        public Color moonFog = new(0.045f, 0.06f, 0.085f);

        void ApplyRunNight(float k)
        {
            var amb = Color.Lerp(dayAmbient, moonAmbient, k);
            RenderSettings.ambientSkyColor = amb * 1.2f;
            RenderSettings.ambientEquatorColor = amb * 0.8f;
            RenderSettings.ambientGroundColor = amb * 0.45f;
            RenderSettings.fogColor = Color.Lerp(dayFog, moonFog, k);
            RenderSettings.fogStartDistance = Mathf.Lerp(45f, 4f, k);
            RenderSettings.fogEndDistance = Mathf.Lerp(170f, 42f, k);
            if (sun != null)
            {
                // Ay: soluk mavi, alçak açıdan uzun gölgeler
                sun.intensity = Mathf.Lerp(1.2f, 0.28f, k);
                sun.color = Color.Lerp(Color.white, new Color(0.62f, 0.72f, 1f), k);
                sun.transform.rotation = Quaternion.Euler(32f, 140f, 0f);
            }
            var cam = Camera.main;
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = RenderSettings.fogColor; }
        }

        void Start()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 170f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            bool night = gm != null && gm.IsNight;
            var rule = gm != null ? gm.CurrentRule : null;

            // Kaçış turu: ay ışıklı, sisli gece (görüş ~40 m; fenerle önünü aydınlatırsın)
            if (gm != null && gm.IsRun && gm.IsPlaying)
            {
                runBlend = Mathf.MoveTowards(runBlend, 1f, Time.deltaTime * 0.6f);
                ApplyRunNight(runBlend);
                return;
            }
            runBlend = 0f;

            blend = Mathf.MoveTowards(blend, night ? 1f : 0f, Time.deltaTime * 0.5f);

            Color nAmb = rule != null && rule.darknessHurts ? darkNightAmbient : nightAmbient;
            Color nFog = rule != null && rule.nightAcidRain ? acidFog : nightFog;

            var amb = Color.Lerp(dayAmbient, nAmb, blend);
            RenderSettings.ambientSkyColor = amb * 1.15f;
            RenderSettings.ambientEquatorColor = amb * 0.85f;
            RenderSettings.ambientGroundColor = amb * 0.5f;
            RenderSettings.fogColor = Color.Lerp(dayFog, nFog, blend);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = Mathf.Lerp(170f, rule != null && rule.darknessHurts ? 25f : 50f, blend);

            if (sun != null)
            {
                sun.color = Color.white;
                sun.intensity = Mathf.Lerp(1.2f, 0.05f, blend);
                // Gündüz boyunca güneşi gökyüzünde gezdir
                float dayT = 0.5f;
                if (gm != null && gm.Phase.Value == DayPhase.Day && gm.dayDuration > 0f)
                    dayT = 1f - Mathf.Clamp01(gm.PhaseTimeLeft.Value / gm.dayDuration);
                float elevation = Mathf.Lerp(Mathf.Lerp(25f, 155f, dayT), 200f, blend);
                sun.transform.rotation = Quaternion.Euler(elevation, -30f, 0f);
            }

            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = RenderSettings.fogColor;
            }
        }
    }
}
