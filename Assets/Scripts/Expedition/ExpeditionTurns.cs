using System.Collections.Generic;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ExpeditionAction { Move, Wait, Attack, Interact, UseTrial, PlaceTrap, UsePowder }

    public sealed partial class ExpeditionTurns
    {
        private readonly ExpeditionBoard[] boards;
        private readonly ExpeditionBoard[] districtBoards;
        private readonly ExpeditionBoard[] districtVariants;
        private readonly AttackPattern attack;
        private readonly AttackPattern thrust;
        private readonly AttackPattern sweep;
        private readonly int easyRecovery;
        private readonly List<ExpeditionEvent> feedback = new();

        public ExpeditionTurns(ExpeditionBoard[] boards, AttackPattern attack, int easyRecovery, ExpeditionBoard[] districtBoards = null,
            AttackPattern thrust = null, AttackPattern sweep = null, ExpeditionBoard[] districtVariants = null, ExpeditionTuning tuning = null)
        {
            this.boards = boards;
            this.districtBoards = districtBoards ?? System.Array.Empty<ExpeditionBoard>();
            this.districtVariants = districtVariants ?? System.Array.Empty<ExpeditionBoard>();
            this.attack = attack;
            this.thrust = thrust;
            this.sweep = sweep;
            this.tuning = tuning;
            this.easyRecovery = easyRecovery;
        }

        public ExpeditionState State { get; private set; }
        public ExpeditionBoard Board => BoardFor(State, State.floor);
        public FloorProgress Current => State.floors[State.floor];
        public bool UsesRoomExploration => State.layoutRevision != 0;
        public string Message { get; private set; }
        public ExpeditionEvent[] TakeFeedback()
        {
            ExpeditionEvent[] cues = feedback.ToArray();
            feedback.Clear();
            return cues;
        }

        private void Emit(RoomCue cue, Vector2Int cell, string label, int damage = 0, float multiplier = 1f, bool silent = false,
            ActorMotion motion = ActorMotion.None, int actorIndex = -1, Vector2Int direction = default)
        {
            feedback.Add(new ExpeditionEvent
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
                direction = direction
            });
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
                researchFormula = district == CargoDistrict.Trial ? ResearchFormula.GlideTonic : ResearchSamples.Select(seed),
                layoutRevision = district != CargoDistrict.Trial && districtVariants.Length != 0 ? 1 : 0,
                health = loadout?.MaxHealth ?? ExpeditionState.MaximumHealth
            };
            if (State.layoutRevision != 0 && (BoardFor(State, 0).HasMechanisms || BoardFor(State, 1).HasMechanisms))
                State.mechanismsRevision = 1;
            for (int floor = 0; floor < 2; floor++)
                State.floors.Add(BoardFor(State, floor).NewProgress(difficulty, State.mechanismsRevision != 0));
            EnterFloor();
            TriggerCharm(CharmTrigger.Equipped);
            Message = "Find the freight lift. The supply station is marked in cyan.";
        }

        public bool TryRestore(ExpeditionState candidate)
        {
            if (candidate == null || !candidate.IsValid())
                return false;

            for (int floor = 0; floor < 2; floor++)
            {
                ExpeditionBoard board = BoardFor(candidate, floor);
                if (board == null)
                    return false;
                FloorMechanisms mechanisms = candidate.floors[floor].mechanisms;
                if (!MechanismsFit(board, mechanisms, candidate.mechanismsRevision != 0))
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

            State = candidate;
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

        public bool Act(ExpeditionAction action, Vector2Int direction = default, ExpeditionInteraction? interaction = null)
        {
            if (State.result != ExpeditionResult.Exploring)
                return false;

            Message = "";
            feedback.Clear();
            chain = new ReactionChain();
            bool adjacent = direction != Vector2Int.zero && GridGeometry.Distance(Vector2Int.zero, direction) == 1;
            bool spent = action switch
            {
                ExpeditionAction.Move => adjacent && Walk(direction),
                ExpeditionAction.Wait => Wait(),
                ExpeditionAction.Attack => adjacent && Strike(direction),
                ExpeditionAction.Interact => Interact(interaction),
                ExpeditionAction.UseTrial => DrinkTrial(),
                ExpeditionAction.PlaceTrap => adjacent && PlaceTrap(State.player + direction),
                ExpeditionAction.UsePowder => adjacent && UsePowder(State.player + direction),
                _ => false
            };
            if (!spent)
                return false;

            EndTurn();
            return true;
        }

        public bool RearrangeGear(int index, bool retain, bool discard)
        {
            ExpeditionLoadout loadout = State.loadout;
            if (loadout == null || State.result != ExpeditionResult.Exploring || index < 0)
                return false;

            feedback.Clear();
            chain = new ReactionChain();
            string previousCharm = loadout.charm?.id;
            int packIndex = index - 3;
            bool changed;
            if (discard)
            {
                if (packIndex < 0 || packIndex >= loadout.pack.Count)
                    return false;
                loadout.pack.RemoveAt(packIndex);
                changed = true;
            }
            else if (retain)
            {
                changed = packIndex < 0 ? loadout.SwapEquippedWithRetained((GearSlot)index) : loadout.SwapPackWithRetained(packIndex);
            }
            else
            {
                changed = loadout.EquipFromPack(packIndex);
            }

            if (!changed)
                return false;
            if (previousCharm != loadout.charm?.id)
            {
                State.waitAttackReady = false;
                ClearCharm();
                TriggerCharm(CharmTrigger.Equipped);
            }
            loadout.LimitHealth(State);
            Message = discard ? "Cargo discarded." : retain ? "Retained stack updated." : "Equipment changed.";
            EndTurn();
            return true;
        }

        private void EndTurn()
        {
            State.turn++;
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
                    ActEnemy(enemy);
                }
            }
            if (State.charmExpiryTurn != 0 && State.turn >= State.charmExpiryTurn)
                ClearCharm();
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
            State.hasTrialDrink = false;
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

        private bool AdvancePlayer(Vector2Int cell, Vector2Int direction)
        {
            if (HasCrate(cell) && !PushCrate(direction, depth: 1))
            {
                Message = "The crate cannot move that way.";
                return false;
            }
            Emit(RoomCue.Move, cell, "Moved", motion: ActorMotion.Step, direction: direction);
            State.player = cell;
            Current.discoveredRooms |= Board.DiscoveryMask(cell);
            Current.sightedRooms |= Board.VisibleRooms(cell);
            Current.enteredBossArea |= Board.InBossArea(cell);
            if (Board.Hazard == cell)
                HurtPlayer("Floor hazard", 4, true);
            if (!Current.heavyPressUsed && Board.HeavySwitch == cell)
                HeavyPress();
            React(cell, 0);
            return true;
        }

        public IEnumerable<Vector2Int> AttackCells(Vector2Int direction)
        {
            AttackPattern pattern = State.loadout?.weapon?.kind switch
            {
                GearKind.ServiceTool when thrust != null => thrust,
                GearKind.SalvageTool when sweep != null => sweep,
                _ => attack
            };
            foreach (Vector2Int offset in pattern.Offsets(direction))
            {
                Vector2Int target = State.player + offset;
                if (GridGeometry.ClearLine(State.player, target, cell => Board.Blocks(cell) || HasCrate(cell)))
                    yield return target;
            }
        }

        private bool Strike(Vector2Int direction)
        {
            Emit(RoomCue.Attack, State.player, $"Attacked with {State.loadout?.weapon?.Name ?? "unarmed strike"}",
                motion: ActorMotion.Strike, direction: direction);
            var targets = new List<Vector2Int>(AttackCells(direction));
            int damage = State.Attack + ConsumeAttackBonus();
            Message = "The strike hits nothing.";
            if (State.loadout?.weapon == null && State.loadout != null && HasCrate(State.player + direction))
                PushCrate(direction, depth: 1);
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (enemy.health == 0 || !EnemyFootprint.Hit(enemy, targets))
                    continue;
                if (EnemyDodged(enemy))
                {
                    Message = $"{Name(enemy.kind)} dodged.";
                    Emit(RoomCue.Evade, enemy.position, Message, silent: true);
                }
                else
                {
                    HurtEnemy(enemy, ExpeditionDamage.Resolve(damage, EnemyDefense(enemy)));
                    TriggerCharm(CharmTrigger.DirectHit);
                    if (State.loadout != null && State.loadout.weapon == null && enemy.health > 0 &&
                        GridGeometry.CanStep(enemy.position, enemy.position + direction, Board.Blocks))
                    {
                        PushEnemy(enemy, direction, false, 1);
                    }
                }
            }
            return true;
        }

        private bool Wait()
        {
            if (Tuned)
                TriggerCharm(CharmTrigger.Wait);
            else
                State.waitAttackReady = (State.loadout?.charm?.AttackAfterWaiting ?? 0) > 0;
            return true;
        }

        private bool DrinkTrial()
        {
            if (!State.hasTrialDrink)
                return false;
            State.hasTrialDrink = false;
            var (recovery, slides) = ResearchSamples.Effects(State.researchFormula);
            State.slideTurns = slides;
            Recover(recovery);
            Message = $"Used {TrialOffer}.";
            Emit(RoomCue.PickUp, State.player, Message);
            return true;
        }

        private bool Near(Vector2Int? cell) => cell.HasValue && GridGeometry.Distance(State.player, cell.Value) <= 1 &&
            GridGeometry.ClearLine(State.player, cell.Value, Board.Blocks);

        private bool CollectCloth()
        {
            if (Current.clothTaken || State.loadout == null || !State.loadout.AddMaterial(CargoKind.Cloth, 3))
                return false;
            Current.clothTaken = true;
            return true;
        }

        private void Recover(int amount) => State.health = Mathf.Min(State.HealthLimit, State.health + amount);

        private void HeavyPress()
        {
            Emit(RoomCue.Switch, State.player, "Heavy switch pressed");
            Emit(RoomCue.Plate, State.player, "Heavy press released");
            Current.heavyPressUsed = true;
            TriggerCharm(CharmTrigger.SwitchFired);
            float multiplier = State.mechanismsRevision == 0 ? 1f + (State.loadout?.charm?.ChainBonus ?? 0f) : ChainMultiplier(1);
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (enemy.health <= 0 || GridGeometry.Distance(EnemyFootprint.ClosestCell(enemy, State.player), State.player) > 3)
                    continue;
                Vector2Int delta = enemy.position - State.player;
                Vector2Int offset = GridGeometry.Direction(delta);
                if (enemy.kind == EnemyKind.TestRobot)
                    offset = Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? new Vector2Int(offset.x, 0) : new Vector2Int(0, offset.y);
                PushEnemy(enemy, offset, true, 1);
                HurtEnemy(enemy, ExpeditionDamage.Resolve(3, EnemyDefense(enemy), multiplier: multiplier), multiplier, "Heavy press");
            }
            Message = "The heavy press fired.";
        }

        private void ActEnemy(EnemyProgress enemy)
        {
            if (UsesRoomExploration && Board.InRefuge(State.player))
            {
                enemy.warning.Clear();
                enemy.chasing = false;
                return;
            }
            if (enemy.kind == EnemyKind.GiantShawarma && !Current.enteredBossArea)
                return;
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
            Emit(RoomCue.Warning, enemy.position, $"{Name(enemy.kind)} is winding up",
                motion: enemy.kind == EnemyKind.GiantShawarma ? ActorMotion.Windup : ActorMotion.None,
                actorIndex: enemy.placement, direction: direction);
            Message = $"{Name(enemy.kind)} is winding up. Dodge the marked tiles.";
            return true;
        }

        private void Charge(EnemyProgress enemy)
        {
            Emit(RoomCue.Dash, enemy.position, $"{Name(enemy.kind)} charged");
            if (enemy.position == enemy.warningOrigin)
            {
                Vector2Int direction = enemy.warning.Count > 0 ? GridGeometry.Direction(enemy.warning[0] - enemy.position) : Vector2Int.zero;
                foreach (Vector2Int cell in enemy.warning)
                {
                    if (cell == State.player)
                    {
                        HurtPlayerDirect(enemy, enemy.kind == EnemyKind.GiantShawarma ? 4 : 3);
                        break;
                    }
                    if (BlocksEnemy(enemy, cell) || (HasCrate(cell) && !PushCrate(direction, depth: 1)))
                        break;
                    if (enemy.health == 0 || State.health == 0)
                        break;
                    MoveEnemyAndReact(enemy, cell, 0);
                    if (enemy.health == 0 || State.health == 0)
                        break;
                }
            }
            enemy.warning.Clear();
            enemy.recovering = enemy.kind == EnemyKind.GiantShawarma;
            if (enemy.recovering && enemy.health > 0)
                Emit(RoomCue.Recover, enemy.position, $"{Name(enemy.kind)} is recovering", silent: true,
                    motion: ActorMotion.Recover, actorIndex: enemy.placement);
        }

        private bool TryMoveEnemy(EnemyProgress enemy, Vector2Int offset)
        {
            Vector2Int target = enemy.position + offset;
            if (offset == Vector2Int.zero || !GridGeometry.CanStep(enemy.position, target, BlocksPursuit) ||
                !EnemyFootprint.Fits(enemy, target, cell => BlocksEnemy(enemy, cell) || HasCrate(cell)))
                return false;
            MoveEnemyAndReact(enemy, target, 0);
            return true;
        }

        private bool BlocksPursuit(Vector2Int cell) => Board.Blocks(cell) || (UsesRoomExploration && Board.InRefuge(cell));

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
            Emit(RoomCue.Damage, enemy.position, $"{source} → {Name(enemy.kind)}", damage, multiplier);
            enemy.health = Mathf.Max(0, enemy.health - damage);
            Message = $"{Name(enemy.kind)} loses {damage} HP.";
            if (enemy.health > 0)
                return;
            enemy.warning.Clear();
            int experience = enemy.kind == EnemyKind.GiantShawarma ? 3 : 1;
            State.experience += experience;
            State.bossDefeated |= enemy.kind == EnemyKind.GiantShawarma;
            Message = $"{Name(enemy.kind)} defeated. +{experience} XP.";
        }

        private void HurtPlayer(string source, int damage, bool environment = false, float multiplier = 1f)
        {
            damage = ExpeditionDamage.Resolve(damage, State.Defense, State.loadout?.Mitigation(environment) ?? 0f, multiplier);
            Emit(RoomCue.Damage, State.player, $"{source} → You", damage, multiplier, motion: ActorMotion.Hurt);
            State.health = Mathf.Max(0, State.health - damage);
            Message = $"{source} hits you for {damage} HP.";
        }

        public static string Name(EnemyKind kind) => kind switch
        {
            EnemyKind.Chicken => "Four-legged chicken",
            EnemyKind.PalletTug => "Pallet tug",
            EnemyKind.Shawarma => "Live shawarma",
            EnemyKind.GiantShawarma => "Giant shawarma",
            _ => "Freight robot"
        };
    }
}
