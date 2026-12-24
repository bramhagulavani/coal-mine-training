using System;
using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Stateful inspection session engine handling deterministic defect seeding, item flow, and scoring.
    /// </summary>
    public sealed class InspectionEngine
    {
        public const int MaxScoredPresentationsPerItem = 2;

        private CatalogLoadResult catalogData;
        private readonly Dictionary<string, int> presentationCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<int>> usedVariantsByItem = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<SessionItemEntry> completedEntries = new List<SessionItemEntry>();
        private readonly System.Random rng = new System.Random();

        public string SessionId { get; private set; }
        public int Seed { get; private set; }
        public string TraineeId { get; private set; }
        public ArScanMode ActiveMode { get; private set; }
        public ItemFlowStep CurrentStep { get; private set; }
        public ActiveItemPresentation ActivePresentation { get; private set; }
        public IReadOnlyList<SessionItemEntry> CompletedEntries => completedEntries;
        public bool BackendSynced { get; set; }

        public bool HasSession => !string.IsNullOrEmpty(SessionId) && catalogData != null && catalogData.Loaded;
        public bool IsFlowOpen => ActivePresentation != null && CurrentStep != ItemFlowStep.Idle;
        public int ItemsInspectedCount => completedEntries.Count;

        public void StartSession(CatalogLoadResult catalog, ArScanMode mode, string traineeId, int? seedOverride = null)
        {
            catalogData = catalog;
            ActiveMode = mode;
            TraineeId = string.IsNullOrEmpty(traineeId) ? "EMP-1042" : traineeId;
            Seed = seedOverride ?? rng.Next(1, int.MaxValue);
            SessionId = "ARINSP-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + rng.Next(1000, 9999);

            presentationCounts.Clear();
            usedVariantsByItem.Clear();
            completedEntries.Clear();
            ActivePresentation = null;
            CurrentStep = ItemFlowStep.Idle;
            BackendSynced = false;
        }

        public bool BeginItem(string itemId, string trigger, bool? forceDefect = null)
        {
            if (!HasSession || IsFlowOpen) return false;

            InspectionItem item = catalogData.FindById(itemId);
            if (item == null) return false;

            int count = 0;
            presentationCounts.TryGetValue(item.id, out count);
            count++;
            presentationCounts[item.id] = count;

            ActiveItemPresentation pres = new ActiveItemPresentation
            {
                item = item,
                trigger = string.IsNullOrEmpty(trigger) ? "image" : trigger,
                presentationIndex = count,
                alreadyInspected = count > MaxScoredPresentationsPerItem
            };

            if (!pres.alreadyInspected)
            {
                InspectionSettings settings = catalogData.Catalog.settings;
                uint hash = Hash32(Seed, item.id, count);
                int threshold = Mathf.Clamp(Mathf.RoundToInt(settings.defectRate * 1000f), 0, 1000);
                bool defect = forceDefect.HasValue ? forceDefect.Value : ((int)(hash % 1000u) < threshold);

                pres.defectPresent = defect;
                pres.defectCheckIndex = defect ? (int)((hash >> 10) % (uint)item.checks.Length) : -1;

                for (int i = 0; i < item.checks.Length; i++)
                {
                    InspectionCheck chk = item.checks[i];
                    bool isDef = defect && i == pres.defectCheckIndex;
                    pres.checks.Add(new PresentedCheck
                    {
                        label = chk.label,
                        text = isDef ? chk.defectText : chk.okText,
                        isDefect = isDef
                    });
                }

                int variantIndex = PickQuestionVariant(item);
                InspectionQuestion q = item.questions[variantIndex];
                pres.questionVariant = variantIndex;
                pres.question = q;

                int optCount = q.options.Length;
                int[] order = new int[optCount];
                for (int i = 0; i < optCount; i++) order[i] = i;
                for (int i = optCount - 1; i > 0; i--)
                {
                    int j = rng.Next(0, i + 1);
                    int tmp = order[i];
                    order[i] = order[j];
                    order[j] = tmp;
                }

                pres.originalOptionIndices = order;
                pres.shuffledOptions = new string[optCount];
                for (int i = 0; i < optCount; i++)
                {
                    pres.shuffledOptions[i] = q.options[order[i]];
                    if (order[i] == q.correctIndex)
                        pres.shuffledCorrectIndex = i;
                }
            }

            ActivePresentation = pres;
            CurrentStep = ItemFlowStep.Card;
            return true;
        }

        public void AdvanceFromCard()
        {
            if (ActivePresentation == null || CurrentStep != ItemFlowStep.Card) return;
            if (ActivePresentation.alreadyInspected)
            {
                CloseActiveItem();
                return;
            }
            CurrentStep = ItemFlowStep.Decision;
        }

        public void SubmitDecision(ItemDecision decision)
        {
            if (ActivePresentation == null || CurrentStep != ItemFlowStep.Decision) return;

            ActivePresentation.decision = decision;
            ActivePresentation.decisionCorrect = ActivePresentation.defectPresent
                ? (decision == ItemDecision.Reject)
                : (decision == ItemDecision.Accept);
            ActivePresentation.criticalMiss = ActivePresentation.defectPresent && decision == ItemDecision.Accept;
            ActivePresentation.falseReject = !ActivePresentation.defectPresent && decision == ItemDecision.Reject;

            CurrentStep = ItemFlowStep.Question;
        }

        public SessionItemEntry SubmitAnswer(int shuffledSlot)
        {
            if (ActivePresentation == null || CurrentStep != ItemFlowStep.Question) return null;
            if (shuffledSlot < 0 || shuffledSlot >= ActivePresentation.shuffledOptions.Length) return null;

            ActivePresentation.chosenOptionIndex = ActivePresentation.originalOptionIndices[shuffledSlot];
            return CompleteQuestion(shuffledSlot == ActivePresentation.shuffledCorrectIndex);
        }

        /// <summary>Records a question timeout as an incorrect answer with no option chosen.</summary>
        public SessionItemEntry SubmitAnswerTimeout()
        {
            if (ActivePresentation == null || CurrentStep != ItemFlowStep.Question) return null;
            ActivePresentation.chosenOptionIndex = -1;
            return CompleteQuestion(false);
        }

        private SessionItemEntry CompleteQuestion(bool answerCorrect)
        {
            InspectionSettings settings = catalogData.Catalog.settings;
            ActivePresentation.answerCorrect = answerCorrect;

            int earned = (ActivePresentation.decisionCorrect ? settings.inspectionPoints : 0) +
                         (ActivePresentation.answerCorrect ? settings.questionPoints : 0);
            int max = settings.inspectionPoints + settings.questionPoints;

            ActivePresentation.earnedPoints = earned;
            ActivePresentation.maxPoints = max;

            ItemResultRecord rec = new ItemResultRecord
            {
                timestamp = DateTime.UtcNow.ToString("o"),
                traineeId = TraineeId,
                sessionId = SessionId,
                itemId = ActivePresentation.item.id,
                trigger = ActivePresentation.trigger,
                defectPresent = ActivePresentation.defectPresent,
                decision = ActivePresentation.decision == ItemDecision.Accept ? "ACCEPT" : "REJECT",
                decisionCorrect = ActivePresentation.decisionCorrect,
                critical = ActivePresentation.criticalMiss,
                questionVariant = ActivePresentation.questionVariant,
                answerIndex = ActivePresentation.chosenOptionIndex,
                answerCorrect = ActivePresentation.answerCorrect,
                points = earned
            };

            SessionItemEntry entry = new SessionItemEntry
            {
                record = rec,
                itemTitle = ActivePresentation.item.title,
                falseReject = ActivePresentation.falseReject,
                maxPoints = max
            };

            completedEntries.Add(entry);
            CurrentStep = ItemFlowStep.Result;
            return entry;
        }

        public void CloseActiveItem()
        {
            ActivePresentation = null;
            CurrentStep = ItemFlowStep.Idle;
        }

        public InspectionReportSummary BuildReportSummary()
        {
            InspectionSettings settings = catalogData != null && catalogData.Loaded
                ? catalogData.Catalog.settings
                : new InspectionSettings();

            int earned = 0;
            int possible = 0;
            InspectionReportSummary summary = new InspectionReportSummary
            {
                sessionId = SessionId ?? string.Empty,
                mode = ActiveMode == ArScanMode.QrScan ? "QR EQUIPMENT SCAN" : "INSPECTION",
                itemsInspected = completedEntries.Count,
                minItemsForPass = settings.minItemsForPass,
                passPercent = settings.passPercent
            };

            for (int i = 0; i < completedEntries.Count; i++)
            {
                SessionItemEntry entry = completedEntries[i];
                earned += entry.record.points;
                possible += entry.maxPoints;
                summary.items.Add(entry);

                if (entry.record.critical)
                    summary.criticalMissTitles.Add(entry.itemTitle);
                if (entry.falseReject)
                    summary.falseRejectTitles.Add(entry.itemTitle);
            }

            summary.earnedPoints = earned;
            summary.possiblePoints = possible;
            summary.percent = possible > 0 ? Mathf.RoundToInt((earned * 100f) / possible) : 0;

            bool countOk = summary.itemsInspected >= settings.minItemsForPass;
            bool scoreOk = summary.percent >= settings.passPercent;
            bool critOk = summary.criticalMissTitles.Count == 0;
            summary.passed = countOk && scoreOk && critOk;

            if (!countOk)
                summary.passFailReasons.Add("Inspected " + summary.itemsInspected + " of " + settings.minItemsForPass + " required items.");
            if (!scoreOk)
                summary.passFailReasons.Add("Score " + summary.percent + "% is below the " + settings.passPercent + "% requirement.");
            if (!critOk)
                summary.passFailReasons.Add(summary.criticalMissTitles.Count + " critical miss(es): defective equipment accepted.");

            return summary;
        }

        public InspectionHistorySummary ToHistorySummary(InspectionReportSummary report)
        {
            return new InspectionHistorySummary
            {
                sessionId = report.sessionId,
                timestamp = DateTime.UtcNow.ToString("o"),
                traineeId = TraineeId ?? "EMP-1042",
                mode = report.mode,
                itemsInspected = report.itemsInspected,
                earnedPoints = report.earnedPoints,
                possiblePoints = report.possiblePoints,
                percent = report.percent,
                passed = report.passed,
                criticalMisses = report.criticalMissTitles.Count,
                falseRejects = report.falseRejectTitles.Count
            };
        }

        public string BuildSessionDebugJson()
        {
            InspectionReportSummary report = BuildReportSummary();
            InspectionHistorySummary hist = ToHistorySummary(report);
            return JsonUtility.ToJson(hist, true);
        }

        private int PickQuestionVariant(InspectionItem item)
        {
            int total = item.questions.Length;
            List<int> used;
            if (!usedVariantsByItem.TryGetValue(item.id, out used))
            {
                used = new List<int>();
                usedVariantsByItem[item.id] = used;
            }

            if (used.Count >= total)
                used.Clear();

            List<int> available = new List<int>(total);
            for (int i = 0; i < total; i++)
            {
                if (!used.Contains(i)) available.Add(i);
            }

            int chosen = available.Count > 0 ? available[rng.Next(0, available.Count)] : 0;
            used.Add(chosen);
            return chosen;
        }

        // Deterministic FNV-1a 32-bit hash across platforms (unlike string.GetHashCode).
        public static uint Hash32(int seed, string itemId, int presentationCount)
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = MixInt(hash, seed);
                if (!string.IsNullOrEmpty(itemId))
                {
                    for (int i = 0; i < itemId.Length; i++)
                    {
                        hash ^= itemId[i];
                        hash *= 16777619u;
                    }
                }
                hash = MixInt(hash, presentationCount);
                return hash;
            }
        }

        private static uint MixInt(uint hash, int value)
        {
            unchecked
            {
                uint u = (uint)value;
                for (int i = 0; i < 4; i++)
                {
                    hash ^= (u & 0xFFu);
                    hash *= 16777619u;
                    u >>= 8;
                }
                return hash;
            }
        }
    }
}
