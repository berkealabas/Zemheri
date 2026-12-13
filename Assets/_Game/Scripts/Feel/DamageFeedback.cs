using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Can kaybını ekranda hissettirir:
    ///  - her darbede kenarlardan kırmızı parlama + sarsıntı (büyük darbede daha güçlü)
    ///  - asit yakarken yeşil kenar (uyarı yazısı HUD'da)
    ///  - can azken nabız gibi atan kırmızı kenar ve kalp atışı sesi
    ///  - can dolarken kısa yeşil parlama
    /// </summary>
    public class DamageFeedback : MonoBehaviour
    {
        static DamageFeedback instance;

        Texture2D vignette;
        Font font;
        float lastHealth = -1f;
        float redFlash, acidGlow, healFlash, lowPulseTime, nextBeat;
        float acidHurtUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("DamageFeedback");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DamageFeedback>();
        }

        void Awake()
        {
            vignette = MakeVignette();
            font = Resources.Load<Font>("Fonts/BarlowCondensed-Bold");
        }

        static PlayerStats LocalStats()
        {
            foreach (var p in PlayerStats.All) if (p != null && p.IsOwner) return p;
            return null;
        }

        void Update()
        {
            var me = LocalStats();
            if (me == null) { lastHealth = -1f; redFlash = acidGlow = healFlash = 0f; return; }

            float h = me.Health.Value;
            if (lastHealth < 0f) lastHealth = h;
            float delta = h - lastHealth;
            lastHealth = h;

            bool acidHurting = AcidRainFx.AcidNow && !me.Sheltered.Value && me.IsAlive;
            if (delta < -0.01f)
            {
                float d = -delta;
                if (acidHurting && d < 5f)
                {
                    acidHurtUntil = Time.time + 0.6f;
                    redFlash = Mathf.Max(redFlash, 0.25f);
                }
                else
                {
                    redFlash = Mathf.Clamp01(redFlash + 0.35f + d / 25f);
                    var ctrl = me.GetComponent<PlayerController>();
                    if (ctrl != null) ctrl.AddShake(Mathf.Clamp(d / 40f, 0.12f, 0.5f));
                    GameAudio.Play("thud", null, Mathf.Clamp(d / 30f, 0.35f, 1f), 0.15f);
                }
            }
            else if (delta > 2f) healFlash = 0.7f;

            acidGlow = Mathf.MoveTowards(acidGlow, Time.time < acidHurtUntil ? 1f : 0f, Time.deltaTime * 2f);
            redFlash = Mathf.MoveTowards(redFlash, 0f, Time.deltaTime * 1.4f);
            healFlash = Mathf.MoveTowards(healFlash, 0f, Time.deltaTime * 1.5f);

            // Can azken kalp atışı
            if (me.IsAlive && h < 30f)
            {
                lowPulseTime += Time.deltaTime * Mathf.Lerp(2.6f, 1.4f, h / 30f);
                if (Time.time >= nextBeat)
                {
                    nextBeat = Time.time + Mathf.Lerp(0.55f, 1.0f, h / 30f);
                    GameAudio.Play("thud", null, 0.35f, 0.02f);
                }
            }
            else lowPulseTime = 0f;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var me = LocalStats();
            if (me == null) return;
            GUI.depth = 10; // HUD'un arkasında kalsın
            var full = new Rect(0, 0, Screen.width, Screen.height);

            float low = 0f;
            if (me.IsAlive && me.Health.Value < 30f)
                low = (0.35f + 0.25f * Mathf.Sin(lowPulseTime * Mathf.PI * 2f)) * (1f - me.Health.Value / 30f) + 0.15f;
            if (me.State.Value == PlayerState.Downed) low = 0.55f + 0.1f * Mathf.Sin(Time.time * 3f);

            float red = Mathf.Clamp01(Mathf.Max(redFlash, low));
            if (red > 0.01f) { GUI.color = new Color(0.75f, 0.02f, 0.02f, red * 0.85f); GUI.DrawTexture(full, vignette); }
            if (acidGlow > 0.01f) { GUI.color = new Color(0.45f, 1f, 0.15f, acidGlow * 0.55f); GUI.DrawTexture(full, vignette); }
            if (healFlash > 0.01f) { GUI.color = new Color(0.4f, 1f, 0.6f, healFlash * 0.4f); GUI.DrawTexture(full, vignette); }

            GUI.color = Color.white;
        }

        static Texture2D MakeVignette()
        {
            const int N = 256;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.1f);
                    float a = Mathf.Clamp01((d - 0.45f) / 0.75f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            t.Apply();
            return t;
        }
    }
}
