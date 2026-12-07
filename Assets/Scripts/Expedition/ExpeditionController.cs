using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dandelion.Prototype;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController : MonoBehaviour
    {
        private static readonly ProfilerMarker CheckpointSaveMarker = new("Dandelion.Checkpoint.Save");
        [SerializeField] private ExpeditionBoard[] boards;
        [SerializeField] private ExpeditionBoard[] districtBoards = Array.Empty<ExpeditionBoard>();
        [SerializeField] private ExpeditionBoard[] districtVariants = Array.Empty<ExpeditionBoard>();
        [SerializeField] private ExpeditionTuning tuning;
        [SerializeField] private AttackPattern attack;
        [SerializeField] private Transform player;
        [SerializeField] private Text status;
        [SerializeField] private ExpeditionHud fieldHud;
        [SerializeField] private ExpeditionResultPanel evacuationPanel;
        [SerializeField] private Text guidance;
        [SerializeField] private Text history;
        [SerializeField] private Text menuText;
        [SerializeField] private Image cargoIcon;
        [SerializeField] private GameObject menu;
        [SerializeField] private AudioSource roomAudio;
        [SerializeField] private SceneMusic backgroundMusic;
        [SerializeField] private AudioClip[] roomClips = Array.Empty<AudioClip>();
        [SerializeField] private Text orientationObjective;
        [SerializeField] private Text orientationWaypoint;
        [SerializeField] private Vector2Int orientationReceivingCell;
        [SerializeField] private Vector2Int orientationCombatCell;
        [SerializeField] private Vector2Int orientationBypassEntrance;
        [SerializeField] private Vector2Int orientationBypassEnd;
        [SerializeField, Range(0, ExpeditionState.MaximumHealth)] private int easyRecovery = 3;

        private ExpeditionTurns turns;
        private IExpeditionSave checkpoint;
        private Action returnToDepot;
        private Func<bool> completeOrientation;
        private Action leaveOrientation;
        private bool orientationSaveFailed;
        private string dispatchId;
        private ExpeditionLoadout departureLoadout;
        private int departureSeed;
        private DistrictFloorLayout[] departureLayout;
        private ExpeditionBoard[] generatedBoards = Array.Empty<ExpeditionBoard>();
        private ExpeditionDifficulty difficulty = ExpeditionDifficulty.Standard;
        private CheckpointStatus checkpointStatus;
        private ExpeditionState saved;
        private ExpeditionState previous;
        private int configuration;
        private CargoDistrict district;
        private bool inMenu;
        private bool confirmNew;
        private bool pendingSave;
        private Task<bool> savingTurn;
        private ExpeditionBoard pendingPreviousBoard;
        private bool aimed;
        private ExpeditionAction aimAction;
        private Vector2Int throwOffset;
        private bool holdUntilReleased;
        private Vector2Int direction = Vector2Int.right;
        private float nextMove;
        private bool acquiringDirection;
        private bool cargoOpen;
        private bool campaignMenuOpen;
        private bool campaignMenuAvailable;
        private bool AimingThrow => FieldConsumable.Cargo(aimAction).HasValue && FieldConsumable.IsAimed(aimAction);
        private Vector2Int AimedOffset => AimingThrow ? throwOffset : direction;
        private IEnumerable<ExpeditionBoard> AuthoredBoards => boards.Concat(districtBoards).Concat(districtVariants);
        private IEnumerable<ExpeditionBoard> AllBoards => AuthoredBoards.Concat(generatedBoards);

        public bool MenuTurnBusy => savingTurn != null || feedbackBoard != null;
        public bool MenuSaveFailed => pendingSave && !MenuTurnBusy;
        public bool CanOpenMenuWithEscape => FieldReady && !cargoOpen && map == null && !aimed &&
            fieldPanel == FieldPanel.None && mousePath.Count == 0;

        public void EnableCampaignMenu() => campaignMenuAvailable = true;

        public bool IsOrientation => orientationObjective != null;

        public void PrepareOrientation(Func<bool> complete, Action leave)
        {
            completeOrientation = complete;
            leaveOrientation = leave;
        }

        public void SetCampaignMenuOpen(bool open)
        {
            campaignMenuOpen = open;
            holdUntilReleased = true;
            acquiringDirection = false;
            mousePath.Clear();
            if (!open && !inMenu && !MenuTurnBusy && !pendingSave)
                Refresh();
            else if (IsOrientation)
                RefreshMouseControls();
        }

        public void RetryMenuSave()
        {
            if (MenuSaveFailed)
                SaveTurn();
        }

        public void PrepareDispatch(IExpeditionSave save, string id, ExpeditionLoadout loadout, int layout,
            ExpeditionDifficulty challenge, int seed, Action leave, CargoDistrict cargoDistrict = CargoDistrict.Trial,
            DistrictFloorLayout[] generatedLayout = null)
        {
            checkpoint = save;
            dispatchId = id;
            departureLoadout = loadout;
            configuration = layout;
            district = cargoDistrict;
            difficulty = challenge;
            departureSeed = seed;
            departureLayout = generatedLayout;
            returnToDepot = leave;
        }

        private void Awake()
        {
            InitialiseCargoLayout();
            historyStart = history.rectTransform.offsetMin.x;
            if (recentLog != null)
                recentLog.Button.onClick.AddListener(ToggleCombatLog);
            if (evacuationPanel != null)
            {
                evacuationPanel.Leave.onClick.AddListener(LeaveBoard);
                if (evacuationPanel.OrientationReturn != null)
                    evacuationPanel.OrientationReturn.onClick.AddListener(ReturnFromFailedOrientation);
            }
            if (worldCamera == null)
                worldCamera = Camera.main;
            InitialiseFieldControls();
            foreach (ExpeditionBoard board in AuthoredBoards)
                board.RememberSpawnCells();
            if (IsOrientation)
            {
                turns = new ExpeditionTurns(boards, attack, easyRecovery, tuning: tuning);
                StartOrientation();
                return;
            }
            checkpoint ??= ExpeditionCheckpoint.OpenProfile();
            ExpeditionState resume = null;
            bool canResume = returnToDepot != null && departureLoadout == null &&
                checkpoint.Read(out resume) == CheckpointStatus.Ready;
            DistrictFloorLayout[] layout = departureLayout ?? (canResume ? resume.generatedLayout : null);
            if (layout is { Length: > 0 })
                InitialiseGeneratedBoards(layout);
            turns = new ExpeditionTurns(boards, attack, easyRecovery, districtBoards, districtVariants, tuning, generatedBoards);
            if (returnToDepot == null)
            {
                OpenMenu();
                return;
            }
            if (departureLoadout != null)
            {
                turns.Start(configuration, difficulty, departureSeed, dispatchId, departureLoadout, district, departureLayout);
                EnterBoard();
                SaveTurn();
                return;
            }
            if (canResume && turns.TryRestore(resume))
            {
                EnterBoard();
                return;
            }
            OpenMenu();
        }

        private void InitialiseGeneratedBoards(DistrictFloorLayout[] layout)
        {
            DistrictDefinition definition = DistrictDefinition.Load(district);
            if (definition == null)
                return;
            ExpeditionBoard[] sources = AuthoredBoards.ToArray();
            generatedBoards = new ExpeditionBoard[layout.Length];
            int districtOffset = CargoDistricts.MainlineIndex(district) * CargoDistricts.Floors;
            for (int index = 0; index < layout.Length; index++)
            {
                int floorStyle = index == layout.Length - 1 ? 1 : 0;
                int templateIndex = districtOffset + floorStyle;
                ExpeditionBoard template = templateIndex >= 0 && templateIndex < districtBoards.Length
                    ? districtBoards[templateIndex] : districtBoards[floorStyle];
                generatedBoards[index] = ExpeditionBoard.InstantiateGenerated(template, layout[index], definition, index, sources, tuning);
            }
        }

        private void OnEnable() => GameText.Changed += RefreshLocalizedText;
        private void OnDisable() => GameText.Changed -= RefreshLocalizedText;

        private void RefreshLocalizedText()
        {
            if (cargoOpen)
                RenderCargo();
            else if (inMenu)
                RefreshMenu();
            else if (fieldPanel == FieldPanel.Interactions)
                RenderInteractions();
            else if (fieldPanel == FieldPanel.PickupReplacement)
                RenderPickupReplacement();
            else if (fieldPanel == FieldPanel.DepartureConfirm)
                RenderDepartureConfirmation();
            else if (fieldPanel == FieldPanel.Sign)
                RenderSign();
            else if (fieldPanel == FieldPanel.Shortcuts)
                RenderShortcutOptions();
            else if (fieldPanel == FieldPanel.Log)
                RenderLog();
            else if (fieldPanel == FieldPanel.Controls)
                RenderControls();
            else if (fieldPanel == FieldPanel.EnemyDetails)
                RenderEnemyDetails();
            else if (fieldPanel == FieldPanel.PlayerDetails)
                RenderPlayerDetails();
            else if (map != null)
            {
                CloseMap();
                OpenMap();
            }
            else if (turns.State != null)
                Refresh();
            RefreshMouseControls();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (campaignMenuOpen || !Application.isFocused || feedbackBoard != null || savingTurn != null)
                return;
            if (ViewingSupplies)
                RefreshSupplyHint();
            if (keyboard == null)
            {
                if (CanActWithMouse() && !UpdatePointer())
                    AdvanceMousePath();
                return;
            }
            if (inMenu)
            {
                if (returnToDepot != null)
                {
                    if (!campaignMenuAvailable && keyboard.qKey.wasPressedThisFrame)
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
                if (!campaignMenuAvailable && keyboard.qKey.wasPressedThisFrame)
                    LeaveBoard();
                return;
            }
            if (evacuationPanel != null && evacuationPanel.gameObject.activeInHierarchy)
            {
                if (IsOrientation && keyboard.rKey.wasPressedThisFrame &&
                    (evacuationPanel.ShowingDefeat || completeOrientation == null))
                    LeaveBoard();
                if (IsOrientation || evacuationPanel.ShowingDefeat)
                    return;
            }
            if (!campaignMenuAvailable && keyboard.qKey.wasPressedThisFrame)
            {
                LeaveBoard();
                return;
            }
            if (UpdateFieldPanel(keyboard))
                return;
            if (turns.State.result != ExpeditionResult.Exploring)
                return;
            if (UpdateMapInput(keyboard))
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
            if (keyboard.cKey.wasPressedThisFrame)
            {
                OpenPlayerDetails();
                return;
            }
            if (UpdatePointer())
                return;

            Vector2Int movement = GridKeyboard.Direction(keyboard);
            if (movement != Vector2Int.zero || keyboard.escapeKey.wasPressedThisFrame)
            {
                if (mousePath.Count > 0)
                {
                    mousePath.Clear();
                    Refresh();
                }
            }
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
                ShowInteractions();
                return;
            }
            if (UpdateQuickSlot(keyboard))
                return;
            if (movement == Vector2Int.zero || holdUntilReleased)
            {
                AdvanceMousePath();
                return;
            }

            if (!acquiringDirection)
            {
                acquiringDirection = true;
                nextMove = Time.unscaledTime + 0.045f;
            }
            if (Time.unscaledTime < nextMove)
                return;

            direction = movement;
            pointerOverWorld = false;
            foreach (EnemyProgress enemy in turns.Current.enemies)
            {
                if (enemy.health > 0 && EnemyFootprint.Occupies(enemy, turns.State.player + movement))
                    holdUntilReleased = true;
            }
            nextMove = Time.unscaledTime + .10f;
            Perform(ExpeditionAction.Move, movement);
            if (feedbackBoard != null)
                nextMove = 0f;
        }

        private void LeaveBoard()
        {
            if (feedbackBoard != null || savingTurn != null)
                return;
            if (IsOrientation)
            {
                if (turns.State.result == ExpeditionResult.Defeated ||
                    (turns.State.result == ExpeditionResult.Evacuated && completeOrientation == null))
                    StartOrientation();
                else if (turns.State.result == ExpeditionResult.Evacuated && !completeOrientation())
                {
                    orientationSaveFailed = true;
                    Refresh();
                }
            }
            else if (returnToDepot == null)
                OpenMenu();
            else
                returnToDepot();
        }

        private void ReturnFromFailedOrientation()
        {
            if (IsOrientation && !MenuTurnBusy && evacuationPanel.ShowingDefeat)
                leaveOrientation?.Invoke();
        }

        private void UpdateAim(Keyboard keyboard, Vector2Int movement)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetAim(false);
                return;
            }
            if (!holdUntilReleased && movement != Vector2Int.zero && AimingThrow)
            {
                throwOffset += movement;
                int range = ItemCatalog.Current.ThrowRange(FieldConsumable.Cargo(aimAction).Value);
                throwOffset.Clamp(new Vector2Int(-range, -range), new Vector2Int(range, range));
                holdUntilReleased = true;
                Refresh();
            }
            else if (!holdUntilReleased && movement != Vector2Int.zero && direction != movement)
            {
                direction = movement;
                Refresh();
            }
            bool confirmByAction = aimAction switch
            {
                ExpeditionAction.PlaceTrap => keyboard.tKey.wasPressedThisFrame,
                ExpeditionAction.UsePowder => keyboard.gKey.wasPressedThisFrame,
                _ => keyboard.fKey.wasPressedThisFrame
            };
            if (confirmByAction || (aimSlot >= 0 && PressedSlot(keyboard) == aimSlot) || keyboard.enterKey.wasPressedThisFrame)
                Perform(aimAction, AimedOffset);
        }

        private void SetAim(bool value, ExpeditionAction action = ExpeditionAction.Attack, int slot = -1)
        {
            mousePath.Clear();
            aimed = value;
            aimAction = action;
            throwOffset = direction;
            aimSlot = slot;
            holdUntilReleased = true;
            acquiringDirection = false;
            Refresh();
        }

        private void Perform(ExpeditionAction action, Vector2Int offset = default)
        {
            if (action != ExpeditionAction.Move)
                mousePath.Clear();
            ApplyPlayerAction(action, offset);
        }

        private bool ApplyPlayerAction(ExpeditionAction action, Vector2Int offset = default, ExpeditionInteraction? interaction = null, int pickupIndex = -1,
            (FieldCargoSlot Slot, int Index)? replacement = null)
        {
            if (campaignMenuOpen || pendingSave || inMenu || feedbackBoard != null)
                return false;
            ExpeditionBoard previousBoard = turns.Board;
            if (!turns.Act(action, offset, interaction, pickupIndex, replacement))
            {
                if (!string.IsNullOrEmpty(turns.Message))
                {
                    SetHistoryItemIcon(null);
                    history.text = GameText.Ui(turns.Message);
                }
                return false;
            }
            if (aimed)
            {
                aimed = false;
                holdUntilReleased = true;
                acquiringDirection = false;
            }
            SaveTurn(previousBoard == turns.Board ? null : previousBoard);
            return true;
        }

        // 每回合先送出存檔，同時播放不揭露結算結果的動作。
        private void SaveTurn(ExpeditionBoard previousBoard = null)
        {
            if (savingTurn != null || feedbackBoard != null)
                return;
            if (turnFeedback == null)
            {
                turnFeedback = turns.TakeFeedback();
                pendingPreviousBoard = previousBoard;
            }
            // 教學重進時從起點開始。回合仍走正式出勤的演出，通過進度交由 CampaignOrientation 儲存。
            if (!IsOrientation)
            {
                pendingSave = true;
                using (CheckpointSaveMarker.Auto())
                    savingTurn = checkpoint.SaveAsync(turns.State);
            }
            RefreshMouseControls();
            StartFeedback(pendingPreviousBoard != null ? pendingPreviousBoard : turns.Board, turnFeedback);
        }

        private IEnumerator WaitForTurnSave()
        {
            Task<bool> save = savingTurn;
            if (save == null)
                yield break;
            while (!save.IsCompleted)
                yield return null;
            savingTurn = null;
            pendingSave = save.Status != TaskStatus.RanToCompletion || !save.Result;
            if (save.IsFaulted)
                _ = save.Exception;
        }

        private void ShowTurnSaveFailure()
        {
            if (evacuationPanel != null)
                evacuationPanel.Hide();
            SetHistoryItemIcon(null);
            guidance.text = campaignMenuAvailable
                ? GameText.Get("fieldMenu.retryHint", "Save failed. R retry this checkpoint  •  Q menu")
                : GameText.Ui("Save failed. R retry this checkpoint  •  Q return to the last saved turn");
            history.text = GameText.Ui("The last completed save is still available.");
            RefreshMouseControls();
        }

        // 存檔及演出完成才更新清單，避免玩家用上一回合的資料再執行一次操作。
        private void FinishFieldTurn()
        {
            if (turns.State.result == ExpeditionResult.Defeated)
            {
                CloseMap();
                CloseFieldPanel();
            }
            if (cargoOpen && turns.State.result != ExpeditionResult.Exploring)
                CloseCargo();
            if (pickupContinuation is { } pickup && (turns.State.result != ExpeditionResult.Exploring ||
                pickup.Board != turns.Board || pickup.Cell != turns.State.player || !turns.GroundLootAt(pickup.Cell).Any()))
            {
                pickupContinuation = null;
                CloseFieldPanel();
            }
            Refresh();
            if (cargoOpen)
                RenderCargo();
            if (pickupContinuation is { } nextPickup)
            {
                pickupContinuation = null;
                OpenInteractionList(InteractionChoices(), nextPickup.Selection);
            }
        }

        private void OpenMenu()
        {
            if (backgroundMusic != null)
                backgroundMusic.Play(null);
            if (cargoOpen)
                CloseCargo();
            CloseMap();
            CloseFieldPanel();
            ClearFeedback();
            SetHistoryItemIcon(null);
            inMenu = true;
            mousePath.Clear();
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
            history.text = "";
            RefreshMenu();
            RefreshMouseControls();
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

        private void StartOrientation()
        {
            orientationSaveFailed = false;
            direction = Vector2Int.right;
            mousePath.Clear();
            turns.Start(0, ExpeditionDifficulty.Standard, 1,
                loadout: new ExpeditionLoadout { weapon = new Gear { id = "orientation-tool", kind = GearKind.BasicTool } },
                orientation: true);
            EnterBoard();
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
            history.text = GameText.Ui("No compatible previous checkpoint could be restored.");
        }

        // 新出勤與續玩共用此入口，依目前存檔的貨區曲目交給 SceneMusic.Play 並顯示樓層。
        private void EnterBoard()
        {
            inMenu = false;
            pendingSave = false;
            pendingPreviousBoard = null;
            aimed = false;
            if (cargoOpen)
                CloseCargo();
            CloseMap();
            CloseFieldPanel();
            cameraBoard = null;
            holdUntilReleased = true;
            acquiringDirection = false;
            menu.SetActive(false);
            player.gameObject.SetActive(true);
            if (backgroundMusic != null)
            {
                DistrictDefinition definition = DistrictDefinition.Load(IsOrientation ? CargoDistrict.Equipment : turns.State.district);
                backgroundMusic.Play(definition != null ? definition.backgroundMusic : null);
            }
            Refresh();
        }

        private void RefreshMenu()
        {
            if (evacuationPanel != null)
                evacuationPanel.Hide();
            if (recentLog != null)
                recentLog.gameObject.SetActive(false);
            if (fieldHud != null)
                fieldHud.Hide();
            status.text = GameText.Ui("Two-floor trial");
            if (returnToDepot != null)
            {
                menuText.text = GameText.Ui("The dispatch checkpoint could not be loaded. Press Q to return to the depot.");
                guidance.text = GameText.Ui("Q depot");
                return;
            }
            guidance.text = GameText.Ui("A / B layout  •  X difficulty  •  Enter new run  •  C continue  •  P previous checkpoint");
            string recovery = previous == null ? GameText.Ui("No previous checkpoint is available.") :
                GameText.Get("trial.recover", "Press P to restore turn {0}.", previous.turn);
            string resume = checkpointStatus switch
            {
                CheckpointStatus.Ready => GameText.Get("trial.ready", "Saved at turn {0}, floor {1}. Press C to continue.", saved.turn, saved.floor + 1),
                CheckpointStatus.Unreadable => GameText.Get("trial.unreadable", "Latest checkpoint is unreadable. {0}", recovery),
                CheckpointStatus.Incompatible => GameText.Get("trial.incompatible", "Latest checkpoint uses a different version. {0}", recovery),
                _ => GameText.Ui("Select a layout and difficulty, then press Enter.")
            };
            menuText.text = confirmNew
                ? GameText.Get("trial.replace", "Start another expedition?\n\nEnter confirms and replaces the incomplete run. Esc cancels.")
                : GameText.Get("trial.options", "Layout {0}   /   {1}\n\n{2}", configuration == 0 ? "A" : "B", GameText.Ui(difficulty.ToString()), resume);
        }

        private void Refresh()
        {
            if (feedbackBoard != null)
                return;
            ExpeditionState state = turns.State;
            foreach (ExpeditionBoard board in AllBoards)
                board.gameObject.SetActive(board == turns.Board);
            player.position = turns.Board.Center(state.player);
            RefreshInspection(false);
            turns.Board.Redraw(turns.Current, Array.Empty<Vector2Int>(),
                state.district != CargoDistrict.Trial, turns.UsesRoomExploration, lootBagMarker != null,
                mousePath, aimed ? null : turns.HeavyPressArea(), turns.MechanismTargets(mechanismInspection),
                showSafeArea: turns.UsesSafeAreas, trapWarning: turns.PendingTrapWarning());
            turns.Board.PresentTerrain(turns.Ice, turns.Conveyor, turns.Current.conveyorReversed);
            if (tuning != null)
                turns.Board.PresentSidePress(tuning.field.sidePressOpen);
            DrawCurrentAim();
            RefreshGroundBags();
            RefreshStatusStrips();
            if (fieldHud != null)
            {
                fieldHud.Present(state, turns.HasActiveGearEffect, turns.PotionCleanseReady, turns.BadgeReady, playerStatusStrip != null);
                status.text = GameText.Get("field.location", "{0} · F{1}   •   {2} vouchers   •   Turn {3}",
                    CargoDistricts.Name(state.district), state.floor + 1, state.vouchers, state.turn);
            }
            else
                status.text = GameText.Get("field.status", "{0}  •  F{1}  •  HP {2}/{3}  •  {4} vouchers  •  Turn {5}",
                    CargoDistricts.Name(state.district), state.floor + 1, state.health, state.HealthLimit, state.vouchers, state.turn);
            guidance.text = aimed ? AimGuidance() : state.loadout == null
                ? GameText.Ui("WASD / arrows / keypad move  •  Space wait  •  F aim  •  E interact  •  1 trial drink  •  Q menu")
                : GameText.Get("fieldMenu.controls", "WASD move  •  F / click aim  •  E interact  •  M map  •  L log  •  Tab backpack  •  F1 controls  •  Esc menu");
            RefreshFieldStatus();
            RefreshMouseControls();
            history.text = state.result switch
            {
                ExpeditionResult.Evacuated => GameText.Get("field.evacuated", "Evacuated. {0} XP and {1} Zenn.{2} Press Q.",
                    state.experience, (checkpoint as IExpeditionSettlementSource)?.Settlement?.credits ?? state.vouchers / 2, state.bossToolTaken ? " " + GameText.Ui("Salvage tool recovered.") : ""),
                ExpeditionResult.Defeated when evacuationPanel != null => "",
                ExpeditionResult.Defeated => GameText.Get("field.defeated", "Defeated. {0} XP earned. Press Q.", state.experience),
                _ => ExplorationHint(state)
            };
            RefreshItemNotice(state);
            if (recentLog != null)
                recentLog.Present(state.recentEvents);
            if (IsOrientation)
                RefreshOrientation();
            if (evacuationPanel != null)
            {
                if (IsOrientation && state.result != ExpeditionResult.Exploring)
                    evacuationPanel.PresentOrientation(state.result, completeOrientation != null, orientationSaveFailed);
                else if (state.result is (ExpeditionResult.Evacuated or ExpeditionResult.Defeated) &&
                    !pendingSave && fieldPanel == FieldPanel.None)
                    evacuationPanel.Present(state, (checkpoint as IExpeditionSettlementSource)?.Settlement, returnToDepot != null);
                else
                    evacuationPanel.Hide();
            }
        }

        // 回合演出結束後先提示避開突進，再依武器範圍與玩家走的路線提供攻擊或撤離提示。
        private void RefreshOrientation()
        {
            ExpeditionState state = turns.State;
            ExpeditionBoard board = turns.Board;
            bool exploring = state.result == ExpeditionResult.Exploring;
            status.text = GameText.Get("entry.fieldStatus", "Entry test  •  Turn {0}", state.turn);
            history.text = "";
            if (!aimed)
                guidance.text = GameText.Get("entry.fieldControls", "WASD / click move  •  Space wait  •  F aim  •  E interact  •  Esc menu");
            if (!exploring)
                return;

            EnemyProgress tug = turns.Current.enemies.First(enemy => enemy.kind == EnemyKind.PalletTug);
            bool pressFired = state.recentEvents.Any(entry => entry.cue == RoomCue.Plate);
            Vector2Int attackDirection = GridGeometry.Direction(tug.position - state.player);
            bool canAttack = tug.health > 0 && turns.AttackCells(attackDirection).Contains(tug.position);
            Vector2Int target = board.Exit;
            string prompt = GameText.Get("entry.step.exit", "Step onto the green exit marker to finish the entry test.");
            if (tug.warning.Contains(state.player))
            {
                prompt = canAttack
                    ? GameText.Get("entry.attackWarning", "Dodge the charge, or aim with F and attack with Enter.")
                    : GameText.Get("entry.step.clear", "Move off the orange cells this turn to avoid the tug's charge.");
                target = state.player;
                foreach (Vector2Int step in new[] { Vector2Int.down, Vector2Int.up, Vector2Int.left, Vector2Int.right })
                {
                    Vector2Int candidate = state.player + step;
                    if (!tug.warning.Contains(candidate) && turns.CanRouteStep(state.player, candidate))
                    {
                        target = candidate;
                        break;
                    }
                }
            }
            else if (canAttack)
            {
                target = tug.position;
                prompt = aimed
                    ? GameText.Get("entry.attackAimed", "Aim at the tug, then press Enter or click it to attack.")
                    : GameText.Get("entry.attack", "Press F to aim, then Enter to attack. Or click the tug twice.");
            }
            else if (state.turn == 0 || (state.player.y < orientationReceivingCell.y && tug.health > 0 && !tug.chasing && !pressFired))
            {
                target = orientationReceivingCell;
                prompt = GameText.Get("entry.fieldEnter", "Reach the green exit. At the arrow, watch for the tug's warning.");
            }
            else if (tug.warning.Contains(turns.Current.mechanisms.crate) &&
                turns.Current.mechanisms.crate + GridGeometry.Direction(tug.warning[0] - tug.position) == board.CrateSwitch)
            {
                target = board.DropPlate.Value;
                prompt = GameText.Get("entry.pressWait", "Stay clear. The tug can push the crate onto the side press switch.");
            }
            else if (pressFired && tug.health > 0 && state.player.y <= orientationReceivingCell.y &&
                state.player.x < orientationCombatCell.x)
            {
                target = orientationCombatCell;
                prompt = GameText.Get("entry.pressCombat", "Move into the open space to face the tug or continue to the exit.");
            }
            else if (state.player.x < orientationBypassEnd.x && (state.player.y > orientationReceivingCell.y ||
                (state.player.x <= orientationBypassEntrance.x && state.player.y == orientationReceivingCell.y)))
            {
                target = state.player.x <= orientationBypassEntrance.x && state.player.y < orientationBypassEntrance.y
                    ? orientationBypassEntrance : orientationBypassEnd;
                prompt = GameText.Get("entry.fieldBypass", "Use the upper aisle to go around the crate and tug.");
            }

            orientationObjective.text = prompt;
            orientationTarget = target;
            PlaceOrientationWaypoint();
        }

        public bool ResultInterruptsMenu => evacuationPanel != null &&
            ((turns?.State?.result == ExpeditionResult.Defeated && (!pendingSave || MenuTurnBusy)) ||
                (IsOrientation && turns?.State?.result == ExpeditionResult.Evacuated));

        private string ExplorationHint(ExpeditionState state)
        {
            string context = GameText.Ui(ContextHint(state));
            string sign = turns.UsesRoomExploration || (turns.UsesSafeAreas && turns.Board.InRefuge(state.player)) ? turns.Board.RoomSign(state.player, turns.Current.discoveredRooms) : null;
            var offers = turns.GroundLootAt(state.player).Take(2).ToArray();
            string pickup = offers.Length switch
            {
                1 => GameText.Get("field.singleLootHint", "E: {0}", InteractionChoiceLabel(
                    new InteractionChoice(offers[0].Kind, offers[0].Item, 0))),
                2 => GameText.Get("field.groundBagHere", "E: pick up from the bag"),
                _ => null
            };
            return sign == null && pickup == null ? context : string.Join("  •  ", new[] { sign, pickup, context }.Where(part => !string.IsNullOrEmpty(part)));
        }

        private string ContextHint(ExpeditionState state)
        {
            if (turns.CanUseExit)
                return GameText.Get("field.departurePrompt", "E: {0}", turns.InteractionLabel(ExpeditionInteraction.Departure));
            if (!turns.Current.enteredBossArea && turns.Board.AtOneWayEntrance(state.player))
                return GameText.Get("field.oneWayEntrance", "One-way gate ahead. You cannot return after entering.");
            if (turns.RecentHeavyPress is ExpeditionEvent press)
                return press.DisplayLabel;
            if (turns.CanActivateHeavyPress)
                return GameText.Get("field.pressReady", "Heavy press · One use · E or click Activate. Amber tiles show the affected area.");
            if (turns.Board.HeavySwitch == state.player)
                return GameText.Get("field.pressSpent", "Heavy press · Already activated.");
            if (turns.CanTalkToResearcher)
                return GameText.Get("service.researcherHint", "E: Talk to the researcher.");
            if (!string.IsNullOrEmpty(turns.Message))
                return turns.Message;
            if (turns.BossReward is Vector2Int reward && GridGeometry.Distance(reward, state.player) <= 1)
                return GameText.Get("field.salvageNearby", "The salvage tool is nearby. Stand on its tile and press E to recover it.");
            if (turns.Board.Shop == state.player)
                return GameText.Get("supply.browseHint", "{0}: E to view supplies.", FieldShopSpeaker(FindFieldService(ExpeditionInteraction.Trade)));
            if (state.hasTrialDrink)
                return GameText.Get("field.trialReady", "Trial drink ready · {0}.", turns.TrialOffer);
            return !state.OnFinalFloor ? GameText.Get("field.findBagOrLift", "Look for loot bags. The green marker is the lift.") :
                "Use either side of the cargo shelves to reach the evacuation marker.";
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused)
                holdUntilReleased = true;
        }
    }
}
