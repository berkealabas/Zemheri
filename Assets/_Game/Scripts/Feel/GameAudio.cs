using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Oyun sesleri. Her ses önce Resources/Audio/&lt;ad&gt; içinde aranır (gerçek ses dosyaları buraya konur).
    /// Bulunamazsa kodla üretilmiş yer tutucu ses çalınır, böylece oyun hiçbir zaman sessiz kalmaz.
    /// Sesler: chop, stone, rustle, pickup, creak, thud, build, click, sting, fail, ambience_forest, fire_loop
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        public static GameAudio Instance { get; private set; }

        public static float SfxVolume = 0.8f;
        public static float AmbientVolume = 0.5f;

        const int Rate = 44100;
        readonly Dictionary<string, AudioClip> clips = new();
        readonly List<AudioSource> pool = new();
        int next;
        AudioSource ambience;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("GameAudio");
            DontDestroyOnLoad(go);
            go.AddComponent<GameAudio>();
        }

        void Awake()
        {
            Instance = this;
            for (int i = 0; i < 12; i++)
            {
                var s = new GameObject("Sfx" + i).AddComponent<AudioSource>();
                s.transform.SetParent(transform, false);
                s.playOnAwake = false;
                s.rolloffMode = AudioRolloffMode.Linear;
                s.minDistance = 2f;
                s.maxDistance = 45f;
                pool.Add(s);
            }
            // Ortam döngüleri sadece gerçek ses dosyası varsa çalar (kodla üretilenler rahatsız ediciydi)
            ambience = gameObject.AddComponent<AudioSource>();
            ambience.loop = true;
            ambience.spatialBlend = 0f;
            ambience.clip = Resources.Load<AudioClip>("Audio/ambience_forest");
            ambience.volume = 0.35f * AmbientVolume;
            if (ambience.clip != null) ambience.Play();

            var fireClip = Resources.Load<AudioClip>("Audio/fire_loop");
            var fire = GameObject.Find("Camp/Campfire");
            if (fire != null && fireClip != null)
            {
                var fs = fire.AddComponent<AudioSource>();
                fs.clip = fireClip;
                fs.loop = true;
                fs.spatialBlend = 1f;
                fs.rolloffMode = AudioRolloffMode.Linear;
                fs.minDistance = 1.5f;
                fs.maxDistance = 18f;
                fs.volume = 0.7f * AmbientVolume;
                fs.Play();
            }
        }

        public static void Play(string id, Vector3? position = null, float volume = 1f, float pitchJitter = 0.08f)
        {
            if (Instance == null) return;
            Instance.PlayInternal(id, position, volume, pitchJitter);
        }

        /// <summary>Hazır bir ses dosyasını çalar (ör. gerçek ayak sesi kayıtları).</summary>
        public static void PlayClip(AudioClip clip, Vector3? position = null, float volume = 1f, float pitch = 1f)
        {
            if (Instance == null || clip == null) return;
            Instance.PlayClipInternal(clip, position, volume, pitch);
        }

        void PlayInternal(string id, Vector3? position, float volume, float pitchJitter)
        {
            var clip = Get(id);
            if (clip == null) return;
            PlayClipInternal(clip, position, volume, 1f + Random.Range(-pitchJitter, pitchJitter));
        }

        void PlayClipInternal(AudioClip clip, Vector3? position, float volume, float pitch)
        {
            var s = pool[next];
            next = (next + 1) % pool.Count;
            s.Stop();
            s.clip = clip;
            s.volume = volume * SfxVolume;
            s.pitch = pitch;
            if (position.HasValue)
            {
                s.spatialBlend = 1f;
                s.transform.position = position.Value;
            }
            else s.spatialBlend = 0f;
            s.Play();
        }

        void Update()
        {
            if (ambience != null) ambience.volume = 0.35f * AmbientVolume;
        }

        AudioClip Get(string id)
        {
            if (clips.TryGetValue(id, out var c)) return c;
            c = Resources.Load<AudioClip>("Audio/" + id);
            if (c == null) c = Synth(id);
            clips[id] = c;
            return c;
        }

        // ---------------- Yer tutucu ses üretimi ----------------

        static AudioClip Synth(string id)
        {
            var rng = new System.Random(id.GetHashCode());
            float Noise() => (float)rng.NextDouble() * 2f - 1f;
            float[] d;

            switch (id)
            {
                case "chop": // balta: boğuk tok vuruş + kısa tahta çıtırtısı
                {
                    d = Buf(0.22f); float lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        lp += (Noise() - lp) * 0.18f;
                        float body = Mathf.Sin(2f * Mathf.PI * (150f - 70f * t) * t) * Mathf.Exp(-t * 26f);
                        d[i] = lp * Mathf.Exp(-t * 38f) * 1.1f + body * 0.9f;
                    }
                    break;
                }
                case "stone": // taş: sert tık + metalik çınlama
                {
                    d = Buf(0.18f); float lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float n = Noise(); lp += (n - lp) * 0.3f;
                        d[i] = (n - lp) * Mathf.Exp(-t * 60f) * 0.7f
                             + Mathf.Sin(2f * Mathf.PI * 920f * t) * Mathf.Exp(-t * 28f) * 0.35f
                             + Mathf.Sin(2f * Mathf.PI * 1390f * t) * Mathf.Exp(-t * 40f) * 0.2f;
                    }
                    break;
                }
                case "step":    // ayak sesi: toprak + kuru yaprak
                case "stepRun": // koşu adımı: daha sert, daha çıtırtılı
                {
                    bool run = id == "stepRun";
                    float len = run ? 0.16f : 0.13f;
                    d = Buf(len); float lp = 0f, lp2 = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float n = Noise();
                        lp += (n - lp) * 0.08f;          // boğuk toprak tümbürtüsü
                        lp2 += (n - lp2) * 0.5f;         // yaprak çıtırtısı (yüksek frekans)
                        float thud = lp * Mathf.Exp(-t * (run ? 30f : 38f)) * (run ? 2.4f : 2f);
                        float crunch = (n - lp2) * Mathf.Exp(-t * 22f) * (run ? 0.5f : 0.3f)
                                     * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 47f * t + (float)rng.NextDouble()));
                        float body = Mathf.Sin(2f * Mathf.PI * 70f * t) * Mathf.Exp(-t * 45f) * 0.4f;
                        d[i] = thud + crunch + body;
                    }
                    break;
                }
                case "breath": // koşarken soluma
                {
                    d = Buf(0.55f); float lp = 0f, lp2 = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float n = Noise(); lp += (n - lp) * 0.25f; lp2 += (lp - lp2) * 0.3f;
                        float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.22f)) * (t < 0.22f ? 1f : 0f) * 0.9f
                                  + Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - 0.27f) / 0.28f)) * (t > 0.27f ? 1f : 0f) * 0.6f;
                        d[i] = (lp - lp2) * env * 0.9f;
                    }
                    break;
                }
                case "grind": // heykel: taşın taşa sürtünmesi, boğuk gıcırtı
                {
                    d = Buf(0.45f); float lp = 0f, lp2 = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float n = Noise();
                        lp += (n - lp) * 0.05f;          // derin gürültü
                        lp2 += (n - lp2) * 0.35f;
                        float grit = (n - lp2) * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 31f * t + Mathf.Sin(2f * Mathf.PI * 7f * t) * 3f));
                        float env = Mathf.SmoothStep(0f, 1f, t / 0.06f) * Mathf.SmoothStep(0f, 1f, (0.45f - t) / 0.12f);
                        float hum = Mathf.Sin(2f * Mathf.PI * (52f + 6f * Mathf.Sin(2f * Mathf.PI * 3f * t)) * t);
                        d[i] = (lp * 2.6f + grit * 0.35f + hum * 0.25f) * env;
                    }
                    break;
                }
                case "moan": // gulyabani: uzun, boğuk, ünlü sesi andıran inilti
                {
                    d = Buf(2.6f);
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float f0 = 92f + 18f * Mathf.Sin(2f * Mathf.PI * 0.35f * t) - 14f * t;
                        float ph = 2f * Mathf.PI * f0 * t;
                        float src = Mathf.Sin(ph) + 0.5f * Mathf.Sin(2f * ph + 0.3f) + 0.3f * Mathf.Sin(3f * ph) + 0.2f * Mathf.Sin(5f * ph);
                        float env = Mathf.SmoothStep(0f, 1f, t / 0.5f) * Mathf.SmoothStep(0f, 1f, (2.6f - t) / 0.9f);
                        float trem = 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 5.5f * t);
                        d[i] = src * env * trem * 0.35f + Noise() * 0.03f * env;
                    }
                    break;
                }
                case "whisper": // fısıltı: kısık, hecelere bölünmüş gürültü
                {
                    d = Buf(1.4f); float lp = 0f, lp2 = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float n = Noise(); lp += (n - lp) * 0.6f; lp2 += (lp - lp2) * 0.15f;
                        float band = lp - lp2;                       // tıslamalı orta-tiz
                        float syll = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 4.2f * t + Mathf.Sin(t * 7f)));
                        float env = Mathf.SmoothStep(0f, 1f, t / 0.15f) * Mathf.SmoothStep(0f, 1f, (1.4f - t) / 0.4f);
                        d[i] = band * syll * env * 0.9f;
                    }
                    break;
                }
                case "rustle": // çalı hışırtısı
                {
                    d = Buf(0.32f); float lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float n = Noise(); lp += (n - lp) * 0.45f;
                        float env = Mathf.Sin(Mathf.PI * t / 0.32f);
                        float flutter = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 23f * t + (float)rng.NextDouble() * 0.3f);
                        d[i] = (n - lp) * env * flutter * 0.6f;
                    }
                    break;
                }
                case "pickup": // toplama blip'i
                {
                    d = Buf(0.11f);
                    float ph = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float f = Mathf.Lerp(880f, 1320f, Mathf.Clamp01(t / 0.09f));
                        ph += 2f * Mathf.PI * f / Rate;
                        d[i] = Mathf.Sin(ph) * Mathf.Exp(-t * 22f) * 0.35f;
                    }
                    break;
                }
                case "creak": // ağaç gıcırtısı
                {
                    d = Buf(1.0f); float ph = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float f = 95f - 40f * t + Mathf.Sin(2f * Mathf.PI * 7f * t) * 8f;
                        ph += 2f * Mathf.PI * f / Rate;
                        float saw = (ph / (2f * Mathf.PI)) % 1f * 2f - 1f;
                        float env = Mathf.SmoothStep(0f, 1f, t / 0.15f) * (1f - t);
                        d[i] = (saw * 0.35f + Noise() * 0.08f) * env * 0.6f;
                    }
                    break;
                }
                case "thud": // devrilen ağacın yere çarpması
                {
                    d = Buf(0.7f); float lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        lp += (Noise() - lp) * 0.05f;
                        d[i] = Mathf.Sin(2f * Mathf.PI * (60f - 20f * t) * t) * Mathf.Exp(-t * 7f) * 0.9f
                             + lp * Mathf.Exp(-t * 9f) * 2.2f;
                    }
                    break;
                }
                case "build": // çekiç vuruşu
                {
                    d = Buf(0.16f); float lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        lp += (Noise() - lp) * 0.25f;
                        d[i] = Mathf.Sin(2f * Mathf.PI * 310f * t) * Mathf.Exp(-t * 35f) * 0.6f + lp * Mathf.Exp(-t * 50f);
                    }
                    break;
                }
                case "click":
                {
                    d = Buf(0.025f); float lp = 0f;
                    for (int i = 0; i < d.Length; i++) { lp += (Noise() - lp) * 0.5f; d[i] = lp * 0.4f; }
                    break;
                }
                case "sting": // gün başlangıcı: yükselen üç nota
                {
                    d = Buf(0.75f);
                    float[] notes = { 392f, 523f, 659f };
                    for (int n = 0; n < 3; n++)
                    {
                        int start = (int)(n * 0.14f * Rate);
                        for (int i = start; i < d.Length; i++)
                        {
                            float t = (i - start) / (float)Rate;
                            float w = Mathf.Sin(2f * Mathf.PI * notes[n] * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[n] * t);
                            d[i] += w * Mathf.Exp(-t * 4.5f) * 0.22f;
                        }
                    }
                    break;
                }
                case "snap": // ayı kapanı: metalik şak + çınlama
                {
                    d = Buf(0.6f); float lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float n = Noise(); lp += (n - lp) * 0.35f;
                        d[i] = (n - lp) * Mathf.Exp(-t * 80f) * 1.2f
                             + Mathf.Sin(2f * Mathf.PI * 1250f * t) * Mathf.Exp(-t * 9f) * 0.25f
                             + Mathf.Sin(2f * Mathf.PI * 1870f * t) * Mathf.Exp(-t * 13f) * 0.18f
                             + Mathf.Sin(2f * Mathf.PI * 95f * t) * Mathf.Exp(-t * 20f) * 0.6f;
                    }
                    break;
                }
                case "scream": // acı çığlığı (yer tutucu): titreyen, düşen ses
                {
                    d = Buf(0.9f); float ph = 0f, lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float f = 620f - 260f * t + Mathf.Sin(2f * Mathf.PI * 9f * t) * 35f;
                        ph += 2f * Mathf.PI * f / Rate;
                        float v = Mathf.Sin(ph) + 0.5f * Mathf.Sin(2f * ph) + 0.25f * Mathf.Sin(3f * ph);
                        lp += (Noise() - lp) * 0.4f;
                        float env = Mathf.SmoothStep(0f, 1f, t / 0.06f) * Mathf.Pow(1f - t / 0.9f, 1.5f);
                        d[i] = (v * 0.28f + lp * 0.12f) * env;
                    }
                    break;
                }
                case "growl": // canavar hırıltısı: alçak, pürüzlü
                {
                    d = Buf(1.1f); float ph = 0f, lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float f = 70f + Mathf.Sin(2f * Mathf.PI * 3f * t) * 12f;
                        ph += 2f * Mathf.PI * f / Rate;
                        float saw = (ph / (2f * Mathf.PI)) % 1f * 2f - 1f;
                        lp += (Noise() - lp) * 0.12f;
                        float rasp = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 31f * t);
                        float env = Mathf.SmoothStep(0f, 1f, t / 0.2f) * (1f - t / 1.1f);
                        d[i] = (saw * 0.3f * rasp + lp * 0.9f) * env;
                    }
                    break;
                }
                case "shriek": // dinleyenin atılma çığlığı: tiz, kesik
                {
                    d = Buf(0.5f); float ph = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float f = 1400f + 900f * t + Mathf.Sin(2f * Mathf.PI * 40f * t) * 120f;
                        ph += 2f * Mathf.PI * f / Rate;
                        float env = Mathf.SmoothStep(0f, 1f, t / 0.03f) * (1f - t / 0.5f);
                        d[i] = (Mathf.Sin(ph) * 0.2f + Noise() * 0.12f) * env;
                    }
                    break;
                }
                case "fail": // inen iki nota
                {
                    d = Buf(0.8f);
                    float[] notes = { 330f, 247f };
                    for (int n = 0; n < 2; n++)
                    {
                        int start = (int)(n * 0.22f * Rate);
                        for (int i = start; i < d.Length; i++)
                        {
                            float t = (i - start) / (float)Rate;
                            d[i] += Mathf.Sin(2f * Mathf.PI * notes[n] * t) * Mathf.Exp(-t * 3.5f) * 0.25f;
                        }
                    }
                    break;
                }
                case "ambience_forest": // rüzgâr uğultusu + ara sıra kuş cıvıltısı
                {
                    d = Buf(10f); float brown = 0f, lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        brown = Mathf.Clamp(brown + Noise() * 0.02f, -1f, 1f);
                        lp += (brown - lp) * 0.02f;
                        float gust = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * t / 10f);
                        d[i] = lp * gust * 0.5f;
                    }
                    for (int b = 0; b < 6; b++)
                    {
                        float at = 0.5f + (float)rng.NextDouble() * 8.8f;
                        float f0 = 2400f + (float)rng.NextDouble() * 1400f;
                        for (int c = 0; c < 3; c++)
                        {
                            int s = (int)((at + c * 0.11f) * Rate);
                            float ph = 0f;
                            for (int i = 0; i < (int)(0.07f * Rate) && s + i < d.Length; i++)
                            {
                                float t = i / (float)Rate;
                                ph += 2f * Mathf.PI * (f0 + 900f * t / 0.07f) / Rate;
                                d[s + i] += Mathf.Sin(ph) * Mathf.Sin(Mathf.PI * t / 0.07f) * 0.08f;
                            }
                        }
                    }
                    d = LoopFade(d, 0.5f);
                    return Clip(id, d);
                }
                case "fire_loop": // ateş: düşük uğultu + rastgele çıtırtılar
                {
                    d = Buf(4f); float brown = 0f, lp = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        brown = Mathf.Clamp(brown + Noise() * 0.03f, -1f, 1f);
                        lp += (brown - lp) * 0.05f;
                        d[i] = lp * 0.35f;
                    }
                    for (int k = 0; k < 70; k++)
                    {
                        int s = rng.Next(d.Length - 2000);
                        float amp = 0.15f + (float)rng.NextDouble() * 0.35f;
                        for (int i = 0; i < 400; i++) d[s + i] += Noise() * amp * Mathf.Exp(-i / 60f);
                    }
                    d = LoopFade(d, 0.2f);
                    return Clip(id, d);
                }
                default:
                    return null;
            }

            Fade(d);
            return Clip(id, d);
        }

        static float[] Buf(float seconds) => new float[Mathf.CeilToInt(seconds * Rate)];

        static void Fade(float[] d)
        {
            int n = Mathf.Min(d.Length / 2, (int)(0.005f * Rate));
            for (int i = 0; i < n; i++)
            {
                float k = i / (float)n;
                d[i] *= k;
                d[d.Length - 1 - i] *= k;
            }
        }

        static float[] LoopFade(float[] d, float seconds)
        {
            // Sonu başa yumuşakça karıştır, döngü dikişi duyulmasın
            int n = Mathf.Min(d.Length / 3, (int)(seconds * Rate));
            for (int i = 0; i < n; i++)
            {
                float k = i / (float)n;
                d[i] = d[i] * k + d[d.Length - n + i] * (1f - k);
            }
            System.Array.Resize(ref d, d.Length - n);
            return d;
        }

        static AudioClip Clip(string id, float[] d)
        {
            float peak = 0.0001f;
            foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
            if (peak > 0.95f) for (int i = 0; i < d.Length; i++) d[i] *= 0.95f / peak;
            var c = AudioClip.Create(id, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
