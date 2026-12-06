using System;

namespace Dandelion.Expedition
{
    public enum JournalSubjectKind { None, Text, Enemy, Gear }
    public enum JournalPhraseKind
    {
        None, Attack, EnemyDodged, PlayerDodged, Windup, Charge, Recover, Hit, VouchersTaken, SupplyUsed, HeavyPress,
        HealthRecovered, SupplyHealthRecovered, ComplaintTapeLine
    }

    [Serializable]
    public struct JournalSubject
    {
        public JournalSubjectKind kind;
        public int id;
        public string key;

        public static JournalSubject Enemy(EnemyKind enemy) => new() { kind = JournalSubjectKind.Enemy, id = (int)enemy };
        public static JournalSubject Gear(GearKind gear) => new() { kind = JournalSubjectKind.Gear, id = (int)gear };
        public static JournalSubject Text(string text) => new() { kind = JournalSubjectKind.Text, key = text };

        public string Name => kind switch
        {
            JournalSubjectKind.Enemy => ExpeditionTurns.Name((EnemyKind)id),
            JournalSubjectKind.Gear => new Gear { kind = (GearKind)id }.Name,
            JournalSubjectKind.Text => GameText.Ui(key),
            _ => ""
        };

        public bool IsValid() => kind switch
        {
            JournalSubjectKind.None => true,
            JournalSubjectKind.Text => !string.IsNullOrEmpty(key),
            JournalSubjectKind.Enemy => ItemCatalog.IsEnemy((EnemyKind)id),
            JournalSubjectKind.Gear => ItemCatalog.IsGear((GearKind)id),
            _ => false
        };
    }

    [Serializable]
    public struct JournalPhrase
    {
        public JournalPhraseKind kind;
        public JournalSubject subject;
        public JournalSubject target;
        public int amount;

        public JournalPhrase(JournalPhraseKind kind, JournalSubject subject = default, JournalSubject target = default, int amount = 0)
        {
            this.kind = kind;
            this.subject = subject;
            this.target = target;
            this.amount = amount;
        }

        public string Present(string legacyLabel) => kind switch
        {
            JournalPhraseKind.Attack => GameText.Get("journal.attack", "Attacked with {0}", subject.Name),
            JournalPhraseKind.EnemyDodged => GameText.Get("journal.enemyDodged", "{0} dodged.", subject.Name),
            JournalPhraseKind.PlayerDodged => GameText.Get("journal.playerDodged", "You dodged {0}.", subject.Name),
            JournalPhraseKind.Windup => GameText.Get("journal.windup", "{0} is winding up", subject.Name),
            JournalPhraseKind.Charge => GameText.Get("journal.charge", "{0} charged", subject.Name),
            JournalPhraseKind.Recover => GameText.Get("journal.recover", "{0} is recovering", subject.Name),
            JournalPhraseKind.Hit => GameText.Get("journal.hit", "{0} → {1}", subject.Name, target.Name),
            JournalPhraseKind.VouchersTaken => GameText.Get("journal.vouchersTaken", "Collected {0} supply vouchers.", amount),
            JournalPhraseKind.SupplyUsed => GameText.Get("journal.supplyUsed", "Bought and used a supply pack. Restored up to {0} HP.", amount),
            JournalPhraseKind.HealthRecovered => GameText.Get("journal.healthRecovered", "Restored {0} HP.", amount),
            JournalPhraseKind.SupplyHealthRecovered => GameText.Get("journal.supplyHealthRecovered", "Bought first aid and restored {0} HP.", amount),
            JournalPhraseKind.ComplaintTapeLine => ComplaintTapeLine(amount),
            JournalPhraseKind.HeavyPress => amount == 0 ? GameText.Get("field.pressEmpty", "Heavy press fired. No enemies in range.") :
                GameText.Get("field.pressHits", "Heavy press fired. Enemies hit: {0}.", amount),
            _ => GameText.Ui(legacyLabel)
        };

        private static string ComplaintTapeLine(int line) => line switch
        {
            0 => GameText.Get("field.complaintTape.line1", "I want to speak to your manager!"),
            1 => GameText.Get("field.complaintTape.line2", "I barely even opened it!"),
            2 => GameText.Get("field.complaintTape.line3", "Your website said free returns!"),
            3 => GameText.Get("field.backToPosts", "Return to your stations."),
            4 => GameText.Get("field.complaintTape.counterfeit2", "False alarm. Resume patrol."),
            5 => GameText.Get("field.complaintTape.counterfeit3", "Inspection cancelled. Back to work."),
            _ => ""
        };

        public bool IsValid() => Enum.IsDefined(typeof(JournalPhraseKind), kind) && subject.IsValid() && target.IsValid() &&
            amount >= 0 && (kind != JournalPhraseKind.ComplaintTapeLine || amount < 6);
    }
}
