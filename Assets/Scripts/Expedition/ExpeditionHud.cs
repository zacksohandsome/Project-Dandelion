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

        public void Present(ExpeditionState state, bool activeGearEffect)
        {
            gameObject.SetActive(true);
            PresentHealth(state.health, state.HealthLimit);

            slide.gameObject.SetActive(state.slideTurns > 0);
            slide.text = "» " + GameText.Get("field.slide", "Slide {0}", state.slideTurns);
            charm.gameObject.SetActive(activeGearEffect);
            charm.text = "◆ " + GameText.Get("field.gearEffectActive", "Gear effect active");
        }

        internal void PresentHealth(int health, int limit)
        {
            float ratio = Mathf.Clamp01((float)health / Mathf.Max(1, limit));
            bool low = ratio <= lowHealthThreshold;
            healthFill.rectTransform.anchorMax = new Vector2(ratio, 1f);
            healthFill.color = low ? lowColor : normalColor;
            healthValue.text = GameText.Get("field.health", "HP {0}/{1}", health, limit);
            lowHealth.text = "! " + GameText.Ui("Low health");
            lowHealth.gameObject.SetActive(low);
        }

        public void Hide() => gameObject.SetActive(false);
    }
}
