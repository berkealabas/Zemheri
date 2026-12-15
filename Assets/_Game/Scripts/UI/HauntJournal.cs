using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Avcının günlüğü (J): bu gece duyduğun/gördüğün ipuçlarını işaretle, uyan yaratıkları gör,
    /// kurallarını oku ve takımın tahminini seç. Doğru tahmin finalde motoru iki kat hızlı ısıtır.
    /// </summary>
    public class HauntJournal : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        public static int ClosedFrame = -1;
        static readonly bool[] marked = new bool[5];
        Font fTitle, fBody, fBold;
        GUIStyle title, body, bold, small;
        int lastRunStamp = -1;

        void Awake()
        {
            fTitle = Resources.Load<Font>("Fonts/BebasNeue-Regular");
            fBody = Resources.Load<Font>("Fonts/Barlow-Regular");
            fBold = Resources.Load<Font>("Fonts/Barlow-SemiBold");
        }

        public static void MarkClue(Clue c) => marked[(int)c] = true; // ipucu ilk görüldüğünde otomatik işaretlenir

        void Update()
        {
            var gm = GameManager.Instance;
            bool can = gm != null && gm.IsSpawned && gm.IsRun && gm.IsPlaying;
            // Yeni turda işaretleri temizle
            int stamp = gm != null && gm.IsSpawned ? gm.StatRetries.Value * 1000 + gm.DayIndex.Value : -1;
            if (stamp != lastRunStamp) { lastRunStamp = stamp; for (int i = 0; i < marked.Length; i++) marked[i] = false; }
            if (!can) { if (IsOpen) Close(); return; }
            if (GameInput.JournalDown() && !GameHUD.Paused) { if (IsOpen) Close(); else Open(); }
            if (IsOpen && GameInput.CancelDown()) Close();
        }

        void Open() { IsOpen = true; PlayerController.LockCursor(false); GameAudio.Play("pickup", null, 0.5f); }
        void Close() { IsOpen = false; ClosedFrame = Time.frameCount; PlayerController.LockCursor(true); }

        void Styles(float s)
        {
            title = new GUIStyle { font = fTitle, fontSize = Mathf.RoundToInt(40 * s) }; title.normal.textColor = new Color(0.95f, 0.85f, 0.6f);
            body = new GUIStyle { font = fBody, fontSize = Mathf.RoundToInt(17 * s), wordWrap = true }; body.normal.textColor = new Color(0.9f, 0.86f, 0.78f);
            bold = new GUIStyle { font = fBold, fontSize = Mathf.RoundToInt(22 * s) }; bold.normal.textColor = new Color(1f, 0.92f, 0.75f);
            small = new GUIStyle(body) { fontSize = Mathf.RoundToInt(15 * s) };
        }

        void OnGUI()
        {
            if (!IsOpen) return;
            GUI.depth = -1000; // her şeyin üstünde
            var gm = GameManager.Instance;
            if (gm == null) return;
            float W = Screen.width, H = Screen.height, s = Mathf.Min(W / 1920f, H / 1080f) * 1.05f;
            Styles(s);
            var white = Texture2D.whiteTexture;
            void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, white); GUI.color = Color.white; }

            Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.6f));
            var page = new Rect(W / 2 - 820 * s, H / 2 - 440 * s, 1640 * s, 880 * s);
            Fill(page, new Color(0.16f, 0.12f, 0.08f, 0.97f));
            Fill(new Rect(page.x, page.y, page.width, 6 * s), new Color(0.75f, 0.55f, 0.25f));
            GUI.Label(new Rect(page.x + 40 * s, page.y + 20 * s, 900 * s, 50 * s), "AVCININ GÜNLÜĞÜ  ·  BU GECE NE VAR?", title);
            GUI.Label(new Rect(page.x + 40 * s, page.y + 70 * s, 1500 * s, 30 * s),
                "Duyduğun/gördüğün ipuçlarını işaretle. Her yaratık iki ipucu bırakır. Doğru tahmin: motor 2 kat hızlı ısınır.  (J / Esc: kapat)", small);

            // Sol: ipuçları
            float x = page.x + 40 * s, y = page.y + 120 * s;
            GUI.Label(new Rect(x, y, 400 * s, 30 * s), "İPUÇLARI", bold);
            y += 40 * s;
            foreach (var c in HauntInfo.AllClues)
            {
                var r = new Rect(x, y, 420 * s, 44 * s);
                bool m = marked[(int)c];
                Fill(r, m ? new Color(0.45f, 0.32f, 0.12f) : new Color(1, 1, 1, 0.06f));
                Fill(new Rect(r.x + 10 * s, r.y + 12 * s, 20 * s, 20 * s), m ? new Color(1f, 0.85f, 0.4f) : new Color(1, 1, 1, 0.3f));
                GUI.Label(new Rect(r.x + 42 * s, r.y + 10 * s, 370 * s, 30 * s), HauntInfo.ClueName(c), body);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { marked[(int)c] = !m; GameAudio.Play("click", null, 0.4f); }
                y += 52 * s;
            }

            // Takım tahmini
            y += 20 * s;
            string guess = gm.TeamGuess.Value == HauntInfo.NoGuess ? "henüz yok" : HauntInfo.Name((Haunt)gm.TeamGuess.Value);
            GUI.Label(new Rect(x, y, 420 * s, 30 * s), $"TAKIMIN TAHMİNİ: {guess}", bold);
            y += 36 * s;
            GUI.Label(new Rect(x, y, 420 * s, 120 * s), gm.EngineWarmLeft.Value >= 0f
                ? "Motor çalıştı; tahmin artık değiştirilemez."
                : "Sağdan bir yaratığa 'BU!' de. Takımdan biri değiştirebilir; herkes görür.", small);

            // Sağ: yaratıklar
            float cx = page.x + 500 * s, cy = page.y + 120 * s, cw = 540 * s, ch = 360 * s;
            int i = 0;
            foreach (var h in HauntInfo.AllHaunts)
            {
                var r = new Rect(cx + (i % 2) * (cw + 20 * s), cy + (i / 2) * (ch + 20 * s), cw, ch);
                bool fits = true;
                for (int k = 0; k < marked.Length; k++) if (marked[k] && !HauntInfo.Has(h, (Clue)k)) fits = false;
                bool chosen = gm.TeamGuess.Value == (byte)h;
                Fill(r, chosen ? new Color(0.35f, 0.22f, 0.08f) : new Color(1, 1, 1, fits ? 0.08f : 0.02f));
                if (chosen) Fill(new Rect(r.x, r.y, 6 * s, r.height), new Color(1f, 0.8f, 0.35f));
                GUI.color = fits ? Color.white : new Color(1, 1, 1, 0.35f);
                GUI.Label(new Rect(r.x + 20 * s, r.y + 12 * s, cw - 40 * s, 44 * s), HauntInfo.Name(h).ToUpper(), title);
                var cl = HauntInfo.Clues(h);
                GUI.Label(new Rect(r.x + 20 * s, r.y + 62 * s, cw - 40 * s, 26 * s), "İz: " + HauntInfo.ClueName(cl[0]) + "  ·  " + HauntInfo.ClueName(cl[1]), small);
                GUI.Label(new Rect(r.x + 20 * s, r.y + 100 * s, cw - 40 * s, 90 * s), HauntInfo.Lore(h), body);
                GUI.Label(new Rect(r.x + 20 * s, r.y + 196 * s, cw - 40 * s, 80 * s), "KURAL: " + HauntInfo.Rule(h), new GUIStyle(body) { font = fBold });
                GUI.color = Color.white;
                var b = new Rect(r.x + 20 * s, r.yMax - 64 * s, 180 * s, 46 * s);
                bool locked = gm.EngineWarmLeft.Value >= 0f;
                Fill(b, locked ? new Color(1, 1, 1, 0.08f) : chosen ? new Color(0.85f, 0.6f, 0.2f) : new Color(0.55f, 0.38f, 0.15f));
                GUI.Label(new Rect(b.x, b.y + 8 * s, b.width, 30 * s), chosen ? "SEÇİLDİ" : "BU!", new GUIStyle(bold) { alignment = TextAnchor.UpperCenter });
                if (!locked && GUI.Button(b, GUIContent.none, GUIStyle.none))
                {
                    var me = NetworkManager.Singleton?.LocalClient?.PlayerObject;
                    var pi = me != null ? me.GetComponent<PlayerInteraction>() : null;
                    if (pi != null) pi.GuessRpc(chosen ? HauntInfo.NoGuess : (byte)h);
                    GameAudio.Play("click", null, 0.6f);
                }
                i++;
            }
        }
    }
}
