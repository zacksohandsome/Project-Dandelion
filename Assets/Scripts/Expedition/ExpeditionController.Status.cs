using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        [SerializeField] private Text statusStripPrefab;
        [SerializeField] private Button playerDetailsButton;
        [SerializeField] private Vector2 enemyDetailsSize = new(760f, 510f);
        private Text playerStatusStrip;
        private Canvas statusCanvas;
        private readonly List<Text> enemyStatusStrips = new();
        private readonly List<(Transform Actor, float Height)> statusTargets = new();
        private EnemyProgress detailedEnemy;

        private void RefreshStatusStrips()
        {
            if (statusStripPrefab == null)
                return;
            if (statusCanvas == null)
                statusCanvas = guidance.GetComponentInParent<Canvas>();
            if (fieldHud != null && playerStatusStrip == null)
                playerStatusStrip = Instantiate(statusStripPrefab, fieldHud.transform);
            if (playerStatusStrip != null)
            {
                playerStatusStrip.text = StatusBadges(turns.State.statuses);
                bool visible = !string.IsNullOrEmpty(playerStatusStrip.text);
                playerStatusStrip.gameObject.SetActive(visible);
                var tooltip = (RectTransform)inspect.transform.parent;
                tooltip.anchorMin = new Vector2(.013f, visible ? .830f : .865f);
                tooltip.anchorMax = new Vector2(.76f, visible ? .884f : .919f);
            }

            statusTargets.Clear();
            foreach (EnemyProgress enemy in turns.Current.enemies)
            {
                if (enemy.health <= 0 || enemy.statuses == null || enemy.statuses.Count == 0)
                    continue;
                Transform actor = turns.Board.Enemies[enemy.placement].actor;
                if (!actor.gameObject.activeInHierarchy)
                    continue;
                int index = statusTargets.Count;
                if (index == enemyStatusStrips.Count)
                    enemyStatusStrips.Add(CreateEnemyStatusStrip());
                enemyStatusStrips[index].text = StatusBadges(enemy.statuses);
                statusTargets.Add((actor, enemy.kind == EnemyKind.TestRobot ? 1.15f : .69f));
            }
            for (int index = statusTargets.Count; index < enemyStatusStrips.Count; index++)
                enemyStatusStrips[index].gameObject.SetActive(false);
            PositionStatusStrips();
        }

        private Text CreateEnemyStatusStrip()
        {
            Text strip = Instantiate(statusStripPrefab, statusCanvas.transform);
            strip.alignment = TextAnchor.MiddleCenter;
            RectTransform rect = strip.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = new Vector2(.5f, 0f);
            rect.sizeDelta = new Vector2(200f, 21f);
            return strip;
        }

        private void PositionStatusStrips()
        {
            if (statusCanvas == null || worldCamera == null)
                return;
            for (int index = 0; index < statusTargets.Count; index++)
            {
                var target = statusTargets[index];
                Text strip = enemyStatusStrips[index];
                Vector3 point = worldCamera.WorldToScreenPoint(target.Actor.position + Vector3.up * target.Height);
                bool visible = fieldPanel == FieldPanel.None && map == null && !cargoOpen && target.Actor.gameObject.activeInHierarchy &&
                    point.z > 0 && point.x >= 0 && point.x <= Screen.width && point.y >= .15f * Screen.height && point.y <= .91f * Screen.height;
                strip.gameObject.SetActive(visible);
                if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)statusCanvas.transform, point,
                    statusCanvas.worldCamera, out Vector2 position))
                    strip.rectTransform.anchoredPosition = position;
            }
        }

        private static string StatusBadges(List<ExpeditionStatus> statuses) => statuses == null
            ? "" : string.Join("  ", statuses.Select(entry =>
            {
                var (symbol, color) = entry.kind switch
                {
                    StatusKind.Poison => ("☠", "#8FEB9E"),
                    StatusKind.Confusion => ("?", "#E9A8FF"),
                    StatusKind.Paralysis => ("⚡", "#FFE183"),
                    StatusKind.AttackUp => ("ATK+", "#80E7FE"),
                    StatusKind.AttackDown => ("ATK−", "#FFAD91"),
                    StatusKind.EvasionUp => ("EVA+", "#80E7FE"),
                    StatusKind.Regeneration => ("HP+", "#8FEB9E"),
                    _ => ("EVA−", "#FFAD91")
                };
                return $"<color={color}>{symbol}{entry.remaining}</color>";
            }));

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
            var text = new StringBuilder(GameText.Get("status.playerTitle", "Player status"));
            text.AppendLine().AppendLine(GameText.Get("status.playerStats", "HP {0}/{1} · ATK {2} · DEF {3}",
                state.health, state.HealthLimit, turns.DisplayAttack, state.Defense));
            text.AppendLine().AppendLine(GameText.Get("status.active", "Active statuses"));
            int statusStart = text.Length;
            if (state.statuses != null)
                foreach (ExpeditionStatus entry in state.statuses)
                    text.AppendLine(GameText.Get("status.detailsLine", "{0} · {1} · {2} turns remaining",
                        ExpeditionStatus.NameOf(entry.kind), StatusMagnitude(entry), entry.remaining));
            if (state.slideTurns > 0)
                text.AppendLine(GameText.Get("field.slide", "Slide {0}", state.slideTurns));
            turns.AppendTemporaryStatus(text);
            if (statusStart == text.Length)
                text.AppendLine(GameText.Get("status.none", "None"));
            menuText.text = text.ToString().TrimEnd();
        }

        private void RenderEnemyDetails()
        {
            var text = new StringBuilder(ExpeditionTurns.Name(detailedEnemy.kind));
            text.AppendLine().AppendLine(GameText.Get("status.enemyStats", "HP {0}/{1} · DEF {2} · EVA {3}%",
                detailedEnemy.health, detailedEnemy.HealthLimit, turns.EnemyDefense(detailedEnemy),
                turns.EnemyEvasion(detailedEnemy)));
            text.AppendLine().AppendLine(GameText.Get("status.active", "Active statuses"));
            if (detailedEnemy.statuses == null || detailedEnemy.statuses.Count == 0)
                text.AppendLine(GameText.Get("status.none", "None"));
            else
                foreach (ExpeditionStatus entry in detailedEnemy.statuses)
                    text.AppendLine(GameText.Get("status.detailsLine", "{0} · {1} · {2} turns remaining",
                        ExpeditionStatus.NameOf(entry.kind), StatusMagnitude(entry), entry.remaining));

            text.AppendLine().AppendLine(GameText.Get("status.resistances", "Resistance and immunity"));
            StatusResistance[] resistances = turns.Resistances(detailedEnemy.kind)
                .Where(entry => entry != null && (entry.immune || entry.percent > 0)).ToArray();
            if (resistances.Length == 0)
                text.AppendLine(GameText.Get("status.none", "None"));
            foreach (StatusResistance entry in resistances)
                text.AppendLine(entry.immune
                    ? GameText.Get("status.detailImmune", "{0} · immune", ExpeditionStatus.NameOf(entry.kind))
                    : GameText.Get("status.detailResistance", "{0} · {1}% resistance", ExpeditionStatus.NameOf(entry.kind), entry.percent));
            menuText.text = text.ToString().TrimEnd();
            guidance.text = GameText.Get("status.closeDetails", "Enemy details · Esc close");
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
