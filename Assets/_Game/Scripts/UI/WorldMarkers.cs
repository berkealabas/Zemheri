using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Ekranda dünya işaretleri: takım arkadaşları (adı, mesafe, durumu: kapanda / yerde / taşınıyor / kozada),
    /// araç parçaları, ölenlerin ruhları ve kamyon. Ekran dışındakiler kenarda okla gösterilir.
    /// </summary>
    public class WorldMarkers : MonoBehaviour
    {
        static WorldMarkers instance;
        Font font;
        Texture2D dot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("WorldMarkers");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<WorldMarkers>();
        }

        void Awake()
        {
            font = Resources.Load<Font>("Fonts/BarlowCondensed-Bold");
            const int N = 32;
            dot = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                    dot.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1f - d) * 3f)));
                }
            dot.Apply();
        }

        static readonly Color Friend = new(0.55f, 0.85f, 1f);
        static readonly Color Danger = new(1f, 0.35f, 0.3f);
        static readonly Color Warn = new(1f, 0.7f, 0.25f);
        static readonly Color Part = new(1f, 0.85f, 0.3f);
        static readonly Color Soul = new(0.5f, 1f, 1f);
        static readonly Color TruckCol = new(0.55f, 1f, 0.55f);
        static readonly Color Cocoon = new(0.85f, 0.7f, 1f);

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var gm = GameManager.Instance;
            var cam = Camera.main;
            if (gm == null || cam == null || !gm.IsPlaying) return;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;
            ulong me = nm.LocalClientId;
            GUI.depth = 5;

            // Takım arkadaşları
            foreach (var p in PlayerStats.All)
            {
                if (p == null || p.OwnerClientId == me || p.State.Value == PlayerState.Dead) continue;
                string status; Color c; bool urgent = true;
                if (p.Hold.Value == Restraint.Cocooned) { status = $"KOZADA {Mathf.CeilToInt(p.HoldTimeLeft.Value)} sn"; c = Cocoon; }
                else if (p.Hold.Value == Restraint.Carried) { status = "TAŞINIYOR!"; c = Danger; }
                else if (p.Hold.Value == Restraint.Hanging) { status = $"ASILI! ipi kes ({Mathf.CeilToInt(p.HoldTimeLeft.Value)} sn)"; c = Warn; }
                else if (p.Hold.Value == Restraint.InPit) { status = $"ÇUKURDA! yukarı çek ({Mathf.CeilToInt(p.HoldTimeLeft.Value)} sn)"; c = Warn; }
                else if (p.Hold.Value == Restraint.Trapped) { status = p.State.Value == PlayerState.Downed ? $"KAPANDA, YERDE {Mathf.CeilToInt(p.DownedTimeLeft.Value)} sn" : "KAPANDA!"; c = Warn; }
                else if (p.State.Value == PlayerState.Downed) { status = $"YERDE {Mathf.CeilToInt(p.DownedTimeLeft.Value)} sn"; c = Danger; }
                else { status = ""; c = Friend; urgent = false; }
                Draw(cam, p.transform.position + Vector3.up * 2.2f, p.DisplayName, status, c, urgent);
            }

            // Ruhlar ve parçalar
            foreach (var l in Log.All)
            {
                if (l == null || !l.IsSpawned) continue;
                if (l.IsSoul)
                {
                    string who = "Ruh";
                    foreach (var p in PlayerStats.All) if (p.OwnerClientId == l.SoulOf.Value) who = p.DisplayName;
                    Draw(cam, l.transform.position + Vector3.up * 0.8f, $"{who} - RUH", "kamyona götür", Soul, true);
                }
                else if (l.IsPart && l.partName == "Anahtar")
                {
                    // Anahtar aranmalı: sadece yakına gelince (30 m) işaret çıkar
                    if (!l.IsCarried && Vector3.Distance(cam.transform.position, l.transform.position) > 30f) continue;
                    Draw(cam, l.transform.position + Vector3.up * 0.7f, "ANAHTAR", l.IsCarried ? "kulübeye götür" : "", Part, false);
                }
                else if (l.IsPart && !(Truck.Instance != null && Truck.Instance.Complete))
                    Draw(cam, l.transform.position + Vector3.up * 0.9f, l.partName.ToUpperInvariant(), l.IsCarried ? "taşınıyor" : "", Part, false);
            }

            // Karakoncolos'un sahte arkadaş işareti (sadece çağrılan oyuncu görür): gerçek arkadaşınla aynı isim!
            if (Karakoncolos.FakeActive)
                Draw(cam, Karakoncolos.FakePos + Vector3.up * 2.2f, Karakoncolos.FakeName, "", Friend, false);

            DrawNoiseMeter(nm);

            // Kamyon
            var t = Truck.Instance;
            if (t != null && gm.IsRun)
                Draw(cam, t.transform.position + Vector3.up * 3f, "KAMYON", t.Complete ? "HAZIR - herkes buraya!" : $"{t.InstalledCount}/{t.requiredParts.Length} parça", TruckCol, t.Complete);

            GUI.color = Color.white;
        }

        /// <summary>Ne kadar ses çıkarıyorsun: artı işaretinin altında küçük dalgalar.</summary>
        void DrawNoiseMeter(Unity.Netcode.NetworkManager nm)
        {
            var me = nm.LocalClient?.PlayerObject;
            var ctrl = me != null ? me.GetComponent<PlayerController>() : null;
            var st = me != null ? me.GetComponent<PlayerStats>() : null;
            if (ctrl == null || st == null || !st.IsAlive) return;
            float n = ctrl.Noise.Value;
            float s = Screen.height / 1080f;
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f + 42f * s);
            int bars = n <= 0.02f ? 0 : n < 0.2f ? 1 : n < 0.6f ? 2 : 3;
            for (int i = 0; i < 3; i++)
            {
                bool on = i < bars;
                var col = bars == 3 ? new Color(1f, 0.35f, 0.3f) : bars == 2 ? new Color(1f, 0.8f, 0.3f) : new Color(0.6f, 1f, 0.6f);
                GUI.color = on ? new Color(col.r, col.g, col.b, 0.9f) : new Color(1f, 1f, 1f, 0.15f);
                float w = (10 + i * 8) * s, h = (4 + i * 3) * s;
                GUI.DrawTexture(new Rect(c.x - w / 2f, c.y + i * 7f * s, w, h), dot);
            }
            if (ctrl.IsCrouching && !ctrl.FlashlightOn.Value && st.Hold.Value == Restraint.None && Concealment.InCover(me.transform.position))
            {
                var hs = new GUIStyle { font = font, fontSize = Mathf.RoundToInt(16 * s), alignment = TextAnchor.UpperCenter };
                hs.normal.textColor = new Color(0.55f, 1f, 0.6f, 0.9f);
                GUI.color = Color.white;
                GUI.Label(new Rect(c.x - 120 * s, c.y + 24 * s, 240 * s, 20 * s), "SAKLANIYORSUN", hs);
            }
            else if (bars == 3)
            {
                var stl = new GUIStyle { font = font, fontSize = Mathf.RoundToInt(16 * s), alignment = TextAnchor.UpperCenter };
                stl.normal.textColor = new Color(1f, 0.4f, 0.35f, 0.9f);
                GUI.color = Color.white;
                GUI.Label(new Rect(c.x - 100 * s, c.y + 24 * s, 200 * s, 20 * s), "GÜRÜLTÜ", stl);
            }
            GUI.color = Color.white;
        }

        void Draw(Camera cam, Vector3 world, string title, string sub, Color color, bool urgent)
        {
            var sp = cam.WorldToScreenPoint(world);
            bool behind = sp.z < 0f;
            float W = Screen.width, H = Screen.height;
            float scale = H / 1080f;
            float dist = Vector3.Distance(cam.transform.position, world);

            var screen = new Vector2(sp.x, H - sp.y);
            if (behind) screen = new Vector2(W - screen.x, H - screen.y);
            float margin = 60f * scale;
            bool off = behind || screen.x < margin || screen.x > W - margin || screen.y < margin || screen.y > H - margin;

            if (off)
            {
                // Ekran kenarına yasla
                var center = new Vector2(W / 2f, H / 2f);
                var dir = screen - center;
                if (behind && dir.sqrMagnitude < 1f) dir = Vector2.down;
                dir.Normalize();
                float kx = (W / 2f - margin) / Mathf.Max(0.001f, Mathf.Abs(dir.x));
                float ky = (H / 2f - margin) / Mathf.Max(0.001f, Mathf.Abs(dir.y));
                screen = center + dir * Mathf.Min(kx, ky);
            }

            // Uzaktaki sakin işaretler soluk, acil olanlar yanıp söner
            float a = urgent ? 0.75f + 0.25f * Mathf.Sin(Time.time * 8f) : Mathf.Lerp(0.95f, 0.55f, Mathf.InverseLerp(20f, 120f, dist));
            float r = (urgent ? 10f : 7f) * scale;
            GUI.color = new Color(color.r, color.g, color.b, a);
            GUI.DrawTexture(new Rect(screen.x - r, screen.y - r, r * 2, r * 2), dot);

            var st = new GUIStyle { font = font, fontSize = Mathf.RoundToInt(20 * scale), alignment = TextAnchor.LowerCenter };
            string text = $"{title}  {Mathf.RoundToInt(dist)} m" + (string.IsNullOrEmpty(sub) ? "" : $"\n{sub}");
            var rect = new Rect(screen.x - 160 * scale, screen.y - r - 56 * scale, 320 * scale, 52 * scale);
            if (off) rect.y = Mathf.Clamp(rect.y, 4, H - rect.height - 4);
            st.normal.textColor = new Color(0, 0, 0, a * 0.8f);
            GUI.color = Color.white;
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, st);
            st.normal.textColor = new Color(color.r, color.g, color.b, a);
            GUI.Label(rect, text, st);
        }
    }
}
