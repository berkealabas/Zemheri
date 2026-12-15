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
        bool showHelp = false;

        GUIStyle title, big, normal, small, box, center, display, label;
        Texture2D white;
        Font fTitle, fBody, fBodyBold, fCond;

        // Palet: koyu orman paneli, kehribar vurgu, krem metin
        static readonly Color Panel = new(0.05f, 0.08f, 0.06f, 0.78f);
        static readonly Color Accent = new(1f, 0.74f, 0.32f);
        static readonly Color Cream = new(0.96f, 0.93f, 0.86f);
        static readonly Color Muted = new(0.75f, 0.78f, 0.72f);
        static readonly Color Good = new(0.55f, 0.88f, 0.42f);
        static readonly Color Bad = new(0.95f, 0.4f, 0.32f);

        // Gün giriş kartı
        int introKey = -1;
        float introStart = -100f;
        bool introRetry;
        DayPhase lastPhase = DayPhase.Lobby;
        const float IntroDuration = 5f;

        void Awake()
        {
            if (GetComponent<HauntJournal>() == null) gameObject.AddComponent<HauntJournal>();
            if (GetComponent<HauntFx>() == null) gameObject.AddComponent<HauntFx>();
            bootstrap = FindAnyObjectByType<NetworkBootstrap>();
        }

        void EnsureStyles()
        {
            if (title != null) return;
            white = Texture2D.whiteTexture;
            fTitle = Resources.Load<Font>("Fonts/BebasNeue-Regular");
            fBody = Resources.Load<Font>("Fonts/Barlow-Regular");
            fBodyBold = Resources.Load<Font>("Fonts/Barlow-SemiBold");
            fCond = Resources.Load<Font>("Fonts/BarlowCondensed-Bold");

            display = new GUIStyle(GUI.skin.label) { font = fTitle, fontSize = 64, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            display.normal.textColor = Cream;
            title = new GUIStyle(GUI.skin.label) { font = fTitle, fontSize = 56, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            title.normal.textColor = Cream;
            big = new GUIStyle(GUI.skin.label) { font = fTitle, fontSize = 34, wordWrap = true };
            big.normal.textColor = Cream;
            normal = new GUIStyle(GUI.skin.label) { font = fBody, fontSize = 21, wordWrap = true };
            normal.normal.textColor = Cream;
            small = new GUIStyle(GUI.skin.label) { font = fBody, fontSize = 17, wordWrap = true };
            small.normal.textColor = Muted;
            label = new GUIStyle(GUI.skin.label) { font = fCond, fontSize = 19, wordWrap = false };
            label.normal.textColor = Accent;
            center = new GUIStyle(normal) { alignment = TextAnchor.MiddleCenter };
            box = new GUIStyle(GUI.skin.box) { fontSize = 20 };
            GUI.skin.button.font = fCond;
            GUI.skin.button.fontSize = 24;
            GUI.skin.textField.font = fBody;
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
                default: DrawGame(W, H, nm, gm); DrawDayIntro(W, H, gm); break;
            }

            DrawToasts(W);
        }

        // ---------- Menü ----------

        void DrawMainMenu(float W, float H)
        {
            Fill(new Rect(0, 0, W, H), new Color(0.05f, 0.08f, 0.06f, 0.85f));
            var logo = new GUIStyle(display) { fontSize = 140 };
            GUI.Label(new Rect(0, 120, W, 150), "30 GÜN", logo);
            var sub = new GUIStyle(display) { fontSize = 54 };
            sub.normal.textColor = Accent;
            GUI.Label(new Rect(0, 255, W, 60), "O R M A N", sub);
            GUI.Label(new Rect(0, 310, W, 40), "Prototip — Günler 1–5", center);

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
            GUI.Label(new Rect(0, 150, W, 100), "LOBİ", new GUIStyle(display) { fontSize = 96 });

            float y = 280;
            foreach (var p in PlayerStats.All)
            {
                GUI.Label(new Rect(W / 2 - 250, y, 500, 34), $"• {p.DisplayName}", normal);
                y += 36;
            }

            y += 30;
            if (nm.IsServer)
            {
                if (GUI.Button(new Rect(W / 2 - 200, y, 400, 60), "Oyunu Başlat")) gm.StartGame();
                y += 80;
            }
            else GUI.Label(new Rect(0, y, W, 40), "Host'un oyunu başlatması bekleniyor...", center);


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

            // Sol üst: görev takipçisi
            if (rule != null)
            {
                bool done = gm.IsQuestComplete();
                float ph = gm.IsRun ? 216 : 168;
                Fill(new Rect(10, 10, 520, ph), Panel);
                Fill(new Rect(10, 10, 6, ph), Accent);
                var dayStyle = new GUIStyle(label) { fontSize = 18 };
                GUI.Label(new Rect(30, 18, 480, 24), $"GÜN {rule.dayNumber}  ·  {Names.Of(rule.type).ToUpper()}", dayStyle);
                GUI.Label(new Rect(30, 38, 480, 44), rule.title.ToUpper(), big);
                GUI.Label(new Rect(30, 80, 480, 26), rule.description, small);
                string deadline = rule.deadline == QuestDeadline.NightStart ? "  ·  gece başlamadan" : "";
                var questStyle = new GUIStyle(normal) { font = fBodyBold };
                questStyle.normal.textColor = done ? Good : Cream;
                // Onay kutusu (yazı tipinde ✓ işareti olmadığı için çiziliyor)
                if (!gm.IsRun)
                {
                    Fill(new Rect(30, 117, 18, 18), done ? Good : new Color(1, 1, 1, 0.5f));
                    if (!done) Fill(new Rect(32, 119, 14, 14), Panel);
                }
                if (gm.IsRun)
                {
                    var objStyle = new GUIStyle(small) { wordWrap = true };
                    objStyle.normal.textColor = Cream;
                    GUI.Label(new Rect(30, 104, 496, 116), gm.RunObjectives(), objStyle);
                }
                else GUI.Label(new Rect(58, 112, 452, 50), rule.questText, questStyle);
                if (!gm.IsRun) {
                float frac = gm.QuestGoal.Value > 0 ? Mathf.Clamp01(gm.QuestProgress.Value / (float)gm.QuestGoal.Value) : 0f;
                Fill(new Rect(30, 160, 380, 6), new Color(1, 1, 1, 0.12f));
                Fill(new Rect(30, 160, 380 * frac, 6), done ? Good : Accent);
                GUI.Label(new Rect(420, 148, 100, 26), $"{gm.QuestProgress.Value}/{gm.QuestGoal.Value}{deadline.Substring(0, 0)}", label);
                }
            }

            // Sağ üst: evre ve süre (kaçış turunda süre sınırı yok, saat gösterilmez)
            if (!gm.IsRun) {
            string phase = gm.Phase.Value switch { DayPhase.Day => "GÜNDÜZ", DayPhase.Night => "GECE", _ => "" };
            int t = Mathf.CeilToInt(Mathf.Max(0, gm.PhaseTimeLeft.Value));
            Fill(new Rect(W - 230, 10, 220, 80), Panel);
            Fill(new Rect(W - 230, 10, 220, 4), gm.IsNight ? new Color(0.45f, 0.55f, 1f) : Accent);
            GUI.Label(new Rect(W - 215, 18, 200, 30), phase, label);
            var clock = new GUIStyle(big) { fontSize = 44 };
            if (t <= 30) clock.normal.textColor = Bad;
            GUI.Label(new Rect(W - 215, 36, 200, 50), $"{t / 60}:{t % 60:00}", clock);
            }

            // Sağ: depo
            var inv = TeamInventory.Instance;
            if (inv != null && !gm.IsRun)
            {
                Fill(new Rect(W - 230, 100, 220, 150), new Color(0, 0, 0, 0.55f));
                GUI.Label(new Rect(W - 220, 104, 200, 30), "Takım deposu", normal);
                GUI.Label(new Rect(W - 220, 136, 200, 110),
                    $"Odun: {inv.Wood.Value}\nTaş: {inv.Stone.Value}\nYiyecek: {inv.Food.Value}\nSu: {inv.Water.Value}", small);
            }

            // Sağ: takım
            float ty = gm.IsRun ? 100 : 260;
            foreach (var p in PlayerStats.All)
            {
                Fill(new Rect(W - 230, ty, 220, 50), new Color(0, 0, 0, 0.45f));
                string st = p.State.Value == PlayerState.Dead ? "ÖLDÜ (ruhu kamyona)"
                    : p.Hold.Value == Restraint.Cocooned ? $"KOZADA {Mathf.CeilToInt(p.HoldTimeLeft.Value)}sn"
                    : p.Hold.Value == Restraint.Carried ? "TAŞINIYOR!"
                    : p.Hold.Value == Restraint.Trapped ? $"KAPANDA ({Mathf.CeilToInt(p.Health.Value)} can)"
                    : p.Hold.Value == Restraint.Hanging ? $"ASILI! {Mathf.CeilToInt(p.HoldTimeLeft.Value)}sn"
                    : p.Hold.Value == Restraint.InPit ? $"ÇUKURDA! {Mathf.CeilToInt(p.HoldTimeLeft.Value)}sn"
                    : p.State.Value == PlayerState.Downed ? $"YERDE {Mathf.CeilToInt(p.DownedTimeLeft.Value)}sn"
                    : $"{Mathf.CeilToInt(p.Health.Value)} can";
                GUI.Label(new Rect(W - 222, ty + 2, 210, 24), p.DisplayName, small);
                GUI.Label(new Rect(W - 222, ty + 24, 210, 24), st, small);
                ty += 56;
            }

            // Sol alt: kendi çubuklarım
            if (stats != null)
            {
                Bar(new Rect(20, H - (gm.IsRun ? 98 : 130), 320, 26), stats.Health.Value / PlayerStats.MaxHealth, new Color(0.8f, 0.2f, 0.2f), $"Can {Mathf.CeilToInt(stats.Health.Value)}");
                if (!gm.IsRun)
                    Bar(new Rect(20, H - 98, 320, 26), stats.Thirst.Value / PlayerStats.MaxThirst, new Color(0.2f, 0.5f, 0.9f), $"Su {Mathf.CeilToInt(stats.Thirst.Value)}");
                if (ctrl != null)
                    Bar(new Rect(20, H - 66, 320, 26), ctrl.Stamina / ctrl.maxStamina, new Color(0.9f, 0.8f, 0.2f), "Dayanıklılık");
                if (gm.IsRun && ctrl != null)
                    Bar(new Rect(20, H - 130, 320, 26), PlayerFlashlight.LocalBattery, new Color(0.7f, 0.62f, 0.22f),
                        ctrl.FlashlightOn.Value ? "Fener AÇIK (F)" : "Fener kapalı (F)");

                string warn = "";
                if (gm.IsNight && rule != null && rule.nightAcidRain && !stats.Sheltered.Value) warn = "ASİT YAĞMURU! Çatı altına gir!";
                else if (gm.IsNight && rule != null && rule.darknessHurts && stats.InDarkness.Value) warn = "KARANLIK! Işığa dön!";
                else if (gm.IsRun && stats.IsAlive && stats.Health.Value < 40f) warn = "CANIN AZ! Böğürtlen çalısı bul, E ile ye (+15 can)";
                else if (!gm.IsRun && stats.Thirst.Value <= 0f) warn = "Susuzluktan can kaybediyorsun! (F: su iç)";
                if (warn != "")
                {
                    var old = GUI.color; GUI.color = new Color(1f, 0.4f, 0.3f);
                    GUI.Label(new Rect(0, H * 0.3f, W, 40), warn, new GUIStyle(big) { alignment = TextAnchor.MiddleCenter });
                    GUI.color = old;
                }

                if (stats.State.Value == PlayerState.Dead && gm.IsRun)
                {
                    var target = PlayerController.SpectateTarget;
                    GUI.Label(new Rect(0, H - 190, W, 120),
                        (target != null ? $"ÖLDÜN  ·  {target.DisplayName} izleniyor\n" : "ÖLDÜN\n") +
                        "Sol tık / Space: sıradaki oyuncu  ·  Ruhunu kamyona götürürlerse dirilirsin", title);
                }
                else if (stats.Hold.Value == Restraint.Carried)
                {
                    GUI.Label(new Rect(0, H / 2 - 60, W, 120),
                        stats.IsAlive ? "TAŞINIYORSUN!\nSpace / Sol tık'a hızlı bas, çırpın: onu yavaşlatırsın.\nKurtulmak için arkadaşların ona 2 kez vurmalı."
                                      : "TAŞINIYORSUN!\nArkadaşların Tepegöz'e 2 kez vurmalı ya da fenerle gözünü kör etmeli.", title);
                }
                else if (stats.Hold.Value == Restraint.Cocooned)
                {
                    Fill(new Rect(0, 0, W, H), new Color(0.75f, 0.78f, 0.68f, 0.35f));
                    GUI.Label(new Rect(0, H / 2 - 60, W, 120),
                        $"KOZAYA SARILDIN\nArkadaşların {Mathf.CeilToInt(stats.HoldTimeLeft.Value)} saniye içinde ine gelip seni kurtarmalı.", title);
                }
                else if (stats.State.Value == PlayerState.Downed)
                {
                    Fill(new Rect(0, 0, W, H), new Color(0.4f, 0f, 0f, 0.35f));
                    GUI.Label(new Rect(0, H / 2 - 60, W, 120),
                        stats.Hold.Value == Restraint.Trapped
                            ? $"KAPANDA YERE DÜŞTÜN\nÖnce kapanı açın, sonra kaldırın. {Mathf.CeilToInt(stats.DownedTimeLeft.Value)} sn."
                            : $"YERE DÜŞTÜN\nArkadaşların {Mathf.CeilToInt(stats.DownedTimeLeft.Value)} saniye içinde seni kaldırmalı.", title);
                }
            }

            // Görev bitti: kampa dönme çağrısı ve geri sayım
            if ((gm.Phase.Value == DayPhase.Day || (gm.IsRun && gm.IsNight)) && gm.IsQuestComplete())
            {
                var call = new GUIStyle(label) { fontSize = 26, alignment = TextAnchor.MiddleCenter };
                string msg = gm.IsRun
                    ? (gm.EngineWarmLeft.Value > 0f
                        ? $"MOTOR ISINIYOR  ·  {Mathf.CeilToInt(gm.EngineWarmLeft.Value)} SN DAYANIN  ·  CANAVARLAR GELİYOR!"
                        : gm.CampCountdown.Value >= 0f
                        ? $"HERKES KAMYONDA  ·  {Mathf.CeilToInt(gm.CampCountdown.Value)} SN İÇİNDE KAÇIYORSUNUZ"
                        : "KAMYON HAZIR  ·  HERKES KAMYONUN YANINA TOPLANSIN (kapandaki/kozadakileri kurtarın)")
                    : gm.CampCountdown.Value >= 0f
                    ? $"HERKES KAMPTA  ·  GECE {Mathf.CeilToInt(gm.CampCountdown.Value)} SN İÇİNDE BAŞLIYOR"
                    : "GÖREV TAMAM  ·  GECEYİ ERKEN BAŞLATMAK İÇİN HERKES KAMP ATEŞİNE DÖNSÜN";
                Fill(new Rect(W / 2 - 420, 108, 840, 44), Panel);
                if (gm.CampCountdown.Value >= 0f) call.normal.textColor = Good;
                GUI.Label(new Rect(W / 2 - 420, 108, 840, 44), msg, call);
            }

            // Uçan "+1 Odun" yazıları
            var fx = FxManager.Instance;
            var cam = Camera.main;
            if (fx != null && cam != null)
            {
                float scale = Screen.height / 1080f;
                var floatStyle = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = 32, fontStyle = FontStyle.Bold };
                for (int i = fx.floating.Count - 1; i >= 0; i--)
                {
                    var f = fx.floating[i];
                    float age = (Time.time - f.born) / FxManager.FloatDuration;
                    if (age >= 1f) { fx.floating.RemoveAt(i); continue; }
                    var sp = cam.WorldToScreenPoint(f.position + Vector3.up * Ease.OutCubic(age) * 0.8f);
                    if (sp.z <= 0f) continue;
                    float gx = sp.x / scale, gy = (Screen.height - sp.y) / scale;
                    float pop = age < 0.15f ? Ease.OutBack(age / 0.15f) : 1f;
                    floatStyle.fontSize = Mathf.RoundToInt(32 * pop);
                    float alpha = age < 0.6f ? 1f : 1f - (age - 0.6f) / 0.4f;
                    var old = GUI.color;
                    GUI.color = new Color(0f, 0f, 0f, 0.85f * alpha);
                    foreach (var o in new[] { new Vector2(-2, 0), new Vector2(2, 0), new Vector2(0, -2), new Vector2(0, 2), new Vector2(2, 2) })
                        GUI.Label(new Rect(gx - 150 + o.x, gy - 20 + o.y, 300, 40), f.text, floatStyle);
                    GUI.color = new Color(f.color.r, f.color.g, f.color.b, alpha);
                    GUI.Label(new Rect(gx - 150, gy - 20, 300, 40), f.text, floatStyle);
                    GUI.color = old;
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
            if (ctrl != null && !ctrl.CursorLocked && !HauntJournal.IsOpen)
                GUI.Label(new Rect(0, H / 2 + 120, W, 40), "Oyuna dönmek için tıkla", center);

            // Yardım
            if (showHelp)
            {
                Fill(new Rect(10, 188, 400, 250), Panel);
                GUI.Label(new Rect(20, 194, 380, 240), gm.IsRun
                    ? "WASD: yürü, Shift: koş (GÜRÜLTÜ!)\nCtrl/C: eğil: sessiz, kapanları uzaktan görürsün\nBoşluk: zıpla\nE: al / bırak\nJ: avcının günlüğü (bu gece hangi yaratık?)\nF: el feneri (dikkat: ışık seni ele verir)\nSol tık: vur (canavara) · fırlat\nArkadaşı kurtar: ibre kırmızıdayken sol tık\nV / orta tuş (basılı): arkana bak\nAğaç ve kaya arkası sesini boğar\nÇalıda eğil: saklanırsın\nEsc: imleç · H: bu yardımı gizle"
                    : "WASD: yürü, Shift: koş\nBoşluk: zıpla, Ctrl/C: çömel (sessiz)\nE: kaldır / su doldur · Sol tık: topla\nF: su iç, G: yemek ye\n1: Çatı, 2: Meşale, 3: Su Arıtıcı\nR: döndür, Sağ tık: inşayı iptal\nEsc: imleci serbest bırak\nH: bu yardımı gizle" +
                    (nm.IsServer ? "\nF8 (host): evreyi atla (test)" : ""), small);
            }
            else GUI.Label(new Rect(14, gm.IsRun ? 232 : 186, 300, 24), "H: kontroller  ·  J: günlük", small);
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.H) showHelp = !showHelp;

            // Sonuç ekranı
            if (gm.Phase.Value == DayPhase.Result)
            {
                bool ok = gm.LastResultSuccess.Value;
                Fill(new Rect(0, H / 2 - 120, W, 240), new Color(0.03f, 0.05f, 0.04f, 0.88f));
                Fill(new Rect(0, H / 2 - 120, W, 4), ok ? Good : Bad);
                Fill(new Rect(0, H / 2 + 116, W, 4), ok ? Good : Bad);
                var res = new GUIStyle(display) { fontSize = 96 };
                res.normal.textColor = ok ? Good : Bad;
                GUI.Label(new Rect(0, H / 2 - 105, W, 100), ok ? "GÜN TAMAMLANDI" : "GÜN BAŞARISIZ", res);
                GUI.Label(new Rect(0, H / 2 - 10, W, 40), gm.LastResultReason.Value.ToString(), center);
                GUI.Label(new Rect(0, H / 2 + 40, W, 40),
                    ok ? "Sonraki güne geçiliyor..." : "Gün baştan başlıyor...", center);
            }
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            var phase = gm.Phase.Value;
            // Yeni gün ya da tekrar: giriş kartını başlat
            int key = gm.DayIndex.Value * 1000 + gm.StatRetries.Value;
            if (phase == DayPhase.Day && key != introKey)
            {
                introRetry = introKey >= 0 && gm.StatRetries.Value > 0 && key / 1000 == introKey / 1000;
                introKey = key;
                introStart = Time.time;
                GameAudio.Play("sting", null, 0.9f, 0f);
            }
            if (phase == DayPhase.Result && lastPhase != DayPhase.Result)
                GameAudio.Play(gm.LastResultSuccess.Value ? "sting" : "fail", null, 0.9f, 0f);
            if (phase == DayPhase.Night && lastPhase == DayPhase.Day)
                GameAudio.Play("fail", null, 0.5f, 0f);
            lastPhase = phase;
        }

        void DrawDayIntro(float W, float H, GameManager gm)
        {
            float t = Time.time - introStart;
            if (t < 0f || t > IntroDuration) return;
            var rule = gm.CurrentRule;
            if (rule == null) return;

            // Zamanlama: 0–0.4 giriş, 4.3–5 çıkış
            float inT = Mathf.Clamp01(t / 0.4f);
            float outT = Mathf.Clamp01((t - (IntroDuration - 0.7f)) / 0.7f);
            float a = Ease.OutCubic(inT) * (1f - Ease.OutCubic(outT));

            Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.03f, 0.02f, 0.72f * a));
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, a);

            float cy = H * 0.5f;
            float slide = (1f - Ease.OutBack(Mathf.Clamp01((t - 0.05f) / 0.5f))) * 40f;

            var top = new GUIStyle(label) { fontSize = 28, alignment = TextAnchor.MiddleCenter };
            if (introRetry) top.normal.textColor = Bad;
            GUI.Label(new Rect(0, cy - 335 + slide, W, 40), introRetry ? "TEKRAR DENEME" : "YENİ BİR GÜN", top);

            var num = new GUIStyle(display) { fontSize = 200 };
            GUI.Label(new Rect(0, cy - 280 + slide, W, 210), $"GÜN {rule.dayNumber}", num);

            var name = new GUIStyle(display) { fontSize = 86 };
            name.normal.textColor = Accent;
            float nameT = Ease.OutBack(Mathf.Clamp01((t - 0.25f) / 0.5f));
            GUI.Label(new Rect(0, cy - 70 + (1f - nameT) * 30f, W, 90), rule.title.ToUpper(), name);

            Fill(new Rect(W / 2 - 220 * nameT, cy + 30, 440 * nameT, 3), new Color(Accent.r, Accent.g, Accent.b, Accent.a * a)); // diğerleriyle birlikte solsun

            var desc = new GUIStyle(normal) { fontSize = 28, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(W / 2 - 500, cy + 45, 1000, 80), rule.description, desc);

            float questT = Mathf.Clamp01((t - 0.9f) / 0.4f);
            GUI.color = new Color(1, 1, 1, a * questT);
            var qh = new GUIStyle(label) { fontSize = 24, alignment = TextAnchor.MiddleCenter };
            string deadline = gm.IsRun ? "GÖREV" : rule.deadline == QuestDeadline.NightStart ? "GÖREV · GECE BAŞLAMADAN" : "GÖREV · GÜN BİTMEDEN";
            GUI.Label(new Rect(0, cy + 140, W, 32), deadline, qh);
            var q = new GUIStyle(normal) { font = fBodyBold, fontSize = 32, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(W / 2 - 600, cy + 175, 1200, 50), rule.questText, q);

            GUI.color = old;
        }

        void DrawVictory(float W, float H, GameManager gm)
        {
            Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.06f, 0.1f, 0.92f));
            var win = new GUIStyle(display) { fontSize = 120 };
            win.normal.textColor = Accent;
            GUI.Label(new Rect(0, 90, W, 130), "KURTULDUNUZ!", win);
            GUI.Label(new Rect(0, 200, W, 40), gm.IsRun ? "Kamyonla ormandan kaçtınız. Ama yol daha bitmedi..." : "Helikopter geldi. Kimse geride kalmadı.", center);

            int total = Mathf.RoundToInt(gm.StatTotalTime.Value);
            string s = gm.IsRun ?
                $"Kaçış süresi: {total / 60} dk {total % 60} sn\n" +
                $"Tekrar deneme: {gm.StatRetries.Value}\n" +
                $"Tuzağa düşme: {gm.StatTrapped.Value}\n" +
                $"Canavara kapılma: {gm.StatCarried.Value}  ·  Kozaya sarılma: {gm.StatCocooned.Value}\n" +
                $"Arkadaş kurtarma: {gm.StatRescues.Value}  ·  Ayağa kaldırma: {gm.StatRevives.Value}\n" +
                $"Yere düşme: {gm.StatDowns.Value}  ·  Ölüm: {gm.StatDeaths.Value}\n" +
                $"Ruhu kamyona getirilip dirilen: {gm.StatSouls.Value}"
                :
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
            float y = 170;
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
