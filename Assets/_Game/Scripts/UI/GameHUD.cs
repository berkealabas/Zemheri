using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Prototip arayüzü (IMGUI): ana menü, lobi, oyun içi göstergeler, sonuç ve bitiş ekranı.
    /// Son sürümde UI Toolkit ile değiştirilecek.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        static readonly List<(string text, float until)> toasts = new();

        public static void Toast(string message)
        {
            toasts.Add((message, Time.unscaledTime + 4f));
            if (toasts.Count > 5) toasts.RemoveAt(0);
        }

        NetworkBootstrap bootstrap;
        string joinAddress = "127.0.0.1";
        string status = "";
        bool showHelp = true;

        GUIStyle title, big, normal, small, box, center;
        Texture2D white;

        void Awake()
        {
            bootstrap = FindAnyObjectByType<NetworkBootstrap>();
        }

        void EnsureStyles()
        {
            if (title != null) return;
            white = Texture2D.whiteTexture;
            title = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            big = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, wordWrap = true };
            normal = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true };
            small = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
            center = new GUIStyle(normal) { alignment = TextAnchor.MiddleCenter };
            box = new GUIStyle(GUI.skin.box) { fontSize = 20 };
            GUI.skin.button.fontSize = 22;
            GUI.skin.textField.fontSize = 22;
        }

        void OnGUI()
        {
            EnsureStyles();
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float W = Screen.width / scale, H = 1080f;

            var nm = NetworkManager.Singleton;
            if (nm == null || (!nm.IsClient && !nm.IsServer))
            {
                DrawMainMenu(W, H);
                return;
            }

            var gm = GameManager.Instance;
            if (gm == null) { GUI.Label(new Rect(20, 20, 600, 40), "Bağlanıyor...", normal); return; }

            switch (gm.Phase.Value)
            {
                case DayPhase.Lobby: DrawLobby(W, H, nm, gm); break;
                case DayPhase.Victory: DrawVictory(W, H, gm); break;
                default: DrawGame(W, H, nm, gm); break;
            }

            DrawToasts(W);
        }

        // ---------- Menü ----------

        void DrawMainMenu(float W, float H)
        {
            Fill(new Rect(0, 0, W, H), new Color(0.05f, 0.08f, 0.06f, 0.85f));
            GUI.Label(new Rect(0, 180, W, 80), "30 GÜN: ORMAN", title);
            GUI.Label(new Rect(0, 260, W, 40), "Prototip — Günler 1–5", center);

            float x = W / 2 - 200;
            if (GUI.Button(new Rect(x, 360, 400, 60), "Oyun Kur (Host)"))
                status = bootstrap != null && bootstrap.Host() ? "" : "Oyun kurulamadı.";

            GUI.Label(new Rect(x, 450, 400, 30), "Katılmak için host'un IP adresi:", small);
            joinAddress = GUI.TextField(new Rect(x, 480, 400, 44), joinAddress);
            if (GUI.Button(new Rect(x, 535, 400, 60), "Katıl"))
                status = bootstrap != null && bootstrap.Join(joinAddress) ? "Bağlanıyor..." : "Bağlanılamadı.";

            GUI.Label(new Rect(x, 610, 400, 60), status, center);
            GUI.Label(new Rect(x - 100, 700, 600, 120),
                "Aynı bilgisayarda test: bir pencerede Oyun Kur, diğerinde 127.0.0.1 ile Katıl.\nAynı ağda: host'un yerel IP'sini yaz (örn. 192.168.1.x).", small);
        }

        void DrawLobby(float W, float H, NetworkManager nm, GameManager gm)
        {
            Fill(new Rect(0, 0, W, H), new Color(0.05f, 0.08f, 0.06f, 0.7f));
            GUI.Label(new Rect(0, 160, W, 80), "Lobi", title);

            float y = 280;
            foreach (var p in PlayerStats.All)
            {
                GUI.Label(new Rect(W / 2 - 250, y, 500, 34), $"• {p.DisplayName} — {Names.Of(p.Role.Value)}", normal);
                y += 36;
            }

            y += 30;
            if (nm.IsServer)
            {
                if (GUI.Button(new Rect(W / 2 - 200, y, 400, 60), "Oyunu Başlat")) gm.StartGame();
                y += 80;
            }
            else GUI.Label(new Rect(0, y, W, 40), "Host'un oyunu başlatması bekleniyor...", center);

            GUI.Label(new Rect(W / 2 - 300, y + 40, 600, 200),
                "Doktor: yerdeki oyuncuyu 2 sn'de kaldırır.\nMühendis: yapılar %25 ucuz.\nAvcı ve Kaşif: yetenekleri sonraki sürümde.", small);

            if (GUI.Button(new Rect(20, H - 70, 160, 50), "Ayrıl")) bootstrap.Leave();
        }

        // ---------- Oyun içi ----------

        void DrawGame(float W, float H, NetworkManager nm, GameManager gm)
        {
            var me = nm.LocalClient?.PlayerObject;
            var stats = me != null ? me.GetComponent<PlayerStats>() : null;
            var ctrl = me != null ? me.GetComponent<PlayerController>() : null;
            var inter = me != null ? me.GetComponent<PlayerInteraction>() : null;
            var rule = gm.CurrentRule;

            // Sol üst: gün, kural, görev
            Fill(new Rect(10, 10, 580, 270), new Color(0, 0, 0, 0.55f));
            if (rule != null)
            {
                GUI.Label(new Rect(24, 16, 540, 40), $"Gün {rule.dayNumber}: {rule.title}", big);
                GUI.Label(new Rect(24, 56, 540, 24), Names.Of(rule.type), small);
                GUI.Label(new Rect(24, 80, 550, 80), rule.description, normal);
                string deadline = rule.deadline == QuestDeadline.NightStart ? " (gece başlamadan)" : "";
                GUI.Label(new Rect(24, 160, 550, 70), $"Görev{deadline}: {rule.questText}", normal);
                var qc = gm.IsQuestComplete() ? Color.green : Color.white;
                var old = GUI.color; GUI.color = qc;
                GUI.Label(new Rect(24, 236, 550, 30), $"İlerleme: {gm.QuestProgress.Value} / {gm.QuestGoal.Value}", normal);
                GUI.color = old;
            }

            // Sağ üst: evre ve süre
            string phase = gm.Phase.Value switch { DayPhase.Day => "GÜNDÜZ", DayPhase.Night => "GECE", _ => "" };
            int t = Mathf.CeilToInt(Mathf.Max(0, gm.PhaseTimeLeft.Value));
            Fill(new Rect(W - 230, 10, 220, 80), new Color(0, 0, 0, 0.55f));
            GUI.Label(new Rect(W - 220, 14, 200, 36), phase, big);
            GUI.Label(new Rect(W - 220, 50, 200, 30), $"{t / 60}:{t % 60:00}", normal);

            // Sağ: depo
            var inv = TeamInventory.Instance;
            if (inv != null)
            {
                Fill(new Rect(W - 230, 100, 220, 150), new Color(0, 0, 0, 0.55f));
                GUI.Label(new Rect(W - 220, 104, 200, 30), "Takım deposu", normal);
                GUI.Label(new Rect(W - 220, 136, 200, 110),
                    $"Odun: {inv.Wood.Value}\nTaş: {inv.Stone.Value}\nYiyecek: {inv.Food.Value}\nSu: {inv.Water.Value}", small);
            }

            // Sağ: takım
            float ty = 260;
            foreach (var p in PlayerStats.All)
            {
                Fill(new Rect(W - 230, ty, 220, 50), new Color(0, 0, 0, 0.45f));
                string st = p.State.Value switch
                {
                    PlayerState.Downed => $"YERDE {Mathf.CeilToInt(p.DownedTimeLeft.Value)}sn",
                    PlayerState.Dead => "ÖLDÜ",
                    _ => $"{Mathf.CeilToInt(p.Health.Value)} can"
                };
                GUI.Label(new Rect(W - 222, ty + 2, 210, 24), $"{p.DisplayName} ({Names.Of(p.Role.Value)})", small);
                GUI.Label(new Rect(W - 222, ty + 24, 210, 24), st, small);
                ty += 56;
            }

            // Sol alt: kendi çubuklarım
            if (stats != null)
            {
                Bar(new Rect(20, H - 130, 320, 26), stats.Health.Value / PlayerStats.MaxHealth, new Color(0.8f, 0.2f, 0.2f), $"Can {Mathf.CeilToInt(stats.Health.Value)}");
                Bar(new Rect(20, H - 98, 320, 26), stats.Thirst.Value / PlayerStats.MaxThirst, new Color(0.2f, 0.5f, 0.9f), $"Su {Mathf.CeilToInt(stats.Thirst.Value)}");
                if (ctrl != null)
                    Bar(new Rect(20, H - 66, 320, 26), ctrl.Stamina / ctrl.maxStamina, new Color(0.9f, 0.8f, 0.2f), "Dayanıklılık");

                string warn = "";
                if (gm.IsNight && rule != null && rule.nightAcidRain && !stats.Sheltered.Value) warn = "ASİT YAĞMURU! Çatı altına gir!";
                else if (gm.IsNight && rule != null && rule.darknessHurts && stats.InDarkness.Value) warn = "KARANLIK! Işığa dön!";
                else if (stats.Thirst.Value <= 0f) warn = "Susuzluktan can kaybediyorsun! (F: su iç)";
                if (warn != "")
                {
                    var old = GUI.color; GUI.color = new Color(1f, 0.4f, 0.3f);
                    GUI.Label(new Rect(0, H * 0.3f, W, 40), warn, new GUIStyle(big) { alignment = TextAnchor.MiddleCenter });
                    GUI.color = old;
                }

                if (stats.State.Value == PlayerState.Downed)
                {
                    Fill(new Rect(0, 0, W, H), new Color(0.4f, 0f, 0f, 0.35f));
                    GUI.Label(new Rect(0, H / 2 - 60, W, 120),
                        $"YERE DÜŞTÜN\nArkadaşların {Mathf.CeilToInt(stats.DownedTimeLeft.Value)} saniye içinde seni kaldırmalı.", title);
                }
            }

            // Orta: nişangâh, ipucu, diriltme
            if (ctrl != null && ctrl.CursorLocked)
                GUI.Label(new Rect(W / 2 - 10, H / 2 - 16, 20, 30), "+", center);
            if (inter != null)
            {
                if (!string.IsNullOrEmpty(inter.Prompt))
                    GUI.Label(new Rect(W / 2 - 400, H / 2 + 30, 800, 60), inter.Prompt, center);
                if (inter.ReviveProgress > 0f)
                    Bar(new Rect(W / 2 - 150, H / 2 + 90, 300, 20), inter.ReviveProgress, Color.green, "Kaldırılıyor");
            }
            if (ctrl != null && !ctrl.CursorLocked)
                GUI.Label(new Rect(0, H / 2 + 120, W, 40), "Oyuna dönmek için tıkla", center);

            // Yardım
            if (showHelp)
            {
                Fill(new Rect(10, 290, 400, 250), new Color(0, 0, 0, 0.45f));
                GUI.Label(new Rect(20, 296, 380, 240),
                    "WASD: yürü, Shift: koş\nE (basılı): topla / kaldır / su doldur\nF: su iç, G: yemek ye\n1: Çatı, 2: Meşale, 3: Su Arıtıcı\nR: döndür, Q: inşayı iptal\nEsc: imleci serbest bırak\nH: bu yardımı gizle" +
                    (nm.IsServer ? "\nF8 (host): evreyi atla (test)" : ""), small);
            }
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.H) showHelp = !showHelp;

            // Sonuç ekranı
            if (gm.Phase.Value == DayPhase.Result)
            {
                bool ok = gm.LastResultSuccess.Value;
                Fill(new Rect(0, H / 2 - 110, W, 220), ok ? new Color(0f, 0.35f, 0.1f, 0.85f) : new Color(0.4f, 0f, 0f, 0.85f));
                GUI.Label(new Rect(0, H / 2 - 90, W, 70), ok ? "GÜN TAMAMLANDI" : "GÜN BAŞARISIZ", title);
                GUI.Label(new Rect(0, H / 2 - 10, W, 40), gm.LastResultReason.Value.ToString(), center);
                GUI.Label(new Rect(0, H / 2 + 40, W, 40),
                    ok ? "Sonraki güne geçiliyor..." : "Gün baştan başlıyor...", center);
            }
        }

        void DrawVictory(float W, float H, GameManager gm)
        {
            Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.06f, 0.1f, 0.92f));
            GUI.Label(new Rect(0, 120, W, 80), "KURTULDUNUZ!", title);
            GUI.Label(new Rect(0, 200, W, 40), "Helikopter geldi. Kimse geride kalmadı.", center);

            int total = Mathf.RoundToInt(gm.StatTotalTime.Value);
            string s =
                $"Toplam süre: {total / 60} dk {total % 60} sn\n" +
                $"Tekrar denenen gün: {gm.StatRetries.Value}\n" +
                $"Ölüm: {gm.StatDeaths.Value}\n" +
                $"Yere düşme: {gm.StatDowns.Value}\n" +
                $"Diriltme: {gm.StatRevives.Value}\n" +
                $"Toplanan kaynak: {gm.StatGathered.Value}\n" +
                $"İnşa edilen yapı: {gm.StatBuilt.Value}";
            Fill(new Rect(W / 2 - 300, 280, 600, 320), new Color(0, 0, 0, 0.5f));
            GUI.Label(new Rect(W / 2 - 270, 300, 540, 300), s, new GUIStyle(normal) { fontSize = 26 });

            PlayerController.LockCursor(false);
            if (GUI.Button(new Rect(W / 2 - 150, 640, 300, 60), "Ana menü")) bootstrap.Leave();
        }

        void DrawToasts(float W)
        {
            toasts.RemoveAll(x => Time.unscaledTime > x.until);
            float y = 100;
            foreach (var (text, _) in toasts)
            {
                Fill(new Rect(W / 2 - 360, y, 720, 40), new Color(0, 0, 0, 0.6f));
                GUI.Label(new Rect(W / 2 - 350, y + 6, 700, 30), text, center);
                y += 46;
            }
        }

        // ---------- Yardımcılar ----------

        void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        void Bar(Rect r, float t, Color c, string label)
        {
            Fill(r, new Color(0, 0, 0, 0.6f));
            Fill(new Rect(r.x + 2, r.y + 2, (r.width - 4) * Mathf.Clamp01(t), r.height - 4), c);
            GUI.Label(new Rect(r.x + 8, r.y, r.width, r.height), label, small);
        }
    }
}
