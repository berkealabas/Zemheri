using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Her oyuncunun ayak sesleri (herkes duyar, 3B). Gerçek kayıtlar (Resources/Audio/Footsteps, CC0) rastgele,
    /// sol/sağ sırayla ve hafif perde farkıyla çalınır. Koşarken sık ve yüksek, yürürken orta, çömelince çok kısık.
    /// Kaya/kütük üstündeyken taş adımı. Koşarken arada çalı hışırtısı, yorulunca soluma.
    /// </summary>
    public class PlayerFootsteps : MonoBehaviour
    {
        static AudioClip[] grassL, grassR, stoneL, stoneR;

        PlayerController ctrl;
        PlayerStats stats;
        float timer, breathTimer;
        bool left;
        int lastIdx = -1;

        void Awake()
        {
            ctrl = GetComponent<PlayerController>();
            stats = GetComponent<PlayerStats>();
            if (grassL == null)
            {
                var g = Resources.LoadAll<AudioClip>("Audio/Footsteps");
                var st = Resources.LoadAll<AudioClip>("Audio/FootstepsStone");
                grassL = System.Array.FindAll(g, c => c.name.Contains("_L"));
                grassR = System.Array.FindAll(g, c => c.name.Contains("_R"));
                stoneL = System.Array.FindAll(st, c => c.name.Contains("_L"));
                stoneR = System.Array.FindAll(st, c => c.name.Contains("_R"));
            }
        }

        AudioClip Pick(bool onStone)
        {
            var set = onStone && stoneL.Length > 0 ? (left ? stoneL : stoneR) : (left ? grassL : grassR);
            if (set == null || set.Length == 0) return null;
            int i = Random.Range(0, set.Length);
            if (set.Length > 1 && i == lastIdx) i = (i + 1) % set.Length; // aynı adımı arka arkaya çalma
            lastIdx = i;
            return set[i];
        }

        bool OnStone()
        {
            if (!Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 0.8f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            return !(hit.collider is TerrainCollider) && hit.collider.GetComponentInParent<PlayerStats>() == null;
        }

        void Update()
        {
            if (ctrl == null || stats == null || !ctrl.IsSpawned) return;
            int gait = ctrl.Gait.Value;
            if (!stats.IsAlive || stats.Hold.Value != Restraint.None) gait = 0;
            if (gait == 0) { timer = Mathf.Min(timer, 0.1f); breathTimer = 0.3f; return; }

            float interval = gait == 3 ? 0.30f : gait == 2 ? 0.48f : 0.7f;
            float vol = gait == 3 ? 1f : gait == 2 ? 0.55f : 0.16f;
            timer -= Time.deltaTime;
            if (timer <= 0f)
            {
                timer = interval * Random.Range(0.95f, 1.05f);
                left = !left;
                bool mine = ctrl.IsOwner;
                var pos = transform.position + Vector3.up * 0.1f;
                var clip = Pick(OnStone());
                float pitch = (gait == 3 ? 1.06f : gait == 1 ? 0.92f : 1f) * Random.Range(0.94f, 1.06f);
                if (clip != null) GameAudio.PlayClip(clip, mine ? (Vector3?)null : pos, (mine ? 0.75f : 1f) * vol * Random.Range(0.85f, 1f), pitch);
                else GameAudio.Play("step", mine ? (Vector3?)null : pos, vol * 0.7f, 0.12f);
                if (gait == 3 && Random.value < 0.25f)
                    GameAudio.Play("rustle", mine ? (Vector3?)null : pos, vol * 0.2f, 0.25f);
            }

            // Yorgun koşarken soluma (sadece kendin duyarsın)
            if (gait == 3 && ctrl.IsOwner && ctrl.Stamina < ctrl.maxStamina * 0.45f)
            {
                breathTimer -= Time.deltaTime;
                if (breathTimer <= 0f)
                {
                    breathTimer = 0.85f;
                    float tired = 1f - ctrl.Stamina / Mathf.Max(1f, ctrl.maxStamina * 0.45f);
                    GameAudio.Play("breath", null, 0.06f + 0.14f * tired, 0.08f);
                }
            }
            else breathTimer = 0.3f;
        }
    }
}
