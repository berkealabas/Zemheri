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

            blend = Mathf.MoveTowards(blend, night ? 1f : 0f, Time.deltaTime * 0.5f);

            Color nAmb = rule != null && rule.darknessHurts ? darkNightAmbient : nightAmbient;
            Color nFog = rule != null && rule.nightAcidRain ? acidFog : nightFog;

            var amb = Color.Lerp(dayAmbient, nAmb, blend);
            RenderSettings.ambientSkyColor = amb * 1.15f;
            RenderSettings.ambientEquatorColor = amb * 0.85f;
            RenderSettings.ambientGroundColor = amb * 0.5f;
            RenderSettings.fogColor = Color.Lerp(dayFog, nFog, blend);
            RenderSettings.fogEndDistance = Mathf.Lerp(170f, rule != null && rule.darknessHurts ? 25f : 50f, blend);

            if (sun != null)
            {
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
