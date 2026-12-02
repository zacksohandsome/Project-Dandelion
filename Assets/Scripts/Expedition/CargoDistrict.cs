namespace Dandelion.Expedition
{
    public enum CargoDistrict { Trial, Receiving, LiveHolding, Equipment, AfterHours }

    public static class CargoDistricts
    {
        public const int Count = 4;
        public const int Floors = 2;

        public static string Name(CargoDistrict district) => GameText.Ui(district switch
        {
            CargoDistrict.Receiving => "General receiving",
            CargoDistrict.LiveHolding => "Live holding",
            CargoDistrict.Equipment => "Faulty equipment",
            CargoDistrict.AfterHours => "After-hours inspection",
            _ => "Receiving trial"
        });

        public static CargoKind Specialty(CargoDistrict district) => district switch
        {
            CargoDistrict.Receiving => CargoKind.Strap,
            CargoDistrict.LiveHolding => CargoKind.HeatCloth,
            CargoDistrict.Equipment => CargoKind.Spring,
            CargoDistrict.AfterHours => CargoKind.Specimen,
            _ => CargoKind.Cloth
        };

        public static string Attendant(CargoDistrict district) => district switch
        {
            CargoDistrict.Receiving => "Receiving clerk",
            CargoDistrict.LiveHolding => "Animal handler",
            CargoDistrict.Equipment => "Maintenance technician",
            CargoDistrict.AfterHours => "Night inspector",
            _ => "Supply attendant"
        };
    }
}
