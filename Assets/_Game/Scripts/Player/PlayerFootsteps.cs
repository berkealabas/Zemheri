using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Her oyuncunun ayak sesleri (herkes duyar, 3B). Koşarken sık ve yüksek, yürürken orta, çömelince neredeyse sessiz.
    /// Koşarken hafif nefes sesi de eklenir. PlayerStats doğunca kendini ekler.
    /// </summary>
    public class PlayerFootsteps : MonoBehaviour
    {
        PlayerController ctrl;
        PlayerStats stats;
        float timer;
        bool left;
        float breathTimer;

        void Awake()
        {
            ctrl = GetComponent<PlayerController>();
            stats = GetComponent<PlayerStats>();
        }

        void Update()
        {
            if (ctrl == null || stats == null || !ctrl.IsSpawned) return;
            int gait = ctrl.Gait.Value;
            if (!stats.IsAlive || stats.Hold.Value != Restraint.None) gait = 0;
            if (gait == 0) { timer = Mathf.Min(timer, 0.12f); return; }

            float interval = gait == 3 ? 0.31f : gait == 2 ? 0.5f : 0.72f;
            float vol = gait == 3 ? 0.85f : gait == 2 ? 0.42f : 0.12f;
            timer -= Time.deltaTime;
            if (timer <= 0f)
            {
                timer = interval;
                left = !left;
                bool mine = ctrl.IsOwner;
                var pos = transform.position + Vector3.up * 0.1f;
                GameAudio.Play(gait == 3 ? "stepRun" : "step", mine ? (Vector3?)null : pos, (mine ? 0.7f : 1f) * vol * (left ? 1f : 0.9f), 0.12f);
                if (gait == 3 && Random.value < 0.35f)
                    GameAudio.Play("rustle", mine ? (Vector3?)null : pos, vol * 0.35f, 0.2f);
            }

            if (gait == 3 && ctrl.IsOwner)
            {
                breathTimer -= Time.deltaTime;
                if (breathTimer <= 0f)
                {
                    breathTimer = 0.9f;
                    float tired = 1f - ctrl.Stamina / Mathf.Max(1f, ctrl.maxStamina);
                    GameAudio.Play("breath", null, 0.12f + 0.3f * tired, 0.1f);
                }
            }
            else breathTimer = 0.2f;
        }
    }
}
