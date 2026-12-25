using System;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>
    /// Probes {0, 90, 180, 270} rotations frame-by-frame until a rotation clearly yields detections,
    /// caches the winner per ScreenOrientation, and re-probes when detections are lost for a while.
    /// Probes are counted in frames (not seconds) so calibration also converges on slow devices.
    /// </summary>
    public sealed class PpeOrientationController
    {
        public const string PrefKeyPrefix = "CMVR_PpeRot_";
        private const string PrefKeyVersionSuffix = "_v3";

        private static readonly int[] CandidateRotations = { 0, 90, 180, 270 };

        // Each candidate rotation is tested on one frame, then the probe advances to the next.
        private const int FramesPerCandidate = 1;
        // Minimum times every candidate must be seen before a winner is picked (~8 frames total).
        private const int MinProbePasses = 2;
        // If evidence is still ambiguous after this many passes (~16 frames), pick the best candidate.
        private const int MaxProbePasses = 4;

        // Evidence = best person confidence + 0.6 * (sum of PPE confidences, capped at 2).
        private const float MinEvidenceForScore = 0.15f;
        private const float StrongLockEvidence = 1.05f;
        private const float MinAcceptEvidence = 0.25f;
        private const float WinnerMarginRatio = 1.15f;
        // While locked, weak-but-visible evidence counts as "still seeing a person".
        private const float KeepEvidenceThreshold = 0.18f;
        private const float MissingEvidenceGraceSeconds = 4.0f;

        private readonly float[] scoreSums = new float[4];
        private readonly float[] bestEvidence = new float[4];
        private readonly int[] sampleCounts = new int[4];

        private bool isCalibrating;
        private int candidateIndex;
        private int candidateFrames;
        private int activeRotation;
        private bool activeMirror;
        private bool manualOverride;
        private float lastObserveRealtime;
        private float missingEvidenceSeconds;

        public bool IsCalibrating => isCalibrating && !manualOverride;
        public int CurrentRotation => isCalibrating && !manualOverride ? CandidateRotations[candidateIndex] : activeRotation;
        public bool CurrentMirror => activeMirror;
        public bool TimedOutFallbackHint { get; private set; }
        public int ProbeFrameCount { get; private set; }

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
            ProbeFrameCount = 0;
            lastObserveRealtime = Time.realtimeSinceStartup;
            missingEvidenceSeconds = 0f;
            TimedOutFallbackHint = false;
            ClearProbeCounters();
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
                if (evidence >= KeepEvidenceThreshold)
                {
                    missingEvidenceSeconds = 0f;
                    TimedOutFallbackHint = false;
                    return;
                }

                missingEvidenceSeconds += dt;
                if (missingEvidenceSeconds >= MissingEvidenceGraceSeconds)
                    StartCalibration();
                return;
            }

            int idx = candidateIndex;
            sampleCounts[idx]++;
            if (evidence >= MinEvidenceForScore)
                scoreSums[idx] += evidence;
            if (evidence > bestEvidence[idx])
                bestEvidence[idx] = evidence;

            ProbeFrameCount++;

            // A confident person (+ PPE) on this candidate locks immediately.
            if (evidence >= StrongLockEvidence)
            {
                AcceptCandidate(idx, orientation, true);
                return;
            }

            candidateFrames++;
            if (candidateFrames >= FramesPerCandidate)
            {
                candidateFrames = 0;
                candidateIndex = (candidateIndex + 1) % CandidateRotations.Length;
            }

            int passes = int.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                if (sampleCounts[i] < passes) passes = sampleCounts[i];
            }

            if (passes < MinProbePasses)
                return;

            int bestIdx;
            float best;
            float second;
            FindBestCandidate(out bestIdx, out best, out second);

            bool clearWinner = best >= MinAcceptEvidence &&
                               (second <= 0.05f || best >= second * WinnerMarginRatio);

            if (clearWinner)
            {
                AcceptCandidate(bestIdx, orientation, true);
                return;
            }

            if (passes >= MaxProbePasses)
            {
                if (best >= MinAcceptEvidence)
                {
                    // Accept the best guess but re-probe automatically if evidence is later lost.
                    AcceptCandidate(bestIdx, orientation, false);
                    TimedOutFallbackHint = !clearWinner;
                }
                else
                {
                    // Nothing useful in view yet; keep cycling fresh probe passes.
                    ClearProbeCounters();
                    candidateFrames = 0;
                    candidateIndex = (idx + 1) % CandidateRotations.Length;
                }
            }
        }

        private void ClearProbeCounters()
        {
            Array.Clear(scoreSums, 0, scoreSums.Length);
            Array.Clear(bestEvidence, 0, bestEvidence.Length);
            Array.Clear(sampleCounts, 0, sampleCounts.Length);
        }

        private void FindBestCandidate(out int bestIdx, out float best, out float second)
        {
            bestIdx = 0;
            best = -1f;
            second = 0f;
            for (int i = 0; i < 4; i++)
            {
                float score = bestEvidence[i];
                if (score > best)
                {
                    second = Mathf.Max(0f, best);
                    best = score;
                    bestIdx = i;
                }
                else if (score > second)
                {
                    second = score;
                }
            }
            if (best < 0f) best = 0f;
        }

        private void AcceptCandidate(int idx, ScreenOrientation orientation, bool persist)
        {
            activeRotation = CandidateRotations[idx];
            isCalibrating = false;
            candidateFrames = 0;
            candidateIndex = idx;
            missingEvidenceSeconds = 0f;
            lastObserveRealtime = Time.realtimeSinceStartup;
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
                   string.Equals(cls, "ear_protection", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "face_mask", StringComparison.OrdinalIgnoreCase);
        }
    }
}
