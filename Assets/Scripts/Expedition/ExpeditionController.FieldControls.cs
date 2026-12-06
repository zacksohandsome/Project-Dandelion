using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        private enum FieldPanel { None, Interactions, Controls, Log, Sign, Shortcuts, EnemyDetails, PickupReplacement, PlayerDetails, DepartureConfirm }

        [SerializeField] private Text fieldHeader;
        [SerializeField] private ServiceRoster serviceRoster;
        private const string QuickPreference = "Dandelion.Expedition.QuickSlot.";
        private static readonly ExpeditionAction[] LegacyQuickActions =
        {
            ExpeditionAction.UseTrial, ExpeditionAction.PlaceTrap, ExpeditionAction.UsePowder, ExpeditionAction.UseRecoveryPotion,
            ExpeditionAction.UseCounterfeitPotion, ExpeditionAction.UseLifelineTea, ExpeditionAction.UseLikeNewSpray,
            ExpeditionAction.UseRabbitHerb, ExpeditionAction.UseComplaintTape, ExpeditionAction.UseExitLamp,
            ExpeditionAction.UseOversizeWeight, ExpeditionAction.UseBloatedHerring, ExpeditionAction.UseSofteningPowder,
            ExpeditionAction.UseStaticFoamBall
        };

        private ExpeditionAction[] QuickActions = LegacyQuickActions;
        private readonly int[] quickBindings = { 0, 1, 2 };
        private int aimSlot = -1;
        private FieldPanel fieldPanel;
        private InteractionChoice[] interactionChoices;
        private int selectedInteraction;
        private bool fieldItemListOpen;
        private InteractionChoice pendingPickup;
        private (ExpeditionBoard Board, Vector2Int Cell, int Selection)? pickupContinuation;
        private (FieldCargoSlot Slot, int Index, CargoStack Cargo)[] pickupReplacements;
        private int selectedReplacement;
        private Text inspect;
        private Vector2 lastPointer = new(-1f, -1f);
        private Vector2Int pointerCell;
        private bool pointerOverWorld;
        private Vector2Int? inspectedMechanism;
        private ExpeditionTurns.MechanismInspection mechanismInspection;
        private ServicePortraitPanel fieldNpc;
        private int displayedSign;
        [SerializeField] private GameObject supplyPrice;
        [SerializeField] private Text supplyPriceAmount;

        private bool ViewingSupplies => fieldPanel == FieldPanel.Interactions && fieldServiceDetails &&
            interactionChoices[selectedInteraction].Kind == ExpeditionInteraction.Trade;

        private void InitialiseFieldControls()
        {
            QuickActions = LegacyQuickActions.Concat(ItemCatalog.Current.CargoKinds
                .Where(ItemCatalog.Current.IsAuthoredConsumable).OrderBy(kind => (int)kind)
                .Select(kind => FieldConsumable.Action(kind).Value)).ToArray();
            BindMouseControls();
            for (int slot = 0; slot < quickBindings.Length; slot++)
            {
                int previous = Mathf.Clamp(PlayerPrefs.GetInt(QuickPreference + slot, slot), 0, LegacyQuickActions.Length - 1);
                var action = (ExpeditionAction)PlayerPrefs.GetInt(QuickPreference + "Action." + slot, (int)LegacyQuickActions[previous]);
                int index = Array.IndexOf(QuickActions, action);
                quickBindings[slot] = index >= 0 ? index : previous;
            }
            fastFeedback = PlayerPrefs.GetInt(FeedbackPreference, 0) != 0;

            Canvas canvas = history.GetComponentInParent<Canvas>();
            var tooltip = new GameObject("Field inspection", typeof(RectTransform), typeof(Image));
            var panel = (RectTransform)tooltip.transform;
            panel.SetParent(canvas.transform, false);
            panel.anchorMin = new Vector2(.013f, .865f);
            panel.anchorMax = new Vector2(.76f, .919f);
            panel.offsetMin = Vector2.zero;
            panel.offsetMax = Vector2.zero;
            Image background = tooltip.GetComponent<Image>();
            background.color = new Color(.047f, .073f, .088f, .97f);
            background.raycastTarget = false;
            var textObject = new GameObject("Enemy stats", typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)textObject.transform;
            rect.SetParent(panel, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(11f, 0f);
            rect.offsetMax = new Vector2(-10f, 0f);
            inspect = textObject.GetComponent<Text>();
            inspect.font = history.font;
            inspect.fontSize = 16;
            inspect.resizeTextForBestFit = true;
            inspect.resizeTextMinSize = 12;
            inspect.resizeTextMaxSize = 16;
            inspect.color = new Color(.85f, .94f, .96f);
            inspect.alignment = TextAnchor.MiddleLeft;
            inspect.raycastTarget = false;
            tooltip.SetActive(false);
        }

        private bool UpdatePointer()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || worldCamera == null)
                return false;
            if (aimed && mouse.rightButton.wasPressedThisFrame)
            {
                SetAim(false);
                return true;
            }
            Vector2 screen = mouse.position.ReadValue();
            if ((recentLog != null && recentLog.Contains(screen)) || PointerOverUi(screen))
            {
                pointerOverWorld = false;
                RefreshInspection();
                return false;
            }
            float y = Screen.height > 0 ? screen.y / Screen.height : 0f;
            if (y is < .13f or > .92f)
            {
                pointerOverWorld = false;
                RefreshInspection();
                return false;
            }
            bool click = mouse.leftButton.wasPressedThisFrame;
            bool details = mouse.rightButton.wasPressedThisFrame;
            bool pointerMoved = (screen - lastPointer).sqrMagnitude > 1f;
            lastPointer = screen;
            Vector3 world = worldCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -worldCamera.transform.position.z));
            pointerCell = turns.Board.Cell(world);
            Vector2Int delta = pointerCell - turns.State.player;
            if (!turns.Board.GroundBounds.Contains((Vector3Int)pointerCell))
            {
                pointerOverWorld = false;
                RefreshInspection();
                return false;
            }
            pointerOverWorld = pointerMoved || click || details || pointerOverWorld;
            if (details && turns.VisibleEnemyAt(pointerCell) is EnemyProgress enemy)
            {
                OpenEnemyDetails(enemy);
                return true;
            }
            if (click)
            {
                HandleWorldClick(pointerCell);
                return true;
            }
            if (aimed && AimingThrow && pointerMoved && throwOffset != delta)
            {
                throwOffset = delta;
                Refresh();
            }
            else if (aimed && !AimingThrow && pointerMoved && delta != Vector2Int.zero && direction != GridGeometry.Direction(delta))
            {
                direction = GridGeometry.Direction(delta);
                Refresh();
            }
            else if (aimed && pointerMoved)
                DrawCurrentAim();
            RefreshInspection();
            return false;
        }

        private void RefreshInspection(bool redraw = true)
        {
            Vector2Int? previous = inspectedMechanism;
            inspectedMechanism = null;
            mechanismInspection = default;
            if (inMenu || cargoOpen || map != null || fieldPanel != FieldPanel.None || turns.State.result != ExpeditionResult.Exploring)
            {
                HideInspection();
                return;
            }
            EnemyProgress enemy = pointerOverWorld ? turns.VisibleEnemyAt(pointerCell) : null;
            if (!aimed && pausedHazard is Vector2Int hazard && pausedHazardTurn == turns.State.turn &&
                pausedHazardStep is Vector2Int step && GridGeometry.Distance(turns.State.player, step) == 1)
                TryInspectMechanism(hazard);
            if (!inspectedMechanism.HasValue && pointerOverWorld && (!aimed || enemy == null))
                TryInspectMechanism(pointerCell);
            if (inspectedMechanism.HasValue)
            {
                inspect.text = mechanismInspection.Text;
                inspect.transform.parent.gameObject.SetActive(true);
            }
            else
                ShowInspection(enemy);
            if (redraw && previous != inspectedMechanism)
                turns.Board.DrawOverlays(Array.Empty<Vector2Int>(), mousePath, aimed ? null : turns.HeavyPressArea(),
                    turns.MechanismTargets(mechanismInspection));
        }

        private void TryInspectMechanism(Vector2Int cell)
        {
            ExpeditionTurns.MechanismInspection detail = turns.InspectMechanism(cell);
            if (detail.Text == null)
                return;
            inspectedMechanism = cell;
            mechanismInspection = detail;
        }

        private void ShowInspection(EnemyProgress enemy)
        {
            if (enemy == null)
            {
                HideInspection();
                return;
            }
            int evasion = turns.EnemyEvasion(enemy);
            string statusText = enemy.recovering ? "Recovering" : enemy.warning.Count != 0 ? "Charging" :
                enemy.chasing ? "Pursuing" : "Patrolling";
            statusText = GameText.Ui(statusText);
            bool targeted = aimed && aimAction == ExpeditionAction.Attack && EnemyFootprint.Hit(enemy, turns.AttackCells(direction));
            string hit = targeted ? "  •  " + GameText.Get("field.hit", "Hit {0}%", 100 - evasion) : "";
            inspect.text = GameText.Get("field.inspect", "{0}  •  HP {1}/{2}  •  DEF {3}  •  EVA {4}%  •  {5}",
                ExpeditionTurns.Name(enemy.kind), enemy.health, enemy.HealthLimit, turns.EnemyDefense(enemy), evasion, statusText) + hit;
            string summary = StatusSummary(enemy);
            if (!string.IsNullOrEmpty(summary))
                inspect.text += "\n" + summary;
            inspect.transform.parent.gameObject.SetActive(true);
        }

        private void HideInspection() => inspect.transform.parent.gameObject.SetActive(false);

        private void RefreshFieldStatus()
        {
            if (fieldHeader == null)
                return;
            ExpeditionState state = turns.State;
            if (state.loadout == null)
            {
                fieldHeader.text = GameText.Ui("EXPEDITION TRIAL");
                return;
            }
            string weapon = state.loadout.weapon?.Label ?? GameText.Ui("Unarmed");
            fieldHeader.text = weapon;
        }

        private IEnumerable<Vector2Int> AimCells()
        {
            if (!aimed || !TargetIsValid())
                return Array.Empty<Vector2Int>();
            Vector2Int cell = turns.State.player + AimedOffset;
            if (aimAction == ExpeditionAction.Attack)
                return turns.IsAimingTimedTrap ? turns.TimedTrapCells(turns.State.loadout.weapon.kind, cell) : turns.AttackCells(direction);
            return FieldConsumable.Cargo(aimAction) is CargoKind kind ? turns.ConsumableArea(kind, cell) : new[] { cell };
        }

        private void DrawCurrentAim()
        {
            if (!aimed)
            {
                turns.Board.DrawAim(null, null, Array.Empty<Vector2Int>());
                return;
            }
            Vector2Int[] selectable = AimChoices().Distinct().ToArray();
            Vector2Int cell = turns.State.player + AimedOffset;
            if (!AimingThrow && pointerOverWorld && GridGeometry.Direction(pointerCell - turns.State.player) == direction &&
                selectable.Contains(pointerCell))
                cell = pointerCell;
            turns.Board.DrawAim(selectable, selectable.Contains(cell) ? cell : null, AimCells());
        }

        private IEnumerable<Vector2Int> AimChoices()
        {
            Vector2Int origin = turns.State.player;
            int range = AimingThrow ? ItemCatalog.Current.ThrowRange(FieldConsumable.Cargo(aimAction).Value) : 1;
            for (int x = -range; x <= range; x++)
                for (int y = -range; y <= range; y++)
                {
                    var offset = new Vector2Int(x, y);
                    Vector2Int cell = origin + offset;
                    if (offset == Vector2Int.zero || !turns.Board.HasGround(cell) || !TargetIsValid(cell))
                        continue;
                    yield return cell;
                    if (aimAction != ExpeditionAction.Attack || turns.IsAimingTimedTrap)
                        continue;
                    foreach (Vector2Int affected in turns.AttackCells(offset))
                        if (GridGeometry.Direction(affected - origin) == offset)
                            yield return affected;
                }
        }

        private bool TargetIsValid() => TargetIsValid(turns.State.player + AimedOffset);

        private bool TargetIsValid(Vector2Int cell) => aimAction switch
        {
            ExpeditionAction.PlaceTrap => turns.CanPlaceTrapAt(cell),
            ExpeditionAction.UsePowder => turns.CanUsePowderAt(cell),
            ExpeditionAction.Attack => !turns.IsAimingTimedTrap || turns.CanAimTimedTrapAt(cell),
            _ => FieldConsumable.Cargo(aimAction) is not CargoKind kind || turns.CanUseConsumable(kind, cell)
        };

        private string AimGuidance()
        {
            string key = aimSlot >= 0 ? (aimSlot + 1).ToString() : aimAction == ExpeditionAction.PlaceTrap ? "T" :
                aimAction == ExpeditionAction.UsePowder ? "G" : "F";
            string action = aimAction == ExpeditionAction.Attack ? GameText.Ui("Strike") : ActionLabel(aimAction);
            string validity = TargetIsValid() ? "" : "  •  " + (aimAction == ExpeditionAction.PlaceTrap
                ? turns.TrapPlacementMessage(turns.State.player + direction)
                : GameText.Ui("Invalid target"));
            return GameText.Get("field.aim", "{0}  •  Aim with mouse or directions  •  {1} / Enter / click confirm  •  Esc cancel", action, key) + validity;
        }

        private void ShowInteractions() => OpenInteractions(false);

        private void OpenInteractions(bool forceChoice)
        {
            mousePath.Clear();
            InteractionChoice[] choices = InteractionChoices();
            if (choices.Length == 0)
                return;
            if (choices.Length == 1 && choices[0].SignIndex >= 0)
            {
                OpenSign(choices[0].SignIndex);
                return;
            }
            if (choices.Length == 1 && choices[0].Kind == ExpeditionInteraction.Departure)
            {
                OpenDepartureConfirmation();
                return;
            }
            if (!forceChoice && choices.Length == 1 && !IsServiceInteraction(choices[0].Kind))
            {
                if (choices[0].PickupIndex >= 0)
                    PickUp(choices[0]);
                else
                    Perform(ExpeditionAction.Interact);
                return;
            }
            OpenInteractionList(choices, 0);
            if (choices.Length == 1 && IsServiceInteraction(choices[0].Kind))
                OfferFieldService();
        }

        private InteractionChoice[] InteractionChoices()
        {
            int sign = turns.Board.SignAt(turns.State.player, turns.State.player, true);
            IEnumerable<InteractionChoice> choices = turns.GroundLootAt(turns.State.player)
                .Select((pickup, index) => new InteractionChoice(pickup.Kind, pickup.Item, index))
                .Concat(turns.AvailableInteractions().Where(kind => IsServiceInteraction(kind) ||
                    kind is ExpeditionInteraction.HeavyPress or ExpeditionInteraction.Departure)
                    .Select(kind => new InteractionChoice(kind, default, -1)));
            return (sign >= 0 ? choices.Append(new InteractionChoice(default, default, -1, sign)) : choices).ToArray();
        }

        private void OpenInteractionList(InteractionChoice[] choices, int selection)
        {
            interactionChoices = choices;
            selectedInteraction = Mathf.Clamp(selection, 0, choices.Length - 1);
            OpenFieldPanel(FieldPanel.Interactions);
            fieldItemListOpen = cargoList != null;
            if (fieldItemListOpen)
            {
                ((RectTransform)menu.transform).sizeDelta = expandedCargoSize;
                menuText.rectTransform.anchorMin = new Vector2(.49f, menuTextAnchor.y);
                menuText.rectTransform.offsetMin = new Vector2(16f, menuTextOffsetMin.y + 55f);
            }
            RenderInteractions();
        }

        private void RenderInteractions()
        {
            if (fieldServiceActive)
            {
                RenderFieldService();
                return;
            }
            InteractionChoice selected = interactionChoices[selectedInteraction];
            if (fieldItemListOpen)
            {
                Sprite fallback = lootBagMarker != null ? lootBagMarker.sprite : null;
                var rows = interactionChoices.Select(choice =>
                {
                    Sprite icon = PickupIcon(choice.Kind, choice.Item);
                    return new ItemListView.Entry(InteractionChoiceLabel(choice), "",
                        icon == null && choice.PickupIndex >= 0 ? fallback : icon);
                }).ToArray();
                cargoList.Show(GameText.Get("field.lootList", "Available here"), rows, selectedInteraction, index =>
                {
                    if (!FieldReady)
                        return;
                    selectedInteraction = index;
                    RenderInteractions();
                }, false);
                menuText.text = GameText.Get("field.pickupSelection", "Selected\n\n{0}", InteractionChoiceLabel(selected));
            }
            else
            {
                var text = new StringBuilder(GameText.Ui("Interact") + "\n\n");
                for (int index = 0; index < interactionChoices.Length; index++)
                    text.AppendLine($"{(index == selectedInteraction ? "›" : " ")}  {InteractionChoiceLabel(interactionChoices[index])}");
                menuText.text = text.ToString().TrimEnd();
            }
            guidance.text = GameText.Ui("W/S or ↑/↓ select  •  Enter / E confirm  •  Esc cancel");
            if (dialogButtons != null)
                LabelButton(dialogButtons[0], InteractionVerb(selected));

        }

        private Sprite PickupIcon(ExpeditionInteraction source, ExpeditionItemChange item) =>
            source == ExpeditionInteraction.Vouchers ? groundVoucherIcon : item.HasItem ? item.Icon(ItemCatalog.Current) : null;

        private string InteractionChoiceLabel(InteractionChoice choice) =>
            choice.SignIndex >= 0 ? turns.Board.SignName(choice.SignIndex) :
            choice.Item.HasItem ? $"{choice.Item.Name} ×{choice.Item.amount}" : turns.InteractionLabel(choice.Kind);

        private string InteractionVerb(InteractionChoice choice) => choice.SignIndex >= 0 ? GameText.Get("mouse.read", "Read sign") :
            choice.Kind == ExpeditionInteraction.Trade ? GameText.Get("service.viewSupplies", "View supplies") :
            choice.Kind == ExpeditionInteraction.Researcher ? GameText.Get("service.talkResearcher", "Talk to researcher") :
            choice.Kind == ExpeditionInteraction.HeavyPress ? GameText.Get("field.activatePress", "Activate heavy press") :
            choice.Kind == ExpeditionInteraction.Departure ? turns.InteractionLabel(choice.Kind) :
            GameText.Get("mouse.pickup", "Pick up");

        private static bool IsServiceInteraction(ExpeditionInteraction kind) => kind is ExpeditionInteraction.Researcher or ExpeditionInteraction.Trade;

        private readonly struct InteractionChoice
        {
            public readonly ExpeditionInteraction Kind;
            public readonly ExpeditionItemChange Item;
            public readonly int PickupIndex;
            public readonly int SignIndex;

            public InteractionChoice(ExpeditionInteraction kind, ExpeditionItemChange item, int pickupIndex, int signIndex = -1)
            {
                Kind = kind;
                Item = item;
                PickupIndex = pickupIndex;
                SignIndex = signIndex;
            }
        }

        [SerializeField] private ServicePortraitPanel servicePortrait;
        [SerializeField] private RectTransform trialOffer;
        [SerializeField] private Image trialOfferIcon;
        [SerializeField] private ScrollRect trialOfferScroll;
        [SerializeField] private Text trialOfferText;
        private bool fieldServiceActive;
        private bool fieldServiceDetails;
        private int interactionConfirmFrame = -1;
        private readonly int[] fieldDialogueLines = new int[System.Enum.GetValues(typeof(ServiceRole)).Length];

        private ServiceDialogue FindFieldService(ExpeditionInteraction kind)
        {
            ServiceRole role = kind == ExpeditionInteraction.Researcher ? ServiceRole.Research : turns.ShopAttendant;
            return serviceRoster == null ? null : serviceRoster.Find(role);
        }

        private string FieldShopSpeaker(ServiceDialogue dialogue) =>
            turns.State.district != CargoDistrict.Trial && dialogue != null
                ? dialogue.Speaker : GameText.Ui(CargoDistricts.Attendant(turns.State.district));

        private void OfferFieldService()
        {
            turns.ShopSelection = 0;
            fieldServiceActive = true;
            ((RectTransform)menu.transform).sizeDelta = expandedCargoSize;
            RenderFieldService();
        }

        private void RenderFieldService()
        {
            ExpeditionInteraction kind = interactionChoices[selectedInteraction].Kind;
            bool trade = kind == ExpeditionInteraction.Trade;
            string claimBlock = fieldServiceDetails && !trade ? turns.TrialClaimBlock : null;
            if (cargoList != null)
                cargoList.Hide();
            if (trialOffer != null)
                trialOffer.gameObject.SetActive(false);
            menuText.rectTransform.anchorMin = menuTextAnchor;
            menuText.rectTransform.offsetMin = menuTextOffsetMin;
            menuText.rectTransform.offsetMax = menuTextOffsetMax;
            menuText.resizeTextForBestFit = false;
            menuText.gameObject.SetActive(fieldServiceDetails);
            RefreshMouseControls();
            if (dialogButtons != null)
            {
                LabelButton(dialogButtons[0], fieldServiceDetails
                    ? (trade ? GameText.Get("mouse.trade", "Buy supplies") : GameText.Get("mouse.accept", "Accept sample"))
                    : (trade ? InteractionVerb(interactionChoices[selectedInteraction]) :
                        GameText.Get("service.viewSample", "View sample")));
                LabelButton(dialogButtons[1], fieldServiceDetails
                    ? GameText.Get("service.back", "Back to service") : GameText.Get("mouse.close", "Close"));
            }

            if (fieldServiceDetails)
            {
                if (fieldNpc != null)
                    fieldNpc.Hide();
                if (trade && turns.ShopStockCount > 1 && cargoList != null)
                {
                    var stock = Enumerable.Range(0, turns.ShopStockCount).Select(index =>
                    {
                        RegionalSupply supply = turns.SupplyAt(index);
                        string label = supply.quantity > 0 ? $"{CargoStack.MaterialName(supply.item)} ×{supply.quantity}" :
                            GameText.Get("supply.firstAid", "First aid");
                        Sprite icon = supply.quantity > 0 ? ItemCatalog.Current.Icon(supply.item) : null;
                        return new ItemListView.Entry(label, "", icon);
                    }).ToArray();
                    menuText.rectTransform.anchorMin = new Vector2(.49f, menuTextAnchor.y);
                    cargoList.Show(GameText.Get("supply.stock", "Supplies"), stock, turns.ShopSelection, index =>
                    {
                        if (turns.ShopSelection == index)
                            return;
                        turns.ShopSelection = index;
                        RenderFieldService();
                    }, false);
                }
                if (trade)
                    menuText.text = GameText.Get("supply.itemDetails", "{0}\n\n{1}", turns.SupplyName, turns.SupplyDescription);
                else
                    RenderTrialOffer(claimBlock);
                guidance.text = claimBlock == null
                    ? GameText.Get("service.fieldConfirm", "Enter / E confirm  •  Esc back")
                    : GameText.Get("service.fieldBack", "Esc back");
                return;
            }

            ServiceDialogue dialogue = FindFieldService(kind);
            if (dialogue == null || servicePortrait == null)
            {
                menuText.gameObject.SetActive(true);
                menuText.text = turns.InteractionLabel(kind);
                return;
            }

            if (fieldNpc == null)
            {
                fieldNpc = Instantiate(servicePortrait, menu.transform, false);
                var rect = (RectTransform)fieldNpc.transform;
                rect.anchorMin = new Vector2(.025f, .21f);
                rect.anchorMax = new Vector2(.975f, .96f);
                fieldNpc.transform.SetAsFirstSibling();
            }
            int index = (int)dialogue.role;
            Sprite portrait = turns.State.district == CargoDistrict.Trial && trade && dialogue.fieldPortrait != null
                ? dialogue.fieldPortrait : dialogue.portrait;
            string name = trade ? FieldShopSpeaker(dialogue) : dialogue.Speaker;
            fieldNpc.Present(portrait, name, dialogue.Line(fieldDialogueLines[index]), () =>
            {
                fieldDialogueLines[index] = (fieldDialogueLines[index] + 1) % dialogue.LineCount;
                RenderFieldService();
            });
            guidance.text = GameText.Get("service.fieldOpen", "Enter / E open  •  Esc close");
        }

        // 圖片獨立固定在上方，只有較長的說明會捲動。
        private void RenderTrialOffer(string claimBlock)
        {
            ResearchFormula formula = turns.State.researchFormula;
            string description = $"<b>{ResearchSamples.Name(formula)}</b>\n\n" +
                ItemEffectText.Describe(ItemCatalog.Current.Effects(formula)) + "\n" +
                ResearchSamples.Description(formula) + "\n\n" + ResearchSamples.RecoveryNotice +
                (claimBlock == null ? "" : "\n\n" + claimBlock);
            if (trialOffer == null)
            {
                menuText.text = description;
                return;
            }

            menuText.gameObject.SetActive(false);
            ItemCatalog.ShowIcon(cargoIcon, null);
            ItemCatalog.ShowIcon(trialOfferIcon, ItemCatalog.Current.Icon(formula));
            trialOfferText.text = description;
            trialOffer.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(trialOfferScroll.content);
            trialOfferScroll.StopMovement();
            trialOfferScroll.verticalNormalizedPosition = 1f;
        }

        private void BackFieldDialog()
        {
            if (fieldPanel == FieldPanel.None || pendingSave || feedbackBoard != null)
                return;
            if (fieldPanel == FieldPanel.PickupReplacement)
            {
                FinishPickup(false);
                return;
            }
            if (fieldServiceDetails)
            {
                ItemCatalog.ShowIcon(cargoIcon, null);
                fieldServiceDetails = false;
                RenderFieldService();
                return;
            }
            if (fieldServiceActive && interactionChoices.Length > 1)
            {
                fieldServiceActive = false;
                menuText.resizeTextForBestFit = true;
                if (fieldNpc != null)
                    fieldNpc.Hide();
                menuText.gameObject.SetActive(true);
                if (fieldItemListOpen)
                {
                    menuText.rectTransform.anchorMin = new Vector2(.49f, menuTextAnchor.y);
                    menuText.rectTransform.offsetMin = new Vector2(16f, menuTextOffsetMin.y + 55f);
                }
                RefreshMouseControls();
                RenderInteractions();
                return;
            }
            CloseFieldPanel();
            Refresh();
        }

        private bool UpdateFieldPanel(Keyboard keyboard)
        {
            if (fieldPanel != FieldPanel.None && (keyboard.escapeKey.wasPressedThisFrame || keyboard.f1Key.wasPressedThisFrame ||
                (fieldPanel == FieldPanel.PlayerDetails && keyboard.cKey.wasPressedThisFrame) ||
                (fieldPanel == FieldPanel.Log && keyboard.lKey.wasPressedThisFrame)))
            {
                BackFieldDialog();
                return true;
            }
            if (fieldPanel == FieldPanel.Interactions)
            {
                int count = interactionChoices.Length;
                int step = GridKeyboard.MenuStep(keyboard);
                if (step != 0 && !fieldServiceActive)
                {
                    selectedInteraction = (selectedInteraction + count + step) % count;
                    RenderInteractions();
                }
                else if (step != 0 && fieldServiceDetails && interactionChoices[selectedInteraction].Kind == ExpeditionInteraction.Trade &&
                    turns.ShopStockCount > 1)
                {
                    turns.ShopSelection = (turns.ShopSelection + step + turns.ShopStockCount) % turns.ShopStockCount;
                    RenderFieldService();
                }
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)
                    ConfirmInteraction();
                if (ViewingSupplies)
                {
                    if (keyboard.tabKey.wasPressedThisFrame && EventSystem.current != null)
                        EventSystem.current.SetSelectedGameObject(dialogButtons[0].gameObject);
                }
                return true;
            }
            if (fieldPanel == FieldPanel.PickupReplacement)
            {
                int step = GridKeyboard.MenuStep(keyboard);
                if (step != 0)
                {
                    selectedReplacement = (selectedReplacement + pickupReplacements.Length + step) % pickupReplacements.Length;
                    RenderPickupReplacement();
                }
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)
                    FinishPickup(true);
                return true;
            }
            if (fieldPanel == FieldPanel.DepartureConfirm)
            {
                if (keyboard.eKey.wasPressedThisFrame)
                    ConfirmFieldDialog();
                return true;
            }
            if (fieldPanel is FieldPanel.Sign or FieldPanel.Shortcuts)
            {
                if (fieldPanel == FieldPanel.Shortcuts)
                {
                    int slot = PressedSlot(keyboard);
                    if (slot >= 0) { shortcutEditSlot = slot; shortcutEditChoice = quickBindings[slot]; }
                    int step = GridKeyboard.MenuStep(keyboard);
                    if (step != 0) shortcutEditChoice = (shortcutEditChoice + QuickActions.Length + step) % QuickActions.Length;
                    if (step != 0 || slot >= 0) RenderShortcutOptions();
                }
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)
                    ConfirmFieldDialog();
                return true;
            }
            if (fieldPanel == FieldPanel.Controls)
            {
                int slot = PressedSlot(keyboard);
                if (slot >= 0)
                    RebindSlot(slot);
                return true;
            }
            if (fieldPanel is FieldPanel.EnemyDetails or FieldPanel.PlayerDetails)
                return true;
            if (UpdateLogInput(keyboard))
                return true;
            if (turns.State.result != ExpeditionResult.Exploring || !keyboard.f1Key.wasPressedThisFrame || cargoOpen || map != null)
                return false;
            OpenFieldPanel(FieldPanel.Controls);
            RenderControls();
            return true;
        }

        private void ConfirmInteraction()
        {
            if (!FieldReady || interactionConfirmFrame == Time.frameCount)
                return;
            interactionConfirmFrame = Time.frameCount;
            InteractionChoice choice = interactionChoices[selectedInteraction];
            if (IsServiceInteraction(choice.Kind) && !fieldServiceDetails)
            {
                if (!fieldServiceActive)
                    OfferFieldService();
                else
                {
                    fieldServiceDetails = true;
                    RenderFieldService();
                }
                return;
            }
            if (choice.Kind == ExpeditionInteraction.Researcher && turns.TrialClaimBlock != null)
                return;
            if (ViewingSupplies && turns.State.vouchers < turns.SupplyVoucherCost)
            {
                guidance.text = GameText.Get("supply.insufficient", "Not enough supply vouchers.");
                return;
            }
            if (choice.PickupIndex >= 0)
            {
                PickUp(choice);
                return;
            }
            if (choice.Kind == ExpeditionInteraction.Departure && choice.SignIndex < 0)
            {
                CloseFieldPanel();
                OpenDepartureConfirmation();
                return;
            }
            CloseFieldPanel();
            if (choice.SignIndex >= 0)
            {
                OpenSign(choice.SignIndex);
                return;
            }
            Refresh();
            PickUp(choice);
        }

        private void OpenDepartureConfirmation()
        {
            interactionConfirmFrame = Time.frameCount;
            OpenFieldPanel(FieldPanel.DepartureConfirm);
            RenderDepartureConfirmation();
            // 滑鼠與鍵盤共用確認視窗，開啟時以取消為焦點。
            dialogButtons[1].Select();
        }

        private void RenderDepartureConfirmation()
        {
            menuText.text = turns.State.OnFinalFloor
                ? GameText.Get("field.confirmEvacuation", "Evacuate now?")
                : GameText.Get("field.confirmLift", "Take the freight lift to the next floor?");
            guidance.text = GameText.Get("field.confirmDepartureControls", "E confirm  •  Esc cancel");
            LabelButton(dialogButtons[0], turns.InteractionLabel(ExpeditionInteraction.Departure));
        }

        private void PickUp(InteractionChoice choice)
        {
            var replacements = turns.PickupReplacements(choice.Item).ToArray();
            if (choice.PickupIndex < 0 || replacements.Length == 0)
            {
                if (choice.PickupIndex >= 0)
                    CollectAndContinue(choice);
                else
                    ApplyPlayerAction(ExpeditionAction.Interact, interaction: choice.Kind);
                return;
            }

            pendingPickup = choice;
            pickupReplacements = replacements;
            selectedReplacement = 0;
            OpenFieldPanel(FieldPanel.PickupReplacement);
            fieldItemListOpen = cargoList != null;
            if (fieldItemListOpen)
            {
                ((RectTransform)menu.transform).sizeDelta = expandedCargoSize;
                menuText.rectTransform.anchorMin = new Vector2(.49f, menuTextAnchor.y);
            }
            RenderPickupReplacement();
        }

        private void RenderPickupReplacement()
        {
            string title = GameText.Get("field.replaceCargo", "Replace cargo");
            ItemListView.Entry[] rows = pickupReplacements.Select(option =>
            {
                CargoStack cargo = option.Cargo;
                var item = cargo.gear != null ? new ExpeditionItemChange(cargo.gear.kind) :
                    new ExpeditionItemChange(cargo.kind, cargo.quantity);
                string name = option.Slot == FieldCargoSlot.SupplyPocket
                    ? GameText.Get("field.replaceSupplyPocket", "Supply pocket · {0}", item.Name) : item.Name;
                return new ItemListView.Entry(name, $"x{item.amount}", item.Icon(ItemCatalog.Current));
            }).ToArray();
            if (fieldItemListOpen)
                cargoList.Show(title, rows, selectedReplacement, index =>
                {
                    selectedReplacement = index;
                    RenderPickupReplacement();
                }, false);
            int remaining = turns.PickupRemainder(pendingPickup.Item);
            menuText.text = GameText.Get("field.pickupRemainder", "On the ground after packing: {0} ×{1}\n\nLeave behind: {2} {3}",
                pendingPickup.Item.Name, remaining, rows[selectedReplacement].Label, rows[selectedReplacement].Note);
            if (dialogButtons != null && dialogButtons.Length > 0)
                LabelButton(dialogButtons[0], title);
        }

        private void FinishPickup(bool replace)
        {
            if (!FieldReady)
                return;
            InteractionChoice choice = pendingPickup;
            var target = pickupReplacements[selectedReplacement];
            CloseFieldPanel();
            if (replace || turns.PickupRemainder(choice.Item) < choice.Item.amount)
            {
                OpenInteractionList(InteractionChoices(), choice.PickupIndex);
                CollectAndContinue(choice, replace ? (target.Slot, target.Index) : null);
            }
            else
                OpenInteractionList(InteractionChoices(), choice.PickupIndex);
        }

        // 一次確認只拾取一疊。演出結束時從原格重新讀取地上物品。
        private void CollectAndContinue(InteractionChoice choice, (FieldCargoSlot Slot, int Index)? replacement = null)
        {
            pickupContinuation = (turns.Board, turns.State.player, choice.PickupIndex);
            if (!ApplyPlayerAction(ExpeditionAction.Interact, interaction: choice.Kind, pickupIndex: choice.PickupIndex, replacement: replacement))
                pickupContinuation = null;
        }

        private void RefreshSupplyHint()
        {
            Button purchase = dialogButtons[0];
            var rect = (RectTransform)purchase.transform;
            bool hovered = Mouse.current != null && RectTransformUtility.RectangleContainsScreenPoint(rect,
                Mouse.current.position.ReadValue(), purchase.GetComponentInParent<Canvas>().worldCamera);
            bool focused = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == purchase.gameObject;
            guidance.text = !purchase.interactable && (hovered || focused)
                ? GameText.Get("supply.insufficient", "Not enough supply vouchers.")
                : GameText.Get("service.fieldConfirm", "Enter / E confirm  •  Esc back");
        }

        private void OpenFieldPanel(FieldPanel panel)
        {
            SetAim(false);
            HideInspection();
            fieldPanel = panel;
            menuText.resizeTextForBestFit = true;
            menuText.resizeTextMinSize = 13;
            menuText.resizeTextMaxSize = Mathf.Min(18, menuText.fontSize);
            menu.SetActive(true);
            RefreshMouseControls();
        }

        private void CloseFieldPanel()
        {
            if (trialOffer != null)
                trialOffer.gameObject.SetActive(false);
            if (fieldPanel == FieldPanel.None)
                return;
            if (fieldPanel == FieldPanel.Log && logList != null)
            {
                logList.Hide();
                ((RectTransform)menu.transform).sizeDelta = menuSize;
            }
            if (fieldPanel is FieldPanel.Sign or FieldPanel.EnemyDetails or FieldPanel.PlayerDetails)
                ((RectTransform)menu.transform).sizeDelta = menuSize;
            if (fieldItemListOpen)
            {
                fieldItemListOpen = false;
                cargoList.Hide();
                ((RectTransform)menu.transform).sizeDelta = menuSize;
                menuText.rectTransform.anchorMin = menuTextAnchor;
                menuText.rectTransform.offsetMin = menuTextOffsetMin;
                menuText.rectTransform.offsetMax = menuTextOffsetMax;
            }
            if (fieldServiceActive)
            {
                ((RectTransform)menu.transform).sizeDelta = menuSize;
                menuText.gameObject.SetActive(true);
                fieldServiceActive = false;
                fieldServiceDetails = false;
            }
            fieldPanel = FieldPanel.None;
            ItemCatalog.ShowIcon(cargoIcon, null);
            detailedEnemy = null;
            if (signScroll != null)
                signScroll.gameObject.SetActive(false);
            holdUntilReleased = true;
            menu.SetActive(false);
            menuText.resizeTextForBestFit = false;
            interactionChoices = null;
            if (fieldNpc != null)
                fieldNpc.Hide();
            RefreshMouseControls();
        }

        private void RenderControls()
        {
            menuText.text = GameText.Get("field.controls", "Controls\n" +
                "WASD / arrows move  ·  Space wait\nF or click to aim  ·  Right click / Esc cancel\n" +
                "E interact  ·  M map  ·  Tab backpack\n" +
                "L combat log  ·  F2 feedback speed\n" +
                "Press a number to change its binding:\n{0}", ShortcutLine());
            guidance.text = GameText.Ui("1–3 change shortcut  •  F1 / Esc close");
        }

        private void RebindSlot(int slot)
        {
            quickBindings[slot] = (quickBindings[slot] + 1) % QuickActions.Length;
            SaveQuickBinding(slot);
            PlayerPrefs.Save();
            RenderControls();
        }

        private bool UpdateQuickSlot(Keyboard keyboard)
        {
            int slot = PressedSlot(keyboard);
            if (slot < 0)
                return false;
            return ExecuteShortcut(slot);
        }

        private bool ExecuteShortcut(int slot)
        {
            if (turns.State.loadout == null)
            {
                if (slot == 0)
                    Perform(ExpeditionAction.UseTrial);
                return slot == 0;
            }
            ExpeditionAction action = QuickActions[quickBindings[slot]];
            switch (action)
            {
                case ExpeditionAction.UseTrial when turns.State.hasTrialDrink:
                    Perform(ExpeditionAction.UseTrial);
                    break;
                case ExpeditionAction.PlaceTrap when turns.CanPlaceTrap:
                    SetAim(true, ExpeditionAction.PlaceTrap, slot);
                    break;
                case ExpeditionAction.UsePowder when turns.CanUsePowder:
                    SetAim(true, ExpeditionAction.UsePowder, slot);
                    break;
                case ExpeditionAction.UseRecoveryPotion or ExpeditionAction.UseCounterfeitPotion when ShortcutCount(action) > 0:
                    Perform(action);
                    break;
                case var consumable when FieldConsumable.Cargo(consumable).HasValue && ShortcutCount(consumable) > 0:
                    if (FieldConsumable.IsAimed(consumable))
                        SetAim(true, consumable, slot);
                    else
                        Perform(consumable);
                    break;
                default:
                    history.text = GameText.Get("field.noQuickItem", "No {0} is available for slot {1}.",
                        ActionLabel(QuickActions[quickBindings[slot]]).ToLowerInvariant(), slot + 1);
                    break;
            }
            return true;
        }

        private static int PressedSlot(Keyboard keyboard) => keyboard.digit1Key.wasPressedThisFrame ? 0 :
            keyboard.digit2Key.wasPressedThisFrame ? 1 : keyboard.digit3Key.wasPressedThisFrame ? 2 : -1;

        private void SaveQuickBinding(int slot) =>
            PlayerPrefs.SetInt(QuickPreference + "Action." + slot, (int)QuickActions[quickBindings[slot]]);

        private string ShortcutLine() => $"1 {ActionLabel(QuickActions[quickBindings[0]])}  ·  " +
            $"2 {ActionLabel(QuickActions[quickBindings[1]])}  ·  3 {ActionLabel(QuickActions[quickBindings[2]])}";

        private static string ActionLabel(ExpeditionAction action) => GameText.Ui(action switch
        {
            ExpeditionAction.PlaceTrap => "Trap",
            ExpeditionAction.UsePowder => "Powder",
            ExpeditionAction.UseRecoveryPotion or ExpeditionAction.UseCounterfeitPotion => CargoStack.MaterialName(CargoKind.RecoveryPotion),
            _ => FieldConsumable.Cargo(action) is CargoKind kind ? CargoStack.MaterialName(kind) : "Trial drink"
        });
    }
}
