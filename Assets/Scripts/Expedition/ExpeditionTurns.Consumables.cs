using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionTurns
    {
        public bool CanUseConsumable(CargoKind kind, Vector2Int target)
        {
            if (State.loadout?.HasMaterial(kind) != true)
                return false;
            int distance = GridGeometry.Distance(target, State.player);
            int range = ItemCatalog.Current.ThrowRange(kind);
            if (range == 0)
                return distance == 0;
            return distance > 0 && distance <= range && GridGeometry.ClearLine(State.player, target, BlocksPlayerAttack) &&
                Board.IsDiscovered(Current, target) && (!ItemCatalog.Current.RequiresEmptyTarget(kind) || EnemyAt(target) == null);
        }

        public IEnumerable<Vector2Int> ConsumableArea(CargoKind kind, Vector2Int origin)
        {
            int radius = ItemCatalog.Current.ImpactRadius(kind);
            for (int x = -radius; x <= radius; x++)
                for (int y = -radius; y <= radius; y++)
                {
                    var cell = origin + new Vector2Int(x, y);
                    if (!BlocksPlayerAttack(cell) && GridGeometry.ClearLine(origin, cell, BlocksPlayerAttack))
                        yield return cell;
                }
        }

        // 確認並消耗道具後，在落點播放錄音帶字幕，再套用道具效果與回合結算。
        private bool UseConsumable(CargoKind kind, Vector2Int target)
        {
            if (!CanUseConsumable(kind, target) || !State.loadout.SpendMaterial(kind))
                return false;
            string label = CargoStack.MaterialName(kind);
            Message = GameText.Get("field.usedSupply", "Used {0}.", label);
            ExpeditionEvent use = Emit(RoomCue.PickUp, target, Message, item: new ExpeditionItemChange(kind, -1));
            if (kind is CargoKind.ComplaintTape or CargoKind.CounterfeitComplaintTape)
                PlayComplaintTape(kind, target);
            ItemEffect[] effects = ItemCatalog.Current.Effects(kind);
            int before = State.health;
            if (ItemCatalog.Current.ThrowRange(kind) == 0)
                ApplyItemEffects(effects, ItemEffectTrigger.Use, State.player, label);
            else
            {
                ItemEffect[] onEnemies = effects.Where(effect => effect != null && !ActsAtLanding(effect)).ToArray();
                ItemEffect[] atLanding = effects.Where(effect => effect != null && ActsAtLanding(effect)).ToArray();
                ApplyItemEffects(atLanding, ItemEffectTrigger.Use, target, label);
                var hit = new HashSet<EnemyProgress>();
                foreach (Vector2Int cell in ConsumableArea(kind, target))
                {
                    EnemyProgress enemy = EnemyAt(cell);
                    if (enemy != null && hit.Add(enemy))
                        ApplyItemEffects(onEnemies, ItemEffectTrigger.Use, enemy.position, label);
                }
            }
            if (State.health > before)
            {
                use.playerHealth = State.health;
                use.phrase = new JournalPhrase(JournalPhraseKind.HealthRecovered, amount: State.health - before);
            }
            if (CargoStack.IsCounterfeit(kind))
            {
                Message = GameText.Get("field.counterfeitUsed", "The {0} was counterfeit.", label);
                Emit(RoomCue.Status, target, Message, silent: true);
            }
            return true;
        }

        private void PlayComplaintTape(CargoKind kind, Vector2Int target)
        {
            bool counterfeit = kind == CargoKind.CounterfeitComplaintTape;
            int uses = counterfeit ? State.counterfeitComplaintTapeUses++ : State.complaintTapeUses++;
            // 每三次重排一組台詞。以已存檔的使用次數產生順序，避免字幕改變戰鬥亂數。
            int seed = unchecked(State.seed ^ ((uses / 3 + 1) * 397) ^ (int)kind);
            int first = DeterministicRoll.Next(ref seed, 3);
            int step = 1 + DeterministicRoll.Next(ref seed, 2);
            int line = (first + uses % 3 * step) % 3;
            var phrase = new JournalPhrase(JournalPhraseKind.ComplaintTapeLine, amount: line + (counterfeit ? 3 : 0));
            Emit(counterfeit ? RoomCue.Switch : RoomCue.Status, target, "", silent: !counterfeit, phrase: phrase);
        }

        private static bool ActsAtLanding(ItemEffect effect) =>
            effect.effect is ItemEffectKind.InvestigateNoise or ItemEffectKind.RecallInvestigators;

        // 假燈只標記同層可到達的其他房間。把標記另存，進房時清除且保留真出口。
        private void MarkFalseExit()
        {
            int currentRoom = Board.DiscoveryMask(State.player);
            int exitRoom = Board.DiscoveryMask(Board.Exit);
            HashSet<Vector2Int> reachable = DistrictLayout.Reachable(State.player,
                cell => Board.Blocks(cell) || (ReturnRouteSealed && !Board.InBossArea(cell)));
            Vector2Int[] candidates = reachable.Select(cell => (Cell: cell, Room: Board.DiscoveryMask(cell)))
                .Where(candidate => candidate.Cell != Board.Exit && candidate.Room != 0 &&
                    candidate.Room != currentRoom && candidate.Room != exitRoom)
                .GroupBy(candidate => candidate.Room).OrderBy(room => room.Key)
                .Select(room => room.OrderBy(candidate => candidate.Cell.y).ThenBy(candidate => candidate.Cell.x).First().Cell)
                .ToArray();
            if (candidates.Length == 0)
                return;
            Vector2Int[] unexplored = candidates.Where(cell => !Board.IsDiscovered(Current, cell)).ToArray();
            Vector2Int[] rooms = unexplored.Length > 0 ? unexplored : candidates;
            Current.falseExitCell = rooms[State.Roll(rooms.Length)];
            Current.falseExitRoom = Board.DiscoveryMask(Current.falseExitCell);
        }

        private void StartNoiseInvestigation(Vector2Int target, int turns)
        {
            int room = Board.DiscoveryMask(target);
            if (room == 0)
                return;
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (enemy.health <= 0 || enemy.chasing || enemy.warning.Count != 0 || enemy.recovering ||
                    enemy.kind == EnemyKind.GiantShawarma || Board.DiscoveryMask(enemy.position) != room)
                    continue;
                if (!Behaviors(enemy).Contains(EnemyBehavior.Patrol))
                    continue;
                enemy.noiseSource = target;
                enemy.investigateUntil = State.turn + Mathf.Clamp(turns, 1, 99);
            }
        }

        private bool InvestigateNoise(EnemyProgress enemy)
        {
            if (enemy.investigateUntil == 0)
                return false;
            if (enemy.chasing || State.turn > enemy.investigateUntil || EnemyFootprint.Occupies(enemy, enemy.noiseSource))
            {
                enemy.investigateUntil = 0;
                return false;
            }
            StepToward(enemy, enemy.noiseSource);
            return true;
        }
    }
}
