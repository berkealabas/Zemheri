using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// El feneri (F). Gece kaçış turunda en önemli araç: önünü aydınlatır ama Taşıyıcı ışığı çok uzaktan
    /// fark eder ve çalıda saklanırken fener açıksa saklanamazsın. Pil yavaşça biter; azalınca titrer.
    /// Kendi fenerin kameraya, arkadaşlarınınki başlarına bağlı bir spot ışık olarak görünür.
    /// </summary>
    public class PlayerFlashlight : MonoBehaviour
    {
        public const float FullBatterySeconds = 240f;
        /// <summary>Yerel oyuncunun pili (0..1).</summary>
        public static float LocalBattery = 1f;

        PlayerController ctrl;
        PlayerStats stats;
        Light spot;
        float flicker, nextFlicker;

        void Awake()
        {
            ctrl = GetComponent<PlayerController>();
            stats = GetComponent<PlayerStats>();
        }

        void Start()
        {
            var go = new GameObject("Flashlight");
            spot = go.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.range = 36f;
            spot.spotAngle = 58f;
            spot.innerSpotAngle = 22f;
            spot.intensity = 6f;
            spot.color = new Color(1f, 0.95f, 0.82f);
            spot.shadows = LightShadows.Soft;
            spot.enabled = false;
            if (ctrl != null && ctrl.IsOwner)
            {
                LocalBattery = 1f;
                var cam = GetComponentInChildren<Camera>(true);
                go.transform.SetParent(cam != null ? cam.transform : transform, false);
                go.transform.localPosition = new Vector3(0.25f, -0.2f, 0.1f);
                go.transform.localRotation = Quaternion.identity;
            }
            else
            {
                spot.shadows = LightShadows.None; // başkalarının feneri gölgesiz (performans)
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(0.25f, 1.45f, 0.3f);
                go.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
            }
        }

        void Update()
        {
            if (ctrl == null || !ctrl.IsSpawned || spot == null) return;
            var gm = GameManager.Instance;
            bool allowed = gm != null && gm.IsRun && stats != null && stats.State.Value != PlayerState.Dead
                           && stats.Hold.Value != Restraint.Cocooned;

            if (ctrl.IsOwner)
            {
                bool on = ctrl.FlashlightOn.Value;
                if (!allowed && on) on = false;
                if (allowed && ctrl.CursorLocked && GameInput.FlashlightDown())
                {
                    if (!on && LocalBattery <= 0.001f) GameHUD.Toast("Fenerin pili bitti!");
                    else { on = !on; GameAudio.Play("click", null, 0.5f, 0.05f); }
                }
                if (on)
                {
                    LocalBattery = Mathf.Max(0f, LocalBattery - Time.deltaTime / FullBatterySeconds);
                    if (LocalBattery <= 0f) { on = false; GameHUD.Toast("Fenerin pili bitti!"); }
                }
                if (on != ctrl.FlashlightOn.Value) ctrl.FlashlightOn.Value = on;
            }

            bool lit = allowed && ctrl.FlashlightOn.Value;
            float battery = ctrl.IsOwner ? LocalBattery : 1f;
            // Pil azalınca titreme
            if (lit && battery < 0.2f && Time.time >= nextFlicker)
            {
                nextFlicker = Time.time + Random.Range(0.05f, 0.6f) * (0.2f + battery * 4f);
                flicker = Random.value < 0.35f ? Random.Range(0f, 0.3f) : 1f;
            }
            else if (battery >= 0.2f) flicker = 1f;
            spot.enabled = lit && flicker > 0.05f;
            spot.intensity = 12f * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(battery * 3f)) * flicker;
        }
    }
}
