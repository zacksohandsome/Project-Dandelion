using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using Unity.Profiling;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ExpeditionAction
    {
        Move, Wait, Attack, Interact, UseTrial, PlaceTrap, UsePowder, UseRecoveryPotion, UseCounterfeitPotion,
        UseLifelineTea, UseLikeNewSpray, UseRabbitHerb, UseComplaintTape, UseExitLamp, UseOversizeWeight,
        UseBloatedHerring, UseSofteningPowder, UseStaticFoamBall
    }

    public sealed partial class ExpeditionTurns
    {
        private readonly ExpeditionBoard[] boards;
        private readonly ExpeditionBoard[] districtBoards;
        private readonly ExpeditionBoard[] districtVariants;
        private readonly ExpeditionBoard[] generatedBoards;
        private readonly AttackPattern attack;
        private readonly int easyRecovery;
        private readonly List<ExpeditionEvent> feedback = new();
        private bool waitedThisTurn;
        private bool isOrientation;

        public ExpeditionTurns(ExpeditionBoard[] boards, AttackPattern attack, int easyRecovery, ExpeditionBoard[] districtBoards = null,
            ExpeditionBoard[] districtVariants = null, ExpeditionTuning tuning = null, ExpeditionBoard[] generatedBoards = null)
        {
            this.boards = boards;
            this.districtBoards = districtBoards ?? System.Array.Empty<ExpeditionBoard>();
            this.districtVariants = districtVariants ?? System.Array.Empty<ExpeditionBoard>();
            this.attack = attack;
            this.tuning = tuning;
            this.generatedBoards = generatedBoards;
            this.easyRecovery = easyRecovery;
        }

        public ExpeditionState State { get; private set; }
        public ExpeditionBoard Board => BoardFor(State, State.floor);
        public FloorProgress Current => State.floors[State.floor];
        public bool UsesRoomExploration => State.layoutRevision != 0;
        public bool UsesSafeAreas => State.district != CargoDistrict.Trial;
        public string Message { get; private set; }
        public ExpeditionEvent[] TakeFeedback()
        {
            ExpeditionEvent[] cues = feedback.ToArray();
            feedback.Clear();
            return cues;
        }

        private ExpeditionEvent Emit(RoomCue cue, Vector2Int cell, string label, int damage = 0, float multiplier = 1f, bool silent = false,
            ActorMotion motion = ActorMotion.None, int actorIndex = -1, Vector2Int direction = default, ExpeditionItemChange item = default,
            JournalPhrase phrase = default)
        {
            var entry = new ExpeditionEvent
            {
                floor = State.floor,
                cue = cue,
                cell = cell,
                label = label,
                damage = damage,
                multiplier = multiplier,
                silent = silent,
                motion = motion,
                actorIndex = actorIndex,
                direction = direction,
                item = item,
                phrase = phrase
            };
            feedback.Add(entry);
            return entry;
        }

        private ExpeditionEvent Travel(Vector2Int target, Vector2Int direction, ExpeditionTravel travel, int actorIndex = -1)
        {
            RoomCue cue = travel == ExpeditionTravel.Crate ? RoomCue.Box : RoomCue.Move;
            ActorMotion motion = travel is ExpeditionTravel.Step or ExpeditionTravel.Charge or ExpeditionTravel.Contact
                ? ActorMotion.Step : ActorMotion.None;
            bool silent = cue == RoomCue.Move && (travel != ExpeditionTravel.Step || actorIndex >= 0);
            ExpeditionEvent entry = Emit(cue, target, cue == RoomCue.Box ? "Crate moved" : "", silent: silent,
                motion: motion, actorIndex: actorIndex, direction: direction);
            entry.travel = travel;
            return entry;
        }

        private void RecordEvents()
        {
            State.recentEvents ??= new List<ExpeditionEvent>();
            foreach (ExpeditionEvent entry in feedback)
            {
                entry.turn = State.turn;
                if (entry.cue != RoomCue.Move)
                    State.recentEvents.Add(entry);
            }
            int excess = State.recentEvents.Count - ExpeditionState.HistoryLimit;
            if (excess > 0)
                State.recentEvents.RemoveRange(0, excess);
        }

        public Vector2Int? BossReward
        {
            get
            {
                if (State.layoutRevision == 2 || !State.bossDefeated || State.bossToolTaken)
                    return null;
                foreach (EnemyProgress enemy in Current.enemies)
                {
                    if (enemy.kind == EnemyKind.GiantShawarma && enemy.health == 0)
                    {
                        Vector2Int cell = EnemyLootCell(enemy);
                        return Board.ReservesDropCell(cell) ? null : cell;
                    }
                }
                return null;
            }
        }

        public void Start(int configuration, ExpeditionDifficulty difficulty, int seed, string dispatchId = null,
            ExpeditionLoadout loadout = null, CargoDistrict district = CargoDistrict.Trial, DistrictFloorLayout[] generatedLayout = null,
            bool orientation = false)
        {
            if (seed == 0)
                seed = 1;
            feedback.Clear();
            isOrientation = orientation;
            State = new ExpeditionState
            {
                configuration = configuration,
                difficulty = difficulty,
                seed = seed,
                randomState = seed,
                dispatchId = dispatchId,
                loadout = loadout,
                district = district,
                itemEffectsRevision = 1,
                researchFormula = district == CargoDistrict.Trial ? ResearchFormula.GlideTonic :
                    generatedLayout != null ? ResearchSamples.Select(seed, district) : ResearchSamples.Select(seed),
                layoutRevision = generatedLayout != null ? 2 : district != CargoDistrict.Trial && districtVariants.Length != 0 ? 1 : 0,
                generatedLayout = generatedLayout,
                health = loadout?.MaxHealth ?? ExpeditionState.MaximumHealth
            };
            int floorCount = orientation ? 1 : generatedLayout?.Length ?? CargoDistricts.Floors;
            if ((orientation || State.layoutRevision != 0) && Enumerable.Range(0, floorCount).Any(floor => BoardFor(State, floor).HasMechanisms))
                State.mechanismsRevision = 1;
            for (int floor = 0; floor < floorCount; floor++)
            {
                FloorProgress progress = BoardFor(State, floor).NewProgress(difficulty, State.mechanismsRevision != 0);
                if (generatedLayout != null)
                    foreach (DistrictLootSpawn item in generatedLayout[floor].loot ?? System.Array.Empty<DistrictLootSpawn>())
                        progress.groundCargo.Add(new GroundCargo
                        {
                            cell = item.cell,
                            stack = new CargoStack { kind = item.kind, quantity = item.quantity }
                        });
                State.floors.Add(progress);
            }
            EnterFloor();
            TriggerGearEffects(GearEffectTrigger.Equipped);
            Message = State.OnFinalFloor ? GameText.Get("field.findEvacuation", "Find the evacuation marker.") :
                GameText.Get("field.findLiftSafe", "Find the freight lift. The painted floor marks the safe area.");
        }

        public bool TryRestore(ExpeditionState candidate)
        {
            if (candidate == null || !candidate.IsValid(allowRebalancedHealth: true))
                return false;

            for (int floor = 0; floor < candidate.floors.Count; floor++)
            {
                ExpeditionBoard board = BoardFor(candidate, floor);
                if (board == null)
                    return false;
                FloorProgress progress = candidate.floors[floor];
                if (progress.falseExitRoom != 0 && (board.Blocks(progress.falseExitCell) ||
                    board.DiscoveryMask(progress.falseExitCell) != progress.falseExitRoom ||
                    progress.falseExitRoom == board.DiscoveryMask(board.Exit)))
                    return false;
                if (candidate.floors[floor].groundCargo != null && candidate.floors[floor].groundCargo.Exists(cargo => board.Blocks(cargo.cell)))
                    return false;
                FloorMechanisms mechanisms = candidate.floors[floor].mechanisms;
                if (!MechanismsFit(board, mechanisms, candidate.mechanismsRevision != 0))
                    return false;
                var traps = candidate.floors[floor].Traps;
                if (candidate.floors[floor].timedTrap is TimedFieldTrap pending && (board.Blocks(pending.cell) ||
                    board.InRefuge(pending.cell) || pending.cell == board.Exit))
                    return false;
                if ((traps.Count > 0 && !board.SupportsTraps) || traps.Distinct().Count() != traps.Count ||
                    traps.Any(cell => board.Blocks(cell) || board.InRefuge(cell) || cell == board.Exit))
                    return false;
                List<EnemyProgress> enemies = candidate.floors[floor].enemies;
                if (enemies.Count != board.Enemies.Length)
                    return false;
                for (int index = 0; index < enemies.Count; index++)
                {
                    EnemyProgress enemy = enemies[index];
                    if (enemy.placement != index || enemy.kind != board.Enemies[index].kind || enemy.patrolIndex < 0 || enemy.dazedUntilTurn < 0 ||
                        !EnemyFootprint.Fits(enemy, enemy.position, cell =>
                            board.Blocks(cell) || (candidate.layoutRevision != 0 && board.InRefuge(cell)) ||
                            (enemy.health > 0 && mechanisms?.crate == cell)))
                        return false;
                }
            }
            if (BoardFor(candidate, candidate.floor).Blocks(candidate.player) ||
                candidate.floors[candidate.floor].mechanisms?.crate == candidate.player)
                return false;

            candidate.loadout?.LimitHealth(candidate);
            State = candidate;
            DiscoverRefuge();
            RelocateReservedLoot();
            RestoreItemEffects();
            RestoreStatuses();
            feedback.Clear();
            Message = "Restored the last complete turn.";
            return true;
        }

        private ExpeditionBoard BoardFor(ExpeditionState state, int floor)
        {
            if (state.layoutRevision == 2)
                return generatedBoards != null && floor < generatedBoards.Length ? generatedBoards[floor] : null;
            if (state.district == CargoDistrict.Trial)
                return boards[state.configuration * CargoDistricts.Floors + floor];

            int index = CargoDistricts.MainlineIndex(state.district) * CargoDistricts.Floors + floor;
            bool useVariant = state.layoutRevision == 1 && DistrictLayout.UsesAlternate(state.seed, state.district, floor);
            ExpeditionBoard[] layouts = useVariant ? districtVariants : districtBoards;
            return index >= 0 && index < layouts.Length ? layouts[index] : null;
        }

        public bool Act(ExpeditionAction action, Vector2Int direction = default, ExpeditionInteraction? interaction = null, int pickupIndex = -1,
            (FieldCargoSlot Slot, int Index)? replacement = null)
        {
            if (State.result != ExpeditionResult.Exploring)
                return false;

            Message = "";
            // 出口只接受由確認視窗送出的明確互動，走到出口、等待或一般拾取都不會換層。
            if (action == ExpeditionAction.Interact && interaction == ExpeditionInteraction.Departure)
                return pickupIndex < 0 && CanUseExit && PlayerOpportunity(() => true, true, leaveFloor: true);

            bool adjacent = direction != Vector2Int.zero && GridGeometry.Distance(Vector2Int.zero, direction) == 1;
            bool couldBeInterrupted = ExpeditionStatus.Strength(State.statuses, StatusKind.Paralysis) > 0 ||
                ExpeditionStatus.Strength(State.statuses, StatusKind.Confusion) > 0;
            bool canAttempt = couldBeInterrupted && action switch
            {
                ExpeditionAction.Move => adjacent && CanWalk(direction),
                ExpeditionAction.Wait => true,
                ExpeditionAction.Attack => adjacent && (!IsAimingTimedTrap || CanAimTimedTrapAt(State.player + direction)),
                ExpeditionAction.Interact => CanAttemptInteraction(interaction, pickupIndex),
                ExpeditionAction.UseTrial => State.hasTrialDrink,
                ExpeditionAction.UseRecoveryPotion => State.loadout?.HasMaterial(CargoKind.RecoveryPotion) == true,
                ExpeditionAction.UseCounterfeitPotion => State.loadout?.HasMaterial(CargoKind.CounterfeitRecoveryPotion) == true,
                ExpeditionAction.PlaceTrap => adjacent && CanPlaceTrapAt(State.player + direction),
                ExpeditionAction.UsePowder => adjacent && CanUsePowderAt(State.player + direction),
                _ => FieldConsumable.Cargo(action) is CargoKind kind && CanUseConsumable(kind, State.player + direction)
            };
            return PlayerOpportunity(() => ExecuteAction(action, canAttempt ? ConfusedDirection(action, direction) : direction,
                adjacent, interaction, pickupIndex, replacement), canAttempt);
        }

        private bool ExecuteAction(ExpeditionAction action, Vector2Int direction, bool adjacent,
            ExpeditionInteraction? interaction, int pickupIndex, (FieldCargoSlot Slot, int Index)? replacement) => action switch
            {
                ExpeditionAction.Move => adjacent && Walk(direction),
                ExpeditionAction.Wait => Wait(),
                ExpeditionAction.Attack => adjacent && Strike(direction),
                ExpeditionAction.Interact => Interact(interaction, pickupIndex, replacement),
                ExpeditionAction.UseTrial => DrinkTrial(),
                ExpeditionAction.UseRecoveryPotion => DrinkRecoveryPotion(CargoKind.RecoveryPotion),
                ExpeditionAction.UseCounterfeitPotion => DrinkRecoveryPotion(CargoKind.CounterfeitRecoveryPotion),
                ExpeditionAction.PlaceTrap => adjacent && PlaceTrap(State.player + direction),
                ExpeditionAction.UsePowder => adjacent && UsePowder(State.player + direction),
                _ => FieldConsumable.Cargo(action) is CargoKind kind && UseConsumable(kind, State.player + direction)
            };

        public bool RearrangeGear(int index, bool retain)
        {
            ExpeditionLoadout loadout = State.loadout;
            if (loadout == null || State.result != ExpeditionResult.Exploring || index < 0)
                return false;

            var previouslyEquipped = new HashSet<string>(loadout.EquippedGear().Select(gear => gear.id));
            int packIndex = index - 3;
            bool canSwap = retain
                ? packIndex < 0 ? loadout.CanSwapEquippedWithRetained((GearSlot)index) : loadout.CanSwapPackWithRetained(packIndex)
                : loadout.CanEquipFromPack(packIndex);
            if (!canSwap)
                return false;
            return PlayerOpportunity(() =>
            {
                bool changed = retain
                    ? packIndex < 0 ? loadout.SwapEquippedWithRetained((GearSlot)index) : loadout.SwapPackWithRetained(packIndex)
                    : loadout.EquipFromPack(packIndex);
                if (!changed)
                    return false;
                CompleteInventoryChange(previouslyEquipped, retain ? "Retained stack updated." : "Equipment changed.");
                return true;
            }, true);
        }

        private static readonly ProfilerMarker EnemyTurnMarker = new("Dandelion.Enemies.Turn");

        private void EndTurn(bool leaveFloor)
        {
            State.turn++;
            if (State.turn > State.temporaryHealthUntil)
                State.temporaryHealth = 0;
            Current.frost.RemoveAll(frost => frost.expires < State.turn);
            TriggerTimedTrap();
            if (!leaveFloor && State.health > 0 && !Current.enemies.Any(enemy => enemy.kind == EnemyKind.SortingMainframe))
            {
                Vector2Int[] belt = Conveyor.ToArray();
                if (belt.Length > 0)
                    MoveConveyor(belt);
            }
            State.gearEffects.RemoveAll(active => !active.IsActive(State.turn));
            // 教學踏上出口就結算通過。正式出勤仍由原本的撤離確認送出 leaveFloor。
            if ((isOrientation || leaveFloor) && AtExit)
            {
                AdvanceFloor();
                RecordEvents();
                return;
            }

            using (EnemyTurnMarker.Auto())
            {
                foreach (EnemyProgress enemy in Current.enemies)
                {
                    if (State.health == 0)
                        break;
                    if (enemy.health <= 0)
                        continue;
                    chain = new ReactionChain();
                    EnemyOpportunity(enemy);
                }
            }
            if (State.health == 0)
            {
                State.result = ExpeditionResult.Defeated;
                State.vouchers = 0;
                State.hasTrialDrink = false;
                State.slideTurns = 0;
            }
            if (pendingDropRelocation)
                RelocateReservedLoot();
            RecordEvents();
        }

        private void EnterFloor()
        {
            ShopSelection = 0;
            State.player = Board.Entry;
            Current.discoveredRooms = Board.DiscoveryMask(State.player);
            Current.sightedRooms = Board.VisibleRooms(State.player);
            DiscoverRefuge();
            RelocateReservedLoot();
        }

        private void DiscoverRefuge()
        {
            if (UsesSafeAreas && Board.InRefuge(State.player))
                Current.refugeVisited = true;
        }

        private void AdvanceFloor()
        {
            Emit(RoomCue.Exit, State.player, State.OnFinalFloor ? "Evacuated" : "Took the freight lift");
            State.experience += 2;
            if (!State.OnFinalFloor)
            {
                Current.timedTrap = null;
                State.floor++;
                if (State.difficulty == ExpeditionDifficulty.Easy)
                    Recover(easyRecovery);
                EnterFloor();
                Message = Board.HasBossArea
                    ? "The gate ahead is one-way. You can evacuate while the boss is still active."
                    : State.OnFinalFloor ? "Freight lift arrived. Follow the green evacuation marker." :
                    "Freight lift arrived. Find the next lift.";
                return;
            }

            State.experience += 2;
            State.slideTurns = 0;
            State.result = ExpeditionResult.Evacuated;
        }

        private bool Walk(Vector2Int direction)
        {
            Vector2Int target = State.player + direction;
            if (!PlayerCanStep(target))
            {
                Message = "That way is blocked.";
                return false;
            }
            if (EnemyAt(target) != null)
                return Strike(direction);

            Vector2Int previous = State.player;
            bool EscapedWarning() => Current.enemies.Any(enemy => enemy.warning.Contains(previous) && !enemy.warning.Contains(State.player));
            if (!AdvancePlayer(target, direction))
                return false;
            bool slide = State.slideTurns > 0 || (!ResistsTerrain && IceAt(State.player));
            if (State.slideTurns > 0)
                State.slideTurns--;
            if (slide)
            {
                Vector2Int next = State.player + direction;
                if (State.health > 0 && State.player != Board.Exit && PlayerCanStep(next) && EnemyAt(next) == null)
                    AdvancePlayer(next, direction);
            }
            if (State.health > 0 && EscapedWarning())
                TriggerGearEffects(GearEffectTrigger.EscapedWarning);
            return true;
        }

        // 首領遭遇會獨立啟動，只有地圖上能完整封閉的開口才阻止回程。
        private bool ReturnRouteSealed => Current.enteredBossArea && Board.HasOneWayGate;

        private bool PlayerCanStep(Vector2Int target) => GridGeometry.CanStep(State.player, target, Board.Blocks) &&
            (!ReturnRouteSealed || Board.InBossArea(target));

        private bool CanWalk(Vector2Int direction)
        {
            Vector2Int target = State.player + direction;
            return PlayerCanStep(target) && (!HasCrate(target) || CanPushCrate(direction));
        }

        public bool CanRouteStep(Vector2Int from, Vector2Int to, bool allowExposedDestination = false) =>
            (Board.IsDiscovered(Current, to) || (allowExposedDestination && Board.IsExposedBorder(Current, to))) &&
            GridGeometry.CanStep(from, to, Board.Blocks) && (!ReturnRouteSealed || Board.InBossArea(to)) &&
            !HasCrate(to) && VisibleEnemyAt(to) == null;

        public bool CanClickStep(Vector2Int target) => PlayerCanStep(target) && EnemyAt(target) == null &&
            (Board.IsDiscovered(Current, target) || Board.IsExposedBorder(Current, target));

        private bool AdvancePlayer(Vector2Int cell, Vector2Int direction)
        {
            if (HasCrate(cell) && !PushCrate(direction, depth: 1))
            {
                Message = "The crate cannot move that way.";
                return false;
            }
            ExpeditionEvent step = Travel(cell, direction, ExpeditionTravel.Step);
            State.player = cell;
            int previousRooms = Current.discoveredRooms;
            bool previouslyVisitedRefuge = Current.refugeVisited;
            int room = Board.DiscoveryMask(cell);
            Current.discoveredRooms |= room;
            if (Current.falseExitRoom != 0 && Current.falseExitRoom == room)
            {
                Current.falseExitRoom = 0;
                Message = GameText.Get("field.falseExitCleared", "There is no exit here.");
                Emit(RoomCue.Status, cell, Message, silent: true);
            }
            Current.sightedRooms |= Board.VisibleRooms(cell);
            DiscoverRefuge();
            if (previousRooms != Current.discoveredRooms || previouslyVisitedRefuge != Current.refugeVisited)
                step.arrival = Board.CaptureDiscovery(Current);
            if (!Current.enteredBossArea && Board.InBossArea(cell))
            {
                Current.enteredBossArea = true;
                if (Board.HasOneWayGate)
                    Emit(RoomCue.Gate, cell, GameText.Get("field.gateLocked", "Return route sealed"));
            }
            if (Board.Hazard == cell)
                HurtPlayer(JournalSubject.Text("Floor hazard"), FieldBalance.floorHazardDamage, true);
            React(cell, 0);
            return true;
        }

        public IEnumerable<Vector2Int> AttackCells(Vector2Int direction)
        {
            AttackPattern pattern = State.loadout == null ? attack : State.loadout.ResolveAttackPattern(attack);
            foreach (Vector2Int offset in pattern.Offsets(direction))
            {
                Vector2Int target = State.player + offset;
                if (GridGeometry.ClearLine(State.player, target, BlocksPlayerAttack))
                    yield return target;
            }
        }

        private bool BlocksPlayerAttack(Vector2Int cell) =>
            Board.Blocks(cell) || HasCrate(cell) || (ReturnRouteSealed && !Board.InBossArea(cell));

        private bool Strike(Vector2Int direction)
        {
            if (IsAimingTimedTrap)
                return PlaceTimedTrap(State.loadout.weapon, State.player + direction);
            JournalSubject weapon = State.loadout?.weapon is Gear gear ? JournalSubject.Gear(gear.kind) : JournalSubject.Text("unarmed strike");
            ExpeditionEvent swing = Emit(RoomCue.Attack, State.player, "", motion: ActorMotion.Strike, direction: direction,
                phrase: new JournalPhrase(JournalPhraseKind.Attack, weapon));
            swing.attackGear = State.loadout?.weapon?.kind;
            swing.attackVisual = swing.attackGear switch
            {
                GearKind.ServiceTool or GearKind.SnowLeopardClaw or GearKind.LiveRecoveryNet => ExpeditionAttackVisual.Thrust,
                GearKind.DualExtendingPole => ExpeditionAttackVisual.DualThrust,
                GearKind.SalvageTool or GearKind.JellyFoamNozzle or GearKind.ScrapBat => ExpeditionAttackVisual.Sweep,
                _ => ExpeditionAttackVisual.Shove
            };
            var targets = new List<Vector2Int>(AttackCells(direction));
            int damage = Mathf.Max(0, State.Attack + ConsumeAttackBonus() + DirectDamageModifier);
            Message = "The strike hits nothing.";
            bool foundTarget = State.loadout?.weapon == null && State.loadout != null &&
                !Board.Blocks(State.player + direction) && HasCrate(State.player + direction) &&
                (!ReturnRouteSealed || Board.InBossArea(State.player + direction)) && PushCrate(direction, depth: 1);
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (enemy.health == 0 || !EnemyFootprint.Hit(enemy, targets))
                    continue;
                foundTarget = true;
                if (EnemyDodged(enemy))
                {
                    var dodge = new JournalPhrase(JournalPhraseKind.EnemyDodged, JournalSubject.Enemy(enemy.kind));
                    Message = dodge.Present("");
                    Emit(RoomCue.Evade, enemy.position, "", silent: true, phrase: dodge);
                }
                else
                {
                    HurtEnemy(enemy, ExpeditionDamage.Resolve(damage, EnemyDefense(enemy)));
                    TriggerGearEffects(GearEffectTrigger.DirectHit, target: enemy.position);
                    int push = State.loadout?.weapon is Gear equipped ? ItemCatalog.Current.Balance(equipped.kind).pushDistance :
                        State.loadout != null ? 1 : 0;
                    for (int step = 0; step < push && enemy.health > 0 &&
                        GridGeometry.CanStep(enemy.position, enemy.position + direction, Board.Blocks); step++)
                    {
                        Vector2Int prior = enemy.position;
                        PushEnemy(enemy, direction, false, 1);
                        if (enemy.position == prior)
                            break;
                    }
                }
            }
            if (!foundTarget)
                Emit(RoomCue.Miss, State.player, "The strike hits nothing.", silent: true);
            feedback[^1].endsAttack = true;
            return true;
        }

        private bool Wait()
        {
            waitedThisTurn = true;
            TriggerGearEffects(GearEffectTrigger.Wait);
            return true;
        }

        private bool DrinkTrial()
        {
            if (!State.hasTrialDrink)
                return false;
            State.hasTrialDrink = false;
            State.slideTurns = 0;
            ApplyItemEffects(ItemCatalog.Current.Effects(State.researchFormula), ItemEffectTrigger.Use,
                State.player, "Research sample");
            Message = GameText.Get("field.trialUsed", "Used {0}.", TrialOffer);
            Emit(RoomCue.PickUp, State.player, Message, item: new ExpeditionItemChange(State.researchFormula, -1));
            return true;
        }

        private bool CollectCloth()
        {
            if (Current.clothTaken || State.loadout == null || !State.loadout.AddMaterial(CargoKind.Cloth, ClothPickupQuantity))
                return false;
            Current.clothTaken = true;
            return true;
        }

        private int Recover(int amount)
        {
            int before = State.health;
            State.health = Mathf.Min(State.HealthLimit, before + amount);
            return State.health - before;
        }

        public bool CanActivateHeavyPress => Board.HeavySwitch == State.player && !Current.heavyPressUsed;

        private bool HeavyPress()
        {
            Vector2Int origin = Board.Hazard ?? State.player;
            Emit(RoomCue.Switch, State.player, "Heavy switch pressed");
            Current.heavyPressUsed = true;
            TriggerGearEffects(GearEffectTrigger.SwitchFired);
            float multiplier = State.mechanismsRevision == 0 ? 1f + GearEffectStrength(GearEffectKind.ChainIncrease) : ChainMultiplier(1);
            int hits = 0;
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (enemy.health <= 0 || !HeavyPressReaches(origin, EnemyFootprint.ClosestCell(enemy, origin)))
                    continue;
                hits++;
                Vector2Int delta = enemy.position - origin;
                Vector2Int offset = GridGeometry.Direction(delta);
                if (enemy.kind == EnemyKind.TestRobot)
                    offset = Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? new Vector2Int(offset.x, 0) : new Vector2Int(0, offset.y);
                PushEnemy(enemy, offset, true, 1);
                HurtEnemy(enemy, ExpeditionDamage.Resolve(FieldBalance.heavyPressDamage, EnemyDefense(enemy), multiplier: multiplier),
                    multiplier, "Heavy press");
            }
            var result = new JournalPhrase(JournalPhraseKind.HeavyPress, amount: hits);
            Emit(RoomCue.Plate, origin, "Heavy press released", phrase: result);
            Message = result.Present("");
            return true;
        }

        private bool HeavyPressReaches(Vector2Int origin, Vector2Int cell) =>
            GridGeometry.Distance(origin, cell) <= FieldBalance.heavyPressRange && GridGeometry.ClearLine(origin, cell, Board.Blocks);

        public ExpeditionEvent RecentHeavyPress => State.recentEvents?.FindLast(entry => entry.turn == State.turn &&
            entry.floor == State.floor && entry.label == "Heavy press released");

        public IEnumerable<Vector2Int> HeavyPressArea()
        {
            Vector2Int? origin = RecentHeavyPress?.cell;
            if (!origin.HasValue && CanActivateHeavyPress)
                origin = Board.Hazard ?? State.player;
            return origin.HasValue ? PressAreaAround(origin.Value) : System.Array.Empty<Vector2Int>();
        }

        private IEnumerable<Vector2Int> PressAreaAround(Vector2Int origin)
        {
            int range = FieldBalance.heavyPressRange;
            BoundsInt bounds = Board.GroundBounds;
            for (int y = Mathf.Max(bounds.yMin, origin.y - range); y <= Mathf.Min(bounds.yMax - 1, origin.y + range); y++)
            {
                for (int x = Mathf.Max(bounds.xMin, origin.x - range); x <= Mathf.Min(bounds.xMax - 1, origin.x + range); x++)
                {
                    var cell = new Vector2Int(x, y);
                    if (!Board.Blocks(cell) && Board.IsDiscovered(Current, cell) && HeavyPressReaches(origin, cell))
                        yield return cell;
                }
            }
        }

        private void ActEnemy(EnemyProgress enemy)
        {
            if (enemy.recovering)
            {
                enemy.recovering = false;
                return;
            }
            if (enemy.warning.Count > 0)
            {
                if (!ResolveDistrictWarning(enemy))
                    Charge(enemy);
                return;
            }
            if (!enemy.recoveringFromStrike && ConfusedEnemyAction(enemy))
                return;

            Vector2Int nearest = EnemyFootprint.ClosestCell(enemy, State.player);
            int range = GridGeometry.Distance(nearest, State.player);
            bool seesPlayer = range <= DetectionRange(enemy) && GridGeometry.ClearLine(nearest, State.player, BlocksPursuit);
            if (seesPlayer)
            {
                enemy.chasing = true;
                enemy.lastSeen = State.player;
            }
            // 首領普攻後留一回合追近或轉向，玩家能先補給或往出口移動。
            if (enemy.recoveringFromStrike)
            {
                enemy.recoveringFromStrike = false;
                if (range > 1)
                    Pursue(enemy);
                else
                    Emit(RoomCue.Recover, enemy.position, "", silent: true, motion: ActorMotion.Recover,
                        actorIndex: enemy.placement, direction: GridGeometry.Direction(State.player - nearest));
                return;
            }
            if (State.layoutRevision == 2 && IsBoss(enemy.kind) && seesPlayer && range == 1 &&
                (enemy.kind == EnemyKind.GiantShawarma || !enemy.prefersSpecial))
            {
                StrikePlayer(enemy);
                enemy.recoveringFromStrike = true;
                if (enemy.kind != EnemyKind.GiantShawarma)
                    enemy.prefersSpecial = true;
                return;
            }
            if (InvestigateNoise(enemy))
                return;
            if (ActDistrictEnemy(enemy, seesPlayer, range))
                return;
            EnemyLogic(enemy, seesPlayer, range);
        }

        private int DetectionRange(EnemyProgress enemy) =>
            6 - (waitedThisTurn && !enemy.chasing ? ArmorBalance?.waitDetectionReduction ?? 0 : 0);

        private bool Pursue(EnemyProgress enemy)
        {
            if (!enemy.chasing)
                return false;
            if (enemy.position == enemy.lastSeen)
            {
                enemy.chasing = false;
                return false;
            }
            return StepToward(enemy, enemy.lastSeen);
        }

        private bool StepToward(EnemyProgress enemy, Vector2Int target, bool fromAnchor = false)
        {
            if (enemy.kind == EnemyKind.TestRobot && State.turn % 2 != 0)
                return false;

            Vector2Int origin = fromAnchor ? enemy.position : EnemyFootprint.ClosestCell(enemy, target);
            Vector2Int offset = GridGeometry.Direction(target - origin);
            if (enemy.kind != EnemyKind.TestRobot && TryMoveEnemy(enemy, offset))
                return true;
            return TryMoveEnemy(enemy, new Vector2Int(offset.x, 0)) || TryMoveEnemy(enemy, new Vector2Int(0, offset.y));
        }

        private bool Warn(EnemyProgress enemy)
        {
            Vector2Int delta = State.player - enemy.position;
            if (delta.x != 0 && delta.y != 0)
                return false;

            Vector2Int direction = GridGeometry.Direction(delta);
            enemy.warningOrigin = enemy.position;
            for (int step = 1; step <= 6; step++)
            {
                Vector2Int cell = enemy.position + direction * step;
                if (BlocksPursuit(cell) || (enemy.kind == EnemyKind.GiantShawarma && !Board.InBossArea(cell)))
                    break;
                enemy.warning.Add(cell);
            }
            if (enemy.warning.Count == 0)
                return false;
            ExpeditionEvent warning = Emit(RoomCue.Warning, enemy.position, "",
                motion: enemy.kind == EnemyKind.GiantShawarma ? ActorMotion.Windup : ActorMotion.None,
                actorIndex: enemy.placement, direction: direction, phrase: new JournalPhrase(JournalPhraseKind.Windup, JournalSubject.Enemy(enemy.kind)));
            warning.warning = enemy.warning.ToArray();
            Message = GameText.Get("field.windupWarning", "{0} is winding up. Dodge the marked tiles.", Name(enemy.kind));
            return true;
        }

        private void Charge(EnemyProgress enemy)
        {
            Emit(RoomCue.Dash, enemy.position, "", actorIndex: enemy.placement,
                phrase: new JournalPhrase(JournalPhraseKind.Charge, JournalSubject.Enemy(enemy.kind))).warning = System.Array.Empty<Vector2Int>();
            if (enemy.position == enemy.warningOrigin)
            {
                Vector2Int direction = enemy.warning.Count > 0 ? GridGeometry.Direction(enemy.warning[0] - enemy.position) : Vector2Int.zero;
                foreach (Vector2Int cell in enemy.warning)
                {
                    if (cell == State.player)
                    {
                        Travel(cell, direction, ExpeditionTravel.Contact, enemy.placement);
                        HurtPlayerDirect(enemy, enemy.kind == EnemyKind.GiantShawarma
                            ? FieldBalance.shawarmaChargeDamage : FieldBalance.palletChargeDamage);
                        Travel(enemy.position, direction, ExpeditionTravel.Recoil, enemy.placement);
                        break;
                    }
                    if (BlocksEnemy(enemy, cell))
                        break;
                    if (HasCrate(cell))
                    {
                        Travel(cell, direction, ExpeditionTravel.Contact, enemy.placement);
                        if (!PushCrate(direction, depth: 1) || enemy.health == 0 || State.health == 0)
                        {
                            Travel(enemy.position, direction, ExpeditionTravel.Recoil, enemy.placement);
                            break;
                        }
                    }
                    MoveEnemyAndReact(enemy, cell, 0, ExpeditionTravel.Charge);
                    if (enemy.health == 0 || State.health == 0)
                        break;
                }
            }
            enemy.warning.Clear();
            enemy.recovering = enemy.kind == EnemyKind.GiantShawarma;
            if (enemy.recovering && enemy.health > 0)
                Emit(RoomCue.Recover, enemy.position, "", silent: true, motion: ActorMotion.Recover, actorIndex: enemy.placement,
                    phrase: new JournalPhrase(JournalPhraseKind.Recover, JournalSubject.Enemy(enemy.kind)));
        }

        private bool TryMoveEnemy(EnemyProgress enemy, Vector2Int offset)
        {
            if (!CanMoveEnemy(enemy, offset))
                return false;
            MoveEnemyAndReact(enemy, enemy.position + offset, 0, ExpeditionTravel.Step);
            if (enemy.kind == EnemyKind.FittingSeal && enemy.health > 0 && IceAt(enemy.position) && CanMoveEnemy(enemy, offset))
                MoveEnemyAndReact(enemy, enemy.position + offset, 0, ExpeditionTravel.Step);
            return true;
        }

        private bool CanMoveEnemy(EnemyProgress enemy, Vector2Int offset) => offset != Vector2Int.zero &&
            GridGeometry.CanStep(enemy.position, enemy.position + offset, BlocksPursuit) &&
            EnemyFootprint.Fits(enemy, enemy.position + offset, cell => BlocksEnemy(enemy, cell) || HasCrate(cell));

        private bool BlocksPursuit(Vector2Int cell) => Board.Blocks(cell) || (UsesSafeAreas && Board.InRefuge(cell));

        private bool BlocksEnemy(EnemyProgress enemy, Vector2Int cell) => BlocksPursuit(cell) || cell == State.player ||
            (IsBoss(enemy.kind) && !Board.InBossArea(cell)) || EnemyAt(cell, enemy) != null;

        private EnemyProgress EnemyAt(Vector2Int cell, EnemyProgress except = null)
        {
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (enemy != except && enemy.health > 0 && EnemyFootprint.Occupies(enemy, cell))
                    return enemy;
            }
            return null;
        }

        private void HurtEnemy(EnemyProgress enemy, int damage, float multiplier = 1f, string source = "Strike")
        {
            if (enemy.health == 0)
                return;
            damage = Mathf.Clamp(damage, 0, enemy.health);
            enemy.health -= damage;
            ExpeditionEvent hit = Emit(RoomCue.Damage, enemy.position, "", damage, multiplier, motion: ActorMotion.Hurt, actorIndex: enemy.placement,
                phrase: new JournalPhrase(JournalPhraseKind.Hit, JournalSubject.Text(source), JournalSubject.Enemy(enemy.kind)));
            hit.defeated = enemy.health == 0;
            Message = GameText.Get("field.enemyHurt", "{0} loses {1} HP.", Name(enemy.kind), damage);
            if (enemy.health > 0)
                return;
            State.RegisterDefeat(enemy.kind);
            enemy.warning.Clear();
            DropEnemyMaterials(enemy);
            int experience = IsBoss(enemy.kind) ? 3 : 1;
            State.experience += experience;
            State.bossDefeated |= IsBoss(enemy.kind);
            Message = GameText.Get("field.enemyDefeated", "{0} defeated. +{1} XP.", Name(enemy.kind), experience);
        }

        private void HurtPlayer(JournalSubject source, int damage, bool environment = false, float multiplier = 1f)
        {
            int adjusted = environment ? damage : Mathf.Max(0, damage + DirectDamageModifier);
            int resolved = ExpeditionDamage.Resolve(adjusted, State.Defense, PlayerProtection(environment), multiplier);
            int remaining = SpendTemporaryHealth(resolved);
            ApplyHealthDamage(source, environment ? remaining : InterceptLethalHit(remaining), multiplier);
        }

        private void DamagePlayer(JournalSubject source, int damage, float multiplier = 1f)
        {
            ApplyHealthDamage(source, SpendTemporaryHealth(damage), multiplier);
        }

        private void ApplyHealthDamage(JournalSubject source, int damage, float multiplier)
        {
            damage = Mathf.Clamp(damage, 0, State.health);
            State.health -= damage;
            Emit(RoomCue.Damage, State.player, "", damage, multiplier, motion: ActorMotion.Hurt,
                phrase: new JournalPhrase(JournalPhraseKind.Hit, source, JournalSubject.Text("You"))).playerHealth = State.health;
            Message = GameText.Get("field.playerHurt", "{0} hits you for {1} HP.", source.Name, damage);
        }

        public static string Name(EnemyKind kind) => GameText.Get(EnemyNameKey(kind),
            ItemCatalog.IsAuthored((int)kind) ? $"Enemy {kind}" : EnemyNameKey(kind));

        public static string EnemyNameKey(EnemyKind kind) => kind switch
        {
            EnemyKind.Chicken => "Four-legged chicken",
            EnemyKind.PalletTug => "Pallet tug",
            EnemyKind.Shawarma => "Live shawarma",
            EnemyKind.GiantShawarma => "Giant shawarma",
            EnemyKind.RepairSpider => "補破網維修蛛",
            EnemyKind.SortingMainframe => "報廢分揀主機",
            EnemyKind.FittingSeal => "試穿海豹",
            EnemyKind.JokeVendor => "冷笑話販賣機",
            EnemyKind.FreezerKing => "冰箱門大王",
            EnemyKind.ReverseExitLight => "逆向疏散燈",
            EnemyKind.UncountedMannequin => "未盤點展示偶",
            EnemyKind.UnclaimedParcel => "無人簽收件",
            EnemyKind.SecondReturnCabinet => "二次退貨櫃",
            _ => ItemCatalog.IsAuthored((int)kind) ? $"enemy.{kind}.name" : "Freight robot"
        };
    }
}
