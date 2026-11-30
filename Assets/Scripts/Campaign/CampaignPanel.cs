using System;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel : MonoBehaviour
    {
        private enum Page { Depot, Departure, Warehouse, Insurance, Workshop, Training, Pockets, Confirm }

        [SerializeField] private bool title;
        [SerializeField] private Text heading;
        [SerializeField] private Text ledger;
        [SerializeField] private Text details;
        [SerializeField] private Text notice;
        [SerializeField] private Button[] buttons;
        [SerializeField] private Text[] labels;

        private CampaignProgress progress;
        private CheckpointStatus status;
        private Page page;
        private Page confirmFrom;
        private string confirmationText;
        private Action confirmation;
        private Command[] commands = Array.Empty<Command>();
        private int selected;
        private int recipe;
        private CargoDistrict district = CargoDistrict.Receiving;
        private ExpeditionDifficulty difficulty = ExpeditionDifficulty.Standard;

        private static readonly GearKind[] Recipes =
        {
            GearKind.ServiceTool, GearKind.SalvageTool, GearKind.WorkVest, GearKind.HeatApron, GearKind.CrewBadge, GearKind.LinkCharm
        };

        private void Awake()
        {
            for (int index = 0; index < buttons.Length; index++)
            {
                int command = index;
                buttons[index].onClick.AddListener(() => Invoke(command));
            }
            Reload();
            Render();
        }

        private void Start() => SelectFirstAvailable();

        private void Invoke(int index)
        {
            if (index < commands.Length && commands[index].Available)
                commands[index].Execute();
        }

        private void Reload()
        {
            status = CampaignFlow.Store.Read(out progress);
            selected = progress == null ? 0 : Mathf.Clamp(selected, 0, Mathf.Max(0, progress.warehouse.Count - 1));
        }

        private void Render()
        {
            ledger.text = progress == null ? "" : $"{progress.credits} credits   •   {progress.experience} XP   •   " +
                $"{progress.cloth} cloth   •   {progress.parts} parts   •   {progress.specimens} specimens";
            RenderServiceDialogue();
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
                case Page.Departure: RenderDeparture(); break;
                case Page.Warehouse: RenderWarehouse(); break;
                case Page.Insurance: RenderInsurance(); break;
                case Page.Workshop: RenderWorkshop(); break;
                case Page.Training: RenderTraining(); break;
                case Page.Pockets: RenderPockets(); break;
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
                string recovery = active == null ? "Recover the previous depot profile?" : $"Recover floor {active.floor + 1}, turn {active.turn}?";
                Show("PROJECT DANDELION", summary, new Command("Recover previous save", () => Confirm(recovery, Recover)),
                    new Command("New game", NewGame));
                return;
            }
            Show("PROJECT DANDELION", summary,
                new Command("Continue", Continue, status == CheckpointStatus.Ready),
                new Command("New game", NewGame));
        }

        private void Recover()
        {
            if (CampaignFlow.Store.RestorePrevious())
                Continue();
            else
                notice.text = "Recovery could not be saved. You can retry.";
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
            notice.text = "The new campaign could not be saved.";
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
            string summary = string.IsNullOrEmpty(progress.settlementSummary)
                ? "The dispatcher can send you to the receiving floors." : progress.settlementSummary;
            if (progress.bossUnlocked)
                summary += "\nSalvage research unlocked.";
            if (progress.HasDispatch)
            {
                ExpeditionState active = progress.ActiveRun();
                Show("Receiving depot", $"Dispatch in progress · Floor {active.floor + 1} · Turn {active.turn}",
                    new Command("Continue dispatch", Continue),
                    new Command("Abandon dispatch", () => Confirm("Abandon this dispatch? Insurance and the retained slot will settle as a loss.",
                        () => Apply(CampaignDispatchSave.Abandon, "Dispatch closed.", Page.Depot))),
                    new Command("Title", ToTitle));
                return;
            }
            Show("Receiving depot", summary,
                new Command("Dispatcher", () => Navigate(Page.Departure)),
                new Command("Warehouse", () => Navigate(Page.Warehouse)),
                new Command("Insurance", () => Navigate(Page.Insurance)),
                new Command("Workshop", () => Navigate(Page.Workshop)),
                new Command("Training & storage", () => Navigate(Page.Training)),
                new Command("Replay entry test", () => CampaignFlow.BeginOrientation(progress.profileId, true)),
                new Command("Title", ToTitle));
        }

        private void RenderDeparture()
        {
            ExpeditionLoadout loadout = progress.PrepareLoadout();
            string requirement = CampaignRules.DistrictRequirement(progress, district);
            string availability = requirement != null ? $"Locked · {requirement}" :
                progress.HasCleared(district) ? "Cleared · available for another dispatch" : "Available";
            string summary = $"{CargoDistricts.Name(district)} · {difficulty}\n" +
                $"Weapon  {loadout.weapon?.Label ?? "Unarmed"}\n" +
                $"Armor  {loadout.armor?.Label ?? "Empty"}   /   Charm  {loadout.charm?.Label ?? "Empty"}\n" +
                $"Spare  {progress.FindGear(progress.spareId)?.Label ?? "Empty"}\n" +
                $"HP {loadout.MaxHealth}   •   ATK {loadout.Attack}   •   DEF {loadout.Defense}   •   Pack {loadout.capacity}\n" +
                $"Regional cargo: {CargoStack.MaterialName(CargoDistricts.Specialty(district))}.\n{availability}";
            Show("Dispatcher", summary, new Command("Switch district", () => { district = (CargoDistrict)((int)district % CargoDistricts.Count + 1); Render(); }),
                new Command("Switch difficulty", () => { difficulty = (ExpeditionDifficulty)(((int)difficulty + 1) % 3); Render(); }),
                new Command("Depart", () => CampaignFlow.Depart(progress, district, difficulty), requirement == null),
                new Command("Change loadout", () => Navigate(Page.Warehouse)), Back());
        }

        private Gear Selected => progress.warehouse.Count > 0 ? progress.warehouse[selected] : null;

        private string GearDetails(Gear gear)
        {
            if (gear == null)
                return "The warehouse is empty.";
            string placement = IsEquipped(gear) ? "Equipped" : gear.id == progress.spareId ? "Packed as spare" : "In storage";
            return $"{selected + 1}/{progress.warehouse.Count}   {gear.Label}\n{gear.Slot} · {placement} · {(gear.insured ? "Insured" : "Uninsured")}\n" +
                $"ATK {gear.Attack}   •   DEF {gear.Defense}   •   HP +{gear.Health}   •   Value {gear.Value}" +
                GearEffect(gear);
        }

        private static string GearEffect(Gear gear) => gear.Slot switch
        {
            GearSlot.Armor => $"\nDirect protection {gear.Mitigation(false):P0} / floor hazards {gear.Mitigation(true):P0}",
            GearSlot.Charm when gear.AttackAfterWaiting > 0 => $"\nWait: +{gear.AttackAfterWaiting} damage on the next attack.",
            GearSlot.Charm => $"\nHeavy press chain damage +{gear.ChainBonus:P0}.",
            _ => ""
        };

        private bool IsEquipped(Gear gear) => gear != null &&
            (gear.id == progress.weaponId || gear.id == progress.armorId || gear.id == progress.charmId);

        private void RenderWarehouse()
        {
            Gear item = Selected;
            bool equipped = IsEquipped(item);
            bool spare = item != null && item.id == progress.spareId;
            bool tradable = item != null && item.kind != GearKind.BasicTool;
            string summary = GearDetails(item) + $"\n\nEquipped · {progress.FindGear(progress.weaponId)?.Name ?? "Unarmed"} / " +
                $"{progress.FindGear(progress.armorId)?.Name ?? "Empty"} / {progress.FindGear(progress.charmId)?.Name ?? "Empty"}";
            Show("Warehouse", summary, PreviousGear(), NextGear(),
                new Command(equipped ? "Unequip" : "Equip", () => Apply(p => CampaignRules.SelectGear(p, equipped ? null : item.id, item.Slot), "Loadout updated."), item != null),
                new Command(spare ? "Leave spare at depot" : "Pack as spare", () => Apply(p => CampaignRules.SelectSpare(p, spare ? null : item.id), "Spare updated."), item != null && !equipped),
                new Command("Sell", () => Confirm($"Sell {item.Label} for {item.SalePrice} credits?",
                    () => Apply(p => CampaignRules.Trade(p, item.id, false), "Gear sold.", Page.Warehouse)), tradable),
                new Command("Dismantle", () => Confirm($"Dismantle {item.Label} for {1 + (int)item.rarity + item.level} parts?",
                    () => Apply(p => CampaignRules.Trade(p, item.id, true), "Parts recovered.", Page.Warehouse)), tradable),
                new Command("Request basic tool", () => Apply(CampaignRules.IssueBasicTool, "Basic tool issued."),
                    !progress.warehouse.Exists(gear => gear.kind == GearKind.BasicTool)), Back());
        }

        private void RenderInsurance()
        {
            Gear item = Selected;
            bool offered = item != null && !item.insured && item.Premium > 0;
            Show("Insurance desk", GearDetails(item) + "\n\nThe policy survives evacuation. A death claim consumes it. Retained cargo takes priority.",
                PreviousGear(), NextGear(),
                new Command(offered ? $"Insure · {item.Premium} credits" : "Insure", () => Apply(p => CampaignRules.Insure(p, item.id), "Policy active."),
                    offered && progress.credits >= item.Premium), Back());
        }

        private void RenderWorkshop()
        {
            Gear item = Selected;
            GearKind blueprint = Recipes[recipe];
            string blueprintName = new Gear { kind = blueprint }.Name;
            bool canUpgrade = item != null && item.level < item.UpgradeLimit;
            int parts = canUpgrade ? item.level + 1 : 0;
            int topUp = canUpgrade && item.insured ? item.PremiumAt(item.level + 1) - item.Premium : 0;
            string upgrade = canUpgrade
                ? $"Upgrade to +{item.level + 1} / +{item.UpgradeLimit} · {parts} parts" + (item.insured ? $" · {topUp} credits premium top-up" : "")
                : "No upgrade available.";
            string summary = $"Blueprint · {blueprintName}\n\nOrdinary · 2 parts\n{CampaignRules.Odds(false)}\n" +
                $"Boosted · 2 parts + 1 specimen\n{CampaignRules.Odds(true)}\n\n{GearDetails(item)}\n{upgrade}";
            Show("Workshop", summary,
                new Command("Next blueprint", () => { recipe = (recipe + 1) % Recipes.Length; Render(); }),
                CraftCommand(blueprint, blueprintName, false), CraftCommand(blueprint, blueprintName, true),
                PreviousGear(), NextGear(),
                new Command("Upgrade selected", () => Confirm(upgrade, () => Apply(p => CampaignRules.Upgrade(p, item.id), "Upgrade saved.", Page.Workshop)),
                    canUpgrade && progress.parts >= parts && progress.credits >= topUp), Back());
        }

        private Command CraftCommand(GearKind kind, string name, bool extra) =>
            new(extra ? "Craft with specimen" : "Craft ordinary", () => Confirm(
                $"Craft {name} for 2 parts{(extra ? " and 1 specimen" : "")}?\n{CampaignRules.Odds(extra)}",
                () => Apply(p => CampaignRules.Craft(p, kind, extra), "Crafted gear added to the warehouse.", Page.Workshop, true)),
                progress.parts >= CampaignRules.CraftParts && (!extra || progress.specimens > 0));

        private void RenderTraining()
        {
            int attackCost = CampaignRules.GrowthCost(progress.attackRank);
            int healthCost = CampaignRules.GrowthCost(progress.healthRank);
            int packCost = CampaignRules.PackCost(progress.packCapacity);
            Show("Training & storage", $"Field training · ATK +{progress.attackRank} / HP +{progress.healthRank}\n" +
                $"Backpack · {progress.packCapacity} slots\nRetained slot · {(progress.retainUnlocked ? "Unlocked" : "Locked")}\n" +
                $"Regional stock · {progress.straps} straps / {progress.heatCloth} heat-resistant cloth / {progress.springs} springs",
                new Command(progress.attackRank < 3 ? $"Train attack · {attackCost} XP" : "Attack at cap",
                    () => Apply(p => CampaignRules.Train(p, true), "Attack increased."), progress.attackRank < 3 && progress.experience >= attackCost),
                new Command(progress.healthRank < 3 ? $"Train health · {healthCost} XP" : "Health at cap",
                    () => Apply(p => CampaignRules.Train(p, false), "Max health increased."), progress.healthRank < 3 && progress.experience >= healthCost),
                new Command(progress.packCapacity < 12 ? $"Expand pack · {packCost} cloth" : "Pack at cap",
                    () => Apply(CampaignRules.Expand, "Backpack expanded."), progress.packCapacity < 12 && progress.cloth >= packCost),
                new Command("Unlock retained · 3 cloth + 10 credits", () => Apply(CampaignRules.UnlockRetain, "Retained slot unlocked."),
                    !progress.retainUnlocked && progress.cloth >= CampaignRules.RetainCloth && progress.credits >= CampaignRules.RetainCredits),
                new Command("Field pockets", () => Navigate(Page.Pockets)),
                Back());
        }

        private void RenderPockets()
        {
            string trap = progress.trapPocketUnlocked ? "Trap pocket · unlocked" :
                $"Unlock trap pocket · {CampaignRules.TrapPocketParts} parts + {CampaignRules.PocketCredits} credits";
            string supply = progress.supplyPocketUnlocked ? "Supply pocket · unlocked" :
                $"Unlock supply pocket · {CampaignRules.SupplyPocketCloth} cloth + {CampaignRules.PocketCredits} credits";
            Show("Field pockets", "Picked-up clip traps and dulling powder fill their own pockets first. Each unlocked pocket holds one stack.",
                new Command(trap, () => Apply(p => CampaignRules.UnlockPocket(p, true), "Trap pocket unlocked."),
                    CampaignRules.CanUnlockPocket(progress, true)),
                new Command(supply, () => Apply(p => CampaignRules.UnlockPocket(p, false), "Supply pocket unlocked."),
                    CampaignRules.CanUnlockPocket(progress, false)),
                new Command("Back to training", () => Navigate(Page.Training)), Back());
        }

        private Command PreviousGear() => new("Previous gear", () => SelectGear(-1), progress.warehouse.Count > 1);
        private Command NextGear() => new("Next gear", () => SelectGear(1), progress.warehouse.Count > 1);
        private Command Back() => new("Back to depot", () => Navigate(Page.Depot));
        private static void ToTitle() => SceneManager.LoadScene(CampaignFlow.TitleScene);

        private void SelectGear(int step)
        {
            int count = progress.warehouse.Count;
            selected = (selected + step + count) % count;
            Render();
        }

        private void Apply(Func<CampaignProgress, bool> change, string success, Page? target = null, bool selectNew = false)
        {
            CampaignChange result = CampaignFlow.Store.Update(progress.profileId, change);
            Reload();
            if (target.HasValue) page = target.Value;
            if (selectNew && result == CampaignChange.Applied) selected = progress.warehouse.Count - 1;
            notice.text = result switch
            {
                CampaignChange.Applied => success,
                CampaignChange.SaveFailed => "Save failed. Choose the action again to retry.",
                _ => "That action is unavailable."
            };
            Render();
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
            page = destination;
            notice.text = "";
            Render();
            SelectFirstAvailable();
        }

        private void SelectFirstAvailable()
        {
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
            heading.text = name;
            details.text = summary;
            commands = actions;
            for (int index = 0; index < buttons.Length; index++)
            {
                bool shown = index < actions.Length;
                buttons[index].gameObject.SetActive(shown);
                if (!shown)
                    continue;
                buttons[index].interactable = actions[index].Available;
                labels[index].text = actions[index].Label;
            }
        }

        private readonly struct Command
        {
            public readonly string Label;
            public readonly Action Execute;
            public readonly bool Available;

            public Command(string label, Action execute, bool available = true)
            {
                Label = label;
                Execute = execute;
                Available = available;
            }
        }
    }
}
