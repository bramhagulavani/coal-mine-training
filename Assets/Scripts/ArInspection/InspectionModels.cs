using System;
using System.Collections.Generic;

namespace CoalMineVR.ArInspection
{
    public enum ArScanMode
    {
        None = 0,
        QuickScan = 1,
        Inspection = 2,
        QrScan = 3,
        // [PPE]
        Ppe = 4
    }

    public enum ItemFlowStep
    {
        Idle = 0,
        Card = 1,
        Decision = 2,
        Question = 3,
        Result = 4
    }

    public enum ItemDecision
    {
        Accept = 0,
        Reject = 1
    }

    public sealed class PresentedCheck
    {
        public string label;
        public string text;
        public bool isDefect;
    }

    public sealed class ActiveItemPresentation
    {
        public InspectionItem item;
        public string trigger;
        public bool alreadyInspected;
        public int presentationIndex;
        public bool defectPresent;
        public int defectCheckIndex;
        public readonly List<PresentedCheck> checks = new List<PresentedCheck>();
        public int questionVariant;
        public InspectionQuestion question;
        public string[] shuffledOptions;
        public int shuffledCorrectIndex;
        public int[] originalOptionIndices;
        public ItemDecision decision;
        public bool decisionCorrect;
        public bool criticalMiss;
        public bool falseReject;
        public int chosenOptionIndex = -1;
        public bool answerCorrect;
        public int earnedPoints;
        public int maxPoints;
    }

    [Serializable]
    public class ItemResultRecord
    {
        public string timestamp;
        public string traineeId;
        public string sessionId;
        public string itemId;
        public string trigger;
        public bool defectPresent;
        public string decision;
        public bool decisionCorrect;
        public bool critical;
        public int questionVariant;
        public int answerIndex;
        public bool answerCorrect;
        public int points;
    }

    public sealed class SessionItemEntry
    {
        public ItemResultRecord record;
        public string itemTitle;
        public bool falseReject;
        public int maxPoints;
    }

    [Serializable]
    public class InspectionHistorySummary
    {
        public string sessionId;
        public string timestamp;
        public string traineeId;
        public string mode;
        public int itemsInspected;
        public int earnedPoints;
        public int possiblePoints;
        public int percent;
        public bool passed;
        public int criticalMisses;
        public int falseRejects;
    }

    [Serializable]
    public class InspectionHistoryFile
    {
        public List<InspectionHistorySummary> sessions = new List<InspectionHistorySummary>();
    }

    public sealed class InspectionReportSummary
    {
        public string sessionId;
        public string mode;
        public int itemsInspected;
        public int minItemsForPass;
        public int earnedPoints;
        public int possiblePoints;
        public int percent;
        public int passPercent;
        public bool passed;
        public readonly List<string> passFailReasons = new List<string>();
        public readonly List<string> criticalMissTitles = new List<string>();
        public readonly List<string> falseRejectTitles = new List<string>();
        public readonly List<SessionItemEntry> items = new List<SessionItemEntry>();
    }
}
