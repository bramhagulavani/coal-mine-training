using System;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>
    /// Handles automatic sensor-rotation calibration across {0, 90, 180, 270}, PlayerPrefs caching
    /// per ScreenOrientation (CMVR_PpeRot_&lt;orientation&gt;), and development-build manual ROT/MIR overrides.
    /// </summary>
    public sealed class PpeOrientationController
    {
        public const string PrefKeyPrefix = "CMVR_PpeRot_";
        private static readonly int[] CandidateRotations = { 0, 90, 180, 270 };

        private const float CalibrationWindowSeconds = 3.0f;
        private const float CalibrationTimeoutSeconds = 10.0f;
        private const float WinnerMarginRatio = 1.25f;
        private const float MinPersonConfForCalib = 0.25f;
        private const float HighConfVerify = 0.50f;
        private const float ReverifyMissingSeconds = 5.0f;

        private readonly float[] scores = new float[4];
        private readonly int[] sampleCounts = new int[4];

        private bool isCalibrating;
        private int candidateIndex;
        private float calibStartRealtime;
        private float? firstPersonSeenRealtime;
        private int activeRotation;
        private bool activeMirror;
        private bool manualOverride;

        // Re-verification state
        private float lastPersonConfirmedRealtime;
        private Vector3 lastCamPos;
        private Quaternion lastCamRot;
        private bool hasCamRef;
        private float cameraMovingSinceMissing;

        public bool IsCalibrating => isCalibrating && !manualOverride;
        public int CurrentRotation => isCalibrating && !manualOverride ? CandidateRotations[candidateIndex] : activeRotation;
        public bool CurrentMirror => activeMirror;
        public bool TimedOutFallbackHint { get; private set; }

        public void Begin(ScreenOrientation orientation, bool mirrorDefault, Camera arCam)
        {
            manualOverride = false;
            activeMirror = mirrorDefault;
            TimedOutFallbackHint = false;
            lastPersonConfirmedRealtime = Time.realtimeSinceStartup;
            cameraMovingSinceMissing = 0f;
            hasCamRef = arCam != null;
            if (arCam != null)
            {
                lastCamPos = arCam.transform.position;
                lastCamRot = arCam.transform.rotation;
            }

            string key = PrefKeyPrefix + orientation;
            if (PlayerPrefs.HasKey(key))
            {
                activeRotation = PpeGeometry.NormalizeRotation(PlayerPrefs.GetInt(key, GetDefaultRotation(orientation)));
                isCalibrating = false;
                return;
            }

            StartCalibration();
        }

        public void StartCalibration()
        {
            if (manualOverride) return;
            isCalibrating = true;
            candidateIndex = 0;
            calibStartRealtime = Time.realtimeSinceStartup;
            firstPersonSeenRealtime = null;
            TimedOutFallbackHint = false;
            Array.Clear(scores, 0, scores.Length);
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

        /// <summary>
        /// Updates calibration or cheap re-verification from the latest frame's detections.
        /// </summary>
        public void ObserveDetections(PpeDetection[] detections, int count, ScreenOrientation orientation, Camera arCam)
        {
            float now = Time.realtimeSinceStartup;
            float bestPersonConf = 0f;
            if (detections != null)
            {
                for (int i = 0; i < count; i++)
                {
                    if (string.Equals(detections[i].className, "person", StringComparison.OrdinalIgnoreCase) &&
                        detections[i].confidence > bestPersonConf)
                    {
                        bestPersonConf = detections[i].confidence;
                    }
                }
            }

            if (manualOverride) return;

            if (!isCalibrating)
            {
                if (bestPersonConf >= HighConfVerify)
                {
                    lastPersonConfirmedRealtime = now;
                    cameraMovingSinceMissing = 0f;
                    return;
                }

                bool camMoved = false;
                if (arCam != null)
                {
                    Vector3 pos = arCam.transform.position;
                    Quaternion rot = arCam.transform.rotation;
                    if (hasCamRef)
                    {
                        camMoved = Vector3.Distance(pos, lastCamPos) > 0.02f || Quaternion.Angle(rot, lastCamRot) > 2.5f;
                    }
                    lastCamPos = pos;
                    lastCamRot = rot;
                    hasCamRef = true;
                }

                if (camMoved && bestPersonConf < MinPersonConfForCalib)
                    cameraMovingSinceMissing += Time.unscaledDeltaTime;

                if (now - lastPersonConfirmedRealtime >= ReverifyMissingSeconds && cameraMovingSinceMissing >= 1.0f)
                    StartCalibration();

                return;
            }

            // Record confidence for the rotation tested in this frame
            sampleCounts[candidateIndex]++;
            if (bestPersonConf >= MinPersonConfForCalib)
            {
                scores[candidateIndex] += bestPersonConf;
                if (!firstPersonSeenRealtime.HasValue)
                    firstPersonSeenRealtime = now;
            }

            // Advance to next candidate rotation on successive frames
            candidateIndex = (candidateIndex + 1) % 4;

            if (firstPersonSeenRealtime.HasValue && (now - firstPersonSeenRealtime.Value) >= CalibrationWindowSeconds)
            {
                int bestIdx = -1;
                float best = -1f;
                float second = -1f;
                for (int i = 0; i < 4; i++)
                {
                    if (scores[i] > best)
                    {
                        second = best;
                        best = scores[i];
                        bestIdx = i;
                    }
                    else if (scores[i] > second)
                    {
                        second = scores[i];
                    }
                }

                if (bestIdx >= 0 && best > 0f && (second <= 0f || best >= second * WinnerMarginRatio))
                {
                    activeRotation = CandidateRotations[bestIdx];
                    isCalibrating = false;
                    lastPersonConfirmedRealtime = now;
                    PlayerPrefs.SetInt(PrefKeyPrefix + orientation, activeRotation);
                    PlayerPrefs.Save();
                    return;
                }
            }

            if (now - calibStartRealtime >= CalibrationTimeoutSeconds)
            {
                activeRotation = GetDefaultRotation(orientation);
                isCalibrating = false;
                TimedOutFallbackHint = true;
            }
        }

        /// <summary>
        /// Derived unverified heuristic for Android rear sensor landscape orientation vs UI ScreenOrientation.
        /// Must be verified on physical device; auto-calibration overrides and persists the true winner.
        /// </summary>
        public static int GetDefaultRotation(ScreenOrientation orientation)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            switch (orientation)
            {
                case ScreenOrientation.Portrait: return 90;
                case ScreenOrientation.PortraitUpsideDown: return 270;
                case ScreenOrientation.LandscapeLeft: return 0;
                case ScreenOrientation.LandscapeRight: return 180;
                default: return 90;
            }
#else
            return 0;
#endif
        }
    }
}
