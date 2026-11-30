using System;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ServiceRole { Dispatch, Warehouse, Insurance, Workshop, Training, Research }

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
        [TextArea] public string introduction;
        [TextArea] public string greeting;
    }
}
