using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Bir günün kuralı, görevi ve oyun içi etkileri.</summary>
    [CreateAssetMenu(menuName = "Forest Survival/Day Rule", fileName = "Day00")]
    public class DayRule : ScriptableObject
    {
        [Header("Kimlik")]
        public int dayNumber = 1;
        public string title = "Yeni Gün";
        public RuleType type = RuleType.Cevre;
        [TextArea(2, 4)] public string description;

        [Header("Görev")]
        [TextArea(1, 3)] public string questText;
        public QuestType questType = QuestType.BuildStructures;
        public StructureType questStructure = StructureType.Roof;
        public int questTarget = 3;
        public QuestDeadline deadline = QuestDeadline.DayEnd;

        [Header("Asit yağmuru")]
        public bool nightAcidRain;
        public float acidDamagePerSecond = 5f;

        [Header("Susuzluk")]
        public float thirstMultiplier = 1f;
        public bool waterSourcesDry;

        [Header("Ses")]
        [Tooltip("0 = kapalı. Oyuncunun gürültüsü bu değeri geçerse yaratık gelir.")]
        public float noiseThreshold;

        [Header("Kaynak")]
        public float gatherMultiplier = 1f;

        [Header("Kaçış turu (QuestType.RepairTruck)")]
        [Tooltip("0 = GameManager'ın varsayılanı")] public float dayDurationOverride = 0f;
        [Tooltip("0 = GameManager'ın varsayılanı")] public float nightDurationOverride = 0f;
        public int trapCount = 18;
        public int listenerCount = 2;
        public int carrierCount = 1;
        [Tooltip("Bakılmadığında yürüyen taş heykel")] public int statueCount = 1;

        [Header("Çılgınlık")]
        [Tooltip("1 = normal. 0.35 = ay yüzeyi gibi: uzun zıplamalar, uçuşan kütükler.")]
        public float gravityMultiplier = 1f;

        [Header("Karanlık")]
        public bool darknessHurts;
        public float darknessDamagePerSecond = 5f;
        public float darknessGrace = 3f;
    }
}
