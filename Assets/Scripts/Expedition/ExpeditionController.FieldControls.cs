using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        private enum FieldPanel { None, Interactions, Controls, Log }

        [SerializeField] private Text fieldHeader;
        [SerializeField] private ServiceRoster serviceRoster;
        private const string QuickPreference = "Dandelion.Expedition.QuickSlot.";
        private static readonly ExpeditionAction[] QuickActions =
            { ExpeditionAction.UseTrial, ExpeditionAction.PlaceTrap, ExpeditionAction.UsePowder };

        private readonly int[] quickBindings = { 0, 1, 2 };
        private int aimSlot = -1;
        private FieldPanel fieldPanel;
        private ExpeditionInteraction[] interactionChoices;
        private int selectedInteraction;
        private Text inspect;
        private Vector2 lastPointer = new(-1f, -1f);
        private Vector2Int pointerCell;
        private ServicePortraitPanel fieldNpc;

        private void InitialiseFieldControls()
        {
            for (int slot = 0; slot < quickBindings.Length; slot++)
                quickBindings[slot] = Mathf.Clamp(PlayerPrefs.GetInt(QuickPreference + slot, slot), 0, QuickActions.Length - 1);
            fastFeedback = PlayerPrefs.GetInt(FeedbackPreference, 0) != 0;

            Canvas canvas = history.GetComponentInParent<Canvas>();
            var tooltip = new GameObject("Enemy inspection", typeof(RectTransform), typeof(Image));
            var panel = (RectTransform)tooltip.transform;
            panel.SetParent(canvas.transform, false);
            panel.anchorMin = new Vector2(.013f, .865f);
            panel.anchorMax = new Vector2(.64f, .919f);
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
            float y = Screen.height > 0 ? screen.y / Screen.height : 0f;
            if (y is < .13f or > .92f)
            {
                HideInspection();
                return false;
            }
            bool click = mouse.leftButton.wasPressedThisFrame;
            bool pointerMoved = (screen - lastPointer).sqrMagnitude > 1f;
            lastPointer = screen;
            Vector3 world = worldCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -worldCamera.transform.position.z));
            pointerCell = turns.Board.Cell(world);
            Vector2Int delta = pointerCell - turns.State.player;
            if (!turns.Board.GroundBounds.Contains((Vector3Int)pointerCell))
            {
                HideInspection();
                return false;
            }
            if (delta != Vector2Int.zero && (click || (aimed && pointerMoved)))
            {
                Vector2Int aimDirection = GridGeometry.Direction(delta);
                if (aimed && direction != aimDirection)
                {
                    direction = aimDirection;
                    Refresh();
                }
                if (click)
                {
                    if (aimed)
                    {
                        if (aimAction == ExpeditionAction.Attack || GridGeometry.Distance(turns.State.player, pointerCell) == 1)
                            Perform(aimAction, aimDirection);
                    }
                    else
                    {
                        direction = aimDirection;
                        SetAim(true);
                    }
                    return true;
                }
            }
            ShowInspection(turns.VisibleEnemyAt(pointerCell));
            return false;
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
            if (enemy.dazedUntilTurn > turns.State.turn)
                statusText += " · Evasion reduced";
            bool targeted = aimed && aimAction == ExpeditionAction.Attack && EnemyFootprint.Hit(enemy, turns.AttackCells(direction));
            string hit = targeted ? $"  •  Hit {100 - evasion}%" : "";
            inspect.text = $"{ExpeditionTurns.Name(enemy.kind)}  •  HP {enemy.health}/{ExpeditionBoard.Health(enemy.kind)}  •  DEF {turns.EnemyDefense(enemy)}" +
                $"  •  EVA {evasion}%  •  {statusText}{hit}";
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
                fieldHeader.text = "EXPEDITION TRIAL";
                return;
            }
            string weapon = state.loadout.weapon?.Label ?? "Unarmed";
            string slide = state.slideTurns > 0 ? $"  •  Slide {state.slideTurns}" : "";
            fieldHeader.text = $"{weapon}  •  ATK {state.Attack} / DEF {state.Defense}{slide}  •  {ShortcutLine()}";
        }

        private IEnumerable<Vector2Int> AimCells()
        {
            if (!aimed)
                return Array.Empty<Vector2Int>();
            if (aimAction == ExpeditionAction.Attack)
                return turns.AttackCells(direction);
            return TargetIsValid() ? new[] { turns.State.player + direction } : Array.Empty<Vector2Int>();
        }

        private bool TargetIsValid() => aimAction switch
        {
            ExpeditionAction.PlaceTrap => turns.CanPlaceTrapAt(turns.State.player + direction),
            ExpeditionAction.UsePowder => turns.CanUsePowderAt(turns.State.player + direction),
            _ => true
        };

        private string AimGuidance()
        {
            string key = aimSlot >= 0 ? (aimSlot + 1).ToString() : aimAction == ExpeditionAction.PlaceTrap ? "T" :
                aimAction == ExpeditionAction.UsePowder ? "G" : "F";
            string action = aimAction == ExpeditionAction.Attack ? "Strike" : ActionLabel(aimAction);
            string validity = TargetIsValid() ? "" : "  •  Invalid target";
            return $"{action}  •  Aim with mouse or directions  •  {key} / Enter / click confirm  •  Esc cancel{validity}";
        }

        private void ShowInteractions()
        {
            ExpeditionInteraction[] choices = turns.AvailableInteractions().ToArray();
            bool npc = choices.Contains(ExpeditionInteraction.Researcher) || choices.Contains(ExpeditionInteraction.Trade);
            if ((!npc && choices.Length <= 1) || turns.State.loadout == null)
            {
                Perform(ExpeditionAction.Interact);
                return;
            }
            OpenFieldPanel(FieldPanel.Interactions);
            interactionChoices = choices;
            selectedInteraction = 0;
            RenderInteractions();
        }

        private void RenderInteractions()
        {
            var text = new StringBuilder("Interact\n\n");
            for (int index = 0; index < interactionChoices.Length; index++)
                text.AppendLine($"{(index == selectedInteraction ? "›" : " ")}  {turns.InteractionLabel(interactionChoices[index])}");
            menuText.text = text.ToString().TrimEnd();
            guidance.text = "↑ ↓ select  •  Enter / E confirm  •  Esc cancel";
            UpdateFieldPortrait(interactionChoices[selectedInteraction]);
        }

        private void UpdateFieldPortrait(ExpeditionInteraction choice)
        {
            if (serviceRoster == null)
                return;
            ServiceRole? role = choice switch
            {
                ExpeditionInteraction.Researcher => ServiceRole.Research,
                ExpeditionInteraction.Trade when turns.State.district == CargoDistrict.Equipment => ServiceRole.Training,
                ExpeditionInteraction.Trade when turns.State.district == CargoDistrict.AfterHours => ServiceRole.Insurance,
                ExpeditionInteraction.Trade => ServiceRole.Warehouse,
                _ => null
            };
            if (fieldNpc == null && role.HasValue)
            {
                Canvas canvas = guidance.GetComponentInParent<Canvas>();
                fieldNpc = ServicePortraitPanel.Create(canvas.transform, guidance.font, new Vector2(.235f, .145f), new Vector2(.765f, .32f));
            }
            if (fieldNpc != null)
            {
                var dialogue = role.HasValue ? serviceRoster.Find(role.Value) : null;
                if (dialogue != null && choice == ExpeditionInteraction.Trade)
                {
                    dialogue = new ServiceDialogue
                    {
                        portrait = dialogue.portrait,
                        speaker = CargoDistricts.Attendant(turns.State.district),
                        introduction = "The cyan threshold holds. Spend four vouchers here for a supply pack and catch your breath.",
                        greeting = "The cyan threshold holds. Four vouchers for a supply pack."
                    };
                }
                fieldNpc.Present(dialogue, choice == ExpeditionInteraction.Researcher || !turns.Current.tradedSupplies);
            }
        }

        private bool UpdateFieldPanel(Keyboard keyboard)
        {
            if (fieldPanel != FieldPanel.None && (keyboard.escapeKey.wasPressedThisFrame || keyboard.f1Key.wasPressedThisFrame ||
                (fieldPanel == FieldPanel.Log && keyboard.lKey.wasPressedThisFrame)))
            {
                CloseFieldPanel();
                Refresh();
                return true;
            }
            if (fieldPanel == FieldPanel.Interactions)
            {
                int count = interactionChoices.Length;
                int previous = selectedInteraction;
                if (keyboard.upArrowKey.wasPressedThisFrame)
                    selectedInteraction = (selectedInteraction + count - 1) % count;
                if (keyboard.downArrowKey.wasPressedThisFrame)
                    selectedInteraction = (selectedInteraction + 1) % count;
                if (selectedInteraction != previous)
                    RenderInteractions();
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)
                    ConfirmInteraction();
                return true;
            }
            if (fieldPanel == FieldPanel.Controls)
            {
                int slot = PressedSlot(keyboard);
                if (slot >= 0)
                    RebindSlot(slot);
                return true;
            }
            if (UpdateLogInput(keyboard))
                return true;
            if (!keyboard.f1Key.wasPressedThisFrame || cargoOpen || map != null)
                return false;
            OpenFieldPanel(FieldPanel.Controls);
            RenderControls();
            return true;
        }

        private void ConfirmInteraction()
        {
            ExpeditionInteraction choice = interactionChoices[selectedInteraction];
            CloseFieldPanel();
            Refresh();
            ApplyPlayerAction(ExpeditionAction.Interact, interaction: choice);
        }

        private void OpenFieldPanel(FieldPanel panel)
        {
            SetAim(false);
            HideInspection();
            fieldPanel = panel;
            menuText.resizeTextForBestFit = true;
            menuText.resizeTextMinSize = 13;
            menuText.resizeTextMaxSize = menuText.fontSize;
            menu.SetActive(true);
        }

        private void CloseFieldPanel()
        {
            if (fieldPanel == FieldPanel.None)
                return;
            fieldPanel = FieldPanel.None;
            menu.SetActive(false);
            menuText.resizeTextForBestFit = false;
            interactionChoices = null;
            if (fieldNpc != null)
                fieldNpc.Present(null, false);
        }

        private void RenderControls()
        {
            menuText.text = "Controls\n" +
                "WASD / arrows move  ·  Space wait\nF or click to aim  ·  Right click / Esc cancel\n" +
                "E interact  ·  M map  ·  Tab backpack\n" +
                "L combat log  ·  F2 feedback speed\n" +
                "Press a number to change its binding:\n" + ShortcutLine();
            guidance.text = "1–3 change shortcut  •  F1 / Esc close";
        }

        private void RebindSlot(int slot)
        {
            quickBindings[slot] = (quickBindings[slot] + 1) % QuickActions.Length;
            PlayerPrefs.SetInt(QuickPreference + slot, quickBindings[slot]);
            PlayerPrefs.Save();
            RenderControls();
        }

        private bool UpdateQuickSlot(Keyboard keyboard)
        {
            int slot = PressedSlot(keyboard);
            if (slot < 0)
                return false;
            if (turns.State.loadout == null)
            {
                if (slot == 0)
                    Perform(ExpeditionAction.UseTrial);
                return slot == 0;
            }
            switch (QuickActions[quickBindings[slot]])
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
                default:
                    history.text = $"No {ActionLabel(QuickActions[quickBindings[slot]]).ToLowerInvariant()} is available for slot {slot + 1}.";
                    break;
            }
            return true;
        }

        private static int PressedSlot(Keyboard keyboard) => keyboard.digit1Key.wasPressedThisFrame ? 0 :
            keyboard.digit2Key.wasPressedThisFrame ? 1 : keyboard.digit3Key.wasPressedThisFrame ? 2 : -1;

        private string ShortcutLine() => $"1 {ActionLabel(QuickActions[quickBindings[0]])}  ·  " +
            $"2 {ActionLabel(QuickActions[quickBindings[1]])}  ·  3 {ActionLabel(QuickActions[quickBindings[2]])}";

        private static string ActionLabel(ExpeditionAction action) => action switch
        {
            ExpeditionAction.PlaceTrap => "Trap",
            ExpeditionAction.UsePowder => "Powder",
            _ => "Trial drink"
        };
    }
}
