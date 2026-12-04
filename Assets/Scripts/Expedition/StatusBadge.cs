using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    // 頭上與 HUD 共用同一種圖示，計數方式由效果資料決定。
    public sealed class StatusBadge : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private Text counter;

        internal void Present(Sprite sprite, string value)
        {
            icon.sprite = sprite;
            counter.text = value;
        }
    }
}
