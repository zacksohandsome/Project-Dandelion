using System.Collections.Generic;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        [SerializeField] private ItemListView cargoList;
        [SerializeField] private Vector2 expandedCargoSize = new(760f, 450f);
        [SerializeField] private RectTransform cargoActions;
        [SerializeField] private Button cargoPrimary;
        [SerializeField] private Button cargoRetain;
        [SerializeField] private Button cargoDrop;
        [SerializeField] private Button cargoSupply;
        [SerializeField] private Text cargoPrimaryLabel;
        [SerializeField] private Text cargoRetainLabel;
        [SerializeField] private Text cargoDropLabel;

        private readonly List<CargoRow> cargoRows = new();
        private int cargoIndex;
        private bool selectSupplyAfterTransfer;
        private Vector2 menuSize;
        private Vector2 menuTextAnchor;
        private Vector2 menuTextOffsetMin;
        private Vector2 menuTextOffsetMax;

        private void InitialiseCargoLayout()
        {
            var rect = (RectTransform)menu.transform;
            menuSize = rect.sizeDelta;
            menuTextAnchor = menuText.rectTransform.anchorMin;
            menuTextOffsetMin = menuText.rectTransform.offsetMin;
            menuTextOffsetMax = menuText.rectTransform.offsetMax;
            if (cargoActions != null)
            {
                cargoPrimary.onClick.AddListener(ApplyCargoSelection);
                cargoRetain.onClick.AddListener(RetainCargoSelection);
                cargoDrop.onClick.AddListener(DropCargoSelection);
                if (cargoSupply != null)
                    cargoSupply.onClick.AddListener(TransferCargoToSupplyPocket);
                cargoActions.gameObject.SetActive(false);
            }
        }

        private void SetCargo(bool visible)
        {
            aimed = false;
            holdUntilReleased = true;
            acquiringDirection = false;
            if (!visible)
            {
                CloseCargo();
                Refresh();
                return;
            }
            cargoOpen = true;
            ((RectTransform)menu.transform).sizeDelta = expandedCargoSize;
            menuText.rectTransform.anchorMin = new Vector2(.49f, menuTextAnchor.y);
            menuText.rectTransform.offsetMin = new Vector2(16f, cargoActions != null ? cargoActions.offsetMax.y + 12f : menuTextOffsetMin.y);
            menuText.resizeTextForBestFit = true;
            menuText.resizeTextMinSize = 14;
            menuText.resizeTextMaxSize = 22;
            menu.SetActive(true);
            if (cargoActions != null)
                cargoActions.gameObject.SetActive(true);
            RenderCargo();
            RefreshMouseControls();
        }

        private void CloseCargo()
        {
            cargoOpen = false;
            holdUntilReleased = true;
            ((RectTransform)menu.transform).sizeDelta = menuSize;
            menuText.rectTransform.anchorMin = menuTextAnchor;
            menuText.rectTransform.offsetMin = menuTextOffsetMin;
            menuText.rectTransform.offsetMax = menuTextOffsetMax;
            menuText.resizeTextForBestFit = false;
            ItemCatalog.ShowIcon(cargoIcon, null);
            if (cargoList != null)
                cargoList.Hide();
            if (cargoActions != null)
                cargoActions.gameObject.SetActive(false);
            menu.SetActive(false);
            RefreshMouseControls();
        }

        private void UpdateCargo(Keyboard keyboard)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetCargo(false);
                return;
            }
            int step = GridKeyboard.MenuStep(keyboard);
            if (step != 0)
                SelectCargo(NextCargoRow(cargoIndex, step));
            if (keyboard.eKey.wasPressedThisFrame)
                ApplyCargoSelection();
            else if (keyboard.pKey.wasPressedThisFrame)
                RetainCargoSelection();
            else if (keyboard.zKey.wasPressedThisFrame)
                DropCargoSelection();
            else if (keyboard.xKey.wasPressedThisFrame)
                TransferCargoToSupplyPocket();
        }

        private int NextCargoRow(int from, int step)
        {
            do
            {
                from = (from + cargoRows.Count + step) % cargoRows.Count;
            } while (cargoRows[from].Entry.IsSection);
            return from;
        }

        private void ApplyCargoSelection()
        {
            if (!cargoOpen || !FieldReady)
                return;
            CargoRow row = cargoRows[cargoIndex];
            if (row.Use is ExpeditionAction use)
            {
                SetCargo(false);
                if (FieldConsumable.IsAimed(use))
                    SetAim(true, use);
                else
                    Perform(use);
                return;
            }
            if (!row.HasItem || row.GearSlot == null)
                return;
            bool changed = row.Source switch
            {
                FieldCargoSlot.Equipped => turns.UnequipGear(row.GearSlot.Value),
                FieldCargoSlot.Retained => turns.RearrangeGear((int)row.GearSlot.Value, retain: true),
                FieldCargoSlot.Backpack => turns.RearrangeGear(row.ActionIndex, retain: false),
                _ => false
            };
            FinishCargoAction(changed);
        }

        private void RetainCargoSelection()
        {
            if (cargoOpen && FieldReady && turns.State.loadout.retainUnlocked && cargoRows[cargoIndex].ActionIndex >= 0)
                FinishCargoAction(turns.RearrangeGear(cargoRows[cargoIndex].ActionIndex, retain: true));
        }

        private void DropCargoSelection()
        {
            if (cargoOpen && FieldReady && cargoRows[cargoIndex].HasItem)
            {
                CargoRow row = cargoRows[cargoIndex];
                int index = row.Source == FieldCargoSlot.Backpack ? row.ActionIndex - 3 : row.ActionIndex;
                FinishCargoAction(turns.DropCargo(row.Source, index));
            }
        }

        // 保留背包畫面。若原本那疊全部移入空口袋或合併，完成後選到口袋列。
        private void TransferCargoToSupplyPocket()
        {
            if (!cargoOpen || !FieldReady || SupplyPackIndex(cargoRows[cargoIndex]) is not int index)
                return;
            ExpeditionLoadout loadout = turns.State.loadout;
            int previousCount = loadout.pack.Count;
            bool changed = turns.TransferToSupplyPocket(index);
            selectSupplyAfterTransfer = changed && loadout.pack.Count < previousCount;
            FinishCargoAction(changed);
        }

        private int? SupplyPackIndex(CargoRow row)
        {
            ExpeditionLoadout loadout = turns.State.loadout;
            int index = row.ActionIndex - 3;
            return loadout.supplyPocketUnlocked && row.Source == FieldCargoSlot.Backpack && row.HasItem &&
                index >= 0 && index < loadout.pack.Count && FieldConsumable.FitsSupplyPocket(loadout.pack[index].kind)
                ? index : null;
        }

        private void FinishCargoAction(bool changed)
        {
            if (!changed)
            {
                history.text = GameText.Ui("That cargo action is unavailable.");
                return;
            }
            SaveTurn();
        }

        private void RenderCargo()
        {
            ExpeditionLoadout loadout = turns.State.loadout;
            ItemCatalog catalog = ItemCatalog.Current;
            cargoRows.Clear();
            AddCargoSection(GameText.Get("cargo.sectionEquipped", "Equipped"));
            for (int index = 0; index < 3; index++)
            {
                GearSlot slot = (GearSlot)index;
                Gear gear = loadout.Equipped(slot);
                AddCargoRow(gear == null ? null : CargoStack.ForGear(gear), GameText.Ui(slot.ToString()), index, FieldCargoSlot.Equipped, catalog);
            }
            AddCargoSection(GameText.Get("cargo.pack", "Backpack {0}/{1}", loadout.pack.Count, loadout.capacity));
            for (int index = 0; index < loadout.pack.Count; index++)
                AddCargoRow(loadout.pack[index], "", index + 3, FieldCargoSlot.Backpack, catalog);

            AddCargoSection(GameText.Get("cargo.sectionPockets", "Special slots"));
            int retainedIndex = loadout.retained != null && loadout.pack.Count < loadout.capacity ? loadout.pack.Count + 3 : -1;
            AddCargoRow(loadout.retained, GameText.Ui("Retained"), retainedIndex, FieldCargoSlot.Retained, catalog, loadout.retainUnlocked, canUse: false);
            AddCargoRow(loadout.trapPocket, GameText.Ui("Trap pocket"), -1, FieldCargoSlot.TrapPocket, catalog, loadout.trapPocketUnlocked);
            AddCargoRow(loadout.supplyPocket, GameText.Ui("Supply pocket"), -1, FieldCargoSlot.SupplyPocket, catalog, loadout.supplyPocketUnlocked);

            if (turns.State.hasTrialDrink)
            {
                ResearchFormula formula = turns.State.researchFormula;
                Sprite icon = catalog == null ? null : catalog.Icon(formula);
                string description = ResearchSamples.Description(formula);
                cargoRows.Add(new CargoRow(new ItemListView.Entry(ResearchSamples.Name(formula), GameText.Ui("Trial drink"), icon),
                    ResearchSamples.Describe(formula) + (description.Length == 0 ? "" : $"\n\n{description}") +
                    $"\n\n{ResearchSamples.RecoveryNotice}",
                    -1, FieldCargoSlot.TrialDrink, ExpeditionAction.UseTrial, null, true));
            }

            if (selectSupplyAfterTransfer)
                cargoIndex = cargoRows.FindIndex(row => row.Source == FieldCargoSlot.SupplyPocket);
            selectSupplyAfterTransfer = false;
            cargoIndex = Mathf.Clamp(cargoIndex, 0, cargoRows.Count - 1);
            if (cargoRows[cargoIndex].Entry.IsSection)
                cargoIndex = NextCargoRow(cargoIndex, 1);
            var entries = new ItemListView.Entry[cargoRows.Count];
            for (int i = 0; i < entries.Length; i++)
                entries[i] = cargoRows[i].Entry;
            if (cargoList != null)
                cargoList.Show(GameText.Get("cargo.carried", "Carried items"), entries, cargoIndex, SelectCargo, false);
            SelectCargo(cargoIndex);
        }

        private void AddCargoSection(string name) =>
            cargoRows.Add(new CargoRow(new ItemListView.Entry(name, "", null, isSection: true), "", -1, default, null, null, false));

        private void AddCargoRow(CargoStack stack, string category, int actionIndex, FieldCargoSlot source, ItemCatalog catalog,
            bool unlocked = true, bool canUse = true)
        {
            if (stack == null)
            {
                cargoRows.Add(new CargoRow(new ItemListView.Entry(GameText.Ui(unlocked ? "Empty" : "Locked"), category, null),
                    "", actionIndex, source, null, null, false));
                return;
            }
            Gear gear = stack.gear;
            Sprite icon = catalog == null ? null : gear == null ? catalog.Icon(stack.kind) : catalog.Icon(gear.kind);
            string description = gear == null ? ItemCatalog.Description(stack.kind) : GearCargoDetails(gear);
            ExpeditionAction? use = canUse ? stack.kind switch
            {
                CargoKind.ClipTrap => ExpeditionAction.PlaceTrap,
                CargoKind.DullingPowder => ExpeditionAction.UsePowder,
                CargoKind.RecoveryPotion => ExpeditionAction.UseRecoveryPotion,
                CargoKind.CounterfeitRecoveryPotion => ExpeditionAction.UseCounterfeitPotion,
                _ => FieldConsumable.Action(stack.kind)
            } : null;
            cargoRows.Add(new CargoRow(new ItemListView.Entry(stack.Label, category, icon), description, actionIndex, source, use, gear?.Slot, true));
        }

        private static string GearCargoDetails(Gear gear)
        {
            string stats = GameText.Get("inventory.gearStats", "ATK {0} · DEF {1} · HP +{2}", gear.Attack, gear.Defense, gear.Health);
            string effects = ItemEffectText.Describe(gear);
            string description = ItemCatalog.Description(gear.kind);
            return stats + (effects.Length == 0 ? "" : $"\n{effects}") + (description.Length == 0 ? "" : $"\n\n{description}");
        }

        private void SelectCargo(int index)
        {
            if (cargoRows[index].Entry.IsSection)
                return;
            cargoIndex = index;
            if (cargoList != null)
                cargoList.Select(index);

            CargoRow row = cargoRows[index];
            ItemCatalog.ShowIcon(cargoIcon, row.Entry.Icon);
            Vector2 max = menuTextOffsetMax;
            if (row.Entry.Icon != null && cargoIcon != null)
                max.x -= cargoIcon.rectTransform.rect.width + 12f;
            menuText.rectTransform.offsetMax = max;
            ExpeditionLoadout loadout = turns.State.loadout;
            menuText.text = $"<b>{row.Entry.Label}</b>\n{row.Entry.Note}" + (row.Description.Length == 0 ? "" : "\n\n" + row.Description) +
                "\n\n" + GameText.Get("inventory.loadoutStats", "Loadout · ATK {0} / DEF {1}", loadout.Attack, loadout.Defense);
            if (cargoActions != null)
                ShowCargoActions(row, loadout);
            guidance.text = GameText.Ui("W/S or ↑/↓ select  •  Tab close");
            if (SupplyPackIndex(row) is int packIndex && loadout.SupplyPocketTransferAmount(packIndex) == 0)
                guidance.text += "\n" + (loadout.supplyPocket?.kind == loadout.pack[packIndex].kind
                    ? GameText.Get("cargo.supplyFull", "The supply pocket stack is full.")
                    : GameText.Get("cargo.supplySwapBlocked", "The two stacks cannot fit in the exchanged slots."));
        }

        private void ShowCargoActions(CargoRow row, ExpeditionLoadout loadout)
        {
            bool canEquip = row.GearSlot.HasValue && (row.Source is FieldCargoSlot.Backpack or FieldCargoSlot.Retained);
            bool canUnequip = row.GearSlot.HasValue && row.Source == FieldCargoSlot.Equipped;
            cargoPrimary.gameObject.SetActive(row.Use.HasValue || canEquip || canUnequip);
            cargoPrimary.interactable = !canUnequip || loadout.pack.Count < loadout.capacity;
            cargoPrimaryLabel.text = row.Use.HasValue ? GameText.Get("cargo.useButton", "Use [E]") :
                canUnequip ? GameText.Get("cargo.unequipButton", "Unequip [E]") : GameText.Get("cargo.equipButton", "Equip [E]");
            cargoRetain.gameObject.SetActive(loadout.retainUnlocked && row.ActionIndex >= 0);
            cargoRetainLabel.text = GameText.Get("cargo.retainButton", "Swap with retained [P]");
            cargoDrop.gameObject.SetActive(row.HasItem);
            cargoDropLabel.text = GameText.Get("cargo.dropButton", "Drop on ground [Z]");
            if (cargoSupply != null)
            {
                int? index = SupplyPackIndex(row);
                cargoSupply.gameObject.SetActive(index.HasValue);
                cargoSupply.interactable = index is int packIndex && loadout.SupplyPocketTransferAmount(packIndex) > 0;
                if (index.HasValue)
                    LabelButton(cargoSupply, loadout.supplyPocket == null || loadout.supplyPocket.kind == loadout.pack[index.Value].kind
                        ? GameText.Get("cargo.moveSupply", "Move to supply pocket [X]")
                        : GameText.Get("cargo.swapSupply", "Swap with supply pocket [X]"));
            }
        }

        private readonly struct CargoRow
        {
            public readonly ItemListView.Entry Entry;
            public readonly string Description;
            public readonly int ActionIndex;
            public readonly FieldCargoSlot Source;
            public readonly ExpeditionAction? Use;
            public readonly GearSlot? GearSlot;
            public readonly bool HasItem;

            public CargoRow(ItemListView.Entry entry, string description, int actionIndex, FieldCargoSlot source,
                ExpeditionAction? use, GearSlot? gearSlot, bool hasItem)
            {
                Entry = entry;
                Description = description;
                ActionIndex = actionIndex;
                Source = source;
                Use = use;
                GearSlot = gearSlot;
                HasItem = hasItem;
            }
        }
    }
}
