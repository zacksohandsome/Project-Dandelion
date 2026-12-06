using System;
using System.Collections.Generic;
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
        private enum Page { Depot, Departure, Warehouse, Insurance, Workshop, WorkshopBlueprints, WorkshopUpgrade, Training, Confirm, AbandonConfirm, Shop, Service, Expansion, WorkshopSupplies, CharacterStatus, Menu, Collection }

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
        [SerializeField] private RectTransform primaryActions;
        [SerializeField] private RectTransform secondaryActions;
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
        private ItemCatalog.MaterialAmount[] confirmationMaterials;
        private Gear confirmationPreviewWeapon;
        private float noticeExpiresAt = float.PositiveInfinity;
        private Color noticeColor;
        private Command[] commands = Array.Empty<Command>();
        private string depotPreviewFooter;
        private int previewIndex = -1;
        private int selected;
        private GearKind? recipe;
        private float blueprintScroll = 1f;
        private bool restoreBlueprintScroll;
        private bool boostedCraft;
        private float contentBottom;
        private Vector2 primaryActionHome;
        private Vector2 listBaseBottom;
        private Vector2 packBaseBottom;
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
            noticeColor = notice.color;
            ConfigureServiceLayout();
            BindSettings();
            detailsRightEdge = details.rectTransform.offsetMax.x;
            detailsTopEdge = details.rectTransform.offsetMax.y;
            detailsBottomAnchor = details.rectTransform.anchorMin.y;
            detailsBottomEdge = details.rectTransform.offsetMin.y;
            detailsLeftAnchor = details.rectTransform.anchorMin.x;
            detailsLeftEdge = details.rectTransform.offsetMin.x;
            details.resizeTextForBestFit = true;
            details.resizeTextMinSize = 12;
            details.resizeTextMaxSize = Mathf.Min(18, details.fontSize);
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
            BindAttackPreview();
            if (craftAttackPreviewButton != null)
                craftAttackPreviewButton.onClick.AddListener(() => OpenAttackPreview(craftPreviewWeapon));
            if (craftResultConfirm != null)
                craftResultConfirm.onClick.AddListener(CloseCraftResult);
            Reload();
            if (!title)
                SelectReturnGuest(CampaignFlow.TakeReturnedDispatch());
            Render();
        }

        private void Start() => SelectFirstAvailable();
        private void OnEnable() => GameText.Changed += Render;
        private void OnDisable() => GameText.Changed -= Render;

        private void LateUpdate()
        {
            if (Time.unscaledTime >= noticeExpiresAt)
                ShowNotice("");
            if (previewWeapon != null && UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                CloseAttackPreview();
            if (craftPreviewWeapon != null && craftDetailsSize != upgradeDetailsScroll.viewport.rect.size)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(upgradeDetailsScroll.content);
                PositionCraftAttackPreview(page == Page.Confirm);
            }
            UpdateCommandPreview();
        }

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
            if (!SettingsOpen && craftedGear == null && previewWeapon == null && index < commands.Length && commands[index].Available)
                commands[index].Execute();
        }

        private void Reload()
        {
            status = CampaignFlow.Store.Read(out progress);
            selected = progress == null ? 0 : Mathf.Clamp(selected, 0, Mathf.Max(0, progress.warehouse.Count - 1));
        }

        private void Render()
        {
            if (previewWeapon != null)
            {
                RenderAttackPreview();
                return;
            }
            if (facility != null)
                facility.text = GameText.Ui("UNDERGROUND RETURNS CENTER");
            ledger.text = title || progress == null ? "" : ledgerZenn == null
                ? GameText.Get("depot.ledgerSimple", "◈ {0} Zenn     ★ {1} XP", progress.credits, progress.experience)
                : GameText.Get("depot.zennLedger", "{0} Zenn   ·   {1} XP", progress.credits, progress.experience);
            UpdateCharacterStatusSurfaces();
            RefreshSettingsEntry();
            if (page != Page.Service && !ShowsReturnGuest && serviceView != null)
                serviceView.Hide();
            RenderServiceBar();
            RenderWarehouseFilters();
            RefreshStorageSurfaces();
            if (page != Page.Collection)
                CloseCollection();
            if (craftedGear != null)
                PresentCraftResult();
            if (page == Page.Confirm)
            {
                if (confirmingQuit)
                {
                    Show(GameText.Get("menu.quit", "Quit game"), confirmationText,
                        new Command("Cancel", () => Navigate(confirmFrom)),
                        new Command(GameText.Get("menu.quit", "Quit game"), confirmation));
                    return;
                }
                Show("Confirm", confirmationText, new Command("Confirm", confirmation), new Command("Cancel", () => Navigate(confirmFrom)));
                ShowConfirmationMaterials();
                if (confirmationMaterials != null)
                    ShowScrollableDetails(details.text);
                ShowCraftAttackPreview(confirmationPreviewWeapon, useHeader: true);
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
                case Page.Warehouse: if (draftPackList != null) RenderStorage(); else RenderWarehouse(); break;
                case Page.Insurance: RenderInsurance(); break;
                case Page.WorkshopBlueprints: RenderBlueprints(); break;
                case Page.WorkshopSupplies: RenderSupplyBlueprints(); break;
                case Page.WorkshopUpgrade: RenderWorkshopUpgrade(); break;
                case Page.Training: RenderTraining(); break;
                case Page.AbandonConfirm: RenderAbandonConfirmation(); break;
                case Page.Shop: RenderShop(); break;
                case Page.Menu: RenderDepotMenu(); break;
                case Page.Collection: RenderCollection(); break;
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
            var mainMenu = new List<Command>
            {
                new(GameText.Get("menu.continue", "Continue game"), Continue, status == CheckpointStatus.Ready),
                new("New game", NewGame),
                new(GameText.Get("settings.title", "Settings"), OpenSettings, settingsPanel != null),
                new(GameText.Get("menu.quit", "Quit game"), ConfirmQuit)
            };
            if (status is CheckpointStatus.Unreadable or CheckpointStatus.Incompatible &&
                CampaignFlow.Store.ReadPrevious(out CampaignProgress previous) == CheckpointStatus.Ready)
            {
                ExpeditionState active = previous.ActiveRun();
                string recovery = active == null ? "Recover the previous depot profile?" :
                    GameText.Get("title.recover", "Recover floor {0}, turn {1}?", active.floor + 1, active.turn);
                mainMenu.Add(new Command("Recover previous save", () => Confirm(recovery, Recover)));
            }
            Show("PROJECT DANDELION", summary, mainMenu.ToArray());
        }

        private void Recover()
        {
            if (CampaignFlow.Store.RestorePrevious())
                Continue();
            else
                ShowNotice("Recovery could not be saved. You can retry.", failure: true);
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
            ShowNotice("The new campaign could not be saved.", failure: true);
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
            var replay = new Command(progress.orientationPassed ? GameText.Get("orientation.replay", "Replay entry test")
                : GameText.Get("orientation.start", "Start entry test"), () => CampaignFlow.BeginOrientation(progress.profileId, progress.orientationPassed),
                preview: "Practice movement, waiting, and using the drop plate to clear the exit.");
            var returnToTitle = new Command("Title", ToTitle, preview: "Return to the title screen.");
            if (HasServiceBar)
            {
                Show("Receiving depot", summary, replay, returnToTitle);
                if (ShowsReturnGuest)
                    PresentReturnGuest();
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
                string status = CampaignRules.DispatchLossLabel(entry.Outcome);
                return new ItemListView.Entry(item.Label, status, icon);
            }).ToArray();
            itemList.Show(GameText.Get("abandon.items", "Dispatch items"), rows, -1, null, false);
            string summary = GameText.Get("abandon.summary",
                "Floor {0} · Turn {1}\n\nLost {2} · Insurance claims {3} · Retained {4}\n\nAbandoning closes this dispatch as a defeat. Remaining unprotected cargo stays in the field.",
                active.floor + 1, active.turn, forecast.Count(entry => entry.Outcome == DispatchLossOutcome.Lost),
                forecast.Count(entry => entry.Outcome == DispatchLossOutcome.Insured), forecast.Count(entry => entry.Outcome == DispatchLossOutcome.Retained));
            Show(GameText.Get("abandon.title", "Abandon this dispatch?"), summary,
                new Command(GameText.Get("abandon.keep", "Keep dispatch"), () => Navigate(Page.Depot)),
                new Command(GameText.Get("abandon.confirm", "Confirm abandon"), AbandonAtDepot));
        }

        private void AbandonAtDepot()
        {
            if (Apply(CampaignDispatchSave.Abandon, "Dispatch closed.", Page.Depot) != CampaignChange.Applied)
                return;
            SelectReturnGuest(progress?.settledDispatch);
            Render();
            SelectFirstAvailable();
        }

        private void RenderDeparture()
        {
            ShowDistrictPreview();
            Show("Dispatcher", districtIntroText == null
                ? $"{CargoDistricts.Name(district)} · {GameText.Ui(difficulty.ToString())}\n\n{DistrictIntroduction(district)}" : "",
                new Command("Switch difficulty", () => { difficulty = (ExpeditionDifficulty)(((int)difficulty + 1) % 3); Render(); }),
                new Command(GameText.Get("service.startDispatch", "Start dispatch"), Depart,
                    !progress.orientationPassed || CampaignRules.DistrictRequirement(progress, district) == null),
                Back());
            ShowDistrictIntroduction();
        }

        private void Depart()
        {
            string failure = CampaignFlow.Depart(progress, district, difficulty);
            if (failure != null)
                ShowNotice(failure, failure: true);
        }

        private Gear Selected => progress.warehouse.Count > 0 ? progress.warehouse[selected] : null;

        private string GearDetails(Gear gear, bool includeWarehousePosition = true)
        {
            if (gear == null)
                return GameText.Ui("The warehouse is empty.");
            string description = ItemCatalog.Description(gear.kind);
            string effects = ItemEffectText.Describe(gear);
            string position = includeWarehousePosition ? $"{selected + 1}/{progress.warehouse.Count}   " : "";
            return position + GameText.Get("gear.statsDetails", "{0}\n{1} · {2} · {3}\nATK {4} · DEF {5} · HP +{6}\nValue {7}",
                gear.Label, GameText.Ui(gear.Slot.ToString()), GearPlacement(gear),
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
            var actions = new List<Command>
            {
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
                    !progress.warehouse.Exists(gear => gear.kind == GearKind.BasicTool))
            };
            if (item?.Slot == GearSlot.Weapon)
                actions.Add(AttackPreviewCommand(item));
            actions.Add(Back());
            Show("Warehouse", summary, actions.ToArray());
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
                ItemCatalog.CraftRecipe candidate = catalog.Recipe(kind);
                bool available = CampaignRules.CanCraft(progress, candidate, boostedCraft && candidate.SupportsBoosted);
                return RecipeListEntry(new Gear { kind = kind }.Name,
                    GameText.Get("workshop.canCraft", "Ready to craft"), catalog.Icon(kind), available);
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
            string title = GameText.Get("workshop.chooseGear", "Choose equipment");
            if (recipe is not GearKind kind)
            {
                Show(title, GameText.Get("workshop.noBlueprints", "No blueprints are available."), Back());
                return;
            }

            ItemCatalog catalog = ItemCatalog.Current;
            ItemCatalog.CraftRecipe definition = catalog.Recipe(kind);
            bool boosted = boostedCraft && definition.SupportsBoosted;
            var gear = new Gear { kind = kind };
            string product = $"{gear.Name} ×1";
            Show(title, product + "\n" + GearBlueprintDetails(kind),
                new Command(GameText.Get("workshop.craftNow", "Craft equipment"),
                    () => ConfirmRecipe(product, definition, boosted, () => CraftGear(kind, boosted), gear: gear),
                    CampaignRules.CanCraft(progress, definition, boosted)), Back());
            PresentCraftCard(catalog.Icon(kind), definition, boosted, gear: true);
            ShowScrollableDetails(details.text);
            ShowCraftAttackPreview(gear, useHeader: false);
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

        private void CraftGear(GearKind kind, bool extra)
        {
            Gear result = null;
            CampaignChange change = Apply(p => CampaignRules.Craft(p, kind, extra, out result),
                "Crafted gear added to the warehouse.", Page.WorkshopBlueprints, true);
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
            if (expansion)
            {
                RenderExpansion();
                return;
            }

            Show(GameText.Get("service.training", "Ability training"), "", Back());
            ItemListView.Entry[] rows =
            {
                TrainingRow(TrainingAbility.Attack, GameText.Get("training.attackName", "Attack")),
                TrainingRow(TrainingAbility.Health, GameText.Get("training.healthName", "Max health")),
                TrainingRow(TrainingAbility.Defense, GameText.Get("training.defenseName", "Defense"))
            };
            expansionCosts.Show(GameText.Get("training.availableXp", "Available XP: {0}", progress.experience), rows, -1, null, true);
        }

        private ItemListView.Entry TrainingRow(TrainingAbility ability, string name)
        {
            int rank = CampaignRules.TrainingRank(progress, ability);
            int cap = CampaignRules.TrainingCap(ability);
            int gain = CampaignRules.TrainingGain(ability);
            string label = GameText.Get("training.abilityRank", "{0}  ·  Lv. {1}/{2}  ·  total +{3}", name, rank, cap, rank * gain);
            if (rank < cap)
                label += "\n" + GameText.Get("training.nextRank", "Next +{0}  ·  {1} XP", gain, CampaignRules.GrowthCost(rank));
            return GrowthRow(label, rank >= cap ? AtGrowthCap() : GameText.Get("training.upgrade", "Upgrade"),
                CampaignRules.CanTrain(progress, ability), () => Apply(p => CampaignRules.Train(p, ability), "Training upgraded."));
        }

        private void RenderExpansion()
        {
            const int maximum = ExpeditionLoadout.MaximumCapacity;
            int capacity = progress.packCapacity;
            int packCost = CampaignRules.PackCost(capacity);
            bool full = capacity >= maximum;
            string pack = full
                ? GameText.Get("training.packCurrent", "Backpack  ·  {0}/{1} slots", capacity, maximum)
                : GameText.Get("training.packNext", "Backpack  ·  {0} → {1} slots (max {2})", capacity, capacity + 1, maximum) +
                    "\n" + ExpansionCost(CargoKind.Cloth, packCost);
            Show(GameText.Get("service.expansion", "Slot expansion"), "", Back());
            ItemListView.Entry[] rows =
            {
                GrowthSection(GameText.Get("training.packSection", "Backpack and retained slot")),
                GrowthRow(pack, full ? AtGrowthCap() : GameText.Get("training.expand", "Expand"),
                    !full && progress.cloth >= packCost, () => Apply(CampaignRules.Expand, "Backpack expanded.")),
                UnlockRow(GameText.Get("training.retainedName", "Retained slot  ·  keeps one stack or piece of gear on defeat"),
                    progress.retainUnlocked, CargoKind.Cloth, CampaignRules.RetainCloth, CampaignRules.RetainCredits,
                    progress.cloth >= CampaignRules.RetainCloth && progress.credits >= CampaignRules.RetainCredits,
                    CampaignRules.UnlockRetain, "Retained slot unlocked."),
                GrowthSection(GameText.Get("training.pocketSection", "Field pockets")),
                UnlockRow(GameText.Get("training.trapName", "Trap pocket  ·  one stack of clip traps, filled first on pickup"),
                    progress.trapPocketUnlocked, CargoKind.Parts, CampaignRules.TrapPocketParts, CampaignRules.PocketCredits,
                    CampaignRules.CanUnlockPocket(progress, true), p => CampaignRules.UnlockPocket(p, true), "Trap pocket unlocked."),
                UnlockRow(GameText.Get("training.supplyName", "Supply pocket  ·  one stack of powder, potions or other field consumables, filled first on pickup"),
                    progress.supplyPocketUnlocked, CargoKind.Cloth, CampaignRules.SupplyPocketCloth, CampaignRules.PocketCredits,
                    CampaignRules.CanUnlockPocket(progress, false), p => CampaignRules.UnlockPocket(p, false), "Supply pocket unlocked.")
            };
            expansionCosts.Show(GameText.Get("training.costs", "Slot requirements"), rows, -1, null, true);
        }

        private ItemListView.Entry UnlockRow(string label, bool unlocked, CargoKind material, int required, int price,
            bool affordable, Func<CampaignProgress, bool> unlock, string success)
        {
            if (!unlocked)
                label += "\n" + ExpansionCost(material, required) + "  ·  " +
                    GameText.Get("training.ownedZenn", "Zenn {0}/{1}", progress.credits, price);
            return GrowthRow(label, unlocked ? GameText.Ui("Unlocked") : GameText.Get("training.unlock", "Unlock"),
                !unlocked && affordable, () => Apply(unlock, success));
        }

        private string ExpansionCost(CargoKind material, int required) =>
            GameText.Get("training.ownedMaterial", "{0} {1}/{2} owned/required",
                CargoStack.MaterialName(material), progress.MaterialQuantity(material), required);

        private static string AtGrowthCap() => GameText.Get("training.atCap", "At maximum");

        private static ItemListView.Entry GrowthSection(string label) => new(label, "", null, isSection: true);

        private ItemListView.Entry GrowthRow(string label, string action, bool available, Action activate) =>
            new(label, action, null, rightNote: true, wrapLabel: true, isAction: true,
                activate: available && !progress.HasDispatch ? activate : null);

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
            ShowNotice(result switch
            {
                CampaignChange.Applied => success,
                CampaignChange.SaveFailed => "Save failed. Choose the action again to retry.",
                _ => "That action is unavailable."
            }, failure: result != CampaignChange.Applied);
            Render();
            return result;
        }

        private void ShowNotice(string message, bool failure = false)
        {
            notice.text = GameText.Ui(message);
            notice.color = !title && failure ? new Color(1f, .54f, .54f) : noticeColor;
            // 成功提示只留兩秒，錯誤等到下一次操作或離開頁面再清除。
            noticeExpiresAt = title || failure || string.IsNullOrEmpty(message) ? float.PositiveInfinity : Time.unscaledTime + 2f;
        }

        private void Confirm(string message, Action action, bool quit = false, ItemCatalog.MaterialAmount[] materials = null,
            Gear previewWeapon = null)
        {
            confirmingQuit = quit;
            confirmFrom = page;
            confirmationText = message;
            confirmation = action;
            confirmationMaterials = materials;
            confirmationPreviewWeapon = previewWeapon;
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
            if (destination == Page.WorkshopBlueprints && page is not (Page.Confirm or Page.WorkshopBlueprints))
                boostedCraft = false;
            page = destination;
            if (destination != Page.Confirm)
            {
                confirmationMaterials = null;
                confirmationPreviewWeapon = null;
            }
            ShowNotice("");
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
            ShowCraftAttackPreview(null, useHeader: false);
            if (upgradeDetailsScroll != null)
                upgradeDetailsScroll.gameObject.SetActive(false);
            details.gameObject.SetActive(true);
            ArrangeServiceActions(actions.Length);
            if (ordinaryRecipe != null)
                ordinaryRecipe.gameObject.SetActive(false);
            if (!ShowsItemList && itemList != null)
                itemList.Hide();
            GearKind? kind = progress == null ? null : page switch
            {
                Page.Warehouse or Page.Insurance or Page.WorkshopUpgrade => Selected?.kind,
                _ => null
            };
            ShowItemIcon(ShowsItemList ? null : kind);
            heading.text = GameText.Ui(name);
            details.resizeTextForBestFit = page is not (Page.Service or Page.Departure);
            commands = actions;
            HideDepartureSurfaces();
            details.text = ShowWarehouseDetails(summary) ? "" : GameText.Ui(summary);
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
            min.y = primaryActions == null ? detailsBottomEdge : contentBottom;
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
