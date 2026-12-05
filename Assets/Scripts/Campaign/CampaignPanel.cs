using System;
using System.Linq;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel : MonoBehaviour
    {
        private enum Page { Depot, Departure, Warehouse, Insurance, Workshop, WorkshopBlueprints, WorkshopRecipe, WorkshopUpgrade, Training, Pockets, Confirm, AbandonConfirm, Shop, AttackPreview, Service, Expansion, WorkshopSupplies, CharacterStatus }

        [SerializeField] private bool title;
        [SerializeField] private Text facility;
        [SerializeField] private Text heading;
        [SerializeField] private Text ledger;
        [SerializeField] private Text details;
        [SerializeField] private Text notice;
        [SerializeField] private Image itemIcon;
        [SerializeField] private Button[] buttons;
        [SerializeField] private Text[] labels;
        [SerializeField] private WorkshopRecipeCard ordinaryRecipe;
        [SerializeField] private WorkshopRecipeCard boostedRecipe;
        [SerializeField] private GameObject craftResult;
        [SerializeField] private Text craftResultTitle;
        [SerializeField] private Text craftResultName;
        [SerializeField] private Text craftResultConfirmLabel;
        [SerializeField] private Image craftResultIcon;
        [SerializeField] private Button craftResultConfirm;

        private CampaignProgress progress;
        private CheckpointStatus status;
        private Page page;
        private Page confirmFrom;
        private string confirmationText;
        private Action confirmation;
        private Command[] commands = Array.Empty<Command>();
        private string depotPreviewFooter;
        private int previewIndex = -1;
        private int selected;
        private GearKind? recipe;
        private float blueprintScroll = 1f;
        private bool restoreBlueprintScroll;
        private float detailsRightEdge;
        private float detailsTopEdge;
        private float detailsBottomAnchor;
        private float detailsBottomEdge;
        private float detailsLeftAnchor;
        private float detailsLeftEdge;
        private CargoDistrict district = CargoDistrict.LiveHolding;
        private ExpeditionDifficulty difficulty = ExpeditionDifficulty.Standard;
        private Gear craftedGear;

        private void Awake()
        {
            detailsRightEdge = details.rectTransform.offsetMax.x;
            detailsTopEdge = details.rectTransform.offsetMax.y;
            detailsBottomAnchor = details.rectTransform.anchorMin.y;
            detailsBottomEdge = details.rectTransform.offsetMin.y;
            detailsLeftAnchor = details.rectTransform.anchorMin.x;
            detailsLeftEdge = details.rectTransform.offsetMin.x;
            details.resizeTextForBestFit = true;
            details.resizeTextMinSize = 12;
            details.resizeTextMaxSize = details.fontSize;
            for (int index = 0; index < buttons.Length; index++)
            {
                int command = index;
                Button button = buttons[index];
                button.onClick.AddListener(() => Invoke(command));
                if (!title)
                {
                    var hover = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                    hover.callback.AddListener(_ => FocusPreviewCommand(command));
                    EventTrigger trigger = button.GetComponent<EventTrigger>();
                    if (trigger == null)
                        trigger = button.gameObject.AddComponent<EventTrigger>();
                    trigger.triggers.Add(hover);
                }
            }
            BindServiceBar();
            BindWarehouseFilters();
            BindEquippedButtons();
            BindCharacterStatus();
            if (previousDistrict != null)
                previousDistrict.onClick.AddListener(() => ChangeDistrict(-1));
            if (nextDistrict != null)
                nextDistrict.onClick.AddListener(() => ChangeDistrict(1));
            if (warehouseAttackDirection != null)
                warehouseAttackDirection.onClick.AddListener(() =>
                {
                    previewDirection = (previewDirection + 1) % PreviewDirections.Length;
                    Render();
                });
            if (craftResultConfirm != null)
                craftResultConfirm.onClick.AddListener(CloseCraftResult);
            Reload();
            Render();
        }

        private void Start() => SelectFirstAvailable();
        private void OnEnable() => GameText.Changed += Render;
        private void OnDisable() => GameText.Changed -= Render;

        private void LateUpdate() => UpdateCommandPreview();

        private bool HasCommandPreviews => !title && page == Page.Depot && !HasServiceBar;

        private bool CanPreview(int index) => HasCommandPreviews && index < commands.Length &&
            commands[index].Available && commands[index].Preview != null;

        private void FocusPreviewCommand(int index)
        {
            EventSystem events = EventSystem.current;
            if (CanPreview(index) && events != null)
                events.SetSelectedGameObject(buttons[index].gameObject);
        }

        private void UpdateCommandPreview()
        {
            if (!HasCommandPreviews)
                return;
            EventSystem events = EventSystem.current;
            if (events == null || events.currentSelectedGameObject == null)
                return;
            for (int index = 0; index < buttons.Length; index++)
            {
                if (events.currentSelectedGameObject != buttons[index].gameObject || !CanPreview(index))
                    continue;
                if (index == previewIndex)
                    return;
                Command command = commands[index];
                string footer = page == Page.Depot ? depotPreviewFooter : null;
                details.text = $"<b>{GameText.Ui(command.Label)}</b>\n{GameText.Ui(command.Preview)}" +
                    (string.IsNullOrEmpty(footer) ? "" : $"\n\n{footer}");
                ShowItemIcon(command.PreviewGear);
                previewIndex = index;
                return;
            }
        }

        private void Invoke(int index)
        {
            if (craftedGear == null && index < commands.Length && commands[index].Available)
                commands[index].Execute();
        }

        private void Reload()
        {
            status = CampaignFlow.Store.Read(out progress);
            selected = progress == null ? 0 : Mathf.Clamp(selected, 0, Mathf.Max(0, progress.warehouse.Count - 1));
        }

        private void Render()
        {
            if (facility != null)
                facility.text = GameText.Ui("UNDERGROUND RETURNS CENTER");
            ledger.text = progress == null ? "" : ledgerZenn == null
                ? GameText.Get("depot.ledgerSimple", "◈ {0} Zenn     ★ {1} XP", progress.credits, progress.experience)
                : GameText.Get("depot.zennLedger", "{0} Zenn   ·   {1} XP", progress.credits, progress.experience);
            UpdateCharacterStatusSurfaces();
            if (page != Page.Service && serviceView != null)
                serviceView.Hide();
            RenderServiceBar();
            RenderWarehouseFilters();
            RefreshStorageSurfaces();
            if (craftedGear != null)
                PresentCraftResult();
            if (page == Page.Confirm)
            {
                Show("Confirm", confirmationText, new Command("Confirm", confirmation), new Command("Cancel", () => Navigate(confirmFrom)));
                return;
            }
            if (title)
            {
                RenderTitle();
                return;
            }
            if (progress == null)
            {
                Show("Receiving depot", "The campaign profile could not be opened.", new Command("Back to Title", ToTitle));
                return;
            }
            switch (page)
            {
                case Page.CharacterStatus: RenderCharacterStatus(); break;
                case Page.Service: RenderService(); break;
                case Page.Expansion: RenderTraining(true); break;
                case Page.Departure: RenderDeparture(); break;
                case Page.AttackPreview: RenderAttackPreview(); break;
                case Page.Warehouse: if (draftPackList != null) RenderStorage(); else RenderWarehouse(); break;
                case Page.Insurance: RenderInsurance(); break;
                case Page.WorkshopBlueprints: RenderBlueprints(); break;
                case Page.WorkshopSupplies: RenderSupplyBlueprints(); break;
                case Page.WorkshopRecipe: RenderWorkshopRecipe(); break;
                case Page.WorkshopUpgrade: RenderWorkshopUpgrade(); break;
                case Page.Training: RenderTraining(); break;
                case Page.Pockets: RenderPockets(); break;
                case Page.AbandonConfirm: RenderAbandonConfirmation(); break;
                case Page.Shop: RenderShop(); break;
                default: RenderDepot(); break;
            }
        }

        private void RenderTitle()
        {
            string summary = status switch
            {
                CheckpointStatus.Ready when progress.HasDispatch => "A dispatch is in progress. Continue from the last completed turn.",
                CheckpointStatus.Ready when progress.orientationPassed => "Your shift is ready at the receiving depot.",
                CheckpointStatus.Ready => "Your entry test is still in progress.",
                CheckpointStatus.Missing => "Start a shift at the underground returns center.",
                _ => "The campaign profile could not be read."
            };
            if (status is CheckpointStatus.Unreadable or CheckpointStatus.Incompatible &&
                CampaignFlow.Store.ReadPrevious(out CampaignProgress previous) == CheckpointStatus.Ready)
            {
                ExpeditionState active = previous.ActiveRun();
                string recovery = active == null ? "Recover the previous depot profile?" :
                    GameText.Get("title.recover", "Recover floor {0}, turn {1}?", active.floor + 1, active.turn);
                Show("PROJECT DANDELION", summary, new Command("Recover previous save", () => Confirm(recovery, Recover)),
                    new Command("New game", NewGame), Language());
                return;
            }
            Show("PROJECT DANDELION", summary,
                new Command("Continue", Continue, status == CheckpointStatus.Ready),
                new Command("New game", NewGame), Language());
        }

        private static Command Language() => new("繁體中文 / English", GameText.ToggleLanguage, GameText.Ready);

        private void Recover()
        {
            if (CampaignFlow.Store.RestorePrevious())
                Continue();
            else
                notice.text = GameText.Ui("Recovery could not be saved. You can retry.");
        }

        private void NewGame()
        {
            if (status != CheckpointStatus.Missing)
            {
                Confirm("Replace the current campaign with a new game?", () => StartNew(true));
                return;
            }
            StartNew(false);
        }

        private void StartNew(bool replace)
        {
            CampaignChange change = CampaignFlow.Store.StartNew(Environment.TickCount, replace);
            Reload();
            if (change == CampaignChange.Applied)
            {
                CampaignFlow.BeginOrientation(progress.profileId, false);
                return;
            }
            notice.text = GameText.Ui("The new campaign could not be saved.");
            Render();
        }

        private void Continue()
        {
            Reload();
            if (progress == null)
            {
                Render();
                return;
            }
            if (progress.HasDispatch)
                CampaignFlow.Continue(progress);
            else if (progress.orientationPassed)
                SceneManager.LoadScene(CampaignFlow.DepotScene);
            else
                CampaignFlow.BeginOrientation(progress.profileId, false);
        }

        private void RenderDepot()
        {
            depotPreviewFooter = progress.settlement?.Summary ?? progress.settlementSummary ?? "";
            if (progress.bossUnlocked)
                depotPreviewFooter = string.IsNullOrEmpty(depotPreviewFooter) ? GameText.Ui("Salvage research unlocked.") :
                    depotPreviewFooter + "\n" + GameText.Ui("Salvage research unlocked.");
            if (progress.HasDispatch)
            {
                ExpeditionState active = progress.ActiveRun();
                depotPreviewFooter = GameText.Get("depot.dispatch", "Dispatch in progress · Floor {0} · Turn {1}", active.floor + 1, active.turn);
                Show("Receiving depot", depotPreviewFooter,
                    new Command("Continue dispatch", Continue, preview: "Resume the current dispatch from the last completed turn."),
                    new Command("Abandon dispatch", () => Navigate(Page.AbandonConfirm),
                        preview: "End the current dispatch and settle it as a loss."),
                    new Command("Title", ToTitle, preview: "Return to the title screen."));
                return;
            }
            string summary = string.IsNullOrEmpty(depotPreviewFooter)
                ? GameText.Ui("The dispatcher can send you to the receiving floors.") : depotPreviewFooter;
            var replay = new Command("Replay entry test", () => CampaignFlow.BeginOrientation(progress.profileId, true),
                preview: "Practice movement, waiting, and using the drop plate to clear the exit.");
            var returnToTitle = new Command("Title", ToTitle, preview: "Return to the title screen.");
            if (HasServiceBar)
            {
                Show("Receiving depot", summary, replay, returnToTitle);
                return;
            }
            Show("Receiving depot", summary,
                new Command("Dispatcher", () => OpenService(Page.Departure), preview: "Choose a district and difficulty, check your loadout, then depart."),
                new Command("Warehouse", () => OpenService(Page.Warehouse), preview: "Check stored gear, change your loadout, or sell and dismantle equipment."),
                new Command("Insurance", () => OpenService(Page.Insurance), preview: "Check coverage and insure gear before a dispatch."),
                new Command("Workshop", () => OpenService(Page.Workshop), preview: "Craft new gear from salvaged materials or upgrade equipment you own."),
                new Command("Training & storage", () => OpenService(Page.Training), preview: "Train attack or health, expand the backpack, and unlock field pockets."),
                replay, returnToTitle);
        }

        private void RenderAbandonConfirmation()
        {
            ExpeditionState active = progress.ActiveRun();
            if (active == null)
            {
                page = Page.Depot;
                RenderDepot();
                return;
            }
            var forecast = CampaignRules.DispatchLosses(progress, active).ToArray();
            ItemCatalog catalog = ItemCatalog.Current;
            var rows = forecast.Select(entry =>
            {
                CargoStack item = entry.Item;
                Sprite icon = item.gear != null ? catalog.Icon(item.gear.kind) : catalog.Icon(item.kind);
                string status = entry.Outcome switch
                {
                    DispatchLossOutcome.Retained => GameText.Get("abandon.retained", "Kept by the retained slot"),
                    DispatchLossOutcome.Insured => GameText.Get("abandon.insured", "Recovered by insurance"),
                    _ => GameText.Get("abandon.lost", "Will be lost")
                };
                return new ItemListView.Entry(item.Label, status, icon);
            }).ToArray();
            itemList.Show(GameText.Get("abandon.items", "Dispatch items"), rows, -1, null, false);
            string summary = GameText.Get("abandon.summary",
                "Floor {0} · Turn {1}\n\nLost {2} · Insurance claims {3} · Retained {4}\n\nAbandoning closes this dispatch as a defeat. Remaining unprotected cargo stays in the field.",
                active.floor + 1, active.turn, forecast.Count(entry => entry.Outcome == DispatchLossOutcome.Lost),
                forecast.Count(entry => entry.Outcome == DispatchLossOutcome.Insured), forecast.Count(entry => entry.Outcome == DispatchLossOutcome.Retained));
            Show(GameText.Get("abandon.title", "Abandon this dispatch?"), summary,
                new Command(GameText.Get("abandon.keep", "Keep dispatch"), () => Navigate(Page.Depot)),
                new Command(GameText.Get("abandon.confirm", "Confirm abandon"), () => Apply(CampaignDispatchSave.Abandon, "Dispatch closed.", Page.Depot)));
        }

        private void RenderDeparture()
        {
            ShowDistrictPreview();
            Show("Dispatcher", districtIntroText == null
                ? $"{CargoDistricts.Name(district)} · {GameText.Ui(difficulty.ToString())}\n\n{DistrictIntroduction(district)}" : "",
                new Command("Switch difficulty", () => { difficulty = (ExpeditionDifficulty)(((int)difficulty + 1) % 3); Render(); }),
                new Command(GameText.Get("service.startDispatch", "Start dispatch"), Depart, CampaignRules.DistrictRequirement(progress, district) == null),
                Back());
            ShowDistrictIntroduction();
        }

        private void Depart()
        {
            string failure = CampaignFlow.Depart(progress, district, difficulty);
            if (failure != null)
                notice.text = GameText.Ui(failure);
        }

        private Gear Selected => progress.warehouse.Count > 0 ? progress.warehouse[selected] : null;

        private string GearDetails(Gear gear)
        {
            if (gear == null)
                return GameText.Ui("The warehouse is empty.");
            string description = ItemCatalog.Description(gear.kind);
            string effects = ItemEffectText.Describe(gear);
            return GameText.Get("gear.details", "{0}/{1}   {2}\n{3} · {4} · {5}\nATK {6}   •   DEF {7}   •   HP +{8}   •   Value {9}",
                selected + 1, progress.warehouse.Count, gear.Label, GameText.Ui(gear.Slot.ToString()), GearPlacement(gear),
                GameText.Ui(gear.insured ? "Insured" : "Uninsured"), gear.Attack, gear.Defense, gear.Health, gear.Value) +
                (effects.Length == 0 ? "" : $"\n{effects}") + (description.Length == 0 ? "" : $"\n{description}");
        }

        private bool IsEquipped(Gear gear) => gear != null &&
            (gear.id == progress.weaponId || gear.id == progress.armorId || gear.id == progress.charmId);

        private void RenderWarehouse()
        {
            if (warehouseMaterial.HasValue && StoredQuantity(warehouseMaterial.Value) == 0)
                warehouseMaterial = null;
            RenderStoredItems(true);
            if (warehouseMaterial is CargoKind material)
            {
                Show("Warehouse", CargoStack.MaterialName(material) + $" ×{StoredQuantity(material)}\n\n" + ItemCatalog.Description(material), Back());
                return;
            }
            if (warehouseSupply is CargoKind supply)
            {
                RenderSupplyStorage(supply);
                return;
            }
            if (stockFilter is StockFilter.Supplies or StockFilter.Materials)
            {
                Show("Warehouse", GameText.Get("warehouse.emptyCategory", "Nothing in this category."), Back());
                return;
            }
            Gear item = Selected;
            bool equipped = IsEquipped(item);
            bool packed = item != null && progress.GearPacked(item.id);
            bool tradable = item != null && item.kind != GearKind.BasicTool;
            string summary = GearDetails(item) + "\n\n" + DraftPackLabel() + "\n" + GameText.Get("gear.equipped", "Equipped · {0} / {1} / {2}",
                progress.FindGear(progress.weaponId)?.Label ?? GameText.Ui("Unarmed"),
                progress.FindGear(progress.armorId)?.Label ?? GameText.Ui("Empty"),
                progress.FindGear(progress.charmId)?.Label ?? GameText.Ui("Empty"));
            Show("Warehouse", summary,
                new Command(equipped ? "Unequip" : "Equip", () => Apply(p => CampaignRules.SelectGear(p, equipped ? null : item.id, item.Slot), "Loadout updated."), item != null),
                new Command(GameText.Get(packed ? "warehouse.unpackGear" : "warehouse.packGear",
                        packed ? "Put back in warehouse" : "Put in expedition pack"),
                    () => Apply(p => CampaignRules.PackGear(p, item.id, !packed), "Loadout updated."),
                    item != null && !equipped && (packed || progress.DraftPackUsed < progress.packCapacity)),
                new Command("Sell", () => Confirm(GameText.Get("warehouse.sell", "Sell {0} for {1} Zenn?", item.Label, item.SalePrice),
                    () => Apply(p => CampaignRules.Trade(p, item.id, false), "Gear sold.", Page.Warehouse)), tradable),
                new Command("Dismantle", () => Confirm(GameText.Get("warehouse.dismantle", "Dismantle {0} for {1} parts?", item.Label, item.DismantleYield),
                    () => Apply(p => CampaignRules.Trade(p, item.id, true), "Parts recovered.", Page.Warehouse)), tradable),
                new Command("Request basic tool", () => Apply(CampaignRules.IssueBasicTool, "Basic tool issued."),
                    !progress.warehouse.Exists(gear => gear.kind == GearKind.BasicTool)), Back());
            ShowWarehouseAttack(item);
        }

        private void RenderSupplyStorage(CargoKind kind)
        {
            int stored = CampaignSupplyStorage.Count(progress.StoredSupplies, kind);
            int packed = CampaignSupplyStorage.Count(progress.PackedSupplies, kind);
            int quantity = Mathf.Clamp(transferQuantity, 1, Mathf.Max(1, Mathf.Max(stored, packed)));
            Show("Warehouse", CargoStack.MaterialName(kind) + "\n" +
                GameText.Get("warehouse.supplyAmounts", "Warehouse {0} · packed {1}", stored, packed) + "\n" + DraftPackLabel() + "\n" +
                GameText.Get("warehouse.transferQuantity", "Transfer quantity · {0}", quantity) + "\n\n" + ItemCatalog.Description(kind),
                new Command(GameText.Get("warehouse.packQuantity", "Pack {0}", quantity),
                    () => Apply(p => CampaignSupplyStorage.Move(p, kind, quantity, true), "Loadout updated."),
                    CampaignSupplyStorage.CanMove(progress, kind, quantity, true)),
                new Command(GameText.Get("warehouse.storeQuantity", "Store {0}", quantity),
                    () => Apply(p => CampaignSupplyStorage.Move(p, kind, quantity, false), "Loadout updated."),
                    CampaignSupplyStorage.CanMove(progress, kind, quantity, false)),
                new Command(GameText.Get("warehouse.less", "− Quantity"), () => ChangeTransferQuantity(quantity - 1), quantity > 1),
                new Command(GameText.Get("warehouse.more", "+ Quantity"), () => ChangeTransferQuantity(quantity + 1), quantity < Mathf.Max(stored, packed)), Back());
        }

        private string DraftPackLabel() => GameText.Get("warehouse.packSlots", "Expedition pack · {0}/{1} slots", progress.DraftPackUsed, progress.packCapacity);

        private void ChangeTransferQuantity(int quantity)
        {
            transferQuantity = quantity;
            Render();
        }

        private void RenderInsurance()
        {
            RenderStoredItems(false);
            Gear item = Selected;
            bool offered = item != null && !item.insured && item.Premium > 0;
            Show("Insurance desk", GearDetails(item) + "\n\n" + GameText.Ui("The policy survives evacuation. A death claim consumes it. Retained cargo takes priority."),
                new Command(offered ? GameText.Get("insurance.price", "Insure · {0} Zenn", item.Premium) : "Insure",
                    () => Apply(p => CampaignRules.Insure(p, item.id), "Policy active."),
                    offered && progress.credits >= item.Premium), Back());
        }

        private void RenderBlueprints()
        {
            GearKind[] recipes = ItemCatalog.Current.CraftableGear().ToArray();
            if (!recipe.HasValue || !recipes.Contains(recipe.Value))
                recipe = recipes.Length == 0 ? null : recipes[0];
            ItemListView.Entry[] rows = recipes.Select(kind =>
            {
                ItemCatalog catalog = ItemCatalog.Current;
                bool available = CampaignRules.CanCraft(progress, catalog.Recipe(kind), false);
                return new ItemListView.Entry(new Gear { kind = kind }.Name,
                    GameText.Get(available ? "workshop.canCraft" : "workshop.needMaterials",
                        available ? "Ready to craft" : "Materials needed"), catalog.Icon(kind));
            }).ToArray();
            int selectedRecipe = recipe.HasValue ? Array.IndexOf(recipes, recipe.Value) : -1;
            itemList.Show(GameText.Get("workshop.blueprints", "Blueprints"), rows, selectedRecipe, index =>
            {
                if (recipe == recipes[index])
                    return;
                recipe = recipes[index];
                itemList.Select(index);
                ShowBlueprintSelection();
            }, true);
            if (restoreBlueprintScroll)
            {
                itemList.ScrollPosition = blueprintScroll;
                restoreBlueprintScroll = false;
            }
            ShowBlueprintSelection();
        }

        private void ShowBlueprintSelection()
        {
            Show(GameText.Get("workshop.chooseGear", "Choose equipment"), recipe.HasValue ? GearBlueprintDetails(recipe.Value) :
                GameText.Get("workshop.noBlueprints", "No blueprints are available."),
                new Command(GameText.Get("workshop.reviewRecipe", "Review crafting"), () => Navigate(Page.WorkshopRecipe), recipe.HasValue),
                Back());
            if (recipe.HasValue)
                PresentRecipeCards(recipe.Value);
        }

        private void RenderWorkshopRecipe()
        {
            if (!recipe.HasValue || ItemCatalog.Current.Recipe(recipe.Value) == null)
            {
                page = Page.WorkshopBlueprints;
                RenderBlueprints();
                return;
            }
            GearKind kind = recipe.Value;
            string name = new Gear { kind = kind }.Name;
            Show(GameText.Get("workshop.confirmTitle", "Confirm crafting · {0}", name), GearBlueprintDetails(kind) + IngredientSources(kind),
                CraftCommand(kind, false), CraftCommand(kind, true),
                new Command("Back to blueprints", () => Navigate(Page.WorkshopBlueprints)));
            PresentRecipeCards(kind);
        }

        private static string IngredientSources(GearKind kind)
        {
            ItemCatalog catalog = ItemCatalog.Current;
            ItemCatalog.CraftRecipe recipe = catalog.Recipe(kind);
            if (recipe == null)
                return "";
            return string.Concat(recipe.Requirements(true).Select(requirement =>
            {
                string source = catalog.MaterialSource(requirement.kind);
                return string.IsNullOrEmpty(source) ? "" :
                    "\n" + GameText.Get("workshop.ingredientSource", "{0} · {1}", CargoStack.MaterialName(requirement.kind), source);
            }));
        }

        private static string GearBlueprintDetails(GearKind kind)
        {
            var preview = new Gear { kind = kind };
            string stats = GameText.Get("workshop.previewStats", "Common +0 · ATK {0} / DEF {1} / HP +{2}",
                preview.Attack, preview.Defense, preview.Health);
            string description = $"{ItemCatalog.Description(kind)}\n{stats}";
            string effects = ItemEffectText.Describe(preview);
            if (effects.Length != 0)
                description += $"\n{effects}";
            return description;
        }

        private void RenderWorkshopUpgrade()
        {
            RenderStoredItems(false);
            Gear item = Selected;
            bool canUpgrade = item != null && item.level < item.UpgradeLimit;
            int parts = canUpgrade ? item.UpgradeParts : 0;
            int topUp = canUpgrade ? item.UpgradePremium : 0;
            string upgrade = canUpgrade
                ? GameText.Get("workshop.upgrade", "Upgrade to +{0} / +{1} · {2} parts", item.level + 1, item.UpgradeLimit, parts) +
                  (item.insured ? " · " + GameText.Get("workshop.premium", "{0} Zenn premium top-up", topUp) : "")
                : GameText.Ui("No upgrade available.");
            string description = GearDetails(item) + "\n" + upgrade;
            Show("Upgrade equipment", description,
                new Command("Upgrade selected", () => Confirm(upgrade, () => Apply(p => CampaignRules.Upgrade(p, item.id), "Upgrade saved.", Page.WorkshopUpgrade)),
                    canUpgrade && progress.parts >= parts && progress.credits >= topUp),
                new Command("Craft equipment", () => Navigate(Page.WorkshopBlueprints)), Back());
            ShowUpgradeDescription(description);
            if (canUpgrade && ordinaryRecipe != null)
            {
                SetRecipeBounds((RectTransform)ordinaryRecipe.transform, .44f, 1f, 10f, -28f, ExpandedRecipeTop);
                ordinaryRecipe.gameObject.SetActive(true);
                ordinaryRecipe.PresentUpgrade(progress, item, ledgerZenn == null ? null : ledgerZenn.sprite);
            }
        }

        private Command CraftCommand(GearKind kind, bool extra)
        {
            ItemCatalog.CraftRecipe definition = ItemCatalog.Current.Recipe(kind);
            return new Command(GameText.Get(extra ? "workshop.confirmBoosted" : "workshop.confirmOrdinary",
                    extra ? "Confirm boosted craft" : "Confirm ordinary craft"),
                () => CraftGear(kind, extra),
                CampaignRules.CanCraft(progress, definition, extra));
        }

        private void CraftGear(GearKind kind, bool extra)
        {
            Gear result = null;
            CampaignChange change = Apply(p => CampaignRules.Craft(p, kind, extra, out result),
                "Crafted gear added to the warehouse.", Page.WorkshopRecipe, true);
            if (change != CampaignChange.Applied || craftResult == null)
                return;
            craftedGear = result;
            PresentCraftResult();
            SelectFirstAvailable();
        }

        private void PresentCraftResult()
        {
            craftResultTitle.text = GameText.Get("workshop.craftResult", "Crafting complete");
            craftResultName.text = craftedGear.Label;
            craftResultConfirmLabel.text = GameText.Ui("Confirm");
            ItemCatalog.ShowIcon(craftResultIcon, ItemCatalog.Current.Icon(craftedGear.kind));
            craftResult.SetActive(true);
        }

        private void CloseCraftResult()
        {
            craftedGear = null;
            craftResult.SetActive(false);
            SelectFirstAvailable();
        }

        private void RenderTraining(bool expansion = false)
        {
            int attackCost = CampaignRules.GrowthCost(progress.attackRank);
            int healthCost = CampaignRules.GrowthCost(progress.healthRank);
            int packCost = CampaignRules.PackCost(progress.packCapacity);
            if (!expansion)
            {
                int attackCap = CampaignRules.TrainingCap(true);
                int healthCap = CampaignRules.TrainingCap(false);
                Show(GameText.Get("service.training", "Ability training"),
                    GameText.Get("training.ranks", "Attack rank {0}/{1} · Health rank {2}/{3}", progress.attackRank, attackCap, progress.healthRank, healthCap),
                    new Command(progress.attackRank < attackCap ? GameText.Get("training.attack", "Train attack · {0} XP", attackCost) : "Attack at cap",
                        () => Apply(p => CampaignRules.Train(p, true), "Attack increased."), progress.attackRank < attackCap && progress.experience >= attackCost),
                    new Command(progress.healthRank < healthCap ? GameText.Get("training.health", "Train health · {0} XP", healthCost) : "Health at cap",
                        () => Apply(p => CampaignRules.Train(p, false), "Max health increased."), progress.healthRank < healthCap && progress.experience >= healthCost),
                    Back());
                return;
            }
            PresentExpansionCosts(false);
            Show(GameText.Get("service.expansion", "Slot expansion"), GameText.Get("training.summary",
                    "Field training · ATK +{0} / HP +{1}\nBackpack · {2} slots\nRetained slot · {3}\nRegional stock · {4} straps / {5} heat-resistant cloth / {6} springs",
                    progress.attackRank, progress.healthRank, progress.packCapacity, GameText.Ui(progress.retainUnlocked ? "Unlocked" : "Locked"),
                    progress.straps, progress.heatCloth, progress.springs),
                new Command(progress.packCapacity < 12 ? GameText.Get("training.pack", "Expand pack · {0} cloth", packCost) : "Pack at cap",
                    () => Apply(CampaignRules.Expand, "Backpack expanded."), progress.packCapacity < 12 && progress.cloth >= packCost),
                new Command(GameText.Get("training.unlockRetained", "Unlock retained slot"),
                    () => Apply(CampaignRules.UnlockRetain, "Retained slot unlocked."),
                    !progress.retainUnlocked && progress.cloth >= CampaignRules.RetainCloth && progress.credits >= CampaignRules.RetainCredits),
                new Command("Field pockets", () => Navigate(Page.Pockets)),
                Back());
        }

        private void RenderPockets()
        {
            PresentExpansionCosts(true);
            string trap = progress.trapPocketUnlocked ? "Trap pocket · unlocked" : GameText.Get("training.unlockTrap", "Unlock trap pocket");
            string supply = progress.supplyPocketUnlocked ? "Supply pocket · unlocked" : GameText.Get("training.unlockSupply", "Unlock supply pocket");
            Show("Field pockets", "Picked-up clip traps and dulling powder fill their own pockets first. Each unlocked pocket holds one stack.",
                new Command(trap, () => Apply(p => CampaignRules.UnlockPocket(p, true), "Trap pocket unlocked."),
                    CampaignRules.CanUnlockPocket(progress, true)),
                new Command(supply, () => Apply(p => CampaignRules.UnlockPocket(p, false), "Supply pocket unlocked."),
                    CampaignRules.CanUnlockPocket(progress, false)),
                new Command(GameText.Get("service.expansion", "Slot expansion"), () => Navigate(Page.Expansion)), Back());
        }

        private Command Back() => page == Page.Service || servicePage == Page.Depot
            ? new("Back to depot", () => Navigate(Page.Depot))
            : new(GameText.Get("service.back", "Back to service"), () => Navigate(Page.Service));
        private static void ToTitle() => SceneManager.LoadScene(CampaignFlow.TitleScene);

        private CampaignChange Apply(Func<CampaignProgress, bool> change, string success, Page? target = null, bool selectNew = false)
        {
            CampaignChange result = CampaignFlow.Store.Update(progress.profileId, change);
            Reload();
            if (target.HasValue) page = target.Value;
            if (selectNew && result == CampaignChange.Applied) selected = progress.warehouse.Count - 1;
            notice.text = GameText.Ui(result switch
            {
                CampaignChange.Applied => success,
                CampaignChange.SaveFailed => "Save failed. Choose the action again to retry.",
                _ => "That action is unavailable."
            });
            Render();
            return result;
        }

        private void Confirm(string message, Action action)
        {
            confirmFrom = page;
            confirmationText = message;
            confirmation = action;
            Navigate(Page.Confirm);
        }

        private void Navigate(Page destination)
        {
            if (craftedGear != null)
                return;
            if (page == Page.WorkshopBlueprints && itemList != null)
            {
                blueprintScroll = itemList.ScrollPosition;
                restoreBlueprintScroll = true;
            }
            page = destination;
            notice.text = "";
            Render();
            SelectFirstAvailable();
        }

        private void SelectFirstAvailable()
        {
            if (craftedGear != null)
            {
                craftResultConfirm.Select();
                return;
            }
            if (ShowsItemList && itemList.FocusSelection())
                return;
            EventSystem system = EventSystem.current;
            if (system == null)
                return;
            for (int index = 0; index < commands.Length; index++)
            {
                if (!commands[index].Available)
                    continue;
                system.SetSelectedGameObject(buttons[index].gameObject);
                return;
            }
        }

        private void Show(string name, string summary, params Command[] actions)
        {
            bool showingRecipe = page == Page.WorkshopRecipe || (page == Page.WorkshopBlueprints && recipe.HasValue);
            if (ordinaryRecipe != null)
                ordinaryRecipe.gameObject.SetActive(showingRecipe);
            if (boostedRecipe != null)
                boostedRecipe.gameObject.SetActive(showingRecipe);
            if (!ShowsItemList && itemList != null)
                itemList.Hide();
            GearKind? kind = progress == null ? null : page switch
            {
                Page.Warehouse or Page.Insurance or Page.WorkshopUpgrade => Selected?.kind,
                Page.WorkshopRecipe => recipe,
                _ => null
            };
            ShowItemIcon(ShowsItemList ? null : kind);
            heading.text = GameText.Ui(name);
            details.resizeTextForBestFit = page is not (Page.Service or Page.Departure);
            details.text = GameText.Ui(summary);
            commands = actions;
            HideDepartureSurfaces();
            if (districtPreview != null)
                districtPreview.gameObject.SetActive(page == Page.Departure && progress != null);
            if (districtNavigation != null)
                districtNavigation.SetActive(page == Page.Departure && progress != null);
            if (districtIntroScroll != null)
                districtIntroScroll.gameObject.SetActive(page == Page.Departure && progress != null);
            previewIndex = -1;
            for (int index = 0; index < buttons.Length; index++)
            {
                bool shown = index < actions.Length;
                buttons[index].gameObject.SetActive(shown);
                if (!shown)
                    continue;
                buttons[index].interactable = actions[index].Available;
                labels[index].text = GameText.Ui(actions[index].Label);
            }
        }

        private void ShowItemIcon(GearKind? kind)
        {
            ItemCatalog catalog = ItemCatalog.Current;
            Sprite sprite = kind.HasValue && catalog != null ? catalog.Icon(kind.Value) : null;
            ItemCatalog.ShowIcon(itemIcon, sprite);
            FitDetails(sprite != null && itemIcon != null ? itemIcon.rectTransform.rect.width + 14f : 0f);
        }

        private void FitDetails(float iconPadding)
        {
            RectTransform rect = details.rectTransform;
            Vector2 anchor = rect.anchorMin;
            anchor.x = ShowsItemList ? .44f : detailsLeftAnchor;
            anchor.y = detailsBottomAnchor;
            rect.anchorMin = anchor;
            Vector2 min = rect.offsetMin;
            min.x = ShowsItemList ? 10f : detailsLeftEdge;
            min.y = detailsBottomEdge;
            if (((page is Page.WorkshopRecipe or Page.WorkshopBlueprints && recipe.HasValue) ||
                (page == Page.WorkshopUpgrade && Selected != null && Selected.level < Selected.UpgradeLimit)) && ordinaryRecipe != null)
                min.y = ((RectTransform)ordinaryRecipe.transform).offsetMax.y + 12f;
            rect.offsetMin = min;
            Vector2 max = rect.offsetMax;
            max.x = detailsRightEdge - iconPadding;
            max.y = detailsTopEdge;
            rect.offsetMax = max;
            ApplyPageDetailsLayout();
        }

        private readonly struct Command
        {
            public readonly string Label;
            public readonly Action Execute;
            public readonly bool Available;
            public readonly string Preview;
            public readonly GearKind? PreviewGear;

            public Command(string label, Action execute, bool available = true, string preview = null, GearKind? previewGear = null)
            {
                Label = label;
                Execute = execute;
                Available = available;
                Preview = preview;
                PreviewGear = previewGear;
            }
        }
    }
}
