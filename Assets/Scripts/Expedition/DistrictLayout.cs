namespace Dandelion.Expedition
{
    public static class DistrictLayout
    {
        public static bool UsesAlternate(int seed, CargoDistrict district, int floor)
        {
            // Keep map selection independent of combat rolls and the order in which floors are visited.
            uint value = unchecked((uint)seed + 0x9E3779B9u * ((uint)district * 2u + (uint)floor));
            value ^= value >> 16;
            value = unchecked(value * 0x85EBCA6Bu);
            value ^= value >> 13;
            return (value & 1u) != 0;
        }
    }
}
