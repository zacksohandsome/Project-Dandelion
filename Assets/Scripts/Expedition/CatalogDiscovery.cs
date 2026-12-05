using System.Collections.Generic;

namespace Dandelion.Expedition
{
    // 舊存檔沿用既有的 64 位元欄位。資料目錄新增的編號寫進獨立清單，避免位元移位回捲。
    public static class CatalogDiscovery
    {
        public static bool Contains(int id, ulong legacy, List<int> authored) => id is >= 0 and < 64
            ? (legacy & (1UL << id)) != 0 : authored?.Contains(id) == true;

        public static void Add(int id, ref ulong legacy, ref List<int> authored)
        {
            if (id is >= 0 and < 64)
                legacy |= 1UL << id;
            else if (ItemCatalog.IsAuthored(id))
            {
                authored ??= new List<int>();
                if (!authored.Contains(id))
                    authored.Add(id);
            }
        }
    }
}
