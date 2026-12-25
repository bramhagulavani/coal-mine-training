using System;
using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    public enum PpeCheckState
    {
        Scanning = 0,
        Cleared = 1,
        NotCleared = 2
    }

    public enum PpeItemStatus
    {
        Waiting = 0,
        Detected = 1,
        Confirmed = 2,
        Missing = 3
    }

    public sealed class PpeItemEvaluation
    {
        public string id;
        public string title;
        public bool isRequired;
        public PpeItemStatus status;
        public int windowPresentCount;
        public int windowSampleCount;
        public bool inCurrentFrame;
    }

    public sealed class PpeEvaluationSnapshot
    {
        public PpeCheckState state;
        public float elapsedSeconds;
        public float holdProgress;
        public float holdRemainingSeconds;
        public bool subjectFound;
        public Rect subjectBoxNorm;
        public int personCount;
        public bool multiplePeople;
        public bool showPointAtWorkerHint;
        public readonly List<PpeItemEvaluation> items = new List<PpeItemEvaluation>();
        public readonly List<string> confirmedTitles = new List<string>();
        public readonly List<string> missingTitles = new List<string>();
    }

    /// <summary>
    /// Pure deterministic compliance state machine: subject selection, geometric region + anchor band
    /// association, negative-class suppression, sliding-window hysteresis, and continuous hold timing.
    /// </summary>
    public sealed class PpeComplianceEvaluator
    {
        private const float NoPersonResetDelaySeconds = 2.0f;

        private sealed class TrackedItemState
        {
            public PpeTypeConfig config;
            public bool isRequired;
            public bool[] ring;
            public int ringWriteIdx;
            public int ringFilled;
            public int presentCount;
            public bool isConfirmed;
            public bool inCurrentFrame;
            public PpeItemEvaluation view;
        }

        private readonly PpeConfigData config;
        private readonly PpeProfileConfig profile;
        private readonly List<TrackedItemState> tracked = new List<TrackedItemState>();
        private readonly PpeEvaluationSnapshot snapshot = new PpeEvaluationSnapshot();

        private double startTimeSec;
        private bool started;
        private double? holdStartSec;
        private double? lastPersonSeenSec;
        private PpeCheckState state = PpeCheckState.Scanning;

        public PpeProfileConfig Profile => profile;
        public PpeCheckState State => state;

        public PpeComplianceEvaluator(PpeConfigLoadResult configResult, PpeProfileConfig activeProfile, double initialNowSec = 0.0)
        {
            config = configResult.Config;
            profile = activeProfile;
            startTimeSec = initialNowSec;
            started = true;
            lastPersonSeenSec = initialNowSec;

            HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddTrackedGroup(activeProfile.required, true, configResult, added);
            AddTrackedGroup(activeProfile.advisory, false, configResult, added);
        }

        public void Reset(double nowSec)
        {
            startTimeSec = nowSec;
            started = true;
            holdStartSec = null;
            lastPersonSeenSec = nowSec;
            state = PpeCheckState.Scanning;
            ClearWindows();
        }

        public void FinishEarly(double nowSec)
        {
            if (state != PpeCheckState.Scanning) return;
            FinalizeVerdict(nowSec);
        }

        public PpeEvaluationSnapshot Evaluate(PpeDetection[] detections, int detectionCount, double nowSec)
        {
            if (!started)
            {
                startTimeSec = nowSec;
                started = true;
            }

            float elapsed = Mathf.Max(0f, (float)(nowSec - startTimeSec));
            snapshot.elapsedSeconds = elapsed;

            if (state != PpeCheckState.Scanning)
            {
                RefreshSnapshotLists(false, Rect.zero, 0, false, false, 1f, 0f);
                return snapshot;
            }

            // 1. Subject selection: largest person box with conf >= personMinConf
            int personCount = 0;
            bool subjectFound = false;
            float bestArea = -1f;
            Rect subjectBox = Rect.zero;

            if (detections != null)
            {
                for (int i = 0; i < detectionCount; i++)
                {
                    PpeDetection d = detections[i];
                    if (!string.Equals(d.className, "person", StringComparison.OrdinalIgnoreCase)) continue;
                    if (d.confidence < config.personMinConf) continue;

                    personCount++;
                    float area = Mathf.Max(0f, d.normBox.width) * Mathf.Max(0f, d.normBox.height);
                    if (area > bestArea)
                    {
                        bestArea = area;
                        subjectBox = d.normBox;
                        subjectFound = true;
                    }
                }
            }

            bool multiplePeople = personCount > 1;
            bool showNoPersonHint = false;

            if (!subjectFound)
            {
                holdStartSec = null;
                if (!lastPersonSeenSec.HasValue)
                    lastPersonSeenSec = nowSec;

                if (nowSec - lastPersonSeenSec.Value >= NoPersonResetDelaySeconds)
                {
                    showNoPersonHint = true;
                    ClearWindows();
                }

                for (int i = 0; i < tracked.Count; i++)
                    tracked[i].inCurrentFrame = false;

                if (elapsed >= config.timeoutSeconds)
                {
                    FinalizeVerdict(nowSec);
                    return snapshot;
                }

                RefreshSnapshotLists(false, Rect.zero, 0, false, showNoPersonHint, 0f, config.holdSeconds);
                return snapshot;
            }

            lastPersonSeenSec = nowSec;

            // Compute expanded subject box
            float ex = subjectBox.width * config.personExpandFraction;
            float ey = subjectBox.height * config.personExpandFraction;
            Rect expandedBox = Rect.MinMaxRect(
                subjectBox.xMin - ex,
                subjectBox.yMin - ey,
                subjectBox.xMax + ex,
                subjectBox.yMax + ey);

            // 2. Evaluate each PPE item against detections + update sliding window
            bool allRequiredConfirmed = true;
            for (int t = 0; t < tracked.Count; t++)
            {
                TrackedItemState item = tracked[t];
                bool present = CheckTypePresent(item.config, detections, detectionCount, subjectBox, expandedBox);
                item.inCurrentFrame = present;
                PushWindow(item, present);

                if (item.isRequired && !item.isConfirmed)
                    allRequiredConfirmed = false;
            }

            // 3. Continuous hold timer or timeout check
            float holdProgress = 0f;
            float holdRemaining = config.holdSeconds;

            if (allRequiredConfirmed)
            {
                if (!holdStartSec.HasValue)
                    holdStartSec = nowSec;

                double held = Math.Max(0.0, nowSec - holdStartSec.Value);
                holdProgress = config.holdSeconds > 0f ? Mathf.Clamp01((float)(held / config.holdSeconds)) : 1f;
                holdRemaining = Mathf.Max(0f, config.holdSeconds - (float)held);

                if (held >= config.holdSeconds)
                {
                    state = PpeCheckState.Cleared;
                    RefreshSnapshotLists(true, subjectBox, personCount, multiplePeople, false, 1f, 0f);
                    return snapshot;
                }
            }
            else
            {
                holdStartSec = null;
            }

            if (elapsed >= config.timeoutSeconds)
            {
                FinalizeVerdict(nowSec);
                return snapshot;
            }

            RefreshSnapshotLists(true, subjectBox, personCount, multiplePeople, false, holdProgress, holdRemaining);
            return snapshot;
        }

        private void AddTrackedGroup(string[] ids, bool required, PpeConfigLoadResult cfgRes, HashSet<string> added)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (string.IsNullOrEmpty(id) || !added.Add(id)) continue;

                PpeTypeConfig tc;
                if (!cfgRes.TypesById.TryGetValue(id, out tc)) continue;

                PpeItemEvaluation eval = new PpeItemEvaluation
                {
                    id = tc.id,
                    title = tc.title,
                    isRequired = required,
                    status = PpeItemStatus.Waiting
                };
                tracked.Add(new TrackedItemState
                {
                    config = tc,
                    isRequired = required,
                    ring = new bool[config.windowSize],
                    view = eval
                });
                snapshot.items.Add(eval);
            }
        }

        private bool CheckTypePresent(PpeTypeConfig tc, PpeDetection[] dets, int count, Rect subjectBox, Rect expandedBox)
        {
            // Bootstrap/person-only subject type counts as present when subject was detected
            if (MatchesAny(tc.positiveClasses, "person"))
                return true;

            if (dets == null || count <= 0) return false;

            float bestPosConf = -1f;
            float bestNegConf = -1f;
            float minItemConf = tc.minConf > 0f ? tc.minConf : config.minConf;

            for (int i = 0; i < count; i++)
            {
                PpeDetection d = dets[i];
                bool isPos = MatchesAny(tc.positiveClasses, d.className);
                bool isNeg = !isPos && MatchesAny(tc.negativeClasses, d.className);
                if (!isPos && !isNeg) continue;

                if (d.confidence < minItemConf) continue;

                Vector2 center = d.normBox.center;
                if (!IsNearSubject(d.normBox, center, subjectBox, expandedBox)) continue;

                float vFrac = subjectBox.height > 1e-5f
                    ? (center.y - subjectBox.yMin) / subjectBox.height
                    : 0.5f;

                // Small tolerance on the vertical band so PPE near a band edge still counts.
                if (vFrac < tc.anchorMin - BandTolerance || vFrac > tc.anchorMax + BandTolerance) continue;

                if (isPos && d.confidence > bestPosConf) bestPosConf = d.confidence;
                if (isNeg && d.confidence > bestNegConf) bestNegConf = d.confidence;
            }

            if (bestPosConf < 0f) return false;
            if (bestNegConf >= 0f && bestNegConf > bestPosConf) return false;
            return true;
        }

        private const float BandTolerance = 0.06f;
        private const float MinOverlapFraction = 0.20f;

        /// <summary>
        /// A PPE box belongs to the subject when its center is in the expanded person box,
        /// or when a meaningful part of the PPE box overlaps the person box.
        /// </summary>
        private static bool IsNearSubject(Rect itemBox, Vector2 itemCenter, Rect subjectBox, Rect expandedBox)
        {
            if (expandedBox.Contains(itemCenter)) return true;

            float ix1 = Mathf.Max(itemBox.xMin, subjectBox.xMin);
            float iy1 = Mathf.Max(itemBox.yMin, subjectBox.yMin);
            float ix2 = Mathf.Min(itemBox.xMax, subjectBox.xMax);
            float iy2 = Mathf.Min(itemBox.yMax, subjectBox.yMax);
            float iw = ix2 - ix1;
            float ih = iy2 - iy1;
            if (iw <= 0f || ih <= 0f) return false;

            float itemArea = Mathf.Max(1e-6f, itemBox.width * itemBox.height);
            return (iw * ih) / itemArea >= MinOverlapFraction;
        }

        private static bool MatchesAny(string[] list, string name)
        {
            if (list == null || string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(list[i], name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void PushWindow(TrackedItemState item, bool present)
        {
            int winLen = item.ring.Length;
            if (item.ringFilled == winLen && item.ring[item.ringWriteIdx])
                item.presentCount--;

            item.ring[item.ringWriteIdx] = present;
            if (present) item.presentCount++;

            item.ringWriteIdx = (item.ringWriteIdx + 1) % winLen;
            if (item.ringFilled < winLen) item.ringFilled++;

            if (!item.isConfirmed && item.presentCount >= config.confirmCount)
                item.isConfirmed = true;
            else if (item.isConfirmed && item.presentCount <= config.dropCount)
                item.isConfirmed = false;
        }

        private void ClearWindows()
        {
            for (int i = 0; i < tracked.Count; i++)
            {
                TrackedItemState item = tracked[i];
                Array.Clear(item.ring, 0, item.ring.Length);
                item.ringWriteIdx = 0;
                item.ringFilled = 0;
                item.presentCount = 0;
                item.isConfirmed = false;
                item.inCurrentFrame = false;
            }
        }

        private void FinalizeVerdict(double nowSec)
        {
            bool allRequired = true;
            for (int i = 0; i < tracked.Count; i++)
            {
                if (tracked[i].isRequired && !tracked[i].isConfirmed)
                {
                    allRequired = false;
                    break;
                }
            }

            state = allRequired ? PpeCheckState.Cleared : PpeCheckState.NotCleared;
            snapshot.elapsedSeconds = Mathf.Max(0f, (float)(nowSec - startTimeSec));
            RefreshSnapshotLists(false, Rect.zero, 0, false, false, allRequired ? 1f : 0f, 0f);
        }

        private void RefreshSnapshotLists(
            bool subjectFound,
            Rect subjectBox,
            int personCount,
            bool multiplePeople,
            bool noPersonHint,
            float holdProgress,
            float holdRemaining)
        {
            snapshot.state = state;
            snapshot.subjectFound = subjectFound;
            snapshot.subjectBoxNorm = subjectBox;
            snapshot.personCount = personCount;
            snapshot.multiplePeople = multiplePeople;
            snapshot.showPointAtWorkerHint = noPersonHint;
            snapshot.holdProgress = holdProgress;
            snapshot.holdRemainingSeconds = holdRemaining;

            snapshot.confirmedTitles.Clear();
            snapshot.missingTitles.Clear();

            for (int i = 0; i < tracked.Count; i++)
            {
                TrackedItemState item = tracked[i];
                PpeItemEvaluation v = item.view;
                v.windowPresentCount = item.presentCount;
                v.windowSampleCount = item.ringFilled;
                v.inCurrentFrame = item.inCurrentFrame;

                if (item.isConfirmed)
                {
                    v.status = PpeItemStatus.Confirmed;
                    snapshot.confirmedTitles.Add(item.config.title);
                }
                else if (state == PpeCheckState.NotCleared && item.isRequired)
                {
                    v.status = PpeItemStatus.Missing;
                    snapshot.missingTitles.Add(item.config.title);
                }
                else if (item.inCurrentFrame || item.presentCount > 0)
                {
                    v.status = PpeItemStatus.Detected;
                    if (state != PpeCheckState.Scanning && item.isRequired)
                        snapshot.missingTitles.Add(item.config.title);
                }
                else
                {
                    v.status = PpeItemStatus.Waiting;
                }
            }
        }
    }
}
