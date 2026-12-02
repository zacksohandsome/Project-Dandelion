using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ExpeditionAction { Move, Wait, Attack, Interact, UseTrial, PlaceTrap, UsePowder, UseRecoveryPotion, UseCounterfeitPotion }

    public sealed partial class ExpeditionTurns
    {
        private readonly ExpeditionBoard[] boards;
        private readonly ExpeditionBoard[] districtBoards;
        private readonly ExpeditionBoard[] districtVariants;
        private readonly AttackPattern attack;
        private readonly int easyRecovery;
        private readonly List<ExpeditionEvent> feedback = new();

        public ExpeditionTurns(ExpeditionBoard[] boards, AttackPattern attack, int easyRecovery, ExpeditionBoard[] districtBoards = null,
            ExpeditionBoard[] districtVariants = null, ExpeditionTuning tuning = null)
        {
            this.boards = boards;
            this.districtBoards = districtBoards ?? System.Array.Empty<ExpeditionBoard>();
            this.districtVariants = districtVariants ?? System.Array.Empty<ExpeditionBoard>();
            this.attack = attack;
            this.tuning = tuning;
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
                if (!State.bossDefeated || State.bossToolTaken || State.floor != 1)
                    return null;
                foreach (EnemyProgress enemy in Current.enemies)
                {
                    if (enemy.kind == EnemyKind.GiantShawarma && enemy.health == 0)
                        return enemy.position;
                }
                return null;
            }
        }

        public void Start(int configuration, ExpeditionDifficulty difficulty, int seed, string dispatchId = null,
            ExpeditionLoadout loadout = null, CargoDistrict district = CargoDistrict.Trial)
        {
            if (seed == 0)
                seed = 1;
            feedback.Clear();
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
                researchFormula = district == CargoDistrict.Trial ? ResearchFormula.GlideTonic : ResearchSamples.Select(seed),
                layoutRevision = district != CargoDistrict.Trial && districtVariants.Length != 0 ? 1 : 0,
                health = loadout?.MaxHealth ?? ExpeditionState.MaximumHealth
            };
            if (State.layoutRevision != 0 && (BoardFor(State, 0).HasMechanisms || BoardFor(State, 1).HasMechanisms))
                State.mechanismsRevision = 1;
            for (int floor = 0; floor < 2; floor++)
                State.floors.Add(BoardFor(State, floor).NewProgress(difficulty, State.mechanismsRevision != 0));
            EnterFloor();
            TriggerGearEffects(GearEffectTrigger.Equipped);
            Message = GameText.Get("field.findLiftSafe", "Find the freight lift. The painted floor marks the safe area.");
        }

        public bool TryRestore(ExpeditionState candidate)
        {
            if (candidate == null || !candidate.IsValid(allowRebalancedHealth: true))
                return false;

            for (int floor = 0; floor < 2; floor++)
            {
                ExpeditionBoard board = BoardFor(candidate, floor);
                if (board == null)
                    return false;
                if (candidate.floors[floor].groundCargo != null && candidate.floors[floor].groundCargo.Exists(cargo => board.Blocks(cargo.cell)))
                    return false;
                FloorMechanisms mechanisms = candidate.floors[floor].mechanisms;
                if (!MechanismsFit(board, mechanisms, candidate.mechanismsRevision != 0))
                    return false;
                var traps = candidate.floors[floor].Traps;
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
            RestoreItemEffects();
            RestoreStatuses();
            feedback.Clear();
            Message = "Restored the last complete turn.";
            return true;
        }

        private ExpeditionBoard BoardFor(ExpeditionState state, int floor)
        {
            if (state.district == CargoDistrict.Trial)
                return boards[state.configuration * CargoDistricts.Floors + floor];

            int index = ((int)state.district - 1) * CargoDistricts.Floors + floor;
            bool useVariant = state.layoutRevision == 1 && DistrictLayout.UsesAlternate(state.seed, state.district, floor);
            ExpeditionBoard[] layouts = useVariant ? districtVariants : districtBoards;
            return index < layouts.Length ? layouts[index] : null;
        }

        public bool Act(ExpeditionAction action, Vector2Int direction = default, ExpeditionInteraction? interaction = null, int pickupIndex = -1)
        {
            if (State.result != ExpeditionResult.Exploring)
                return false;

            Message = "";
            bool adjacent = direction != Vector2Int.zero && GridGeometry.Distance(Vector2Int.zero, direction) == 1;
            bool couldBeInterrupted = ExpeditionStatus.Strength(State.statuses, StatusKind.Paralysis) > 0 ||
                ExpeditionStatus.Strength(State.statuses, StatusKind.Confusion) > 0;
            bool canAttempt = couldBeInterrupted && action switch
            {
                ExpeditionAction.Move => adjacent && CanWalk(direction),
                ExpeditionAction.Wait => true,
                ExpeditionAction.Attack => adjacent,
                ExpeditionAction.Interact => CanAttemptInteraction(interaction, pickupIndex),
                ExpeditionAction.UseTrial => State.hasTrialDrink,
                ExpeditionAction.UseRecoveryPotion => State.loadout?.HasMaterial(CargoKind.RecoveryPotion) == true,
                ExpeditionAction.UseCounterfeitPotion => State.loadout?.HasMaterial(CargoKind.CounterfeitRecoveryPotion) == true,
                ExpeditionAction.PlaceTrap => adjacent && CanPlaceTrapAt(State.player + direction),
                ExpeditionAction.UsePowder => adjacent && CanUsePowderAt(State.player + direction),
                _ => false
            };
            return PlayerOpportunity(() => ExecuteAction(action, canAttempt ? ConfusedDirection(action, direction) : direction,
                adjacent, interaction, pickupIndex), canAttempt);
        }

        private bool ExecuteAction(ExpeditionAction action, Vector2Int direction, bool adjacent,
            ExpeditionInteraction? interaction, int pickupIndex) => action switch
            {
                ExpeditionAction.Move => adjacent && Walk(direction),
                ExpeditionAction.Wait => Wait(),
                ExpeditionAction.Attack => adjacent && Strike(direction),
                ExpeditionAction.Interact => Interact(interaction, pickupIndex),
                ExpeditionAction.UseTrial => DrinkTrial(),
                ExpeditionAction.UseRecoveryPotion => DrinkRecoveryPotion(CargoKind.RecoveryPotion),
                ExpeditionAction.UseCounterfeitPotion => DrinkRecoveryPotion(CargoKind.CounterfeitRecoveryPotion),
                ExpeditionAction.PlaceTrap => adjacent && PlaceTrap(State.player + direction),
                ExpeditionAction.UsePowder => adjacent && UsePowder(State.player + direction),
                _ => false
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

        private void EndTurn()
        {
            State.turn++;
            State.gearEffects.RemoveAll(active => !active.IsActive(State.turn));
            if (State.health > 0 && State.player == Board.Exit)
            {
                AdvanceFloor();
                RecordEvents();
                return;
            }

            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (State.health == 0)
                    break;
                if (enemy.health > 0 && (Current.discoveredRooms & enemy.room) != 0)
                {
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
            RecordEvents();
        }

        private void EnterFloor()
        {
            State.player = Board.Entry;
            Current.discoveredRooms = Board.DiscoveryMask(State.player);
            Current.sightedRooms = Board.VisibleRooms(State.player);
            DiscoverRefuge();
        }

        private void DiscoverRefuge()
        {
            if (UsesSafeAreas && Board.InRefuge(State.player))
                Current.refugeVisited = true;
        }

        private void AdvanceFloor()
        {
            Emit(RoomCue.Exit, State.player, State.floor == 0 ? "Took the freight lift" : "Evacuated");
            State.experience += 2;
            if (State.floor == 0)
            {
                State.floor = 1;
                if (State.difficulty == ExpeditionDifficulty.Easy)
                    Recover(easyRecovery);
                EnterFloor();
                Message = Board.HasBossArea
                    ? "The gate ahead is one-way. You can evacuate while the boss is still active."
                    : "Freight lift arrived. Follow the green evacuation marker.";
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

            if (!AdvancePlayer(target, direction))
                return false;
            if (State.slideTurns > 0)
            {
                State.slideTurns--;
                Vector2Int next = State.player + direction;
                if (State.health > 0 && State.player != Board.Exit && PlayerCanStep(next) && EnemyAt(next) == null)
                    AdvancePlayer(next, direction);
            }
            return true;
        }

        private bool PlayerCanStep(Vector2Int target) => GridGeometry.CanStep(State.player, target, Board.Blocks) &&
            (!Current.enteredBossArea || Board.InBossArea(target));

        private bool CanWalk(Vector2Int direction)
        {
            Vector2Int target = State.player + direction;
            return PlayerCanStep(target) && (!HasCrate(target) || CanPushCrate(direction));
        }

        public bool CanRouteStep(Vector2Int from, Vector2Int to, bool allowExposedDestination = false) =>
            (Board.IsDiscovered(Current, to) || (allowExposedDestination && Board.IsExposedBorder(Current, to))) &&
            GridGeometry.CanStep(from, to, Board.Blocks) && (!Current.enteredBossArea || Board.InBossArea(to)) &&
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
            Current.discoveredRooms |= Board.DiscoveryMask(cell);
            Current.sightedRooms |= Board.VisibleRooms(cell);
            DiscoverRefuge();
            if (previousRooms != Current.discoveredRooms || previouslyVisitedRefuge != Current.refugeVisited)
                step.arrival = Board.CaptureDiscovery(Current);
            if (!Current.enteredBossArea && Board.InBossArea(cell))
            {
                Current.enteredBossArea = true;
                Emit(RoomCue.Gate, cell, "One-way gate closed");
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
            Board.Blocks(cell) || HasCrate(cell) || (Current.enteredBossArea && !Board.InBossArea(cell));

        private bool Strike(Vector2Int direction)
        {
            JournalSubject weapon = State.loadout?.weapon is Gear gear ? JournalSubject.Gear(gear.kind) : JournalSubject.Text("unarmed strike");
            Emit(RoomCue.Attack, State.player, "", motion: ActorMotion.Strike, direction: direction,
                phrase: new JournalPhrase(JournalPhraseKind.Attack, weapon)).attackVisual = State.loadout?.weapon?.kind switch
                {
                    GearKind.ServiceTool => ExpeditionAttackVisual.Thrust,
                    GearKind.SalvageTool => ExpeditionAttackVisual.Sweep,
                    _ => ExpeditionAttackVisual.Shove
                };
            var targets = new List<Vector2Int>(AttackCells(direction));
            int damage = State.Attack + ConsumeAttackBonus();
            Message = "The strike hits nothing.";
            bool foundTarget = State.loadout?.weapon == null && State.loadout != null &&
                !Board.Blocks(State.player + direction) && HasCrate(State.player + direction) &&
                (!Current.enteredBossArea || Board.InBossArea(State.player + direction)) && PushCrate(direction, depth: 1);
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
                    if (State.loadout != null && State.loadout.weapon == null && enemy.health > 0 &&
                        GridGeometry.CanStep(enemy.position, enemy.position + direction, Board.Blocks))
                    {
                        PushEnemy(enemy, direction, false, 1);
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

        private void Recover(int amount) => State.health = Mathf.Min(State.HealthLimit, State.health + amount);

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
                Charge(enemy);
                return;
            }
            if (ConfusedEnemyAction(enemy))
                return;

            Vector2Int nearest = EnemyFootprint.ClosestCell(enemy, State.player);
            int range = GridGeometry.Distance(nearest, State.player);
            bool seesPlayer = range <= 6 && GridGeometry.ClearLine(nearest, State.player, BlocksPursuit);
            if (seesPlayer)
            {
                enemy.chasing = true;
                enemy.lastSeen = State.player;
            }
            EnemyLogic(enemy, seesPlayer, range);
        }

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
                        HurtPlayerDirect(enemy, enemy.kind == EnemyKind.GiantShawarma ? 4 : 3);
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
            return true;
        }

        private bool CanMoveEnemy(EnemyProgress enemy, Vector2Int offset) => offset != Vector2Int.zero &&
            GridGeometry.CanStep(enemy.position, enemy.position + offset, BlocksPursuit) &&
            EnemyFootprint.Fits(enemy, enemy.position + offset, cell => BlocksEnemy(enemy, cell) || HasCrate(cell));

        private bool BlocksPursuit(Vector2Int cell) => Board.Blocks(cell) || (UsesSafeAreas && Board.InRefuge(cell));

        private bool BlocksEnemy(EnemyProgress enemy, Vector2Int cell) => BlocksPursuit(cell) || cell == State.player ||
            (enemy.kind == EnemyKind.GiantShawarma && !Board.InBossArea(cell)) || EnemyAt(cell, enemy) != null;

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
            enemy.health = Mathf.Max(0, enemy.health - damage);
            ExpeditionEvent hit = Emit(RoomCue.Damage, enemy.position, "", damage, multiplier, motion: ActorMotion.Hurt, actorIndex: enemy.placement,
                phrase: new JournalPhrase(JournalPhraseKind.Hit, JournalSubject.Text(source), JournalSubject.Enemy(enemy.kind)));
            hit.defeated = enemy.health == 0;
            Message = GameText.Get("field.enemyHurt", "{0} loses {1} HP.", Name(enemy.kind), damage);
            if (enemy.health > 0)
                return;
            enemy.warning.Clear();
            DropEnemyMaterials(enemy);
            int experience = enemy.kind == EnemyKind.GiantShawarma ? 3 : 1;
            State.experience += experience;
            State.bossDefeated |= enemy.kind == EnemyKind.GiantShawarma;
            Message = GameText.Get("field.enemyDefeated", "{0} defeated. +{1} XP.", Name(enemy.kind), experience);
        }

        private void HurtPlayer(JournalSubject source, int damage, bool environment = false, float multiplier = 1f)
        {
            DamagePlayer(source, ExpeditionDamage.Resolve(damage, State.Defense, State.loadout?.Mitigation(environment) ?? 0f, multiplier),
                multiplier);
        }

        private void DamagePlayer(JournalSubject source, int damage, float multiplier = 1f)
        {
            State.health = Mathf.Max(0, State.health - damage);
            Emit(RoomCue.Damage, State.player, "", damage, multiplier, motion: ActorMotion.Hurt,
                phrase: new JournalPhrase(JournalPhraseKind.Hit, source, JournalSubject.Text("You"))).playerHealth = State.health;
            Message = GameText.Get("field.playerHurt", "{0} hits you for {1} HP.", source.Name, damage);
        }

        public static string Name(EnemyKind kind) => GameText.Ui(kind switch
        {
            EnemyKind.Chicken => "Four-legged chicken",
            EnemyKind.PalletTug => "Pallet tug",
            EnemyKind.Shawarma => "Live shawarma",
            EnemyKind.GiantShawarma => "Giant shawarma",
            _ => "Freight robot"
        });
    }
}
