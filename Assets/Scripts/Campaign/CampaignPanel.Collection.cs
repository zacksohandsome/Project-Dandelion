using System;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private ExpeditionTuning collectionTuning;
        [SerializeField] private Sprite collectionUnknown;
        [SerializeField] private Sprite collectionPalletTug;
        [SerializeField] private Sprite collectionRobot;
        [SerializeField] private Image collectionPortrait;
        [SerializeField] private Image collectionCounterfeitPortrait;
        [SerializeField] private GameObject collectionDetails;
        [SerializeField] private ScrollRect collectionScroll;
        [SerializeField] private Text collectionText;

        private static ExpeditionItemChange[] CollectionItems =>
            ItemCatalog.Current.GearKinds.Select(kind => new ExpeditionItemChange(kind))
            .Concat(ItemCatalog.Current.CargoKinds.Where(kind => kind != CargoKind.Gear)
                .Select(kind => new ExpeditionItemChange(kind, 1)))
            .Concat(((ResearchFormula[])Enum.GetValues(typeof(ResearchFormula))).Select(kind => new ExpeditionItemChange(kind, 1)))
            .ToArray();
        private static EnemyKind[] CollectionEnemies => ItemCatalog.Current.Enemies.Kinds.ToArray();
        private static readonly CargoDistrict[] CollectionDistricts = ((CargoDistrict[])Enum.GetValues(typeof(CargoDistrict)))
            .Where(district => district != CargoDistrict.Trial).ToArray();

        private Dictionary<CargoDistrict, HashSet<EnemyKind>> collectionDistrictEnemies;
        private int selectedCollectionItem = -1;
        private EnemyKind? selectedCollectionEnemy;
        private int collectionDistrict = -1;
        private bool collectionShowsEnemies;

        private void OpenCollection()
        {
            collectionDistrict = -1;
            collectionShowsEnemies = false;
            selectedCollectionItem = -1;
            selectedCollectionEnemy = null;
            Navigate(Page.Collection);
        }

        private void CloseCollection()
        {
            if (collectionDetails != null)
                collectionDetails.SetActive(false);
        }

        // 圖鑑只讀角色收藏。未登錄的列留在原位，沒有回呼，點擊不會改變目前的詳情。
        private void RenderCollection()
        {
            CampaignCollection collection = progress.collection;
            string titleText = GameText.Get("collection.title", "Collection");
            var actions = new List<Command>
            {
                new(GameText.Get("collection.items", "Items"), () => ChangeCollectionTab(false), collectionShowsEnemies),
                new(GameText.Get("collection.enemies", "Enemies"), () => ChangeCollectionTab(true), !collectionShowsEnemies)
            };
            if (collectionShowsEnemies)
            {
                actions.Add(new Command(GameText.Get("collection.previousDistrict", "Previous district"), () => ChangeCollectionDistrict(-1),
                    collectionDistrict >= 0));
                actions.Add(new Command(GameText.Get("collection.nextDistrict", "Next district"), () => ChangeCollectionDistrict(1),
                    collectionDistrict < CollectionDistricts.Length - 1));
            }
            else if (selectedCollectionItem >= 0)
            {
                ExpeditionItemChange selectedItem = CollectionItems[selectedCollectionItem];
                if (selectedItem.type == ExpeditionItemType.Gear && collection.Has(selectedItem))
                {
                    var gear = new Gear { kind = (GearKind)selectedItem.itemId };
                    if (gear.Slot == GearSlot.Weapon)
                        actions.Add(AttackPreviewCommand(gear));
                }
            }
            actions.Add(new Command(GameText.Get("collection.backToMenu", "Back to menu"), () => Navigate(Page.Menu)));
            Show(titleText, "", actions.ToArray());
            collectionDetails.SetActive(true);
            if (collectionShowsEnemies)
                RenderEnemyCollection(collection);
            else
                RenderItemCollection(collection);
        }

        private void ChangeCollectionTab(bool showEnemies)
        {
            collectionShowsEnemies = showEnemies;
            Render();
            itemList.ScrollPosition = 1f;
        }

        private void ChangeCollectionDistrict(int change)
        {
            collectionDistrict += change;
            Render();
            itemList.ScrollPosition = 1f;
        }

        private void RenderItemCollection(CampaignCollection collection)
        {
            ItemCatalog catalog = ItemCatalog.Current;
            ExpeditionItemChange[] items = CollectionItems;
            ItemListView.Entry[] entries = items.Select(item => collection.Has(item)
                ? new ItemListView.Entry(CollectionItemName(item), CollectionItemCategory(item), item.Icon(catalog))
                : LockedCollectionRow()).ToArray();
            string headingText = GameText.Get("collection.progress", "{0} · {1}/{2}",
                GameText.Get("collection.items", "Items"), items.Count(collection.Has), entries.Length);
            itemList.Show(headingText, entries, selectedCollectionItem, index =>
            {
                ExpeditionItemChange item = items[index];
                if (!collection.Has(item))
                    return;
                float scroll = itemList.ScrollPosition;
                selectedCollectionItem = index;
                RenderCollection();
                itemList.ScrollPosition = scroll;
            }, true);
            if (selectedCollectionItem < 0)
                ShowCollectionDetails(null, GameText.Get("collection.chooseItem", "Select a discovered item to read its entry."));
            else
                ShowCollectionItem(items[selectedCollectionItem], catalog);
        }

        private void ShowCollectionItem(ExpeditionItemChange item, ItemCatalog catalog)
        {
            string description = item.type switch
            {
                ExpeditionItemType.Gear => CollectionGearDescription((GearKind)item.itemId),
                ExpeditionItemType.Formula => ResearchSamples.Description((ResearchFormula)item.itemId) + "\n\n" +
                    ResearchSamples.Describe((ResearchFormula)item.itemId) + "\n\n" + ResearchSamples.RecoveryNotice,
                _ => ItemCatalog.Description((CargoKind)item.itemId, showActual: true)
            };
            Sprite actual = item.Icon(catalog);
            string text = CollectionItemName(item) + "\n\n" + description;
            if (item.type == ExpeditionItemType.Material && CargoStack.IsCounterfeit((CargoKind)item.itemId))
            {
                text = GameText.Get("collection.counterfeitComparison", "Genuine (left) · Counterfeit (right)") + "\n\n" + text;
                ShowCollectionDetails(catalog.Icon(CargoStack.ApparentKind((CargoKind)item.itemId)), text, actual);
                return;
            }
            ShowCollectionDetails(actual, text);
        }

        private static string CollectionGearDescription(GearKind kind)
        {
            var gear = new Gear { kind = kind, rarity = GearRarity.Common };
            string stats = GameText.Get("collection.gearStats", "ATK {0}   DEF {1}   HP +{2}", gear.Attack, gear.Defense, gear.Health);
            return stats + "\n\n" + ItemCatalog.Description(kind) + "\n" + ItemEffectText.Describe(gear);
        }

        private static string CollectionItemName(ExpeditionItemChange item) =>
            item.type == ExpeditionItemType.Material && CargoStack.IsCounterfeit((CargoKind)item.itemId)
                ? GameText.Get($"cargo.{(CargoKind)item.itemId}.name", item.Name) : item.Name;

        private static string CollectionItemCategory(ExpeditionItemChange item) => item.type switch
        {
            ExpeditionItemType.Gear => GameText.Get("warehouse.gear", "Equipment"),
            ExpeditionItemType.Formula => GameText.Get("collection.samples", "Research samples"),
            _ => CampaignProgress.IsMaterial((CargoKind)item.itemId)
                ? GameText.Get("warehouse.materials", "Materials") : GameText.Get("collection.consumables", "Consumables")
        };

        private void RenderEnemyCollection(CampaignCollection collection)
        {
            collectionDistrictEnemies ??= CollectionDistricts.ToDictionary(district => district, DistrictEnemies);
            CargoDistrict? district = collectionDistrict < 0 ? null : CollectionDistricts[collectionDistrict];
            EnemyKind[] kinds = CollectionEnemies;
            EnemyKind[] enemies = district.HasValue
                ? kinds.Where(collectionDistrictEnemies[district.Value].Contains).ToArray() : kinds;
            ItemListView.Entry[] rows = enemies.Select(kind => collection.Has(kind)
                ? new ItemListView.Entry(ExpeditionTurns.Name(kind), "", CollectionEnemyIcon(kind)) : LockedCollectionRow()).ToArray();
            int index = selectedCollectionEnemy.HasValue ? Array.IndexOf(enemies, selectedCollectionEnemy.Value) : -1;
            string titleText = district.HasValue ? CargoDistricts.Name(district.Value) : GameText.Get("collection.allDistricts", "All districts");
            string headingText = GameText.Get("collection.progress", "{0} · {1}/{2}", titleText, enemies.Count(collection.Has), enemies.Length);
            itemList.Show(headingText, rows, index, row =>
            {
                EnemyKind kind = enemies[row];
                if (!collection.Has(kind))
                    return;
                selectedCollectionEnemy = kind;
                itemList.Select(row);
                ShowCollectionEnemy(kind, collection);
            }, true);
            if (index < 0)
                ShowCollectionDetails(null, DistrictCollectionProgress(collection));
            else
                ShowCollectionEnemy(enemies[index], collection);
        }

        private void ShowCollectionEnemy(EnemyKind kind, CampaignCollection collection)
        {
            EnemyTuning balance = collectionTuning.ForEnemy(kind);
            int hp = collectionTuning.BaseEnemyHealth(kind);
            int defense = collectionTuning.BaseEnemyDefense(kind);
            int evasion = collectionTuning.BaseEnemyEvasion(kind);
            string stats = GameText.Get("collection.enemyStats", "HP {0}   DEF {1}   EVA {2}%", hp, defense, evasion);
            string[] resistances = balance?.resistances?.Where(entry => entry != null && entry.HasEffect)
                .Select(entry => entry.Description)
                .ToArray() ?? Array.Empty<string>();
            string districts = string.Join(", ", CollectionDistricts.Where(district => collectionDistrictEnemies[district].Contains(kind))
                .Select(CargoDistricts.Name));
            string text = ExpeditionTurns.Name(kind) + "\n" + districts + "\n" + stats;
            if (resistances.Length > 0)
                text += "\n" + string.Join("\n", resistances);
            text += "\n\n" + GameText.Get($"collection.enemy.{kind}", "") + "\n\n" + DistrictCollectionProgress(collection);
            ShowCollectionDetails(CollectionEnemyIcon(kind), text);
        }

        private string DistrictCollectionProgress(CampaignCollection collection) => string.Join("\n", CollectionDistricts.Select(district =>
        {
            HashSet<EnemyKind> kinds = collectionDistrictEnemies[district];
            return GameText.Get("collection.progress", "{0} · {1}/{2}", CargoDistricts.Name(district), kinds.Count(collection.Has), kinds.Count);
        }));

        private static HashSet<EnemyKind> DistrictEnemies(CargoDistrict district)
        {
            DistrictDefinition definition = DistrictDefinition.Load(district);
            return definition == null ? new HashSet<EnemyKind>() : definition.floors.SelectMany(floor =>
                floor.enemyTotals.Where(total => total.count > 0).Select(total => total.kind)
                    .Concat(floor.rooms.SelectMany(room => room.enemies.Select(spawn => spawn.kind))))
                .ToHashSet();
        }

        private Sprite CollectionEnemyIcon(EnemyKind kind) => kind switch
        {
            EnemyKind.PalletTug => collectionPalletTug,
            EnemyKind.TestRobot => collectionRobot,
            _ => collectionTuning.ForEnemy(kind)?.idleSprite
        };

        private ItemListView.Entry LockedCollectionRow() =>
            new(GameText.Get("collection.locked", "Undiscovered"), "", collectionUnknown, isAction: true);

        private void ShowCollectionDetails(Sprite sprite, string value, Sprite counterfeit = null)
        {
            ItemCatalog.ShowIcon(collectionPortrait, sprite);
            ItemCatalog.ShowIcon(collectionCounterfeitPortrait, counterfeit);
            if (collectionCounterfeitPortrait != null)
            {
                RectTransform portrait = collectionPortrait.rectTransform;
                portrait.sizeDelta = Vector2.one * (counterfeit == null ? 128f : 64f);
                portrait.anchoredPosition = new Vector2(counterfeit == null ? 80f : 48f, -76f);
            }
            if (collectionText.text == value)
                return;
            collectionText.text = value;
            LayoutRebuilder.ForceRebuildLayoutImmediate(collectionScroll.content);
            collectionScroll.StopMovement();
            collectionScroll.verticalNormalizedPosition = 1f;
        }
    }
}
