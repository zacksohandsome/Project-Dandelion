namespace Dandelion.Expedition
{
    public enum CargoDistrict { Trial = 0, LiveHolding = 2, Equipment = 3, ColdChain = 5, AnomalyArchive = 6 }

    public static class CargoDistricts
    {
        public const int Floors = 2;
        public const int ClearMask = (1 << (int)CargoDistrict.LiveHolding) | (1 << (int)CargoDistrict.Equipment) |
            (1 << (int)CargoDistrict.ColdChain) | (1 << (int)CargoDistrict.AnomalyArchive);
        private static readonly CargoDistrict[] Mainline =
            { CargoDistrict.LiveHolding, CargoDistrict.Equipment, CargoDistrict.ColdChain, CargoDistrict.AnomalyArchive };

        // 出勤插畫與固定樓層依主線順序排列，區域識別碼則用於 Unity 資產及出勤紀錄。
        public static int MainlineIndex(CargoDistrict district) => System.Array.IndexOf(Mainline, district);

        public static CargoDistrict NextMainline(CargoDistrict current) =>
            Mainline[(MainlineIndex(current) + 1) % Mainline.Length];

        public static CargoDistrict? AdjacentMainline(CargoDistrict current, int step)
        {
            int target = MainlineIndex(current) + step;
            return target >= 0 && target < Mainline.Length ? Mainline[target] : null;
        }

        public static bool IsMainline(CargoDistrict district) => MainlineIndex(district) >= 0;

        public static string Name(CargoDistrict district) => GameText.Ui(district switch
        {
            CargoDistrict.LiveHolding => "Live holding",
            CargoDistrict.Equipment => "Faulty equipment",
            CargoDistrict.ColdChain => "冷鏈退貨倉",
            CargoDistrict.AnomalyArchive => "異常退貨封存庫",
            _ => "Receiving trial"
        });

        public static CargoKind Specialty(CargoDistrict district) => district switch
        {
            CargoDistrict.LiveHolding => CargoKind.HeatCloth,
            CargoDistrict.Equipment => CargoKind.Spring,
            CargoDistrict.ColdChain => CargoKind.InsulatingFilling,
            CargoDistrict.AnomalyArchive => CargoKind.AnomalySeal,
            _ => CargoKind.Cloth
        };

        public static string Attendant(CargoDistrict district) => district switch
        {
            CargoDistrict.LiveHolding => "Animal handler",
            CargoDistrict.Equipment => "Maintenance technician",
            CargoDistrict.ColdChain or CargoDistrict.AnomalyArchive => "Supply attendant",
            _ => "Supply attendant"
        };
    }
}
