using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ExpeditionController : MonoBehaviour
    {
        [SerializeField] private ExpeditionBoard[] boards;
        [SerializeField] private ExpeditionBoard[] districtBoards = Array.Empty<ExpeditionBoard>();
        [SerializeField] private ExpeditionBoard[] districtVariants = Array.Empty<ExpeditionBoard>();
        [SerializeField] private ExpeditionTuning tuning;
        [SerializeField] private AttackPattern attack;
        [SerializeField] private AttackPattern thrust;
        [SerializeField] private AttackPattern sweep;
        [SerializeField] private Transform player;
        [SerializeField] private Text status;
        [SerializeField] private Text guidance;
        [SerializeField] private Text history;
        [SerializeField] private Text menuText;
        [SerializeField] private GameObject menu;
        [SerializeField] private AudioSource roomAudio;
        [SerializeField] private AudioClip[] roomClips = Array.Empty<AudioClip>();
        [SerializeField, Range(0, ExpeditionState.MaximumHealth)] private int easyRecovery = 3;

        private ExpeditionTurns turns;
        private IExpeditionSave checkpoint;
        private Action returnToDepot;
        private string dispatchId;
        private ExpeditionLoadout departureLoadout;
        private int departureSeed;
        private ExpeditionDifficulty difficulty = ExpeditionDifficulty.Standard;
        private CheckpointStatus checkpointStatus;
        private ExpeditionState saved;
        private ExpeditionState previous;
        private int configuration;
        private CargoDistrict district;
        private bool inMenu;
        private bool confirmNew;
        private bool pendingSave;
        private bool aimed;
        private ExpeditionAction aimAction;
        private bool holdUntilReleased;
        private Vector2Int direction = Vector2Int.right;
        private float nextMove;
        private bool acquiringDirection;
        private bool cargoOpen;
        private int cargoIndex;
        private IEnumerable<ExpeditionBoard> AllBoards => boards.Concat(districtBoards).Concat(districtVariants);

        public void PrepareDispatch(IExpeditionSave save, string id, ExpeditionLoadout loadout, int layout,
            ExpeditionDifficulty challenge, int seed, Action leave, CargoDistrict cargoDistrict = CargoDistrict.Trial)
        {
            checkpoint = save;
            dispatchId = id;
            departureLoadout = loadout;
            configuration = layout;
            district = cargoDistrict;
            difficulty = challenge;
            departureSeed = seed;
            returnToDepot = leave;
        }

        private void Awake()
        {
            foreach (ExpeditionBoard board in AllBoards)
                board.RememberSpawnCells();
            turns = new ExpeditionTurns(boards, attack, easyRecovery, districtBoards, thrust, sweep, districtVariants, tuning);
            checkpoint ??= ExpeditionCheckpoint.OpenProfile();
            if (returnToDepot == null)
            {
                OpenMenu();
                return;
            }
            if (departureLoadout != null)
            {
                turns.Start(configuration, difficulty, departureSeed, dispatchId, departureLoadout, district);
                EnterBoard();
                SaveTurn();
                return;
            }
            if (checkpoint.Read(out ExpeditionState resume) == CheckpointStatus.Ready && turns.TryRestore(resume))
            {
                EnterBoard();
                return;
            }
            OpenMenu();
            menuText.text = "The dispatch checkpoint could not be loaded. Press Q to return to the depot.";
            guidance.text = "Q depot";
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !Application.isFocused)
                return;
            if (inMenu)
            {
                if (returnToDepot != null)
                {
                    if (keyboard.qKey.wasPressedThisFrame)
                        LeaveBoard();
                    return;
                }
                UpdateMenu(keyboard);
                return;
            }
            if (pendingSave)
            {
                if (keyboard.rKey.wasPressedThisFrame)
                    SaveTurn();
                if (keyboard.qKey.wasPressedThisFrame)
                    LeaveBoard();
                return;
            }
            if (keyboard.qKey.wasPressedThisFrame)
            {
                LeaveBoard();
                return;
            }
            if (turns.State.result != ExpeditionResult.Exploring)
                return;
            if (turns.State.loadout != null && keyboard.tabKey.wasPressedThisFrame)
            {
                SetCargo(!cargoOpen);
                return;
            }
            if (cargoOpen)
            {
                UpdateCargo(keyboard);
                return;
            }

            Vector2Int movement = GridKeyboard.Direction(keyboard);
            if (movement == Vector2Int.zero)
            {
                holdUntilReleased = false;
                acquiringDirection = false;
            }
            if (aimed)
            {
                UpdateAim(keyboard, movement);
                return;
            }
            if (keyboard.fKey.wasPressedThisFrame)
            {
                SetAim(true);
                return;
            }
            if (keyboard.tKey.wasPressedThisFrame && turns.CanPlaceTrap)
            {
                SetAim(true, ExpeditionAction.PlaceTrap);
                return;
            }
            if (keyboard.gKey.wasPressedThisFrame && turns.CanUsePowder)
            {
                SetAim(true, ExpeditionAction.UsePowder);
                return;
            }
            if (keyboard.spaceKey.wasPressedThisFrame || keyboard.numpad5Key.wasPressedThisFrame)
            {
                Perform(ExpeditionAction.Wait);
                return;
            }
            if (keyboard.eKey.wasPressedThisFrame)
            {
                Perform(ExpeditionAction.Interact);
                return;
            }
            if (keyboard.digit1Key.wasPressedThisFrame)
            {
                Perform(ExpeditionAction.UseTrial);
                return;
            }
            if (movement == Vector2Int.zero || holdUntilReleased)
                return;

            if (!acquiringDirection)
            {
                acquiringDirection = true;
                nextMove = Time.unscaledTime + 0.045f;
            }
            if (Time.unscaledTime < nextMove)
                return;

            direction = movement;
            foreach (EnemyProgress enemy in turns.Current.enemies)
            {
                if (enemy.health > 0 && EnemyFootprint.Occupies(enemy, turns.State.player + movement))
                    holdUntilReleased = true;
            }
            nextMove = Time.unscaledTime + 0.13f;
            Perform(ExpeditionAction.Move, movement);
        }

        private void LeaveBoard()
        {
            if (returnToDepot == null)
                OpenMenu();
            else
                returnToDepot();
        }

        private void SetCargo(bool visible)
        {
            cargoOpen = visible;
            aimed = false;
            holdUntilReleased = true;
            acquiringDirection = false;
            menu.SetActive(visible);
            if (visible)
                RenderCargo();
            else
                Refresh();
        }

        private void UpdateCargo(Keyboard keyboard)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetCargo(false);
                return;
            }
            ExpeditionLoadout loadout = turns.State.loadout;
            int last = 2 + loadout.pack.Count;
            if (loadout.retained != null && loadout.pack.Count < loadout.capacity)
                last++;
            if (keyboard.upArrowKey.wasPressedThisFrame) cargoIndex = (cargoIndex + last) % (last + 1);
            if (keyboard.downArrowKey.wasPressedThisFrame) cargoIndex = (cargoIndex + 1) % (last + 1);
            RenderCargo();
            bool retain = keyboard.pKey.wasPressedThisFrame;
            bool discard = keyboard.deleteKey.wasPressedThisFrame;
            if (!retain && !discard && !keyboard.eKey.wasPressedThisFrame)
                return;
            if (!turns.RearrangeGear(cargoIndex, retain, discard))
            {
                history.text = "That cargo action is unavailable.";
                return;
            }
            cargoOpen = false;
            menu.SetActive(false);
            SaveTurn();
        }

        private void RenderCargo()
        {
            ExpeditionLoadout loadout = turns.State.loadout;
            int count = 3 + loadout.pack.Count + (loadout.retained != null && loadout.pack.Count < loadout.capacity ? 1 : 0);
            cargoIndex = Mathf.Clamp(cargoIndex, 0, count - 1);
            int top = Mathf.Clamp(cargoIndex - 1, 0, Mathf.Max(0, count - 4));
            var text = new System.Text.StringBuilder($"Backpack {loadout.pack.Count}/{loadout.capacity}\n");
            for (int index = top; index < Mathf.Min(count, top + 4); index++)
            {
                string label = index < 3 ? $"{(GearSlot)index} · {loadout.Equipped((GearSlot)index)?.Label ?? "empty"}" :
                    index - 3 < loadout.pack.Count ? loadout.pack[index - 3].Label : "Empty backpack slot";
                text.AppendLine($"{(index == cargoIndex ? "›" : " ")}  {label}");
            }
            text.Append($"Retained · {(loadout.retainUnlocked ? loadout.retained?.Label ?? "empty" : "locked")}");
            menuText.text = text.ToString();
            guidance.text = loadout.retainUnlocked
                ? "↑ ↓ select  •  E equip  •  P swap with retained  •  Delete discard  •  Tab close"
                : "↑ ↓ select  •  E equip  •  Delete discard  •  Tab close";
        }

        private void UpdateAim(Keyboard keyboard, Vector2Int movement)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetAim(false);
                return;
            }
            if (!holdUntilReleased && movement != Vector2Int.zero && direction != movement)
            {
                direction = movement;
                Refresh();
            }
            bool confirm = aimAction switch
            {
                ExpeditionAction.PlaceTrap => keyboard.tKey.wasPressedThisFrame,
                ExpeditionAction.UsePowder => keyboard.gKey.wasPressedThisFrame,
                _ => keyboard.fKey.wasPressedThisFrame
            };
            if (confirm)
                Perform(aimAction, direction);
        }

        private void SetAim(bool value, ExpeditionAction action = ExpeditionAction.Attack)
        {
            aimed = value;
            aimAction = action;
            holdUntilReleased = true;
            acquiringDirection = false;
            Refresh();
        }

        private IEnumerator PlayFeedback(RoomCue[] events)
        {
            foreach (RoomCue cue in events)
            {
                int index = (int)cue;
                if (index >= roomClips.Length || roomClips[index] == null)
                    continue;
                roomAudio.PlayOneShot(roomClips[index]);
                yield return new WaitForSecondsRealtime(0.07f);
            }
        }

        private void Perform(ExpeditionAction action, Vector2Int offset = default)
        {
            if (pendingSave || inMenu)
                return;
            if (!turns.Act(action, offset))
            {
                if (!string.IsNullOrEmpty(turns.Message))
                    history.text = turns.Message;
                return;
            }
            if (aimed)
            {
                aimed = false;
                holdUntilReleased = true;
                acquiringDirection = false;
            }
            SaveTurn();
        }

        private void SaveTurn()
        {
            pendingSave = !checkpoint.Save(turns.State);
            if (pendingSave)
            {
                guidance.text = "Save failed. R retry this checkpoint  •  Q return to the last saved turn";
                history.text = "The last completed save is still available.";
                return;
            }
            Refresh();
            RoomCue[] cues = turns.TakeFeedback();
            if (roomAudio != null && cues.Length > 0)
                StartCoroutine(PlayFeedback(cues));
        }

        private void OpenMenu()
        {
            inMenu = true;
            confirmNew = false;
            checkpointStatus = checkpoint.Read(out saved);
            if (checkpointStatus == CheckpointStatus.Ready && !turns.TryRestore(saved))
                checkpointStatus = CheckpointStatus.Unreadable;
            previous = null;
            if (checkpointStatus is CheckpointStatus.Unreadable or CheckpointStatus.Incompatible)
                checkpoint.ReadPrevious(out previous);
            foreach (ExpeditionBoard board in AllBoards)
                board.gameObject.SetActive(false);
            player.gameObject.SetActive(false);
            menu.SetActive(true);
            status.text = "Two-floor trial";
            guidance.text = "A / B layout  •  X difficulty  •  Enter new run  •  C continue  •  P previous checkpoint";
            history.text = "";
            RefreshMenu();
        }

        private void UpdateMenu(Keyboard keyboard)
        {
            if (keyboard.aKey.wasPressedThisFrame || keyboard.bKey.wasPressedThisFrame)
            {
                configuration = keyboard.aKey.wasPressedThisFrame ? 0 : 1;
                confirmNew = false;
                RefreshMenu();
            }
            if (keyboard.xKey.wasPressedThisFrame)
            {
                difficulty = (ExpeditionDifficulty)(((int)difficulty + 1) % 3);
                confirmNew = false;
                RefreshMenu();
            }
            if (keyboard.escapeKey.wasPressedThisFrame && confirmNew)
            {
                confirmNew = false;
                RefreshMenu();
            }
            if (keyboard.enterKey.wasPressedThisFrame)
                ConfirmStart();
            if (keyboard.cKey.wasPressedThisFrame && checkpointStatus == CheckpointStatus.Ready)
                Continue(saved);
            if (keyboard.pKey.wasPressedThisFrame && checkpointStatus is CheckpointStatus.Unreadable or CheckpointStatus.Incompatible)
                RestorePrevious();
        }

        private void ConfirmStart()
        {
            if (!confirmNew && checkpointStatus != CheckpointStatus.Missing && saved?.result != ExpeditionResult.Evacuated &&
                saved?.result != ExpeditionResult.Defeated)
            {
                confirmNew = true;
                RefreshMenu();
                return;
            }
            StartExpedition(configuration, difficulty, Environment.TickCount);
        }

        private void StartExpedition(int layout, ExpeditionDifficulty challenge, int seed)
        {
            turns.Start(layout, challenge, seed);
            EnterBoard();
            SaveTurn();
        }

        private void Continue(ExpeditionState state)
        {
            if (!turns.TryRestore(state))
                return;
            EnterBoard();
            Refresh();
        }

        private void RestorePrevious()
        {
            if (previous != null && turns.TryRestore(previous) &&
                checkpoint.RestorePrevious(out ExpeditionState restored))
            {
                Continue(restored);
                return;
            }
            history.text = "No compatible previous checkpoint could be restored.";
        }

        private void EnterBoard()
        {
            inMenu = false;
            pendingSave = false;
            aimed = false;
            cargoOpen = false;
            holdUntilReleased = true;
            acquiringDirection = false;
            menu.SetActive(false);
            player.gameObject.SetActive(true);
            Refresh();
        }

        private void RefreshMenu()
        {
            string recovery = previous == null ? "No previous checkpoint is available." : $"Press P to restore turn {previous.turn}.";
            string resume = checkpointStatus switch
            {
                CheckpointStatus.Ready => $"Saved at turn {saved.turn}, floor {saved.floor + 1}. Press C to continue.",
                CheckpointStatus.Unreadable => $"Latest checkpoint is unreadable. {recovery}",
                CheckpointStatus.Incompatible => $"Latest checkpoint uses a different version. {recovery}",
                _ => "Select a layout and difficulty, then press Enter."
            };
            menuText.text = confirmNew
                ? "Start another expedition?\n\nEnter confirms and replaces the incomplete run. Esc cancels."
                : $"Layout {(configuration == 0 ? "A" : "B")}   /   {difficulty}\n\n{resume}";
        }

        private void Refresh()
        {
            ExpeditionState state = turns.State;
            foreach (ExpeditionBoard board in AllBoards)
                board.gameObject.SetActive(board == turns.Board);
            player.position = turns.Board.Center(state.player);
            IEnumerable<Vector2Int> aimCells = !aimed ? Array.Empty<Vector2Int>() :
                aimAction == ExpeditionAction.Attack ? turns.AttackCells(direction) : new[] { state.player + direction };
            turns.Board.Redraw(turns.Current, aimCells,
                state.district != CargoDistrict.Trial, turns.UsesRoomExploration);
            status.text = $"{CargoDistricts.Name(state.district)}  •  F{state.floor + 1}  •  HP {state.health}/{state.HealthLimit}  •  {state.vouchers} vouchers  •  Turn {state.turn}" +
                (turns.HasActiveCharm ? "  •  Charm active" : "");
            guidance.text = aimed ? AimGuidance() :
                state.loadout == null ? "WASD / arrows / keypad move  •  Space wait  •  F aim  •  E interact  •  1 trial drink  •  Q menu" :
                "WASD move  •  Space wait  •  F aim  •  E interact  •  1 trial drink  •  Tab backpack  •  Q depot" +
                (turns.CanPlaceTrap ? "  •  T trap" : "") + (turns.CanUsePowder ? "  •  G powder" : "");
            history.text = state.result switch
            {
                ExpeditionResult.Evacuated => $"Evacuated. {state.experience} XP and {state.vouchers / 2} voucher credit.{(state.bossToolTaken ? " Salvage tool recovered." : "")} Press Q.",
                ExpeditionResult.Defeated => $"Defeated. {state.experience} XP earned. Press Q.",
                _ => ExplorationHint(state)
            };
        }

        private string AimGuidance() => aimAction switch
        {
            ExpeditionAction.PlaceTrap => "Direction to place  •  T confirm  •  Esc cancel",
            ExpeditionAction.UsePowder => "Direction to target  •  G confirm  •  Esc cancel",
            _ => "Direction to aim  •  F strike  •  Esc cancel"
        };

        private string ExplorationHint(ExpeditionState state)
        {
            string context = ContextHint(state);
            string sign = turns.UsesRoomExploration ? turns.Board.RoomSign(state.player, turns.Current.discoveredRooms) : null;
            return sign == null ? context : $"{sign}  •  {context}";
        }

        private string ContextHint(ExpeditionState state)
        {
            if (!string.IsNullOrEmpty(turns.Message))
                return turns.Message;
            if (turns.BossReward is Vector2Int reward && GridGeometry.Distance(reward, state.player) <= 1)
                return "The salvage tool is on the boss's last tile. Stand there and press E to recover it.";
            if (turns.Board.Researcher is Vector2Int researcher && GridGeometry.Distance(researcher, state.player) <= 1)
                return "Researcher: E takes a free drink. +3 HP, slides one extra cell on your next two moves.";
            if (turns.Board.Shop is Vector2Int shop && GridGeometry.Distance(shop, state.player) <= 1)
                return $"{CargoDistricts.Attendant(state.district)}: E trades 4 vouchers to recover up to 3 HP.";
            if (state.district != CargoDistrict.Trial && turns.Board.Vouchers == state.player && !turns.Current.specialtyTaken)
                return $"E packs {CargoStack.MaterialName(CargoDistricts.Specialty(state.district)).ToLowerInvariant()} from this marker.";
            if (turns.Current.mechanisms is FloorMechanisms devices &&
                ((!devices.supplyTaken && turns.Board.TrapSupply == state.player) ||
                 (!devices.decoyTaken && turns.Board.DecoySupply == state.player) ||
                 (!devices.powderTaken && turns.Board.PowderSupply == state.player)))
                return "E collects the field supply.";
            if (turns.Board.HasBossArea && !turns.Current.enteredBossArea)
                return "The boss gate is one-way. The final exit works while the boss is alive.";
            if (state.hasTrialDrink)
                return "Trial drink ready. Press 1 to use.";
            return state.floor == 0 ? "E collects vouchers on the yellow marker. The green marker is the lift." :
                "Use either side of the cargo shelves to reach the evacuation marker.";
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused)
                holdUntilReleased = true;
        }
    }
}
