using System;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ServiceRole
    {
        Dispatch, Warehouse, Insurance, Workshop, Training, Research, Shop,
        ReceivingClerk, AnimalHandler, MaintenanceTechnician, NightInspector,
        ColdChainShopkeeper, AnomalyArchiveShopkeeper
    }

    [CreateAssetMenu(menuName = "Dandelion/Service Roster")]
    public sealed class ServiceRoster : ScriptableObject
    {
        [SerializeField] private ServiceDialogue[] services = Array.Empty<ServiceDialogue>();

        public ServiceDialogue Find(ServiceRole role) => Array.Find(services, service => service != null && service.role == role);
    }

    [Serializable]
    public sealed class ServiceDialogue
    {
        public ServiceRole role;
        public string speaker;
        public Sprite portrait;
        public Sprite fieldPortrait;
        [TextArea] public string personality;
        [TextArea] public string[] lines = Array.Empty<string>();

        public int LineCount => Mathf.Max(1, lines.Length);
        public string Speaker => GameText.Get($"npc.{role}.speaker", speaker);
        public string Line(int index) => lines.Length == 0
            ? GameText.Get($"npc.{role}.greeting", greeting)
            : GameText.Get($"npc.{role}.line{index + 1}", lines[index]);
        [TextArea] public string introduction;
        [TextArea] public string greeting;
    }
}
