using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Oyuncunun kalıcı ayarları ve ilerlemesi (PlayerPrefs).</summary>
    public static class GameSettings
    {
        public static float Volume = 0.9f;
        public static float Sensitivity = 1f;
        public static bool Fullscreen = true;
        public static int Quality = 2;          // 0 düşük · 1 orta · 2 yüksek
        public static string PlayerName = "";
        public static int Difficulty = 1;       // 0 Kolay · 1 Normal · 2 Zor · 3 Kâbus
        public static int UnlockedNight = 1;    // kurulan oyunlarda başlanabilecek en ileri gece (1..5)
        public static int BestNightCleared;     // tamamlanan en ileri gece

        public static readonly string[] DifficultyNames = { "KOLAY", "NORMAL", "ZOR", "KÂBUS" };
        public static readonly string[] QualityNames = { "DÜŞÜK", "ORTA", "YÜKSEK" };
        static bool loaded;

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            Volume = PlayerPrefs.GetFloat("vol", 0.9f);
            Sensitivity = PlayerPrefs.GetFloat("sens", 1f);
            Fullscreen = PlayerPrefs.GetInt("full", 1) == 1;
            Quality = PlayerPrefs.GetInt("quality", 2);
            PlayerName = PlayerPrefs.GetString("name", "");
            Difficulty = PlayerPrefs.GetInt("diff", 1);
            UnlockedNight = Mathf.Clamp(PlayerPrefs.GetInt("unlocked", 1), 1, 5);
            BestNightCleared = PlayerPrefs.GetInt("best", 0);
            if (string.IsNullOrWhiteSpace(PlayerName)) PlayerName = "Avcı" + Random.Range(10, 99);
            Apply();
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("vol", Volume);
            PlayerPrefs.SetFloat("sens", Sensitivity);
            PlayerPrefs.SetInt("full", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("quality", Quality);
            PlayerPrefs.SetString("name", PlayerName);
            PlayerPrefs.SetInt("diff", Difficulty);
            PlayerPrefs.SetInt("unlocked", UnlockedNight);
            PlayerPrefs.SetInt("best", BestNightCleared);
            PlayerPrefs.Save();
        }

        public static void Apply()
        {
            AudioListener.volume = Volume;
            if (!Application.isEditor && Screen.fullScreen != Fullscreen) Screen.fullScreen = Fullscreen;
            int levels = QualitySettings.names.Length;
            if (levels > 0)
            {
                int q = Quality == 0 ? 0 : Quality == 1 ? levels / 2 : levels - 1;
                if (QualitySettings.GetQualityLevel() != q) QualitySettings.SetQualityLevel(q, true);
            }
        }

        /// <summary>Host bir geceyi bitirdi: sonraki gece açılır.</summary>
        public static void NightCleared(int nightNumber)
        {
            BestNightCleared = Mathf.Max(BestNightCleared, nightNumber);
            UnlockedNight = Mathf.Clamp(Mathf.Max(UnlockedNight, nightNumber + 1), 1, 5);
            Save();
        }

        public static string CleanName(string n)
        {
            n = (n ?? "").Trim();
            if (n.Length > 16) n = n.Substring(0, 16);
            return string.IsNullOrEmpty(n) ? "Avcı" : n;
        }
    }

    /// <summary>5 gecelik hikâye: her gece bir başlık ve kısa bir giriş.</summary>
    public static class Story
    {
        public const int Nights = 5;
        public static readonly string[] Titles = { "Issız Köy", "Kayıp Çoban", "Değirmen Yolu", "Zemheri", "Son Gece" };
        public static readonly string[] Intros =
        {
            "Kamyon köy yolunda bozuldu. Köyde tek bir ışık yanmıyor; sadece sis ve ormanın sesi.",
            "Dün geceden sağ çıktınız ama yol bir sonraki köyde yine kesildi. Avcının günlüğünde bir not: \"Sesleri taklit ediyorlar.\"",
            "Değirmenin çarkı kendi kendine dönüyor. Biri ormanın içinden adınızı çağırıyor.",
            "Kışın en uzun gecesi. Yaşlılar zemheride kapıların açılmaması gerektiğini söylerdi. Yaratıklar artık daha cesur.",
            "Kasabanın ışıkları tepenin ardında. Kamyonu son kez çalıştırın ve bu ormandan sonsuza dek çıkın."
        };
        public static readonly string[] Endings =
        {
            "Kamyon homurdanarak sisin içinden çıktı. Ama yol daha bitmedi...",
            "Bir köy daha geride kaldı. Günlükte yeni bir sayfa açıldı.",
            "Değirmenin çarkı arkanızda durdu. Çağıran ses sustu.",
            "Zemheri bitti. Ufukta ilk ışık göründü.",
            "Kasabanın ışıklarına ulaştınız. Arkanızda, ormanın kenarında, bir şey sizi izlemeye devam etti."
        };
    }
}
