using System;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    [CreateAssetMenu(menuName = "Dandelion/Item Catalog")]
    public sealed class ItemCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class GearBalance
        {
            [Min(0)] public int attack;
            [Min(0)] public int attackPerRarity;
            [Min(0)] public int attackPerRank;
            [Min(0)] public int defense;
            [Tooltip("Each step adds one defense for that many combined rarity and rank points."), Min(0)]
            public int defenseStep;
            [Min(0)] public int health;
            [Min(0)] public int healthPerRarity;
            [Min(0)] public int healthPerRank;
            [Range(0f, 1f)] public float directProtection;
            [Range(0f, 1f)] public float hazardProtection;
            [Min(0)] public int creditValue;
            [Range(0, 97)] public int upgradeLimit = 2;
            [Range(0, 1)] public int extraRanksPerRarity = 1;
            [Range(0, 2)] public int pushDistance;
            [Min(0)] public int timedTrapDamage;
            [Range(1, 6)] public int timedTrapRange = 1;
            [Range(1, 6)] public int timedTrapDelay = 1;
            [Range(0f, 1f)] public float firstHitProtection;
            [Range(0f, 1f)] public float waitProtection;
            [Range(0, 6)] public int waitDetectionReduction;
            [Range(0, 100)] public int poisonResistance;
            [Min(0)] public int extraVouchers;
            public bool cleanseWithPotion;
            public bool interceptLethalHit;
        }

        [Serializable]
        public sealed class CraftRecipe
        {
            public bool available;
            [Min(0)] public int parts = 2;
            [Min(0)] public int boostSpecimens = 1;
            public bool SupportsBoosted => boostSpecimens > 0;
            public MaterialAmount[] materials = Array.Empty<MaterialAmount>();

            public IEnumerable<MaterialAmount> Requirements(bool boosted)
            {
                var quantities = new Dictionary<CargoKind, int>();
                Add(CargoKind.Parts, parts);
                if (materials != null)
                    foreach (MaterialAmount amount in materials)
                        Add(amount.kind, amount.quantity);
                if (boosted)
                    Add(CargoKind.Specimen, boostSpecimens);
                return quantities.Select(pair => new MaterialAmount { kind = pair.Key, quantity = pair.Value });

                void Add(CargoKind kind, int quantity)
                {
                    if (quantity <= 0 || kind == CargoKind.Gear || !IsCargo(kind))
                        return;
                    quantities.TryGetValue(kind, out int existing);
                    quantities[kind] = (int)Math.Min(int.MaxValue, (long)existing + quantity);
                }
            }
        }

        [Serializable]
        public struct MaterialAmount
        {
            public CargoKind kind;
            [Min(1)] public int quantity;
        }

        [Serializable]
        public struct EnemyDrop
        {
            public CargoKind kind;
            [Range(1, CargoStack.MaximumStoredQuantity)] public int quantity;
            [Range(0, 100)] public int chance;
        }

        [Serializable]
        private sealed class DropTable
        {
            public EnemyKind enemy;
            public GearKind bossReward;
            public EnemyDrop[] drops = Array.Empty<EnemyDrop>();
        }

        [Serializable]
        public sealed class EconomyBalance
        {
            [Min(0)] public int gearValueBonusPerRarity = 50;
            [Min(0)] public int gearValuePerRank = 10;
            [Range(0, 100)] public int insurancePercent = 20;
            [Range(0, 100)] public int resalePercent = 50;
            [Min(0)] public int dismantleParts = 1;
            [Min(0)] public int dismantlePartsPerRarity = 1;
            [Min(0)] public int dismantlePartsPerRank = 1;
            [Min(0)] public int upgradeParts = 1;
            [Min(0)] public int upgradePartsPerRank = 1;
            [Range(0, 100)] public int commonChance = 60;
            [Range(0, 100)] public int uncommonChance = 30;
            [Range(0, 100)] public int boostedCommonChance = 45;
            [Range(0, 100)] public int boostedUncommonChance = 35;
            [Min(0)] public int trainingCost = 8;
            [Min(0)] public int trainingCostPerRank = 4;
            [Range(3, ExpeditionLoadout.MaximumTrainingRank)] public int attackTrainingCap = 5;
            [Range(3, ExpeditionLoadout.MaximumTrainingRank)] public int healthTrainingCap = 5;
            [Range(3, ExpeditionLoadout.MaximumTrainingRank)] public int defenseTrainingCap = 5;
            [Min(1)] public int attackTrainingGain = 1;
            [Min(1)] public int healthTrainingGain = 1;
            [Min(1)] public int defenseTrainingGain = 1;
            [Min(0)] public int packExpansionCost = 3;
            [Min(0)] public int packExpansionCostPerSlot = 1;
            [Min(0)] public int retainedCloth = 3;
            [Min(0)] public int retainedCredits = 10;
            [Min(0)] public int pocketCredits = 10;
            [Min(0)] public int trapPocketParts = 2;
            [Min(0)] public int supplyPocketCloth = 3;
            [Range(0, 100)] public int voucherExchangePercent = 50;
        }

        [Serializable]
        private sealed class GearEntry
        {
            public GearKind kind;
            [HideInInspector] public GearSlot slot;
            public Sprite icon;
            public AttackPattern attackPattern;
            [Tooltip("Optional attack presentation prefab. Uses the expedition controller's default effect when unset.")]
            public GameObject attackEffect;
            public GearBalance balance = new();
            public CraftRecipe recipe = new();
            public GearEffect[] effects = Array.Empty<GearEffect>();
        }

        [Serializable]
        private sealed class CargoEntry
        {
            public CargoKind kind;
            [HideInInspector] public bool consumable;
            public Sprite icon;
            [Range(1, CargoStack.MaximumStoredQuantity)] public int stackLimit = 9;
            [Range(1, CargoStack.MaximumStoredQuantity)] public int pickupQuantity = 1;
            [Min(0)] public int shopPrice;
            [Min(0)] public int resalePrice;
            [Min(0)] public int dismantleParts;
            [Tooltip("Show source enemies when used as a recipe ingredient.")]
            public bool exclusiveDrop;
            [Min(0)] public int throwRange;
            [Min(0)] public int impactRadius;
            public bool requiresEmptyTarget;
            [Min(0)] public int craftedQuantity;
            public CraftRecipe recipe = new();
            public ItemEffect[] effects = Array.Empty<ItemEffect>();
        }

        [Serializable]
        private sealed class FormulaEntry
        {
            public ResearchFormula kind;
            public Sprite icon;
            public ItemEffect[] effects = Array.Empty<ItemEffect>();
        }

        [SerializeField] private EconomyBalance economy = new();
        [SerializeField] private ExpeditionTuning enemyCatalog;
        [SerializeField, HideInInspector] private int nextContentId = FirstAuthoredId;
        [SerializeField] private GearEntry[] gear = Array.Empty<GearEntry>();
        [SerializeField] private CargoEntry[] cargo = Array.Empty<CargoEntry>();
        [SerializeField] private FormulaEntry[] formulas = Array.Empty<FormulaEntry>();
        [SerializeField] private DropTable[] enemyDrops = Array.Empty<DropTable>();

        private static ItemCatalog catalog;

        public static ItemCatalog Current
        {
            get
            {
                if (catalog == null)
                    catalog = Resources.Load<ItemCatalog>("Expedition Item Catalog");
                return catalog;
            }
        }

        private GearEntry FindGear(GearKind kind) => Array.Find(gear, entry => entry != null && entry.kind == kind);

        public const int FirstAuthoredId = 1000;
        public const int LastAuthoredId = 999999;
        public static bool IsAuthored(int id) => id is >= FirstAuthoredId and <= LastAuthoredId;
        public static bool IsGear(GearKind kind) => Enum.IsDefined(typeof(GearKind), kind) ||
            IsAuthored((int)kind) && Current != null && Current.FindGear(kind) != null;
        public static bool IsCargo(CargoKind kind) => Enum.IsDefined(typeof(CargoKind), kind) ||
            IsAuthored((int)kind) && Current != null && Current.FindCargo(kind) != null;
        public static bool IsEnemy(EnemyKind kind) => Enum.IsDefined(typeof(EnemyKind), kind) ||
            IsAuthored((int)kind) && Current != null && Current.Enemies != null && Current.Enemies.ForEnemy(kind) != null;

        public IEnumerable<GearKind> GearKinds => gear.Where(entry => entry != null).Select(entry => entry.kind).Distinct();
        public IEnumerable<CargoKind> CargoKinds => cargo.Where(entry => entry != null).Select(entry => entry.kind).Distinct();
        public ExpeditionTuning Enemies => enemyCatalog;
        public GearSlot AuthoredSlot(GearKind kind) => FindGear(kind)?.slot ?? GearSlot.Weapon;

