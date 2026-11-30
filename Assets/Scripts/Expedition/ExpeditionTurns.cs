using System.Collections.Generic;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ExpeditionAction { Move, Wait, Attack, Interact, UseTrial }

    public sealed class ExpeditionTurns
    {
        private readonly ExpeditionBoard[] boards;
        private readonly AttackPattern attack;
        private readonly int easyRecovery;

        public ExpeditionTurns(ExpeditionBoard[] boards, AttackPattern attack, int easyRecovery)
        {
            this.boards = boards;
            this.attack = attack;
            this.easyRecovery = easyRecovery;
        }

        public ExpeditionState State { get; private set; }
        public ExpeditionBoard Board => boards[State.configuration * 2 + State.floor];
        public FloorProgress Current => State.floors[State.floor];
        public string Message { get; private set; }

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

        public void Start(int configuration, ExpeditionDifficulty difficulty, int seed, string dispatchId = null, ExpeditionLoadout loadout = null)
        {
            if (seed == 0)
                seed = 1;
            State = new ExpeditionState
            {
                configuration = configuration,
                difficulty = difficulty,
                seed = seed,
                randomState = seed,
                dispatchId = dispatchId,
                loadout = loadout,
                health = loadout?.MaxHealth ?? ExpeditionState.MaximumHealth
            };
            for (int floor = 0; floor < 2; floor++)
                State.floors.Add(boards[configuration * 2 + floor].NewProgress(difficulty));
            EnterFloor();
            Message = "Find the freight lift. The supply station is marked in cyan.";
        }

        public bool TryRestore(ExpeditionState candidate)
        {
            if (candidate == null || !candidate.IsValid())
                return false;

            for (int floor = 0; floor < 2; floor++)
            {
                ExpeditionBoard board = boards[candidate.configuration * 2 + floor];
                List<EnemyProgress> enemies = candidate.floors[floor].enemies;
                if (enemies.Count != board.Enemies.Length)
                    return false;
                for (int index = 0; index < enemies.Count; index++)
                {
                    EnemyProgress enemy = enemies[index];
                    if (enemy.placement != index || enemy.kind != board.Enemies[index].kind || board.Blocks(enemy.position))
                        return false;
                }
            }
            if (boards[candidate.configuration * 2 + candidate.floor].Blocks(candidate.player))
                return false;

            State = candidate;
            Message = "Restored the last complete turn.";
            return true;
        }

        public bool Act(ExpeditionAction action, Vector2Int direction = default)
        {
            if (State.result != ExpeditionResult.Exploring)
                return false;

            Message = "";
            bool adjacent = direction != Vector2Int.zero && GridGeometry.Distance(Vector2Int.zero, direction) == 1;
            bool spent = action switch
            {
                ExpeditionAction.Move => adjacent && Walk(direction),
                ExpeditionAction.Wait => true,
                ExpeditionAction.Attack => adjacent && Strike(direction),
                ExpeditionAction.Interact => Interact(),
                ExpeditionAction.UseTrial => DrinkTrial(),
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
            loadout.LimitHealth(State);
            Message = discard ? "Cargo discarded." : retain ? "Retained stack updated." : "Equipment changed.";
            EndTurn();
            return true;
        }

        private void EndTurn()
        {
            State.turn++;
            if (State.player == Board.Exit)
            {
                AdvanceFloor();
                return;
            }

            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (State.health == 0)
                    break;
                if (enemy.health > 0 && (Current.discoveredRooms & enemy.room) != 0)
                    ActEnemy(enemy);
            }
            if (State.health == 0)
            {
                State.result = ExpeditionResult.Defeated;
                State.vouchers = 0;
                State.hasTrialDrink = false;
                State.slideTurns = 0;
            }
        }

        private void EnterFloor()
        {
            State.player = Board.Entry;
            Current.discoveredRooms = Board.DiscoveryMask(State.player);
        }

        private void AdvanceFloor()
        {
            State.experience += 2;
            if (State.floor == 0)
            {
                State.floor = 1;
                if (State.difficulty == ExpeditionDifficulty.Easy)
                    Recover(easyRecovery);
                EnterFloor();
                Message = "The gate ahead is one-way. You can evacuate while the boss is still active.";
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

            EnterCell(target);
            if (State.slideTurns > 0)
            {
                State.slideTurns--;
                Vector2Int next = State.player + direction;
                if (State.player != Board.Exit && PlayerCanStep(next) && EnemyAt(next) == null)
                    EnterCell(next);
            }
            return true;
        }

        private bool PlayerCanStep(Vector2Int target) => GridGeometry.CanStep(State.player, target, Board.Blocks) &&
            (!Current.enteredBossArea || Board.InBossArea(target));

        private void EnterCell(Vector2Int cell)
        {
            State.player = cell;
            Current.discoveredRooms |= Board.DiscoveryMask(cell);
            Current.enteredBossArea |= Board.InBossArea(cell);
            if (!Current.heavyPressUsed && Board.HeavySwitch == cell)
                HeavyPress();
        }

        public IEnumerable<Vector2Int> AttackCells(Vector2Int direction)
        {
            foreach (Vector2Int offset in attack.Offsets(direction))
            {
                Vector2Int target = State.player + offset;
                if (GridGeometry.ClearLine(State.player, target, Board.Blocks))
                    yield return target;
            }
        }

        private bool Strike(Vector2Int direction)
        {
            var targets = new List<Vector2Int>(AttackCells(direction));
            Message = "The strike hits nothing.";
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (enemy.health == 0 || !EnemyFootprint.Hit(enemy, targets))
                    continue;
                if (enemy.kind == EnemyKind.Shawarma && State.Roll(100) < 40)
                    Message = "The live shawarma dodged.";
                else
                    HurtEnemy(enemy, State.Attack);
            }
            return true;
        }

        private bool Interact()
        {
            if (BossReward == State.player)
            {
                if (State.loadout != null && !State.loadout.AddGear(new Gear
                { id = State.dispatchId + "-salvage", kind = GearKind.SalvageTool, rarity = GearRarity.Uncommon }))
                {
                    Message = "The backpack is full.";
                    return false;
                }
                State.bossToolTaken = true;
                Message = "Recovered the giant shawarma's salvage tool.";
                return true;
            }
            if (!Current.voucherTaken && Board.Vouchers == State.player)
            {
                Current.voucherTaken = true;
                State.vouchers += 6;
                Message = "Collected 6 supply vouchers.";
                if (CollectCloth())
                    Message += " Packed 3 cloth.";
                return true;
            }
            if (Board.Vouchers == State.player && CollectCloth())
            {
                Message = "Packed 3 cloth.";
                return true;
            }

            if (State.loadout != null)
            {
                foreach (EnemyProgress enemy in Current.enemies)
                {
                    if (enemy.health != 0 || enemy.lootTaken || enemy.position != State.player ||
                        (Board.Enemies[enemy.placement].hardOnly && State.difficulty != ExpeditionDifficulty.Hard))
                        continue;
                    if (!State.loadout.AddMaterial(enemy.kind == EnemyKind.GiantShawarma ? CargoKind.Specimen : CargoKind.Parts, 1))
                    {
                        Message = "The backpack is full.";
                        return false;
                    }
                    enemy.lootTaken = true;
                    Message = "Packed material from the encounter.";
                    return true;
                }
            }

            if (Near(Board.Shop))
            {
                if (State.vouchers < 4 || State.health == State.HealthLimit)
                {
                    Message = State.vouchers < 4 ? "A supply pack costs 4 vouchers." : "Health is already full.";
                    return false;
                }
                State.vouchers -= 4;
                Recover(3);
                Message = "Bought and used a supply pack. Restored up to 3 HP.";
                return true;
            }

            if (!Current.trialTaken && Near(Board.Researcher))
            {
                Current.trialTaken = true;
                State.hasTrialDrink = true;
                Message = "Trial drink acquired. Press 1 to recover 3 HP and slide on the next two moves.";
                return true;
            }
            Message = "Nothing to collect or trade here.";
            return false;
        }

        private bool DrinkTrial()
        {
            if (!State.hasTrialDrink)
                return false;
            State.hasTrialDrink = false;
            State.slideTurns = 2;
            Recover(3);
            Message = "Trial drink used. Your next two moves may slide one extra cell.";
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
            Current.heavyPressUsed = true;
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (enemy.health <= 0 || GridGeometry.Distance(enemy.position, State.player) > 3)
                    continue;
                Vector2Int offset = GridGeometry.Direction(enemy.position - State.player);
                EnemyFootprint.TryPush(enemy, offset, true, cell => BlocksEnemy(enemy, cell));
                HurtEnemy(enemy, 3);
            }
            Message = "The heavy press fired.";
        }

        private void ActEnemy(EnemyProgress enemy)
        {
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

            bool seesPlayer = GridGeometry.Distance(enemy.position, State.player) <= 6 &&
                GridGeometry.ClearLine(enemy.position, State.player, Board.Blocks);
            if (seesPlayer)
            {
                enemy.chasing = true;
                enemy.lastSeen = State.player;
                if (enemy.kind is EnemyKind.PalletTug or EnemyKind.GiantShawarma)
                {
                    if (Warn(enemy))
                        return;
                }
                else if (GridGeometry.Distance(enemy.position, State.player) == 1)
                {
                    HurtPlayer(enemy, 1);
                    return;
                }
            }

            if (!enemy.chasing)
                return;
            if (enemy.position == enemy.lastSeen)
            {
                enemy.chasing = false;
                return;
            }
            if (enemy.kind == EnemyKind.TestRobot && State.turn % 2 != 0)
                return;

            Vector2Int offset = GridGeometry.Direction(enemy.lastSeen - enemy.position);
            if (enemy.kind != EnemyKind.TestRobot && TryMoveEnemy(enemy, offset))
                return;
            if (!TryMoveEnemy(enemy, new Vector2Int(offset.x, 0)))
                TryMoveEnemy(enemy, new Vector2Int(0, offset.y));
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
                if (Board.Blocks(cell) || (enemy.kind == EnemyKind.GiantShawarma && !Board.InBossArea(cell)))
                    break;
                enemy.warning.Add(cell);
            }
            if (enemy.warning.Count == 0)
                return false;
            Message = $"{Name(enemy.kind)} is winding up. Dodge the marked tiles.";
            return true;
        }

        private void Charge(EnemyProgress enemy)
        {
            if (enemy.position == enemy.warningOrigin)
            {
                foreach (Vector2Int cell in enemy.warning)
                {
                    if (cell == State.player)
                    {
                        HurtPlayer(enemy, enemy.kind == EnemyKind.GiantShawarma ? 4 : 3);
                        break;
                    }
                    if (BlocksEnemy(enemy, cell))
                        break;
                    enemy.position = cell;
                }
            }
            enemy.warning.Clear();
            enemy.recovering = enemy.kind == EnemyKind.GiantShawarma;
        }

        private bool TryMoveEnemy(EnemyProgress enemy, Vector2Int offset)
        {
            Vector2Int target = enemy.position + offset;
            if (offset == Vector2Int.zero || !GridGeometry.CanStep(enemy.position, target, Board.Blocks) ||
                !EnemyFootprint.Fits(enemy, target, cell => BlocksEnemy(enemy, cell)))
                return false;
            enemy.position = target;
            return true;
        }

        private bool BlocksEnemy(EnemyProgress enemy, Vector2Int cell) => Board.Blocks(cell) || cell == State.player ||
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

        private void HurtEnemy(EnemyProgress enemy, int damage)
        {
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

        private void HurtPlayer(EnemyProgress enemy, int damage)
        {
            damage = Mathf.Max(1, damage - State.Defense);
            State.health = Mathf.Max(0, State.health - damage);
            Message = $"{Name(enemy.kind)} hits you for {damage} HP.";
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
