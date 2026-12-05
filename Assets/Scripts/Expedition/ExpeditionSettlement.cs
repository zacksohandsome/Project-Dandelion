using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    [Serializable]
    public sealed class ExpeditionSettlement
    {
        public ExpeditionResult result;
        public int experience;
        public int credits;
        public int claims;
        public int lost;
        [SerializeReference] public CargoStack retained;
        public List<CargoStack> deposited = new();
        public List<CargoStack> carried = new();
        public List<CargoStack> equipped = new();
        public bool hasRecoveredSample;
        public ResearchFormula recoveredSample;

        public string Summary => result == ExpeditionResult.Evacuated
            ? GameText.Get("settlement.saved", "Evacuated · +{0} XP · +{1} Zenn", experience, credits)
            : GameText.Get("settlement.lost", "Shift lost · +{0} XP · {1} claims · {2} gear lost", experience, claims, lost) +
              (retained == null ? "" : " · " + GameText.Get("settlement.retained", "retained {0}", retained.Label));

        public bool IsValid() => result is ExpeditionResult.Evacuated or ExpeditionResult.Defeated &&
            (!hasRecoveredSample || Enum.IsDefined(typeof(ResearchFormula), recoveredSample)) &&
            experience >= 0 && credits >= 0 && claims >= 0 && lost >= 0 &&
            (retained == null || retained.IsValid()) && deposited != null && deposited.TrueForAll(item => item != null && item.IsValid()) &&
            (carried == null || carried.TrueForAll(item => item != null && item.IsValid())) &&
            (equipped == null || equipped.TrueForAll(item => item?.gear != null && item.IsValid()));
    }

    public interface IExpeditionSettlementSource
    {
        ExpeditionSettlement Settlement { get; }
    }
}
