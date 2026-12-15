namespace ForestSurvival
{
    public enum RuleType { Cevre, Biyolojik, Varlik, Kaynak, Sosyal, Meta, Psikolojik }

    public enum QuestType { BuildStructures, DrinkWaterPerPlayer, GatherFood, GatherTotal, RepairTruck }

    public enum QuestDeadline { NightStart, DayEnd }

    public enum ResourceType { Wood, Stone, Food, Water }

    public enum StructureType { Roof, Torch, WaterPurifier }

    public enum DayPhase : byte { Lobby, Day, Night, Result, Victory }

    public enum PlayerState : byte { Alive, Downed, Dead }

    /// <summary>Oyuncuyu tutan şey: kapan, canavarın sırtı ya da koza.</summary>
    public enum Restraint : byte { None, Trapped, Carried, Cocooned, Hanging, InPit }

    public enum TrapKind : byte { Bear, Snare, Pit }

    /// <summary>Gecenin musallat yaratığı (Anadolu folkloru). Her gece biri; oyuncular ipuçlarından hangisi olduğunu çözer.</summary>
    public enum Haunt : byte { Gulyabani, Tepegoz, Albasti, Karakoncolos }

    /// <summary>İpucu türleri: her yaratık ikisini verir; tek ipucu çoğu zaman iki yaratığa uyar.</summary>
    public enum Clue : byte { Inilti, AgirAdim, KizilParilti, Fisilti, SogukNefes }

    public static class HauntInfo
    {
        public const byte NoGuess = 255;
        public static readonly Haunt[] AllHaunts = { Haunt.Gulyabani, Haunt.Tepegoz, Haunt.Albasti, Haunt.Karakoncolos };
        public static readonly Clue[] AllClues = { Clue.Inilti, Clue.AgirAdim, Clue.KizilParilti, Clue.Fisilti, Clue.SogukNefes };

        public static string Name(Haunt h) => h switch
        {
            Haunt.Gulyabani => "Gulyabani",
            Haunt.Tepegoz => "Tepegöz",
            Haunt.Albasti => "Albastı",
            _ => "Karakoncolos"
        };

        public static Clue[] Clues(Haunt h) => h switch
        {
            Haunt.Gulyabani => new[] { Clue.Inilti, Clue.AgirAdim },
            Haunt.Tepegoz => new[] { Clue.AgirAdim, Clue.KizilParilti },
            Haunt.Albasti => new[] { Clue.KizilParilti, Clue.Fisilti },
            _ => new[] { Clue.Fisilti, Clue.SogukNefes }
        };

        public static bool Has(Haunt h, Clue c) => System.Array.IndexOf(Clues(h), c) >= 0;

        public static string ClueName(Clue c) => c switch
        {
            Clue.Inilti => "Uzaktan inilti",
            Clue.AgirAdim => "Ağır adımlar, yer sarsılıyor",
            Clue.KizilParilti => "Sisin içinde kızıl parıltı",
            Clue.Fisilti => "Kulağına fısıltı",
            _ => "Nefesin buz kesiyor"
        };

        public static string Lore(Haunt h) => h switch
        {
            Haunt.Gulyabani => "Mezarlıklarda dolaşan, kıllı, uzun kollu dev. Gözleri zayıf ama kulakları keskin.",
            Haunt.Tepegoz => "Tek gözlü dev. Gördüğünü yakalayıp inine taşır. Basat onu gözünden vurarak yendi.",
            Haunt.Albasti => "Kızıl saçlı, görünmez kadın. Yalnız kalanın göğsüne çöküp onu ezer. Demirden korkar.",
            _ => "Zemheri gecelerinin kıllı cini. Sevdiklerinin kılığına girip adınla çağırır. Işığa dayanamaz."
        };

        public static string Rule(Haunt h) => h switch
        {
            Haunt.Gulyabani => "Sessiz ol: koşma, bağırma. Duyarsa gelir.",
            Haunt.Tepegoz => "Görünme. Yakalanırsan arkadaşın fenerini GÖZÜNE tutsun: kör olur, bırakır.",
            Haunt.Albasti => "Asla yalnız kalma. Demir çivi taşıyan ona dokundurmaz.",
            _ => "Çağrıya gitme! Aynı arkadaştan iki tane varsa biri sahte. Fenerle tut, kaçar."
        };
    }


    public static class Names
    {
        public static string Of(ResourceType t) => t switch
        {
            ResourceType.Wood => "Odun",
            ResourceType.Stone => "Taş",
            ResourceType.Food => "Yiyecek",
            ResourceType.Water => "Su",
            _ => t.ToString()
        };

        public static string Of(StructureType t) => t switch
        {
            StructureType.Roof => "Çatı",
            StructureType.Torch => "Meşale",
            StructureType.WaterPurifier => "Su Arıtıcı",
            _ => t.ToString()
        };

        public static string Of(RuleType t) => t switch
        {
            RuleType.Cevre => "Çevre",
            RuleType.Biyolojik => "Biyolojik",
            RuleType.Varlik => "Varlık",
            RuleType.Kaynak => "Kaynak",
            RuleType.Sosyal => "Sosyal",
            RuleType.Meta => "Meta",
            RuleType.Psikolojik => "Psikolojik",
            _ => t.ToString()
        };
    }
}
