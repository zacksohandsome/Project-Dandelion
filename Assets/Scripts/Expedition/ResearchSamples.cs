namespace Dandelion.Expedition
{
    public enum ResearchFormula
    {
        GlideTonic, RecoverySalts, RushTonic, BorrowedHeart, MutualHarmJelly, RebootTablet, SourShellCandy, FloorIsLavaCovers, EchoCandy
    }

    public static class ResearchSamples
    {
        public static ResearchFormula Select(int seed) => (ResearchFormula)(unchecked((uint)seed) % 3);

        public static ResearchFormula Select(int seed, CargoDistrict district)
        {
            uint roll = unchecked((uint)seed);
            if (roll % 4 == 0)
            {
                if (district is CargoDistrict.Equipment or CargoDistrict.ColdChain)
                    return ResearchFormula.FloorIsLavaCovers;
                if (district == CargoDistrict.AnomalyArchive)
                    return ResearchFormula.EchoCandy;
            }
            return (ResearchFormula)(roll % 7);
        }

        public static string Name(ResearchFormula formula) => GameText.Get($"formula.{formula}.name", formula switch
        {
            ResearchFormula.RecoverySalts => "Recovery salts",
            ResearchFormula.RushTonic => "Rush tonic",
            ResearchFormula.BorrowedHeart => "借心分期飲",
            ResearchFormula.MutualHarmJelly => "互相傷害果凍",
            ResearchFormula.RebootTablet => "關掉再開錠",
            ResearchFormula.SourShellCandy => "酸到縮殼糖",
            ResearchFormula.FloorIsLavaCovers => "地板是岩漿鞋套",
            ResearchFormula.EchoCandy => "回聲定位糖",
            _ => "Glide tonic"
        });

        public static string Describe(ResearchFormula formula)
        {
            string effects = ItemEffectText.Describe(ItemCatalog.Current.Effects(formula));
            return effects.Length == 0 ? Name(formula) : $"{Name(formula)} · {effects}";
        }

        public static string RecoveryNotice => GameText.Get("formula.recoveryNotice",
            "For this expedition only. Unused samples are reclaimed when you leave.");

        public static string Description(ResearchFormula formula) => GameText.Get($"formula.{formula}.description", "");
    }
}
