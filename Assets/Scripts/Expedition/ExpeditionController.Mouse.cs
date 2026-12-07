using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        [SerializeField] private Button[] fieldButtons;
        [SerializeField] private Button[] dialogButtons;
        [SerializeField] private Button[] shortcutButtons;
        [SerializeField] private Image[] shortcutIcons;
        [SerializeField] private ScrollRect signScroll;
        [SerializeField] private Text signHeading;
        [SerializeField] private Text signText;
        [SerializeField] private Button signConfirm;
        [SerializeField] private Vector2 signMenuSize = new(820f, 380f);
        [SerializeField, Min(.05f)] private float mouseStepInterval = .16f;
        private readonly Queue<Vector2Int> mousePath = new();
        private float nextMouseStep;
        private Vector2Int? pausedHazard;
        private Vector2Int? pausedHazardStep;
        private int pausedHazardTurn = -1;
        private int shortcutEditSlot;
        private int shortcutEditChoice;

        private bool FieldReady => !campaignMenuOpen && !inMenu && !pendingSave && feedbackBoard == null &&
            turns.State.result == ExpeditionResult.Exploring;
        private bool TrialMenuActive => inMenu && returnToDepot == null;

        private void BindMouseControls()
        {
            if (fieldButtons == null || fieldButtons.Length == 0)
                return;
            fieldButtons[0].onClick.AddListener(() =>
            {
                if (TrialMenuActive) { configuration = 1 - configuration; RefreshMenu(); RefreshMouseControls(); }
                else if (CanActWithMouse())
                {
                    if (turns.CanActivateHeavyPress && turns.AvailableInteractions().Count() == 1 &&
                        turns.Board.SignAt(turns.State.player, turns.State.player, true) < 0)
                        ApplyPlayerAction(ExpeditionAction.Interact, interaction: ExpeditionInteraction.HeavyPress);
                    else
                        OpenInteractions(true);
                }
            });
            fieldButtons[1].onClick.AddListener(() =>
            {
                if (TrialMenuActive) { difficulty = (ExpeditionDifficulty)(((int)difficulty + 1) % 3); RefreshMenu(); RefreshMouseControls(); }
                else if (CanActWithMouse()) { mousePath.Clear(); Perform(ExpeditionAction.Wait); }
            });
            fieldButtons[2].onClick.AddListener(() =>
            {
                if (TrialMenuActive) { ConfirmStart(); RefreshMouseControls(); }
                else if (CanActWithMouse()) { if (aimed) Perform(aimAction, AimedOffset); else SetAim(true); }
            });
            fieldButtons[3].onClick.AddListener(() => { if (FieldReady && fieldPanel == FieldPanel.None && map == null && turns.State.loadout != null) SetCargo(!cargoOpen); });
            fieldButtons[4].onClick.AddListener(() => { if (map != null) { CloseMap(); Refresh(); } else if (CanActWithMouse()) OpenMap(); });
            fieldButtons[5].onClick.AddListener(LeaveBoard);
            fieldButtons[6].onClick.AddListener(() => { if (CanActWithMouse()) OpenShortcutOptions(); });
            fieldButtons[7].onClick.AddListener(() => { if (pendingSave) SaveTurn(); else if (TrialMenuActive) StartMouseTrial(); });
            dialogButtons[0].onClick.AddListener(ConfirmFieldDialog);
            dialogButtons[1].onClick.AddListener(BackFieldDialog);
            if (playerDetailsButton != null)
                playerDetailsButton.onClick.AddListener(OpenPlayerDetails);
            if (signConfirm != null)
                signConfirm.onClick.AddListener(ConfirmFieldDialog);
            for (int i = 0; i < shortcutButtons.Length; i++)
            {
                int slot = i;
                shortcutButtons[i].onClick.AddListener(() =>
                {
                    if (fieldPanel == FieldPanel.Shortcuts) { shortcutEditSlot = slot; shortcutEditChoice = quickBindings[slot]; RenderShortcutOptions(); }
                    else if (CanActWithMouse()) ExecuteShortcut(slot);
                });
            }
        }

        private bool CanActWithMouse() => FieldReady && !cargoOpen && fieldPanel == FieldPanel.None && map == null;

        private static void LabelButton(Button button, string text) => button.GetComponentInChildren<Text>(true).text = text;

        private void RefreshMouseControls()
        {
            if (fieldButtons == null || fieldButtons.Length == 0)
                return;
            bool loaded = turns?.State?.loadout != null;
            bool playing = !inMenu && turns?.State != null && turns.State.result == ExpeditionResult.Exploring;
            // 回合存檔與演出期間保留同一排操作。FieldReady 仍會擋下新操作，完成後才更新互動內容。
            bool actionsVisible = playing && !cargoOpen && map == null && fieldPanel == FieldPanel.None;
            if (IsOrientation)
            {
                bool showGuide = actionsVisible && !campaignMenuOpen;
                orientationObjective.transform.parent.gameObject.SetActive(showGuide);
                orientationWaypoint.gameObject.SetActive(showGuide);
            }
            if (!actionsVisible)
                fieldButtons[0].gameObject.SetActive(false);
            else if (FieldReady)
                RefreshInteractionButton();
            SetFieldButton(1, actionsVisible, "mouse.wait", "Wait");
            SetFieldButton(2, actionsVisible, aimed ? "mouse.confirm" : "mouse.aim", aimed ? "Confirm" : "Aim [F]");
            SetFieldButton(3, playing && loaded && fieldPanel == FieldPanel.None && map == null, "mouse.pack", "Backpack [Tab]");
            SetFieldButton(4, actionsVisible || map != null, map == null ? "mouse.map" : "mouse.close", map == null ? "Map [M]" : "Close");
            bool leaveVisible = campaignMenuAvailable ? !playing && !pendingSave && !inMenu :
                playing || returnToDepot != null || (!inMenu && turns?.State != null);
            leaveVisible &= !ResultInterruptsMenu && !IsOrientation;
            SetFieldButton(5, leaveVisible, "mouse.leave", "Leave [Q]");
            SetFieldButton(6, actionsVisible && loaded, "mouse.shortcuts", "Shortcuts");
            bool canRetry = pendingSave && savingTurn == null;
            SetFieldButton(7, canRetry || (inMenu && returnToDepot == null), canRetry ? "mouse.retry" : "mouse.start",
                canRetry ? "Retry save" : "Start / continue");
            if (playerDetailsButton != null)
            {
                playerDetailsButton.gameObject.SetActive(actionsVisible);
                LabelButton(playerDetailsButton, GameText.Get("status.playerButton", "Status [C]"));
            }
            if (TrialMenuActive)
            {
                SetFieldButton(0, true, "mouse.switchLayout", "Switch layout");
                SetFieldButton(1, true, "Switch difficulty", "Switch difficulty");
                SetFieldButton(2, true, confirmNew ? "mouse.confirm" : "mouse.newRun", confirmNew ? "Confirm" : "New run");
            }
            bool setting = fieldPanel == FieldPanel.Shortcuts;
            for (int i = 0; i < shortcutButtons.Length; i++)
            {
                ExpeditionAction action = QuickActions[quickBindings[i]];
                bool show = loaded && (actionsVisible || setting);
                shortcutButtons[i].gameObject.SetActive(show);
                if (!show || (!setting && !FieldReady))
                    continue;
                int quantity = ShortcutCount(action);
                LabelButton(shortcutButtons[i], $"{(setting && shortcutEditSlot == i ? "▸ " : "")}{i + 1} · x{quantity}");
                ItemCatalog.ShowIcon(shortcutIcons[i], ShortcutIcon(action));
                if (shortcutIcons[i] != null)
                    shortcutIcons[i].color = new Color(1f, 1f, 1f, quantity == 0 ? .35f : 1f);
            }
            foreach (Button button in dialogButtons)
                button.gameObject.SetActive(fieldPanel is FieldPanel.Interactions or FieldPanel.Shortcuts or FieldPanel.Log or FieldPanel.Controls or
                    FieldPanel.EnemyDetails or FieldPanel.PlayerDetails or FieldPanel.PickupReplacement or FieldPanel.DepartureConfirm);
            dialogButtons[0].interactable = ViewingSupplies ? turns.State.vouchers >= turns.SupplyVoucherCost :
                !fieldServiceDetails || interactionChoices[selectedInteraction].Kind != ExpeditionInteraction.Researcher || turns.TrialClaimBlock == null;
            if (supplyPrice != null)
            {
                supplyPrice.SetActive(ViewingSupplies);
                if (ViewingSupplies)
                    supplyPriceAmount.text = turns.SupplyVoucherCost.ToString();
            }
            dialogButtons[0].gameObject.SetActive(fieldPanel is FieldPanel.Interactions or FieldPanel.Shortcuts or FieldPanel.PickupReplacement or FieldPanel.DepartureConfirm ||
                (fieldPanel == FieldPanel.Sign && signConfirm == null));
            if (signConfirm != null)
                signConfirm.gameObject.SetActive(fieldPanel == FieldPanel.Sign);
            string cancel = fieldPanel == FieldPanel.PickupReplacement ? GameText.Get("field.cancelReplacement", "Keep what fits") :
                fieldPanel == FieldPanel.DepartureConfirm ? GameText.Ui("Cancel") :
                fieldServiceDetails ? GameText.Get("service.back", "Back to service") : GameText.Get("mouse.close", "Close");
            LabelButton(dialogButtons[1], cancel);
        }

        private void RefreshInteractionButton()
        {
            var interactions = turns.AvailableInteractions().ToArray();
            bool sign = turns.Board.SignAt(turns.State.player, turns.State.player, true) >= 0;
            if (sign && interactions.Length == 0)
                SetFieldButton(0, true, "mouse.read", "Read sign");
            else if (!sign && interactions.Length == 1)
            {
                LabelButton(fieldButtons[0], InteractionVerb(new InteractionChoice(interactions[0], default, -1)));
                fieldButtons[0].gameObject.SetActive(true);
            }
            else
                SetFieldButton(0, interactions.Length > 0, "mouse.interact", "Interact [E]");
        }

        private void SetFieldButton(int index, bool visible, string key, string fallback)
        {
            Button button = fieldButtons[index];
            button.gameObject.SetActive(visible);
            LabelButton(button, GameText.Get(key, fallback));
        }

        private bool PointerOverUi(Vector2 position)
        {
            if (fieldButtons != null && fieldButtons.Concat(shortcutButtons).Any(button => button.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint((RectTransform)button.transform, position)))
                return true;
            EventSystem events = EventSystem.current;
            if (events == null)
                return false;
            var results = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = position }, results);
            return results.Any(hit => hit.gameObject.GetComponentInParent<Selectable>() != null);
        }

        private void HandleWorldClick(Vector2Int cell)
        {
            mousePath.Clear();
            Vector2Int current = turns.State.player;
            if (aimed)
            {
                if (AimingThrow)
                {
                    throwOffset = cell - current;
                    if (TargetIsValid())
                        Perform(aimAction, throwOffset);
                    else
                        Refresh();
                }
                else if (cell != current && AimChoices().Contains(cell))
                    Perform(aimAction, GridGeometry.Direction(cell - current));
                return;
            }
            if (cell == current)
            {
                OpenInteractions(true);
                return;
            }
            if (turns.VisibleEnemyAt(cell) != null)
            {
                direction = GridGeometry.Direction(cell - current);
                SetAim(true);
                return;
            }
            if (GridGeometry.Distance(current, cell) == 1 && turns.CanClickStep(cell))
            {
                if (MouseStepHazard(current, cell) is Vector2Int hazard &&
                    (pausedHazard != hazard || pausedHazardStep != cell || pausedHazardTurn != turns.State.turn))
                {
                    PauseBeforeMechanism(cell, hazard);
                    return;
                }
                pausedHazard = null;
                Perform(ExpeditionAction.Move, cell - current);
                return;
            }
            pausedHazard = null;
            FindMousePath(current, cell);
            nextMouseStep = Time.unscaledTime + mouseStepInterval;
            Refresh();
        }

        private void FindMousePath(Vector2Int start, Vector2Int end)
        {
            ExpeditionBoard board = turns.Board;
            if (board.Blocks(end) || (!board.IsDiscovered(turns.Current, end) && !board.IsExposedBorder(turns.Current, end)))
                return;
            Vector2Int delta = end - start;
            int steps = GridGeometry.Distance(start, end);
            Vector2Int previous = start;
            for (int step = 1; step <= steps; step++)
            {
                Vector2Int next = start + Vector2Int.RoundToInt((Vector2)delta * step / steps);
                if (!turns.CanRouteStep(previous, next, next == end))
                    break;
                mousePath.Enqueue(next);
                previous = next;
            }
            if (mousePath.Count == steps)
                return;
            mousePath.Clear();
            var parents = new Dictionary<Vector2Int, Vector2Int> { [start] = start };
            var costs = new Dictionary<Vector2Int, (int Steps, int Deviation)> { [start] = (0, 0) };
            var frontier = new Queue<Vector2Int>();
            frontier.Enqueue(start);
            while (frontier.Count > 0)
            {
                Vector2Int from = frontier.Dequeue();
                var cost = costs[from];
                if (costs.TryGetValue(end, out var destinationCost) && cost.Steps >= destinationCost.Steps)
                    break;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        var to = from + new Vector2Int(x, y);
                        if (to == board.Exit && to != end)
                            continue;
                        Vector2Int relative = to - start;
                        int deviation = cost.Deviation + Mathf.Abs(relative.x * delta.y - relative.y * delta.x);
                        bool known = costs.TryGetValue(to, out var prior);
                        if (known && (prior.Steps < cost.Steps + 1 || prior.Deviation <= deviation))
                            continue;
                        if (!turns.CanRouteStep(from, to, to == end))
                            continue;
                        parents[to] = from;
                        costs[to] = (cost.Steps + 1, deviation);
                        if (!known)
                            frontier.Enqueue(to);
                    }
            }
            if (!parents.ContainsKey(end))
                return;
            var path = new Stack<Vector2Int>();
            for (Vector2Int cell = end; cell != start; cell = parents[cell])
                path.Push(cell);
            foreach (Vector2Int cell in path)
                mousePath.Enqueue(cell);
        }

        private void AdvanceMousePath()
        {
            if (mousePath.Count == 0 || Time.unscaledTime < nextMouseStep)
                return;
            if (StopMousePathForWarning())
            {
                Refresh();
                ShowRouteWarning();
                return;
            }
            Vector2Int old = turns.State.player;
            Vector2Int next = mousePath.Peek();
            if (MouseStepHazard(old, next) is Vector2Int hazard)
            {
                PauseBeforeMechanism(next, hazard);
                return;
            }
            if (!turns.CanRouteStep(old, next, mousePath.Count == 1))
            {
                mousePath.Clear();
                Refresh();
                return;
            }
            int floor = turns.State.floor;
            mousePath.Dequeue();
            nextMouseStep = Time.unscaledTime + mouseStepInterval;
            Perform(ExpeditionAction.Move, next - old);
            if (mousePath.Count > 0 &&
                (turns.State.floor != floor || turns.State.player != next))
            {
                mousePath.Clear();
                if (!pendingSave)
                    Refresh();
            }
        }

        private bool StopMousePathForWarning()
        {
            if (mousePath.Count == 0)
                return false;
            ExpeditionBoard board = turns.Board;
            if (!turns.Current.enemies.Any(enemy => enemy.warning.Exists(cell => board.IsDiscovered(turns.Current, cell))))
                return false;
            mousePath.Clear();
            return true;
        }

        private void ShowRouteWarning()
        {
            SetHistoryItemIcon(null);
            history.text = GameText.Get("field.routeWarning", "Charge warning ahead. Automatic movement stopped.");
        }

        private Vector2Int? MouseStepHazard(Vector2Int from, Vector2Int next)
        {
            if (turns.WillTriggerOnEntry(next))
                return next;
            if (turns.State.slideTurns <= 0 || next == turns.Board.Exit)
                return null;
            Vector2Int landing = next + (next - from);
            return turns.WillTriggerOnEntry(landing) && turns.CanRouteStep(next, landing, true) ? landing : null;
        }

        private void PauseBeforeMechanism(Vector2Int step, Vector2Int hazard)
        {
            mousePath.Clear();
            pausedHazard = hazard;
            pausedHazardStep = step;
            pausedHazardTurn = turns.State.turn;
            Refresh();
            history.text = GameText.Get("field.routeStopped", "Mechanism ahead. Click your next step again or move manually to proceed.");
        }

        private void StartMouseTrial()
        {
            if (checkpointStatus == CheckpointStatus.Ready)
                Continue(saved);
            else if (previous != null)
                RestorePrevious();
            else
                ConfirmStart();
        }

        private void ConfirmFieldDialog()
        {
            switch (fieldPanel)
            {
                case FieldPanel.Interactions: ConfirmInteraction(); break;
                case FieldPanel.PickupReplacement: FinishPickup(true); break;
                case FieldPanel.Sign: CloseFieldPanel(); Refresh(); break;
                case FieldPanel.DepartureConfirm:
                    if (!FieldReady || interactionConfirmFrame == Time.frameCount)
                        break;
                    CloseFieldPanel();
                    ApplyPlayerAction(ExpeditionAction.Interact, interaction: ExpeditionInteraction.Departure);
                    break;
                case FieldPanel.Shortcuts:
                    quickBindings[shortcutEditSlot] = shortcutEditChoice;
                    SaveQuickBinding(shortcutEditSlot);
                    PlayerPrefs.Save();
                    RenderShortcutOptions();
                    break;
            }
        }

        private void OpenSign(int index)
        {
            OpenFieldPanel(FieldPanel.Sign);
            ((RectTransform)menu.transform).sizeDelta = signMenuSize;
            displayedSign = index;
            RenderSign();
        }

        private void RenderSign()
        {
            string name = turns.Board.SignName(displayedSign);
            string message = turns.Board.SignDescription(displayedSign);
            menuText.text = signScroll == null ? name + "\n\n" + message : "";
            if (signScroll != null)
            {
                signScroll.gameObject.SetActive(true);
                if (signHeading != null)
                    signHeading.text = name;
                signText.text = message;
                signScroll.StopMovement();
                LayoutRebuilder.ForceRebuildLayoutImmediate(signScroll.content);
                signScroll.verticalNormalizedPosition = 1f;
            }
            Button confirm = signConfirm != null ? signConfirm : dialogButtons?[0];
            if (confirm != null)
                LabelButton(confirm, GameText.Get("mouse.confirm", "Confirm"));
        }

        private void OpenShortcutOptions()
        {
            shortcutEditSlot = 0;
            shortcutEditChoice = quickBindings[0];
            OpenFieldPanel(FieldPanel.Shortcuts);
            fieldItemListOpen = true;
            ((RectTransform)menu.transform).sizeDelta = expandedCargoSize;
            menuText.rectTransform.anchorMin = new Vector2(.49f, menuTextAnchor.y);
            RenderShortcutOptions();
        }

        private void RenderShortcutOptions()
        {
            var choices = QuickActions.Select(action => new ItemListView.Entry(ShortcutName(action),
                ShortcutCount(action).ToString(), ShortcutIcon(action))).ToArray();
            cargoList.Show(GameText.Get("mouse.shortcuts", "Shortcuts"), choices, shortcutEditChoice, index =>
            {
                shortcutEditChoice = index;
                RenderShortcutOptions();
            }, false);
            menuText.text = GameText.Get("mouse.shortcutSetting", "Slot {0}\n\nSelect an item and apply the binding.", shortcutEditSlot + 1);
            RefreshMouseControls();
            LabelButton(dialogButtons[0], GameText.Get("mouse.bind", "Apply binding"));
        }

        private static CargoKind ShortcutCargo(ExpeditionAction action) => action switch
        {
            ExpeditionAction.PlaceTrap => CargoKind.ClipTrap,
            ExpeditionAction.UsePowder => CargoKind.DullingPowder,
            ExpeditionAction.UseCounterfeitPotion => CargoKind.CounterfeitRecoveryPotion,
            _ => FieldConsumable.Cargo(action) ?? CargoKind.RecoveryPotion
        };

        private static string ShortcutName(ExpeditionAction action) => action == ExpeditionAction.UseTrial
            ? ActionLabel(action) : CargoStack.MaterialName(ShortcutCargo(action));

        private Sprite ShortcutIcon(ExpeditionAction action) => action == ExpeditionAction.UseTrial
            ? ItemCatalog.Current.Icon(turns.State.researchFormula) : ItemCatalog.Current.Icon(ShortcutCargo(action));

        private int ShortcutCount(ExpeditionAction action)
        {
            if (action == ExpeditionAction.UseTrial)
                return turns.State.hasTrialDrink ? 1 : 0;
            ExpeditionLoadout pack = turns.State.loadout;
            CargoKind kind = ShortcutCargo(action);
            return pack.pack.Where(item => item.kind == kind).Sum(item => item.quantity) +
                (pack.trapPocket?.kind == kind ? pack.trapPocket.quantity : 0) + (pack.supplyPocket?.kind == kind ? pack.supplyPocket.quantity : 0);
        }
    }
}
