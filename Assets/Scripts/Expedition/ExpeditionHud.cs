using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ExpeditionHud : MonoBehaviour
    {
        [SerializeField] private Image healthFill;
        [SerializeField] private Text healthValue;
        [SerializeField] private Text lowHealth;
        [SerializeField] private Text slide;
        [SerializeField] private Text charm;
        [SerializeField, Range(0f, 1f)] private float lowHealthThreshold = .25f;
        [SerializeField] private Color normalColor = new(.37f, .82f, .63f);
        [SerializeField] private Color lowColor = new(1f, .40f, .31f);
        private Image temporaryFill;

        public void Present(ExpeditionState state, bool activeGearEffect, bool potionCleanseReady = false, bool badgeReady = false, bool showBadges = false)
        {
            gameObject.SetActive(true);
            PresentHealth(state.health, state.HealthLimit, state.temporaryHealth);

            slide.gameObject.SetActive(!showBadges && state.slideTurns > 0);
            slide.text = "» " + GameText.Get("field.slide", "Slide {0}", state.slideTurns);
            charm.gameObject.SetActive(!showBadges && (activeGearEffect || potionCleanseReady || badgeReady));
            charm.text = "◆ " + (potionCleanseReady ? GameText.Get("gear.potionReady", "Potion cleanse ready") :
                badgeReady ? GameText.Get("gear.badgeReady", "Substitute badge ready") :
                GameText.Get("field.gearEffectActive", "Gear effect active"));
        }

        internal void PresentHealth(int health, int limit, int temporary = 0)
        {
            float denominator = Mathf.Max(1, limit + temporary);
            float ratio = Mathf.Clamp01(health / denominator);
            bool low = (float)health / Mathf.Max(1, limit) <= lowHealthThreshold;
            healthFill.rectTransform.anchorMax = new Vector2(ratio, 1f);
            healthFill.color = low ? lowColor : normalColor;
            healthValue.text = GameText.Get("field.health", "HP {0}/{1}", health, limit);
            if (temporary > 0)
            {
                if (temporaryFill == null)
                {
                    temporaryFill = Instantiate(healthFill, healthFill.transform.parent);
                    temporaryFill.name = "Temporary health";
                    temporaryFill.color = new Color(1f, .78f, .32f);
                }
                temporaryFill.rectTransform.anchorMin = new Vector2(ratio, 0f);
                temporaryFill.rectTransform.anchorMax = new Vector2((health + temporary) / denominator, 1f);
                healthValue.text += $" +{temporary}";
            }
            if (temporaryFill != null)
                temporaryFill.gameObject.SetActive(temporary > 0);
            lowHealth.text = "! " + GameText.Ui("Low health");
            lowHealth.gameObject.SetActive(low);
        }

        public void Hide() => gameObject.SetActive(false);
    }
}
