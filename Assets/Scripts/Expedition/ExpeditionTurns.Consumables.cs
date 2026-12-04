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

        private bool UseConsumable(CargoKind kind, Vector2Int target)
        {
            if (!CanUseConsumable(kind, target) || !State.loadout.SpendMaterial(kind))
                return false;
            string label = CargoStack.MaterialName(kind);
            Message = GameText.Get("field.usedSupply", "Used {0}.", label);
            Emit(RoomCue.PickUp, target, Message, item: new ExpeditionItemChange(kind, -1));
            ItemEffect[] effects = ItemCatalog.Current.Effects(kind);
            if (ItemCatalog.Current.ThrowRange(kind) == 0)
                ApplyItemEffects(effects, ItemEffectTrigger.Use, State.player, label);
            else
            {
                ItemEffect[] onEnemies = effects.Where(effect => effect != null && effect.effect != ItemEffectKind.InvestigateNoise).ToArray();
                ItemEffect[] atLanding = effects.Where(effect => effect != null && effect.effect == ItemEffectKind.InvestigateNoise).ToArray();
                ApplyItemEffects(atLanding, ItemEffectTrigger.Use, target, label);
                var hit = new HashSet<EnemyProgress>();
                foreach (Vector2Int cell in ConsumableArea(kind, target))
                {
                    EnemyProgress enemy = EnemyAt(cell);
                    if (enemy != null && hit.Add(enemy))
                        ApplyItemEffects(onEnemies, ItemEffectTrigger.Use, enemy.position, label);
                }
            }
            return true;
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
