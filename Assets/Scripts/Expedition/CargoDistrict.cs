namespace Dandelion.Expedition
{
    public enum CargoDistrict { Trial, Receiving, LiveHolding, Equipment }

    public static class CargoDistricts
    {
        public const int Count = 3;
        public const int Floors = 2;

        public static string Name(CargoDistrict district) => district switch
        {
            CargoDistrict.Receiving => "General receiving",
            CargoDistrict.LiveHolding => "Live holding",
            CargoDistrict.Equipment => "Faulty equipment",
            _ => "Receiving trial"
        };

        public static CargoKind Specialty(CargoDistrict district) => district switch
        {
            CargoDistrict.Receiving => CargoKind.Strap,
            CargoDistrict.LiveHolding => CargoKind.HeatCloth,
            CargoDistrict.Equipment => CargoKind.Spring,
            _ => CargoKind.Cloth
        };

        public static string Attendant(CargoDistrict district) => district switch
        {
            CargoDistrict.Receiving => "Receiving clerk",
            CargoDistrict.LiveHolding => "Animal handler",
            CargoDistrict.Equipment => "Maintenance technician",
            _ => "Supply attendant"
        };
    }
}
