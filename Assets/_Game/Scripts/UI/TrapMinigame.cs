using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Kapana yakalanınca kendi başına kurtulma: gidip gelen ibre kırmızı bölgedeyken sol tıkla.
    /// 3 isabet = kapan açılır. Iska: 5 can. 3 kademe: her isabette biraz hızlanır, bölge biraz daralır; son kademe zor ama yapılabilir.
    /// Arkadaşlar yine E basılı tutarak çok daha hızlı açabilir.
    /// </summary>
    public class TrapMinigame : MonoBehaviour
    {
        static TrapMinigame instance;
        Font font;
        Texture2D white;

        float needle, dir = 1f, speed;
        float zoneCenter, zoneWidth;
        int hits;
        float flashTime; bool flashGood;
        bool active;
        Restraint lastHold;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("TrapMinigame");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<TrapMinigame>();
        }

        void Awake()
        {
            font = Resources.Load<Font>("Fonts/BarlowCondensed-Bold");
            white = Texture2D.whiteTexture;
        }

        static PlayerStats Local()
        {
            foreach (var p in PlayerStats.All) if (p != null && p.IsOwner) return p;
            return null;
        }

        void Restart()
        {
            hits = 0; speed = Speeds[0]; zoneWidth = Zones[0]; needle = 0f; dir = 1f;
            NewZone();
        }

        // 3 kademe: kolay → orta → zor (son kademe zor ama yapılabilir). Iskalamak kademeyi değiştirmez.
        static readonly float[] Speeds = { 1.05f, 1.3f, 1.55f };
        static readonly float[] Zones = { 0.22f, 0.18f, 0.15f };

        void NewZone() => zoneCenter = Random.Range(0.2f, 0.8f);

        void Update()
        {
            var me = Local();
            var h = me != null ? me.Hold.Value : Restraint.None;
            bool want = me != null && me.IsAlive && (h == Restraint.Trapped || h == Restraint.Hanging || h == Restraint.InPit);
            if (want && active && h != lastHold) Restart();
            lastHold = h;
            if (want && !active) Restart();
            active = want;
            if (!active) return;

            needle += dir * speed * Time.deltaTime;
            if (needle > 1f) { needle = 1f; dir = -1f; }
            if (needle < 0f) { needle = 0f; dir = 1f; }

            if (GameInput.PrimaryDown() && Time.time - flashTime > 0.3f)
            {
                bool ok = Mathf.Abs(needle - zoneCenter) <= zoneWidth / 2f;
                me.SkillCheckRpc(ok);
                flashTime = Time.time; flashGood = ok;
                if (ok)
                {
                    hits++;
                    int lvl = Mathf.Min(hits, Speeds.Length - 1);
                    speed = Speeds[lvl];
                    zoneWidth = Zones[lvl];
                    NewZone();
                    GameAudio.Play("click", null, 1f);
                    GameAudio.Play("snap", null, 0.35f, 0.2f);
                }
                else
                {
                    GameAudio.Play("fail", null, 0.6f);
                    me.GetComponent<PlayerController>()?.AddShake(0.25f);
                }
            }
        }

        void OnGUI()
        {
            if (!active || Event.current.type != EventType.Repaint) return;
            var me = Local();
            if (me == null) return;
            float W = Screen.width, H = Screen.height, s = H / 1080f;
            float bw = 520 * s, bh = 34 * s;
            var bar = new Rect(W / 2 - bw / 2, H * 0.72f, bw, bh);

            GUI.color = new Color(0, 0, 0, 0.65f); GUI.DrawTexture(new Rect(bar.x - 6 * s, bar.y - 46 * s, bar.width + 12 * s, bar.height + 80 * s), white);
            GUI.color = new Color(0.25f, 0.25f, 0.27f, 1f); GUI.DrawTexture(bar, white);
            // kırmızı bölge
            GUI.color = new Color(0.85f, 0.15f, 0.12f, 1f);
            GUI.DrawTexture(new Rect(bar.x + (zoneCenter - zoneWidth / 2f) * bw, bar.y, zoneWidth * bw, bh), white);
            // ibre
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(bar.x + needle * bw - 3 * s, bar.y - 6 * s, 6 * s, bh + 12 * s), white);
            // geri bildirim
            if (Time.time - flashTime < 0.25f)
            {
                GUI.color = flashGood ? new Color(0.3f, 1f, 0.4f, 0.5f) : new Color(1f, 0.2f, 0.2f, 0.5f);
                GUI.DrawTexture(bar, white);
            }
            // ilerleme
            float prog = me.ReleaseProgress.Value;
            GUI.color = new Color(1, 1, 1, 0.15f); GUI.DrawTexture(new Rect(bar.x, bar.y + bh + 10 * s, bw, 6 * s), white);
            GUI.color = new Color(0.4f, 1f, 0.5f, 1f); GUI.DrawTexture(new Rect(bar.x, bar.y + bh + 10 * s, bw * prog, 6 * s), white);

            GUI.color = Color.white;
            var st = new GUIStyle { font = font, fontSize = Mathf.RoundToInt(24 * s), alignment = TextAnchor.MiddleCenter };
            st.normal.textColor = new Color(1f, 0.85f, 0.5f);
            string title = me.Hold.Value switch
            {
                Restraint.Hanging => $"İPİ KES: ibre kırmızıdayken SOL TIK  ·  Leşçi {Mathf.CeilToInt(me.HoldTimeLeft.Value)} sn",
                Restraint.InPit => $"TIRMAN: ibre kırmızıdayken SOL TIK  ·  Leşçi {Mathf.CeilToInt(me.HoldTimeLeft.Value)} sn",
                _ => "KAPANI ZORLA: ibre kırmızıdayken SOL TIK  ·  ıska = can gider"
            };
            GUI.Label(new Rect(bar.x, bar.y - 42 * s, bw, 36 * s), title, st);
        }
    }
}
