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
        string joinAddress = "";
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
            GameSettings.Load();
        }

        // ---- Ekran ölçeği (tasarım 1920x1080 mantıksal birimlerle) ----
        float S = 1f, styleScale = -1f;
        Rect R(float x, float y, float w, float h) => new Rect(x * S, y * S, w * S, h * S);
        Rect Sc(Rect r) => new Rect(r.x * S, r.y * S, r.width * S, r.height * S);
        int F(float size) => Mathf.Max(1, Mathf.RoundToInt(size * S));

        void EnsureStyles()
        {
            if (title != null && Mathf.Approximately(styleScale, S)) return;
            styleScale = S;
            white = Texture2D.whiteTexture;
            fTitle = Resources.Load<Font>("Fonts/BebasNeue-Regular");
            fBody = Resources.Load<Font>("Fonts/Barlow-Regular");
            fBodyBold = Resources.Load<Font>("Fonts/Barlow-SemiBold");
            fCond = Resources.Load<Font>("Fonts/BarlowCondensed-Bold");

            display = new GUIStyle(GUI.skin.label) { font = fTitle, fontSize = F(64), alignment = TextAnchor.MiddleCenter, wordWrap = false };
            display.normal.textColor = Cream;
            title = new GUIStyle(GUI.skin.label) { font = fTitle, fontSize = F(56), alignment = TextAnchor.MiddleCenter, wordWrap = true };
            title.normal.textColor = Cream;
            big = new GUIStyle(GUI.skin.label) { font = fTitle, fontSize = F(34), wordWrap = true };
            big.normal.textColor = Cream;
            normal = new GUIStyle(GUI.skin.label) { font = fBody, fontSize = F(21), wordWrap = true };
            normal.normal.textColor = Cream;
            small = new GUIStyle(GUI.skin.label) { font = fBody, fontSize = F(17), wordWrap = true };
            small.normal.textColor = Muted;
            label = new GUIStyle(GUI.skin.label) { font = fCond, fontSize = F(19), wordWrap = false };
            label.normal.textColor = Accent;
            center = new GUIStyle(normal) { alignment = TextAnchor.MiddleCenter };
            box = new GUIStyle(GUI.skin.box) { fontSize = F(20) };
            GUI.skin.button.font = fCond;
            GUI.skin.button.fontSize = F(24);
            // Koyu, sıcak tonlu düğmeler: üstüne gelince kehribar
            Texture2D Tex(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }
            var bn = GUI.skin.button;
            bn.normal.background = Tex(new Color(0.11f, 0.1f, 0.09f, 0.96f)); bn.normal.textColor = Cream;
            bn.hover.background = Tex(new Color(0.3f, 0.2f, 0.08f, 0.98f)); bn.hover.textColor = Accent;
            bn.active.background = Tex(new Color(0.55f, 0.36f, 0.12f, 1f)); bn.active.textColor = Color.white;
            bn.focused.background = bn.normal.background; bn.focused.textColor = Cream;
            bn.border = new RectOffset(0, 0, 0, 0);
            var tf = GUI.skin.textField;
            tf.normal.background = Tex(new Color(0.06f, 0.06f, 0.07f, 0.95f)); tf.normal.textColor = Cream;
            tf.focused.background = Tex(new Color(0.1f, 0.09f, 0.08f, 0.98f)); tf.focused.textColor = Color.white;
            tf.hover.background = tf.normal.background; tf.hover.textColor = Cream;
            tf.padding = new RectOffset(F(12), F(12), F(10), F(10));
            GUI.skin.toggle.font = fBody; GUI.skin.toggle.fontSize = F(22); GUI.skin.toggle.normal.textColor = Cream; GUI.skin.toggle.onNormal.textColor = Accent;
            GUI.skin.textField.font = fBody;
            GUI.skin.textField.fontSize = F(22);
        }

        void OnGUI()
        {
            // Yazılar net kalsın diye GUI'yi ölçeklemek yerine konumları ve yazı boyutlarını ekrana göre büyütüyoruz
            S = Mathf.Max(0.3f, Screen.height / 1080f);
            EnsureStyles();
            GUI.matrix = Matrix4x4.identity;
            float W = Screen.width / S, H = 1080f;

            var nm = NetworkManager.Singleton;
            if (nm == null || (!nm.IsClient && !nm.IsServer))
            {
                DrawMainMenu(W, H);
                return;
            }

            var gm = GameManager.Instance;
            if (gm == null) { GUI.Label(R(20, 20, 600, 40), "Bağlanıyor...", normal); return; }

            switch (gm.Phase.Value)
            {
                case DayPhase.Lobby: DrawLobby(W, H, nm, gm); break;
                case DayPhase.Victory: DrawVictory(W, H, gm); break;
                default: DrawGame(W, H, nm, gm); DrawDayIntro(W, H, gm); if (Paused) DrawPause(W, H); break;
            }

            DrawToasts(W);
        }

        // ---------- Menü ----------

        enum MenuPanel { None, Settings, HowTo }
        MenuPanel panel = MenuPanel.None;
        public static bool Paused;
        string nameField;
        int lobbyNight = 1;

        void DrawMainMenu(float W, float H)
        {
            GameSettings.Load();
            if (nameField == null) nameField = GameSettings.PlayerName;
            Paused = false;
            Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.03f, 0.05f, 0.94f));
            // altta kızıl bir ufuk çizgisi (zemheri gecesi)
            Fill(new Rect(0, H - 6, W, 6), new Color(0.55f, 0.12f, 0.05f, 0.7f + 0.2f * Mathf.Sin(Time.time * 0.8f)));
            var logo = new GUIStyle(display) { fontSize = F(190) };
            logo.normal.textColor = new Color(0.92f, 0.9f, 0.86f);
            GUI.Label(R(0, 70, W, 200), "ZEMHERİ", logo);
            var sub = new GUIStyle(label) { fontSize = F(26), alignment = TextAnchor.MiddleCenter };
            GUI.Label(R(0, 255, W, 40), "ANADOLU'NUN EN UZUN GECESİ  ·  1–4 OYUNCU  ·  5 GECE", sub);

            if (panel == MenuPanel.Settings) { DrawSettings(W, H, () => panel = MenuPanel.None); return; }
            if (panel == MenuPanel.HowTo) { DrawHowTo(W, H); return; }

            float x = W / 2 - 220, y = 330;
            GUI.Label(R(x, y, 440, 28), "Adın:", small);
            nameField = GUI.TextField(R(x, y + 28, 440, 44), nameField ?? "", 16);
            y += 90;
            GUI.enabled = !NetworkBootstrap.Busy;
            if (GUI.Button(R(x, y, 300, 62), "OYUN KUR"))
            {
                SaveName(); status = "";
                if (bootstrap != null) bootstrap.HostOnline();
            }
            if (GUI.Button(R(x + 310, y, 130, 62), "AĞDA KUR"))
            {
                SaveName();
                status = bootstrap != null && bootstrap.Host() ? "" : "Oyun kurulamadı.";
            }
            y += 80;
            GUI.Label(R(x, y, 440, 26), "Katılma kodu (ya da aynı ağdaysan kurucunun IP adresi):", small);
            joinAddress = GUI.TextField(R(x, y + 28, 300, 50), joinAddress, 40);
            if (GUI.Button(R(x + 310, y + 28, 130, 50), "KATIL"))
            {
                SaveName(); status = "";
                string a = (joinAddress ?? "").Trim();
                if (bootstrap != null)
                {
                    if (a.Contains(".") || a.Contains(":") || a.Length == 0)
                        status = bootstrap.Join(a) ? "Bağlanıyor..." : "Bağlanılamadı.";
                    else bootstrap.JoinOnline(a);
                }
            }
            GUI.enabled = true;
            if (!string.IsNullOrEmpty(NetworkBootstrap.OnlineStatus))
                GUI.Label(R(x - 100, y + 82, 640, 26), NetworkBootstrap.OnlineStatus, new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Accent } });
            y += 100;
            if (GUI.Button(R(x, y, 215, 54), "AYARLAR")) panel = MenuPanel.Settings;
            if (GUI.Button(R(x + 225, y, 215, 54), "NASIL OYNANIR")) panel = MenuPanel.HowTo;
            y += 66;
            if (GUI.Button(R(x, y, 440, 54), "ÇIKIŞ")) Application.Quit();
            y += 70;
            GUI.Label(R(x - 100, y, 640, 40), status, center);
            string prog = GameSettings.BestNightCleared > 0 ? $"En iyi: {GameSettings.BestNightCleared}. gece atlatıldı" : "Henüz bir gece atlatılmadı";
            GUI.Label(R(20, H - 40, 600, 30), prog, small);
        }

        void SaveName()
        {
            GameSettings.PlayerName = GameSettings.CleanName(nameField);
            nameField = GameSettings.PlayerName;
            GameSettings.Save();
        }

        void DrawSettings(float W, float H, System.Action onClose)
        {
            var r = new Rect(W / 2 - 330, 320, 660, 520);
            Fill(r, new Color(0.08f, 0.07f, 0.06f, 0.97f));
            Fill(new Rect(r.x, r.y, r.width, 5), Accent);
            GUI.Label(R(r.x, r.y + 16, r.width, 50), "AYARLAR", new GUIStyle(display) { fontSize = F(52) });
            float y = r.y + 90, x = r.x + 40, w = r.width - 80;
            GUI.Label(R(x, y, w, 30), $"Ses: %{Mathf.RoundToInt(GameSettings.Volume * 100)}", normal);
            GameSettings.Volume = GUI.HorizontalSlider(R(x, y + 36, w, 24), GameSettings.Volume, 0f, 1f);
            y += 80;
            GUI.Label(R(x, y, w, 30), $"Fare hassasiyeti: {GameSettings.Sensitivity:0.0}x", normal);
            GameSettings.Sensitivity = GUI.HorizontalSlider(R(x, y + 36, w, 24), GameSettings.Sensitivity, 0.3f, 3f);
            y += 80;
            GameSettings.Fullscreen = GUI.Toggle(R(x, y, w, 34), GameSettings.Fullscreen, "  Tam ekran");
            y += 56;
            GUI.Label(R(x, y, w, 30), "Grafik kalitesi:", normal);
            for (int i = 0; i < 3; i++)
            {
                bool sel = GameSettings.Quality == i;
                var br = new Rect(x + i * (w / 3f), y + 36, w / 3f - 10, 50);
                if (sel) Fill(new Rect(br.x - 3, br.y - 3, br.width + 6, br.height + 6), Accent);
                if (GUI.Button(Sc(br), GameSettings.QualityNames[i])) GameSettings.Quality = i;
            }
            GameSettings.Apply();
            if (GUI.Button(R(r.x + r.width / 2 - 150, r.yMax - 80, 300, 56), "KAYDET VE KAPAT"))
            {
                GameSettings.Save();
                onClose();
            }
        }

        void DrawHowTo(float W, float H)
        {
            var r = new Rect(W / 2 - 520, 310, 1040, 640);
            Fill(r, new Color(0.08f, 0.07f, 0.06f, 0.97f));
            Fill(new Rect(r.x, r.y, r.width, 5), Accent);
            GUI.Label(R(r.x, r.y + 14, r.width, 50), "NASIL OYNANIR", new GUIStyle(display) { fontSize = F(52) });
            string t =
                "Kamyonunuz ıssız bir Anadolu köyünde bozuldu. Her gece ormana dört yaratıktan biri musallat olur.\n\n" +
                "1.  Anahtarı bul, avcı kulübesini aç, aküyü iki kişiyle kamyona taşı.\n" +
                "2.  Kaza yapmış arabadan benzin çek (E basılı, gürültülü), kamyona dök.\n" +
                "3.  İpuçlarını dinle (inilti, ağır adımlar, kızıl parıltı, fısıltı, buz kesen nefes). J ile günlüğü aç, yaratığı tahmin et.\n" +
                "4.  Motor çalışınca her şey üstünüze gelir: ısınana kadar dayanın, kamyonda toplanıp kaçın.\n\n" +
                "Gulyabani sese gelir · Tepegöz görünce kapar (fenerle gözüne tut) · Albastı yalnız kalanı ezer (demir çivi korur) · " +
                "Karakoncolos arkadaşının kılığında çağırır (fenerle tut, kaçar).\n\n" +
                "WASD yürü · Shift koş · Ctrl eğil · E al/bırak · Sol tık vur/fırlat · F fener · J günlük · V arkana bak · Esc menü";
            GUI.Label(R(r.x + 50, r.y + 90, r.width - 100, r.height - 180), t, new GUIStyle(normal) { fontSize = F(23) });
            if (GUI.Button(R(r.x + r.width / 2 - 120, r.yMax - 80, 240, 56), "TAMAM")) panel = MenuPanel.None;
        }

        void DrawLobby(float W, float H, NetworkManager nm, GameManager gm)
        {
            GameSettings.Load();
            Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.03f, 0.05f, 0.9f));
            GUI.Label(R(0, 90, W, 100), "LOBİ", new GUIStyle(display) { fontSize = F(96) });
            if (nm.IsServer)
            {
                string ip = LocalIp();
                if (!string.IsNullOrEmpty(NetworkBootstrap.SessionCode))
                {
                    GUI.Label(R(0, 196, W, 50), $"KATILMA KODU:  {NetworkBootstrap.SessionCode}", new GUIStyle(display) { fontSize = F(40), normal = { textColor = Accent } });
                    if (GUI.Button(R(W / 2 + 260, 202, 120, 38), "KOPYALA")) GUIUtility.systemCopyBuffer = NetworkBootstrap.SessionCode;
                    GUI.Label(R(0, 244, W, 24), $"Arkadaşların bu kodu ana menüde girip KATIL'a bassın  ·  aynı ağ: {ip}", new GUIStyle(center) { fontSize = F(18) });
                }
                else GUI.Label(R(0, 180, W, 34), $"Arkadaşların aynı ağdaysa bu adresle katılır: {ip}", center);
            }

            float y = string.IsNullOrEmpty(NetworkBootstrap.SessionCode) ? 240 : 284;
            GUI.Label(R(W / 2 - 250, y, 500, 30), $"OYUNCULAR ({PlayerStats.All.Count}/{NetworkBootstrap.MaxPlayers})", label);
            y += 36;
            foreach (var p in PlayerStats.All)
            {
                Fill(new Rect(W / 2 - 250, y, 500, 40), new Color(1, 1, 1, 0.06f));
                GUI.Label(R(W / 2 - 235, y + 6, 470, 30), (p.IsOwner ? "► " : "•  ") + p.DisplayName, normal);
                y += 46;
            }

            y = Mathf.Max(y + 20, 520);
            if (nm.IsServer)
            {
                GUI.Label(R(W / 2 - 330, y, 660, 30), "ZORLUK", label);
                for (int i = 0; i < 4; i++)
                {
                    var br = new Rect(W / 2 - 330 + i * 165, y + 32, 155, 52);
                    if (GameSettings.Difficulty == i) Fill(new Rect(br.x - 3, br.y - 3, br.width + 6, br.height + 6), Accent);
                    if (GUI.Button(Sc(br), GameSettings.DifficultyNames[i])) { GameSettings.Difficulty = i; GameSettings.Save(); }
                }
                y += 104;
                GUI.Label(R(W / 2 - 330, y, 660, 30), "BAŞLANGIÇ GECESİ (atlattıkça açılır)", label);
                lobbyNight = Mathf.Clamp(lobbyNight, 1, GameSettings.UnlockedNight);
                for (int n = 1; n <= Story.Nights; n++)
                {
                    var br = new Rect(W / 2 - 330 + (n - 1) * 132, y + 32, 122, 52);
                    bool open = n <= GameSettings.UnlockedNight;
                    if (lobbyNight == n) Fill(new Rect(br.x - 3, br.y - 3, br.width + 6, br.height + 6), Accent);
                    GUI.enabled = open;
                    if (GUI.Button(Sc(br), open ? $"{n}. GECE" : "KİLİTLİ")) lobbyNight = n;
                    GUI.enabled = true;
                }
                y += 104;
                GUI.Label(R(0, y, W, 30), $"{lobbyNight}. gece: {Story.Titles[lobbyNight - 1]}", center);
                y += 44;
                GUI.Label(R(0, y + 74, W, 24), "Test: F8 ile tüm geceleri aç · oyunda F8 o geceyi geçer", new GUIStyle(small) { alignment = TextAnchor.MiddleCenter });
                if (GUI.Button(R(W / 2 - 220, y, 440, 66), "GECEYİ BAŞLAT")) gm.StartCampaign(lobbyNight, GameSettings.Difficulty);
            }
            else GUI.Label(R(0, y, W, 40), "Kurucu zorluğu seçip geceyi başlatacak...", center);

            if (GUI.Button(R(20, H - 70, 160, 50), "AYRIL")) bootstrap.Leave();
        }

        static string LocalIp()
        {
            try
            {
                foreach (var a in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a)) return a.ToString();
            }
            catch { }
            return "127.0.0.1";
        }

        void DrawPause(float W, float H)
        {
            Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.6f));
            if (panel == MenuPanel.Settings) { DrawSettings(W, H, () => panel = MenuPanel.None); return; }
            GUI.Label(R(0, 260, W, 100), "DURAKLATILDI", new GUIStyle(display) { fontSize = F(80) });
            GUI.Label(R(0, 350, W, 34), "Oyun arkada devam ediyor — çok oyunculu oyunda zaman durmaz!", center);
            float x = W / 2 - 200, y = 420;
            if (GUI.Button(R(x, y, 400, 62), "DEVAM ET")) { Paused = false; PlayerController.LockCursor(true); }
            if (GUI.Button(R(x, y + 80, 400, 62), "AYARLAR")) panel = MenuPanel.Settings;
            if (GUI.Button(R(x, y + 160, 400, 62), "ANA MENÜYE DÖN")) { Paused = false; panel = MenuPanel.None; bootstrap.Leave(); }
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
                var dayStyle = new GUIStyle(label) { fontSize = F(18) };
                GUI.Label(R(30, 18, 480, 24), gm.IsRun ? $"GECE {gm.Night.Value + 1}/{Story.Nights}  ·  {GameSettings.DifficultyNames[Mathf.Clamp(gm.Difficulty.Value, 0, 3)]}" : $"GÜN {rule.dayNumber}  ·  {Names.Of(rule.type).ToUpper()}", dayStyle);
                GUI.Label(R(30, 38, 480, 44), gm.IsRun ? Story.Titles[Mathf.Clamp(gm.Night.Value, 0, Story.Nights - 1)].ToUpper() : rule.title.ToUpper(), big);
                GUI.Label(R(30, 80, 480, 26), gm.IsRun ? "Kamyon bozuk. Akü kilitli kulübede, benzin devrik arabada." : rule.description, small);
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
                    GUI.Label(R(30, 104, 496, 116), gm.RunObjectives(), objStyle);
                }
                else GUI.Label(R(58, 112, 452, 50), rule.questText, questStyle);
                if (!gm.IsRun) {
                float frac = gm.QuestGoal.Value > 0 ? Mathf.Clamp01(gm.QuestProgress.Value / (float)gm.QuestGoal.Value) : 0f;
                Fill(new Rect(30, 160, 380, 6), new Color(1, 1, 1, 0.12f));
                Fill(new Rect(30, 160, 380 * frac, 6), done ? Good : Accent);
                GUI.Label(R(420, 148, 100, 26), $"{gm.QuestProgress.Value}/{gm.QuestGoal.Value}{deadline.Substring(0, 0)}", label);
                }
            }

            // Sağ üst: evre ve süre (kaçış turunda süre sınırı yok, saat gösterilmez)
            if (!gm.IsRun) {
            string phase = gm.Phase.Value switch { DayPhase.Day => "GÜNDÜZ", DayPhase.Night => "GECE", _ => "" };
            int t = Mathf.CeilToInt(Mathf.Max(0, gm.PhaseTimeLeft.Value));
            Fill(new Rect(W - 230, 10, 220, 80), Panel);
            Fill(new Rect(W - 230, 10, 220, 4), gm.IsNight ? new Color(0.45f, 0.55f, 1f) : Accent);
            GUI.Label(R(W - 215, 18, 200, 30), phase, label);
            var clock = new GUIStyle(big) { fontSize = F(44) };
            if (t <= 30) clock.normal.textColor = Bad;
            GUI.Label(R(W - 215, 36, 200, 50), $"{t / 60}:{t % 60:00}", clock);
            }

            // Sağ: depo
            var inv = TeamInventory.Instance;
            if (inv != null && !gm.IsRun)
            {
                Fill(new Rect(W - 230, 100, 220, 150), new Color(0, 0, 0, 0.55f));
                GUI.Label(R(W - 220, 104, 200, 30), "Takım deposu", normal);
                GUI.Label(R(W - 220, 136, 200, 110),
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
                GUI.Label(R(W - 222, ty + 2, 210, 24), p.DisplayName, small);
                GUI.Label(R(W - 222, ty + 24, 210, 24), st, small);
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
                    GUI.Label(R(0, H * 0.3f, W, 40), warn, new GUIStyle(big) { alignment = TextAnchor.MiddleCenter });
                    GUI.color = old;
                }

                if (stats.State.Value == PlayerState.Dead && gm.IsRun)
                {
                    var target = PlayerController.SpectateTarget;
                    GUI.Label(R(0, H - 190, W, 120),
                        (target != null ? $"ÖLDÜN  ·  {target.DisplayName} izleniyor\n" : "ÖLDÜN\n") +
                        "Sol tık / Space: sıradaki oyuncu  ·  Ruhunu kamyona götürürlerse dirilirsin", title);
                }
                else if (stats.Hold.Value == Restraint.Carried)
                {
                    GUI.Label(R(0, H / 2 - 60, W, 120),
                        stats.IsAlive ? "TAŞINIYORSUN!\nSpace / Sol tık'a hızlı bas, çırpın: onu yavaşlatırsın.\nKurtulmak için arkadaşların ona 2 kez vurmalı."
                                      : "TAŞINIYORSUN!\nArkadaşların Tepegöz'e 2 kez vurmalı ya da fenerle gözünü kör etmeli.", title);
                }
                else if (stats.Hold.Value == Restraint.Cocooned)
                {
                    Fill(new Rect(0, 0, W, H), new Color(0.75f, 0.78f, 0.68f, 0.35f));
                    GUI.Label(R(0, H / 2 - 60, W, 120),
                        $"KOZAYA SARILDIN\nArkadaşların {Mathf.CeilToInt(stats.HoldTimeLeft.Value)} saniye içinde ine gelip seni kurtarmalı.", title);
                }
                else if (stats.State.Value == PlayerState.Downed)
                {
                    Fill(new Rect(0, 0, W, H), new Color(0.4f, 0f, 0f, 0.35f));
                    GUI.Label(R(0, H / 2 - 60, W, 120),
                        stats.Hold.Value == Restraint.Trapped
                            ? $"KAPANDA YERE DÜŞTÜN\nÖnce kapanı açın, sonra kaldırın. {Mathf.CeilToInt(stats.DownedTimeLeft.Value)} sn."
                            : $"YERE DÜŞTÜN\nArkadaşların {Mathf.CeilToInt(stats.DownedTimeLeft.Value)} saniye içinde seni kaldırmalı.", title);
                }
            }

            // Görev bitti: kampa dönme çağrısı ve geri sayım
            if ((gm.Phase.Value == DayPhase.Day || (gm.IsRun && gm.IsNight)) && gm.IsQuestComplete())
            {
                var call = new GUIStyle(label) { fontSize = F(26), alignment = TextAnchor.MiddleCenter };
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
                GUI.Label(R(W / 2 - 420, 108, 840, 44), msg, call);
            }

            // Uçan "+1 Odun" yazıları
            var fx = FxManager.Instance;
            var cam = Camera.main;
            if (fx != null && cam != null)
            {
                float scale = Screen.height / 1080f;
                var floatStyle = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = F(32), fontStyle = FontStyle.Bold };
                for (int i = fx.floating.Count - 1; i >= 0; i--)
                {
                    var f = fx.floating[i];
                    float age = (Time.time - f.born) / FxManager.FloatDuration;
                    if (age >= 1f) { fx.floating.RemoveAt(i); continue; }
                    var sp = cam.WorldToScreenPoint(f.position + Vector3.up * Ease.OutCubic(age) * 0.8f);
                    if (sp.z <= 0f) continue;
                    float gx = sp.x / scale, gy = (Screen.height - sp.y) / scale;
                    float pop = age < 0.15f ? Ease.OutBack(age / 0.15f) : 1f;
                    floatStyle.fontSize = F(Mathf.RoundToInt(32 * pop));
                    float alpha = age < 0.6f ? 1f : 1f - (age - 0.6f) / 0.4f;
                    var old = GUI.color;
                    GUI.color = new Color(0f, 0f, 0f, 0.85f * alpha);
                    foreach (var o in new[] { new Vector2(-2, 0), new Vector2(2, 0), new Vector2(0, -2), new Vector2(0, 2), new Vector2(2, 2) })
                        GUI.Label(R(gx - 150 + o.x, gy - 20 + o.y, 300, 40), f.text, floatStyle);
                    GUI.color = new Color(f.color.r, f.color.g, f.color.b, alpha);
                    GUI.Label(R(gx - 150, gy - 20, 300, 40), f.text, floatStyle);
                    GUI.color = old;
                }
            }

            // Orta: nişangâh, ipucu, diriltme
            if (ctrl != null && ctrl.CursorLocked)
                GUI.Label(R(W / 2 - 10, H / 2 - 16, 20, 30), "+", center);
            if (inter != null)
            {
                if (!string.IsNullOrEmpty(inter.Prompt))
                    GUI.Label(R(W / 2 - 400, H / 2 + 30, 800, 60), inter.Prompt, center);
                if (inter.ReviveProgress > 0f)
                    Bar(new Rect(W / 2 - 150, H / 2 + 90, 300, 20), inter.ReviveProgress, Color.green, "Kaldırılıyor");
            }
            if (ctrl != null && !ctrl.CursorLocked && !HauntJournal.IsOpen)
                GUI.Label(R(0, H / 2 + 120, W, 40), "Oyuna dönmek için tıkla", center);

            // Yardım
            if (showHelp)
            {
                string help = gm.IsRun
                    ? "WASD: yürü, Shift: koş (GÜRÜLTÜ!)\nCtrl/C: eğil: sessiz, kapanları uzaktan görürsün\nBoşluk: zıpla\nE: al / bırak\nJ: avcının günlüğü (bu gece hangi yaratık?)\nF: el feneri (dikkat: ışık seni ele verir)\nSol tık: vur (canavara) · fırlat\nArkadaşı kurtar: ibre kırmızıdayken sol tık\nV / orta tuş (basılı): arkana bak\nAğaç ve kaya arkası sesini boğar\nÇalıda eğil: saklanırsın\nEsc: menü · H: bu yardımı gizle"
                    : "WASD: yürü, Shift: koş\nBoşluk: zıpla, Ctrl/C: çömel (sessiz)\nE: kaldır · Sol tık: vur / fırlat\nEsc: menü\nH: bu yardımı gizle";
                if (nm.IsServer) help += gm.IsRun ? "\nF8 (kurucu, test): bu geceyi geç" : "\nF8 (kurucu, test): evreyi atla";
                int lines = help.Split('\n').Length;
                float top = gm.IsRun ? 250 : 188, ph = 24 + lines * 25;
                Fill(new Rect(10, top, 470, ph), Panel);
                Fill(new Rect(10, top, 6, ph), Accent);
                GUI.Label(R(26, top + 10, 450, ph - 12), help, new GUIStyle(small) { wordWrap = false, normal = { textColor = Cream } });
            }
            else GUI.Label(R(14, gm.IsRun ? 232 : 186, 300, 24), "H: kontroller  ·  J: günlük", small);
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.H) showHelp = !showHelp;

            // Sonuç ekranı
            if (gm.Phase.Value == DayPhase.Result)
            {
                bool ok = gm.LastResultSuccess.Value;
                Fill(new Rect(0, H / 2 - 120, W, 240), new Color(0.03f, 0.05f, 0.04f, 0.88f));
                Fill(new Rect(0, H / 2 - 120, W, 4), ok ? Good : Bad);
                Fill(new Rect(0, H / 2 + 116, W, 4), ok ? Good : Bad);
                var res = new GUIStyle(display) { fontSize = F(96) };
                res.normal.textColor = ok ? Good : Bad;
                GUI.Label(R(0, H / 2 - 105, W, 100), ok ? "GÜN TAMAMLANDI" : "GÜN BAŞARISIZ", res);
                GUI.Label(R(0, H / 2 - 10, W, 40), gm.LastResultReason.Value.ToString(), center);
                GUI.Label(R(0, H / 2 + 40, W, 40),
                    ok ? "Sonraki güne geçiliyor..." : "Gün baştan başlıyor...", center);
            }
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            // Esc: duraklatma menüsü (günlük açıksa önce o kapanır)
            bool inGame = gm.IsSpawned && gm.Phase.Value != DayPhase.Lobby && gm.Phase.Value != DayPhase.Victory;
            if (!inGame) Paused = false;
            else if (GameInput.CancelDown() && !HauntJournal.IsOpen && HauntJournal.ClosedFrame != Time.frameCount)
            {
                Paused = !Paused; panel = MenuPanel.None;
                PlayerController.LockCursor(!Paused);
            }
            var phase = gm.Phase.Value;
            // Yeni gün ya da tekrar: giriş kartını başlat
            int key = gm.Night.Value * 100000 + gm.DayIndex.Value * 1000 + gm.StatRetries.Value;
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

            var top = new GUIStyle(label) { fontSize = F(28), alignment = TextAnchor.MiddleCenter };
            if (introRetry) top.normal.textColor = Bad;
            bool run = gm.IsRun;
            int nIdx = Mathf.Clamp(gm.Night.Value, 0, Story.Nights - 1);
            GUI.Label(R(0, cy - 335 + slide, W, 40), introRetry ? "TEKRAR DENEME" : run ? $"{GameSettings.DifficultyNames[Mathf.Clamp(gm.Difficulty.Value, 0, 3)]}  ·  YENİ BİR GECE" : "YENİ BİR GÜN", top);

            var num = new GUIStyle(display) { fontSize = F(200) };
            GUI.Label(R(0, cy - 280 + slide, W, 210), run ? $"GECE {nIdx + 1}" : $"GÜN {rule.dayNumber}", num);

            var name = new GUIStyle(display) { fontSize = F(86) };
            name.normal.textColor = Accent;
            float nameT = Ease.OutBack(Mathf.Clamp01((t - 0.25f) / 0.5f));
            GUI.Label(R(0, cy - 70 + (1f - nameT) * 30f, W, 90), run ? Story.Titles[nIdx].ToUpper() : rule.title.ToUpper(), name);

            Fill(new Rect(W / 2 - 220 * nameT, cy + 30, 440 * nameT, 3), new Color(Accent.r, Accent.g, Accent.b, Accent.a * a)); // diğerleriyle birlikte solsun

            var desc = new GUIStyle(normal) { fontSize = F(28), alignment = TextAnchor.MiddleCenter };
            GUI.Label(R(W / 2 - 520, cy + 45, 1040, 90), run ? Story.Intros[nIdx] : rule.description, desc);

            float questT = Mathf.Clamp01((t - 0.9f) / 0.4f);
            GUI.color = new Color(1, 1, 1, a * questT);
            var qh = new GUIStyle(label) { fontSize = F(24), alignment = TextAnchor.MiddleCenter };
            string deadline = gm.IsRun ? "GÖREV" : rule.deadline == QuestDeadline.NightStart ? "GÖREV · GECE BAŞLAMADAN" : "GÖREV · GÜN BİTMEDEN";
            GUI.Label(R(0, cy + 140, W, 32), deadline, qh);
            var q = new GUIStyle(normal) { font = fBodyBold, fontSize = F(32), alignment = TextAnchor.MiddleCenter };
            GUI.Label(R(W / 2 - 600, cy + 175, 1200, 50), run ? "Yaratığı çöz · kamyonu çalıştır · birlikte kaçın" : rule.questText, q);

            GUI.color = old;
        }

        void DrawVictory(float W, float H, GameManager gm)
        {
            Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.06f, 0.1f, 0.92f));
            var win = new GUIStyle(display) { fontSize = F(120) };
            win.normal.textColor = Accent;
            GUI.Label(R(0, 90, W, 130), gm.IsRun ? "ZEMHERİ BİTTİ" : "KURTULDUNUZ!", win);
            GUI.Label(R(W / 2 - 600, 200, 1200, 60), gm.IsRun ? Story.Endings[Story.Nights - 1] + $"  ({GameSettings.DifficultyNames[Mathf.Clamp(gm.Difficulty.Value, 0, 3)]})" : "Helikopter geldi. Kimse geride kalmadı.", center);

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
            GUI.Label(R(W / 2 - 270, 300, 540, 300), s, new GUIStyle(normal) { fontSize = F(26) });

            PlayerController.LockCursor(false);
            GUI.Label(R(0, 615, W, 30), "ZEMHERİ  ·  Bir Anadolu korku oyunu  ·  Oynadığınız için teşekkürler", new GUIStyle(small) { alignment = TextAnchor.MiddleCenter });
            if (GUI.Button(R(W / 2 - 150, 660, 300, 60), "ANA MENÜ")) bootstrap.Leave();
        }

        void DrawToasts(float W)
        {
            toasts.RemoveAll(x => Time.unscaledTime > x.until);
            float y = 170;
            foreach (var (text, _) in toasts)
            {
                Fill(new Rect(W / 2 - 360, y, 720, 40), new Color(0, 0, 0, 0.6f));
                GUI.Label(R(W / 2 - 350, y + 6, 700, 30), text, center);
                y += 46;
            }
        }

        // ---------- Yardımcılar ----------

        void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(Sc(r), white);
            GUI.color = old;
        }

        void Bar(Rect r, float t, Color c, string label)
        {
            Fill(r, new Color(0, 0, 0, 0.6f));
            Fill(new Rect(r.x + 2, r.y + 2, (r.width - 4) * Mathf.Clamp01(t), r.height - 4), c);
            GUI.Label(R(r.x + 8, r.y, r.width, r.height), label, small);
        }
    }
}
