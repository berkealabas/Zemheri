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

    public enum PlayerRole : byte { Doktor, Muhendis, Avci, Kasif }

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

        public static string Of(PlayerRole r) => r switch
        {
            PlayerRole.Doktor => "Doktor",
            PlayerRole.Muhendis => "Mühendis",
            PlayerRole.Avci => "Avcı",
            PlayerRole.Kasif => "Kaşif",
            _ => r.ToString()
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
