using System;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>Calibrates and caches the upright rotation for PPE frames and re-calibrates when evidence is lost.</summary>
    public sealed class PpeOrientationController
    {
        public const string PrefKeyPrefix = "CMVR_PpeRot_";
        private const string PrefKeyVersionSuffix = "_v2";

        private static readonly int[] CandidateRotations = { 0, 90, 180, 270 };

        private const float CalibrationWindowSeconds = 3.0f;
        private const float CalibrationTimeoutSeconds = 12.0f;
        private const float WinnerMarginRatio = 1.2f;
        private const float MinEvidenceForScore = 0.20f;
        private const float StrongEvidenceThreshold = 0.45f;
        private const float AbsentEvidenceThreshold = 0.12f;
        private const float MissingEvidenceGraceSeconds = 2.5f;
        private const float MinWinnerMean = 0.22f;
        private const int FramesPerCandidate = 3;
        private const int MinSamplesPerCandidate = 4;

        private readonly float[] scoreSums = new float[4];
        private readonly int[] sampleCounts = new int[4];

        private bool isCalibrating;
        private int candidateIndex;
        private int candidateFrames;
        private float calibStartRealtime;
        private float? firstEvidenceRealtime;
        private int activeRotation;
        private bool activeMirror;
        private bool manualOverride;
        private float lastObserveRealtime;
        private float missingEvidenceSeconds;

        public bool IsCalibrating => isCalibrating && !manualOverride;
        public int CurrentRotation => isCalibrating && !manualOverride ? CandidateRotations[candidateIndex] : activeRotation;
        public bool CurrentMirror => activeMirror;
        public bool TimedOutFallbackHint { get; private set; }

        public static string PrefKeyFor(ScreenOrientation orientation)
        {
            return PrefKeyPrefix + orientation + PrefKeyVersionSuffix;
        }

        public void Begin(ScreenOrientation orientation, bool mirrorDefault)
        {
            manualOverride = false;
            activeMirror = mirrorDefault;
            TimedOutFallbackHint = false;
            missingEvidenceSeconds = 0f;
            lastObserveRealtime = Time.realtimeSinceStartup;

            string key = PrefKeyFor(orientation);
            if (PlayerPrefs.HasKey(key))
            {
                int saved = PlayerPrefs.GetInt(key, -1);
                if (IsValidRotation(saved))
                {
                    activeRotation = saved;
                    isCalibrating = false;
                    return;
                }
            }

            StartCalibration();
        }

        public void StartCalibration()
        {
            if (manualOverride) return;
            isCalibrating = true;
            candidateIndex = 0;
            candidateFrames = 0;
            calibStartRealtime = Time.realtimeSinceStartup;
            lastObserveRealtime = calibStartRealtime;
            firstEvidenceRealtime = null;
            TimedOutFallbackHint = false;
            Array.Clear(scoreSums, 0, scoreSums.Length);
            Array.Clear(sampleCounts, 0, sampleCounts.Length);
        }

        public void CycleManualRotation()
        {
            manualOverride = true;
            isCalibrating = false;
            activeRotation = (activeRotation + 90) % 360;
        }

        public void ToggleManualMirror()
        {
            manualOverride = true;
            activeMirror = !activeMirror;
        }

        /// <summary>Updates calibration or re-validates the cached rotation from the latest detections.</summary>
        public void ObserveDetections(PpeDetection[] detections, int count, ScreenOrientation orientation)
        {
            if (manualOverride) return;

            float now = Time.realtimeSinceStartup;
            float dt = Mathf.Clamp(now - lastObserveRealtime, 0f, 0.5f);
            lastObserveRealtime = now;

            float evidence = ComputeEvidence(detections, count);

            if (!isCalibrating)
            {
                if (evidence >= StrongEvidenceThreshold)
                {
                    missingEvidenceSeconds = 0f;
                    TimedOutFallbackHint = false;
                    return;
                }

                missingEvidenceSeconds += dt * (evidence >= AbsentEvidenceThreshold ? 0.6f : 1f);
                if (missingEvidenceSeconds >= MissingEvidenceGraceSeconds)
                    StartCalibration();
                return;
            }

            if (evidence >= MinEvidenceForScore)
            {
                if (!firstEvidenceRealtime.HasValue)
                    firstEvidenceRealtime = now;
                scoreSums[candidateIndex] += evidence;
            }
            sampleCounts[candidateIndex]++;

            candidateFrames++;
            if (candidateFrames >= FramesPerCandidate)
            {
                candidateFrames = 0;
                candidateIndex = (candidateIndex + 1) % 4;
            }

            if (firstEvidenceRealtime.HasValue)
            {
                float elapsedSinceEvidence = now - firstEvidenceRealtime.Value;
                if (elapsedSinceEvidence >= CalibrationWindowSeconds)
                {
                    int bestIdx;
                    float bestMean;
                    float secondMean;
                    if (TryGetBestCandidate(out bestIdx, out bestMean, out secondMean))
                    {
                        bool clearWinner = bestMean >= MinWinnerMean &&
                                           (secondMean <= 0.01f || bestMean >= secondMean * WinnerMarginRatio);
                        if (clearWinner)
                        {
                            AcceptCandidate(bestIdx, orientation, true, now);
                            return;
                        }
                    }
                }
            }

            if (now - calibStartRealtime >= CalibrationTimeoutSeconds)
            {
                int bestIdx;
                float bestMean;
                float secondMean;
                if (TryGetBestCandidate(out bestIdx, out bestMean, out secondMean) && bestMean >= 0.15f)
                {
                    bool confident = bestMean >= MinWinnerMean &&
                                     (secondMean <= 0.01f || bestMean >= secondMean * WinnerMarginRatio);
                    AcceptCandidate(bestIdx, orientation, confident, now);
                    TimedOutFallbackHint = !confident;
                    return;
                }

                TimedOutFallbackHint = true;
                candidateIndex = 0;
                candidateFrames = 0;
                calibStartRealtime = now;
                firstEvidenceRealtime = null;
                Array.Clear(scoreSums, 0, scoreSums.Length);
                Array.Clear(sampleCounts, 0, sampleCounts.Length);
            }
        }

        private bool TryGetBestCandidate(out int bestIdx, out float bestMean, out float secondMean)
        {
            bestIdx = -1;
            bestMean = 0f;
            secondMean = 0f;
            for (int i = 0; i < 4; i++)
            {
                if (sampleCounts[i] < MinSamplesPerCandidate)
                    return false;
            }

            float best = -1f;
            float second = 0f;
            int idx = -1;
            for (int i = 0; i < 4; i++)
            {
                float mean = scoreSums[i] / sampleCounts[i];
                if (mean > best)
                {
                    second = Mathf.Max(0f, best);
                    best = mean;
                    idx = i;
                }
                else if (mean > second)
                {
                    second = mean;
                }
            }

            if (idx < 0) return false;
            bestIdx = idx;
            bestMean = best;
            secondMean = second;
            return true;
        }

        private void AcceptCandidate(int idx, ScreenOrientation orientation, bool persist, float now)
        {
            activeRotation = CandidateRotations[idx];
            isCalibrating = false;
            candidateFrames = 0;
            missingEvidenceSeconds = 0f;
            lastObserveRealtime = now;
            TimedOutFallbackHint = false;

            if (persist)
            {
                PlayerPrefs.SetInt(PrefKeyFor(orientation), activeRotation);
                PlayerPrefs.Save();
            }
        }

        private static bool IsValidRotation(int rot)
        {
            return rot == 0 || rot == 90 || rot == 180 || rot == 270;
        }

        private static float ComputeEvidence(PpeDetection[] detections, int count)
        {
            if (detections == null || count <= 0) return 0f;
            int limit = Mathf.Min(count, detections.Length);
            float bestPerson = 0f;
            float ppeSum = 0f;
            for (int i = 0; i < limit; i++)
            {
                PpeDetection d = detections[i];
                if (string.IsNullOrEmpty(d.className) || d.confidence <= 0f) continue;
                string cls = d.className;
                if (string.Equals(cls, "person", StringComparison.OrdinalIgnoreCase))
                {
                    if (d.confidence > bestPerson) bestPerson = d.confidence;
                }
                else if (IsPpeClass(cls))
                {
                    ppeSum += d.confidence;
                }
            }

            if (bestPerson <= 0f && ppeSum <= 0f) return 0f;
            return bestPerson + Mathf.Min(2f, ppeSum) * 0.6f;
        }

        private static bool IsPpeClass(string cls)
        {
            return string.Equals(cls, "helmet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "vest", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "boots", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "gloves", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "glasses", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "no_helmet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "no_vest", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "no_boots", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "no_gloves", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "no_glasses", StringComparison.OrdinalIgnoreCase);
        }
    }
}
