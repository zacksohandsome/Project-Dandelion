namespace Dandelion.Expedition
{
    public enum ResearchFormula { GlideTonic, RecoverySalts, RushTonic }

    public static class ResearchSamples
    {
        public static ResearchFormula Select(int seed) => (ResearchFormula)(unchecked((uint)seed) % 3);

        public static string Name(ResearchFormula formula) => GameText.Get($"formula.{formula}.name", formula switch
        {
            ResearchFormula.RecoverySalts => "Recovery salts",
            ResearchFormula.RushTonic => "Rush tonic",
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