#if UNITY_EDITOR
        // 編輯器共用一個遞增編號。改名、調序或調數值時不重新分配。
        public int ReserveContentId()
        {
            int greatest = GearKinds.Select(kind => (int)kind).Concat(CargoKinds.Select(kind => (int)kind))
                .Concat(enemyCatalog.Kinds.Select(kind => (int)kind)).Max();
            int id = Mathf.Max(FirstAuthoredId, nextContentId, greatest + 1);
            if (id > LastAuthoredId)
                throw new InvalidOperationException("The item catalog has no remaining content IDs.");
            nextContentId = id + 1;
            return id;
        }

        public void AddGearDefinition(int id, GearSlot slot) => gear = gear.Append(new GearEntry
        {
            kind = (GearKind)id,
            slot = slot
        }).ToArray();

        public void AddCargoDefinition(int id, bool consumable) => cargo = cargo.Append(new CargoEntry
        {
            kind = (CargoKind)id,
            consumable = consumable
        }).ToArray();

        public void AddEnemyDropTable(EnemyKind kind) => enemyDrops = enemyDrops.Append(new DropTable { enemy = kind }).ToArray();
#endif

        public Sprite Icon(GearKind kind) => FindGear(kind)?.icon;
        public GearBalance Balance(GearKind kind) => FindGear(kind)?.balance ??
            throw new InvalidOperationException($"Expedition Item Catalog is missing balance data for {kind}.");
        public CraftRecipe Recipe(GearKind kind) => kind != GearKind.BasicTool && FindGear(kind)?.recipe is { available: true } recipe ? recipe : null;
        public IEnumerable<GearKind> CraftableGear() => gear.Where(entry => entry != null).Select(entry => entry.kind)
            .Distinct().Where(kind => IsGear(kind) && Recipe(kind) != null);
        public AttackPattern Pattern(GearKind kind) => FindGear(kind)?.attackPattern;
        public GameObject AttackEffect(GearKind kind) => FindGear(kind)?.attackEffect;
        public GearEffect[] Effects(GearKind kind) => FindGear(kind)?.effects ?? Array.Empty<GearEffect>();
        public EconomyBalance Economy => economy;

        private CargoEntry FindCargo(CargoKind kind) => Array.Find(cargo, entry => entry != null && entry.kind == kind);

        public Sprite Icon(CargoKind kind) => FindCargo(kind)?.icon;
        public int ShopPrice(CargoKind kind) => FindCargo(kind)?.shopPrice ?? 0;
        public int ResalePrice(CargoKind kind) => FindCargo(kind)?.resalePrice ?? 0;
        public int DismantleParts(CargoKind kind) => FindCargo(kind)?.dismantleParts ?? 0;
        public int StackLimit(CargoKind kind) => Mathf.Clamp(FindCargo(kind)?.stackLimit ?? 9, 1, CargoStack.MaximumStoredQuantity);
        public int PickupQuantity(CargoKind kind) => Mathf.Clamp(FindCargo(kind)?.pickupQuantity ?? 1, 1, CargoStack.MaximumStoredQuantity);
        public ItemEffect[] Effects(CargoKind kind) => FindCargo(kind)?.effects ?? Array.Empty<ItemEffect>();
        public bool IsAuthoredConsumable(CargoKind kind) => IsAuthored((int)kind) && FindCargo(kind)?.consumable == true;
        public int ThrowRange(CargoKind kind) => Mathf.Clamp(FindCargo(kind)?.throwRange ?? 0, 0, 12);
        public int ImpactRadius(CargoKind kind) => Mathf.Clamp(FindCargo(kind)?.impactRadius ?? 0, 0, 6);
        public bool RequiresEmptyTarget(CargoKind kind) => FindCargo(kind)?.requiresEmptyTarget == true;
        public int CraftedQuantity(CargoKind kind) => Mathf.Clamp(FindCargo(kind)?.craftedQuantity ?? 0, 0, CargoStack.MaximumStoredQuantity);
        public CraftRecipe Recipe(CargoKind kind) => CraftedQuantity(kind) > 0 && FindCargo(kind)?.recipe is { available: true } recipe ? recipe : null;
        public IEnumerable<CargoKind> CraftableSupplies() =>
            cargo.Where(entry => entry != null && Recipe(entry.kind) != null).Select(entry => entry.kind).Distinct();

        internal EnemyDrop[] Drops(EnemyKind kind) => Array.Find(enemyDrops,
            table => table != null && table.enemy == kind)?.drops;

        internal GearKind BossDrop(EnemyKind kind) => Array.Find(enemyDrops,
            table => table != null && table.enemy == kind)?.bossReward ?? GearKind.BasicTool;

        public string MaterialSource(CargoKind kind)
        {
            if (FindCargo(kind)?.exclusiveDrop != true)
                return "";
            string[] sources = enemyDrops.Where(table => table?.drops != null &&
                Array.Exists(table.drops, drop => drop.kind == kind && drop.chance > 0 && drop.quantity > 0))
                .Select(table => ExpeditionTurns.Name(table.enemy)).Distinct().ToArray();
            return sources.Length == 0 ? "" :
                GameText.Get("workshop.materialSource", "Drops from {0}", string.Join(" / ", sources));
        }

        private FormulaEntry FindFormula(ResearchFormula kind) => Array.Find(formulas, entry => entry != null && entry.kind == kind);

        public Sprite Icon(ResearchFormula kind) => FindFormula(kind)?.icon;
        public ItemEffect[] Effects(ResearchFormula kind) => FindFormula(kind)?.effects ?? Array.Empty<ItemEffect>();

        private void OnValidate()
        {
            foreach (GearEntry entry in gear)
            {
                if (entry?.effects == null)
                    continue;
                var ids = new HashSet<string>();
                foreach (GearEffect effect in entry.effects)
                {
                    if (effect == null || (!string.IsNullOrEmpty(effect.id) && ids.Add(effect.id)))
                        continue;
                    effect.id = Guid.NewGuid().ToString("N");
                    ids.Add(effect.id);
                }
            }
        }

        public static string Description(GearKind kind) => GameText.Get($"gear.{kind}.description", "");

        public static string Description(CargoKind kind, bool showActual = false)
        {
            if (!showActual)
                kind = CargoStack.ApparentKind(kind);
            string description = GameText.Get($"cargo.{kind}.description", "");
            if (kind is CargoKind.ClipTrap or CargoKind.DullingPowder)
                description += "\n\n" + GameText.Get($"cargo.{kind}.operation", "");
            string effects = ItemEffectText.Describe(Current.Effects(kind));
            if (description.Length == 0 || effects.Length == 0)
                return description + effects;
            return description + "\n\n" + effects;
        }

        public static void ShowIcon(UnityEngine.UI.Image image, Sprite sprite)
        {
            if (image == null)
                return;
            image.sprite = sprite;
            image.enabled = sprite != null;
        }
    }
}
