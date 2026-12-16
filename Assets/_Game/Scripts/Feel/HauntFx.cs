using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Gecenin yaratığının ipuçları (her oyuncu kendi ipuçlarını yaşar): uzaktan inilti, ağır adımlar,
    /// sisin içinde kızıl parıltı, kulağa fısıltı, buz kesen nefes. Her yaratık ikisini verir.
    /// Her ipucu alt yazı olarak da görünür ve avcının günlüğüne işlenir.
    /// </summary>
    public class HauntFx : MonoBehaviour
    {
        readonly float[] timers = new float[5];
        int lastStamp = -1;
        string subtitle = ""; float subtitleUntil;
        float breathTimer;
        ParticleSystem breath;
        Font font;

        void Awake() { font = Resources.Load<Font>("Fonts/Barlow-Regular"); }

        void ResetTimers()
        {
            for (int i = 0; i < timers.Length; i++) timers[i] = Random.Range(15f, 50f);
        }

        static Texture2D MakeVignette()
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.25f, r))));
                }
            t.Apply();
            return t;
        }

        void Say(string text) { subtitle = text; subtitleUntil = Time.time + 4.5f; }

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsSpawned || !gm.IsRun || !gm.IsPlaying) return;
            var cam = Camera.main;
            if (cam == null) return;
            int stamp = gm.StatRetries.Value * 1000 + gm.DayIndex.Value + (int)gm.CurrentHaunt.Value * 100000;
            if (stamp != lastStamp) { lastStamp = stamp; ResetTimers(); }
            var me = Unity.Netcode.NetworkManager.Singleton?.LocalClient?.PlayerObject;
            var st = me != null ? me.GetComponent<PlayerStats>() : null;
            if (st == null || st.State.Value == PlayerState.Dead) return;

            var h = gm.CurrentHaunt.Value;
            foreach (var c in HauntInfo.Clues(h))
            {
                int i = (int)c;
                timers[i] -= Time.deltaTime;
                if (timers[i] > 0f) continue;
                timers[i] = Random.Range(35f, 60f);
                Play(c, h, cam.transform, st);
            }

            // Buz kesen nefes: sürekli, birkaç saniyede bir buhar
            if (HauntInfo.Has(h, Clue.SogukNefes))
            {
                breathTimer -= Time.deltaTime;
                if (breathTimer <= 0f)
                {
                    breathTimer = Random.Range(2.8f, 4f);
                    var p = cam.transform.position + cam.transform.forward * 0.45f + Vector3.down * 0.15f;
                    FxManager.Emit(FxManager.Burst.Smoke, p, 2);
                }
            }
        }

        void Play(Clue c, Haunt h, Transform cam, PlayerStats st)
        {
            var fwd = cam.forward; fwd.y = 0; fwd.Normalize();
            Vector3 Far(float dist, float spreadDeg)
            {
                var d = Quaternion.Euler(0, Random.Range(-spreadDeg, spreadDeg), 0) * fwd;
                return cam.position + d * dist;
            }
            switch (c)
            {
                case Clue.Inilti:
                    GameAudio.Play("moan", Far(38f, 180f), 1f, 0.1f);
                    Say("(uzaklardan uzun, boğuk bir inilti...)");
                    break;
                case Clue.AgirAdim:
                {
                    var p = Far(32f, 180f);
                    StartCoroutineSafe(Steps(p));
                    Say("(yer sarsılıyor... ağır adımlar)");
                    break;
                }
                case Clue.KizilParilti:
                {
                    var p = Far(Random.Range(26f, 36f), 55f);
                    var t = Terrain.activeTerrain;
                    if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y + 1.7f;
                    StartCoroutineSafe(Glow(p));
                    Say("(sisin içinde bir an kızıl bir parıltı...)");
                    break;
                }
                case Clue.Fisilti:
                    GameAudio.Play("whisper", cam.position + cam.right * (Random.value < 0.5f ? -1.5f : 1.5f), 0.9f, 0.05f);
                    Say(h == Haunt.Albasti ? "\"...yalnız mısın...?\"" : $"\"...{st.DisplayName}... buraya gel...\"");
                    break;
                case Clue.SogukNefes:
                    Say("(nefesin buz kesiyor... hava birden soğudu)");
                    break;
            }
            HauntJournal.MarkClue(c);
        }

        void StartCoroutineSafe(System.Collections.IEnumerator e) { if (isActiveAndEnabled) StartCoroutine(e); }

        System.Collections.IEnumerator Steps(Vector3 p)
        {
            for (int i = 0; i < 3; i++)
            {
                GameAudio.Play("thud", p, 1f, 0.05f);
                GameAudio.Play("grind", p, 0.35f, 0.2f);
                foreach (var pc in FindObjectsByType<PlayerController>(FindObjectsSortMode.None)) if (pc.IsOwner) pc.AddShake(0.12f);
                yield return new WaitForSeconds(0.9f);
            }
        }

        System.Collections.IEnumerator Glow(Vector3 p)
        {
            var go = new GameObject("KizilParilti");
            go.transform.position = p;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.15f, 0.05f); l.range = 7f; l.shadows = LightShadows.None;
            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(orb.GetComponent<Collider>());
            orb.transform.SetParent(go.transform, false); orb.transform.localScale = Vector3.one * 0.18f;
            var m = FxManager.FromTemplate("Unlit", "Universal Render Pipeline/Unlit"); m.color = new Color(1f, 0.25f, 0.1f);
            orb.GetComponent<Renderer>().material = m;
            float t = 0f;
            while (t < 2.6f)
            {
                t += Time.deltaTime;
                float k = Mathf.Sin(Mathf.Clamp01(t / 2.6f) * Mathf.PI) * (0.7f + 0.3f * Mathf.PerlinNoise(t * 9f, 0f));
                l.intensity = 6f * k;
                orb.transform.localScale = Vector3.one * 0.18f * k;
                yield return null;
            }
            Destroy(go);
        }

        Texture2D vignette;

        void OnGUI()
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            var me = nm != null ? nm.LocalClient?.PlayerObject : null;
            var ps = me != null ? me.GetComponent<PlayerStats>() : null;
            if (ps != null && GameManager.Instance != null && GameManager.Instance.IsRun)
            {
                // Albastı korkusu: ekranın kenarları kızarır ve nabız atar
                float d = ps.Dread.Value;
                if (d > 0.25f)
                {
                    if (vignette == null) vignette = MakeVignette();
                    float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * (3f + d * 5f));
                    GUI.color = new Color(0.7f, 0.02f, 0.02f, Mathf.InverseLerp(0.25f, 1f, d) * 0.85f * pulse);
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), vignette);
                    GUI.color = Color.white;
                }
                if (ps.HasIron.Value)
                {
                    var st2 = new GUIStyle { font = font, fontSize = Mathf.RoundToInt(16 * Screen.height / 1080f) };
                    st2.normal.textColor = new Color(0.75f, 0.8f, 0.85f);
                    GUI.Label(new Rect(22, Screen.height - 160, 300, 24), "[Demir çivi cebinde]", st2);
                }
            }
            if (Time.time > subtitleUntil || string.IsNullOrEmpty(subtitle)) return;
            float W = Screen.width, H = Screen.height, s = H / 1080f;
            float a = Mathf.Clamp01((subtitleUntil - Time.time) / 1f);
            var st = new GUIStyle { font = font, fontSize = Mathf.RoundToInt(24 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Italic };
            st.normal.textColor = new Color(0.9f, 0.85f, 0.8f, 0.9f * a);
            GUI.Label(new Rect(0, H * 0.78f, W, 40 * s), subtitle, st);
        }
    }
}
