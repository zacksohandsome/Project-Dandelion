namespace Dandelion.Expedition
{
    public enum ResearchFormula { GlideTonic, RecoverySalts, RushTonic }

    public static class ResearchSamples
    {
        public static ResearchFormula Select(int seed) => (ResearchFormula)(unchecked((uint)seed) % 3);

        public static string Name(ResearchFormula formula) => formula switch
        {
            ResearchFormula.RecoverySalts => "Recovery salts",
            ResearchFormula.RushTonic => "Rush tonic",
            _ => "Glide tonic"
        };

        public static (int recovery, int slides) Effects(ResearchFormula formula) => formula switch
        {
            ResearchFormula.RecoverySalts => (2, 0),
            ResearchFormula.RushTonic => (5, 4),
            _ => (3, 2)
        };

        public static string Describe(ResearchFormula formula)
        {
            var (recovery, slides) = Effects(formula);
            string sideEffect = slides == 0 ? "no side effect" : $"slides on the next {slides} moves";
            return $"{Name(formula)} · +{recovery} HP · {sideEffect}";
        }
    }
}
