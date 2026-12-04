using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        [SerializeField] private RectTransform statusBadgesPrefab;
        [SerializeField] private StatusBadge statusBadgePrefab;
        [SerializeField] private Sprite[] statusIcons;
        [SerializeField] private Button playerDetailsButton;
        [SerializeField] private Vector2 enemyDetailsSize = new(760f, 510f);
        [SerializeField] private RectTransform playerStatusStrip;
        private Canvas statusCanvas;
        private readonly List<RectTransform> worldStatusStrips = new();
        private readonly List<(Transform Actor, float Height)> statusTargets = new();
        private EnemyProgress detailedEnemy;

        // 狀態從遊戲資料重新建構，切層與續玩時不保留上一個畫面的計數。
        private void RefreshStatusStrips()
        {
            if (statusBadgesPrefab == null || statusBadgePrefab == null)
                return;
            if (statusCanvas == null)
                statusCanvas = guidance.GetComponentInParent<Canvas>();
            StatusPresentation[] playerEffects = CombatStatuses(turns.State.statuses).Concat(turns.TemporaryStatuses()).ToArray();
            if (playerStatusStrip != null)
            {
                int shown = PaintBadges(playerStatusStrip, playerEffects.Where(status => !status.Negative));
                var tooltip = (RectTransform)inspect.transform.parent;
                float offset = shown > 7 ? .080f : shown > 0 ? .035f : 0f;
                tooltip.anchorMin = new Vector2(.013f, .865f - offset);
                tooltip.anchorMax = new Vector2(.76f, .919f - offset);
            }

            statusTargets.Clear();
            AddWorldStatuses(player, .68f, playerEffects);
            foreach (EnemyProgress enemy in turns.Current.enemies)
            {
                if (enemy.health <= 0 || enemy.statuses == null || enemy.statuses.Count == 0)
                    continue;
                Transform actor = turns.Board.Enemies[enemy.placement].actor;
                AddWorldStatuses(actor, ExpeditionTurns.IsBoss(enemy.kind) || enemy.kind == EnemyKind.TestRobot
                    ? 1.15f : .69f, CombatStatuses(enemy.statuses));
            }
            for (int index = statusTargets.Count; index < worldStatusStrips.Count; index++)
                worldStatusStrips[index].gameObject.SetActive(false);
            PositionStatusStrips();
        }

        private Sprite StatusSprite(StatusIcon icon) => statusIcons != null && (int)icon < statusIcons.Length ? statusIcons[(int)icon] : null;

        private int PaintBadges(RectTransform strip, IEnumerable<StatusPresentation> statuses)
        {
            int index = 0;
            foreach (StatusPresentation status in statuses)
            {
                StatusBadge badge = index < strip.childCount
                    ? strip.GetChild(index).GetComponent<StatusBadge>()
                    : Instantiate(statusBadgePrefab, strip, false);
                badge.Present(StatusSprite(status.Icon), status.Counter);
                badge.gameObject.SetActive(true);
                index++;
            }
            for (int child = index; child < strip.childCount; child++)
                strip.GetChild(child).gameObject.SetActive(false);
            strip.gameObject.SetActive(index > 0);
            return index;
        }

        private void AddWorldStatuses(Transform actor, float height, IEnumerable<StatusPresentation> statuses)
        {
            var negative = statuses.Where(status => status.Negative).ToArray();
            if (actor == null || !actor.gameObject.activeInHierarchy || negative.Length == 0)
                return;
            int index = statusTargets.Count;
            if (index == worldStatusStrips.Count)
            {
                RectTransform rect = Instantiate(statusBadgesPrefab, statusCanvas.transform, false);
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                rect.pivot = new Vector2(.5f, 0f);
                rect.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
                worldStatusStrips.Add(rect);
            }
            PaintBadges(worldStatusStrips[index], negative);
            statusTargets.Add((actor, height));
        }

        private void PositionStatusStrips()
        {
            if (statusCanvas == null || worldCamera == null)
                return;
            for (int index = 0; index < statusTargets.Count; index++)
            {
                var target = statusTargets[index];
                RectTransform strip = worldStatusStrips[index];
                Vector3 point = worldCamera.WorldToScreenPoint(target.Actor.position + Vector3.up * target.Height);
                bool visible = !inMenu && map == null && !cargoOpen && target.Actor.gameObject.activeInHierarchy &&
                    point.z > 0 && point.x >= 0 && point.x <= Screen.width && point.y >= .15f * Screen.height && point.y <= .88f * Screen.height &&
                    (fieldPanel == FieldPanel.None || (fieldPanel is FieldPanel.PlayerDetails or FieldPanel.EnemyDetails &&
                        !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)menu.transform, point, statusCanvas.worldCamera)));
                strip.gameObject.SetActive(visible);
                if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)statusCanvas.transform, point,
                    statusCanvas.worldCamera, out Vector2 position))
                    strip.anchoredPosition = position;
            }
        }

        private static IEnumerable<StatusPresentation> CombatStatuses(List<ExpeditionStatus> statuses)
        {
            if (statuses == null)
                yield break;
            foreach (ExpeditionStatus status in statuses)
                yield return new((StatusIcon)status.kind, ExpeditionStatus.NameOf(status.kind), StatusMagnitude(status),
                    status.remaining, negative: !ExpeditionStatus.IsBuff(status.kind));
        }

        private static string StatusSummary(EnemyProgress enemy) => enemy.statuses == null
            ? "" : string.Join(" · ", enemy.statuses.Select(entry =>
                GameText.Get("status.summary", "{0} ({1})", ExpeditionStatus.NameOf(entry.kind), entry.remaining)));

        private void OpenEnemyDetails(EnemyProgress enemy)
        {
            detailedEnemy = enemy;
            OpenFieldPanel(FieldPanel.EnemyDetails);
            ((RectTransform)menu.transform).sizeDelta = enemyDetailsSize;
            RenderEnemyDetails();
        }

        private void OpenPlayerDetails()
        {
            if (!CanActWithMouse())
                return;
            mousePath.Clear();
            OpenFieldPanel(FieldPanel.PlayerDetails);
            ((RectTransform)menu.transform).sizeDelta = enemyDetailsSize;
            RenderPlayerDetails();
        }

        private void RenderPlayerDetails()
        {
            ExpeditionState state = turns.State;
            string stats = GameText.Get("status.playerStats", "HP {0}/{1} · ATK {2} · DEF {3}",
                state.health, state.HealthLimit, turns.DisplayAttack, state.Defense);
            RenderStatusDetails(GameText.Get("status.playerTitle", "Player status"), stats,
                CombatStatuses(state.statuses).Concat(turns.TemporaryStatuses()));
        }

        private void RenderEnemyDetails()
        {
            var stats = new StringBuilder(GameText.Get("status.enemyStats", "HP {0}/{1} · DEF {2} · EVA {3}%",
                detailedEnemy.health, detailedEnemy.HealthLimit, turns.EnemyDefense(detailedEnemy), turns.EnemyEvasion(detailedEnemy)));
            stats.AppendLine().AppendLine().AppendLine(GameText.Get("status.resistances", "Resistance and immunity"));
            StatusResistance[] resistances = turns.Resistances(detailedEnemy.kind)
                .Where(entry => entry != null && (entry.immune || entry.percent > 0)).ToArray();
            if (resistances.Length == 0)
                stats.AppendLine(GameText.Get("status.none", "None"));
            foreach (StatusResistance entry in resistances)
                stats.AppendLine(entry.immune
                    ? GameText.Get("status.detailImmune", "{0} · immune", ExpeditionStatus.NameOf(entry.kind))
                    : GameText.Get("status.detailResistance", "{0} · {1}% resistance", ExpeditionStatus.NameOf(entry.kind), entry.percent));
            RenderStatusDetails(ExpeditionTurns.Name(detailedEnemy.kind), stats.ToString().TrimEnd(),
                CombatStatuses(detailedEnemy.statuses));
            guidance.text = GameText.Get("status.closeDetails", "Enemy details · Esc close");
        }

        private void RenderStatusDetails(string title, string stats, IEnumerable<StatusPresentation> entries)
        {
            StatusPresentation[] shown = entries.ToArray();
            if (shown.Length == 0)
            {
                menuText.text = $"{title}\n\n{stats}\n\n" + GameText.Get("status.noneActive", "No active effects");
                return;
            }
            if (cargoList == null)
            {
                menuText.text = $"{title}\n\n{stats}\n\n" + string.Join("\n\n", shown.Select(entry =>
                    $"{entry.Name} · {entry.Remaining}\n{entry.Detail}"));
                return;
            }
            fieldItemListOpen = true;
            menuText.rectTransform.anchorMin = new Vector2(.49f, menuTextAnchor.y);
            menuText.rectTransform.offsetMin = new Vector2(16f, menuTextOffsetMin.y);
            var rows = shown.Select(entry => new ItemListView.Entry(entry.Name, entry.Counter, StatusSprite(entry.Icon))).ToArray();
            void Select(int index)
            {
                StatusPresentation entry = shown[index];
                menuText.text = $"<b>{title}</b>\n{stats}\n\n<b>{entry.Name}</b>\n{entry.Detail}\n{entry.Remaining}".TrimEnd();
            }
            cargoList.Show(GameText.Get("status.active", "Active statuses"), rows, 0, Select, false);
            Select(0);
        }

        private static string StatusMagnitude(ExpeditionStatus entry) => entry.kind switch
        {
            StatusKind.Poison => GameText.Get("status.poisonMagnitude", "−{0} HP per action", entry.strength),
            StatusKind.Regeneration => GameText.Get("status.regenerationMagnitude", "+{0} HP per action", entry.strength),
            StatusKind.Confusion or StatusKind.Paralysis => GameText.Get("status.procMagnitude", "{0}% trigger chance", entry.strength),
            StatusKind.AttackUp => GameText.Get("status.attackMagnitude", "{0:+0;-0} attack", entry.strength),
            StatusKind.AttackDown => GameText.Get("status.attackMagnitude", "{0:+0;-0} attack", -entry.strength),
            StatusKind.EvasionUp => GameText.Get("status.evasionMagnitude", "{0:+0;-0}% evasion", entry.strength),
            _ => GameText.Get("status.evasionMagnitude", "{0:+0;-0}% evasion", -entry.strength)
        };
    }
}
