namespace Dandelion.Expedition
{
    public enum CargoDistrict { Trial, Receiving, LiveHolding, Equipment, AfterHours, ColdChain, AnomalyArchive }

    public static class CargoDistricts
    {
        public const int Count = 6;
        public const int Floors = 2;
        private static readonly CargoDistrict[] Mainline =
            { CargoDistrict.LiveHolding, CargoDistrict.Equipment, CargoDistrict.ColdChain, CargoDistrict.AnomalyArchive };

        public static CargoDistrict NextMainline(CargoDistrict current) =>
            Mainline[(System.Array.IndexOf(Mainline, current) + 1) % Mainline.Length];

        public static CargoDistrict? AdjacentMainline(CargoDistrict current, int step)
        {
            int target = System.Array.IndexOf(Mainline, current) + step;
            return target >= 0 && target < Mainline.Length ? Mainline[target] : null;
        }

        public static bool IsMainline(CargoDistrict district) => System.Array.IndexOf(Mainline, district) >= 0;

        public static string Name(CargoDistrict district) => GameText.Ui(district switch
        {
            CargoDistrict.Receiving => "General receiving",
            CargoDistrict.LiveHolding => "Live holding",
            CargoDistrict.Equipment => "Faulty equipment",
            CargoDistrict.AfterHours => "After-hours inspection",
            CargoDistrict.ColdChain => "冷鏈退貨倉",
            CargoDistrict.AnomalyArchive => "異常退貨封存庫",
            _ => "Receiving trial"
        });

        public static CargoKind Specialty(CargoDistrict district) => district switch
        {
            CargoDistrict.Receiving => CargoKind.Strap,
            CargoDistrict.LiveHolding => CargoKind.HeatCloth,
            CargoDistrict.Equipment => CargoKind.Spring,
            CargoDistrict.AfterHours => CargoKind.Specimen,
            CargoDistrict.ColdChain => CargoKind.InsulatingFilling,
            CargoDistrict.AnomalyArchive => CargoKind.AnomalySeal,
            _ => CargoKind.Cloth
        };

        public static string Attendant(CargoDistrict district) => district switch
        {
            CargoDistrict.Receiving => "Receiving clerk",
            CargoDistrict.LiveHolding => "Animal handler",
            CargoDistrict.Equipment => "Maintenance technician",
            CargoDistrict.AfterHours => "Night inspector",
            CargoDistrict.ColdChain or CargoDistrict.AnomalyArchive => "Supply attendant",
            _ => "Supply attendant"
        };
    }
}
