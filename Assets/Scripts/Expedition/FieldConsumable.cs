using System;

namespace Dandelion.Expedition
{
    public static class FieldConsumable
    {
        private static readonly CargoKind[] Kinds =
        {
            CargoKind.LifelineTea, CargoKind.LikeNewSpray, CargoKind.ScreamingRabbitHerb, CargoKind.ComplaintTape,
            CargoKind.ExitLamp, CargoKind.OversizeWeight, CargoKind.BloatedHerring, CargoKind.SofteningPowder, CargoKind.StaticFoamBall
        };

        public static CargoKind? Cargo(ExpeditionAction action)
        {
            int index = (int)action - (int)ExpeditionAction.UseLifelineTea;
            return index >= 0 && index < Kinds.Length ? Kinds[index] : null;
        }

        public static ExpeditionAction? Action(CargoKind kind)
        {
            int index = Array.IndexOf(Kinds, kind);
            return index < 0 ? null : ExpeditionAction.UseLifelineTea + index;
        }

        public static bool IsAimed(ExpeditionAction action) => action is ExpeditionAction.PlaceTrap or ExpeditionAction.UsePowder ||
            (Cargo(action) is CargoKind kind && ItemCatalog.Current.ThrowRange(kind) > 0);

        public static bool FitsSupplyPocket(CargoKind kind) =>
            kind is CargoKind.DullingPowder or CargoKind.RecoveryPotion or CargoKind.CounterfeitRecoveryPotion || Action(kind).HasValue;
    }
}
