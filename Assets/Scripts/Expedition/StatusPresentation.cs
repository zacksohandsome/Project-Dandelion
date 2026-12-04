namespace Dandelion.Expedition
{
    internal enum StatusIcon
    {
        Poison, Confusion, Paralysis, AttackUp, AttackDown, EvasionUp, EvasionDown, Regeneration,
        Slide, TemporaryHealth, DirectDamageUp, DirectDamageDown, TerrainResistance, Echo,
        NextAttack, ChainIncrease, PotionCleanse, BadgeReady
    }

    internal readonly struct StatusPresentation
    {
        internal readonly StatusIcon Icon;
        internal readonly string Name;
        internal readonly string Detail;
        internal readonly int Turns;
        internal readonly int Uses;
        internal readonly bool Negative;
        internal string Counter => Uses > 0 ? $"×{Uses}" : Turns > 0 ? Turns.ToString() : "";
        internal string Remaining => string.Join(" · ", new[]
        {
            Turns > 0 ? GameText.Get("status.turnsLeft", "{0} turns remaining", Turns) : "",
            Uses > 0 ? GameText.Get("status.usesLeft", "{0} uses remaining", Uses) : ""
        }).Trim(' ', '·');

        internal StatusPresentation(StatusIcon icon, string name, string detail, int turns = 0, int uses = 0, bool negative = false)
        {
            Icon = icon;
            Name = name;
            Detail = detail;
            Turns = turns;
            Uses = uses;
            Negative = negative;
        }
    }
}
