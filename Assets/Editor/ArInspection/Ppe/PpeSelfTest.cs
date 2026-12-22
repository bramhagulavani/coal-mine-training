using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe.Editor
{
    /// <summary>
    /// Pure-logic unit test runner executed from CoalMineVR/AR/PPE/Run Logic Self-Test.
    /// </summary>
    public static class PpeSelfTest
    {
        private const float Tol = 1e-4f;

        [MenuItem("CoalMineVR/AR/PPE/Run Logic Self-Test")]
        public static void RunMenu()
        {
            List<string> failures = new List<string>();
            int passed = 0;
            int total = 0;

            void RunCase(string name, Func<bool> fn)
            {
                total++;
                bool ok = false;
                try { ok = fn(); }
                catch (Exception ex) { Debug.LogError("[PPE][SelfTest] " + name + " threw: " + ex); }

                if (ok)
                {
                    passed++;
                    Debug.Log("[PPE][SelfTest] PASS: " + name);
                }
                else
                {
                    failures.Add(name);
                    Debug.LogError("[PPE][SelfTest] FAIL: " + name);
                }
            }

            RunCase("RotationAndMirrorRoundTrips_0_90_180_270", TestRotationRoundTrips);
            RunCase("LetterboxAndScreenCoverRoundTrips", TestLetterboxAndScreenCover);
            RunCase("DecoderBothLayoutsAndNms", TestDecoderBothLayoutsAndNms);
            RunCase("ComplianceAssociationAndAnchorBands", TestAssociationAndAnchorBands);
            RunCase("ComplianceNegativeClassSuppression", TestNegativeClassSuppression);
            RunCase("ComplianceSlidingWindowHysteresis", TestSlidingWindowHysteresis);
            RunCase("ComplianceHoldResetAndCleared", TestHoldAndCleared);
            RunCase("ComplianceTimeoutAndMultiPersonSubject", TestTimeoutAndMultiPerson);
            RunCase("ComplianceNoPersonResetAfter2Sec", TestNoPersonReset);

            string summary = "[PPE][SelfTest] " + passed + "/" + total + " passed." +
                             (failures.Count > 0 ? " Failed: " + string.Join(", ", failures) : "");
            Debug.Log(summary);
            EditorUtility.DisplayDialog("PPE Logic Self-Test", summary, "OK");
        }

        private static bool TestRotationRoundTrips()
        {
            int[] rots = { 0, 90, 180, 270 };
            bool[] mirrors = { false, true };
            Vector2[] pts = { new Vector2(0.17f, 0.29f), new Vector2(0.83f, 0.12f), new Vector2(0.51f, 0.77f) };

            foreach (int r in rots)
            {
                foreach (bool m in mirrors)
                {
                    foreach (Vector2 p in pts)
                    {
                        Vector2 up = PpeGeometry.SourceNormToUprightNorm(p, r, m);
                        Vector2 back = PpeGeometry.UprightNormToSourceNorm(up, r, m);
                        if (Vector2.Distance(p, back) > Tol) return false;
                    }
                }
            }
            return true;
        }

        private static bool TestLetterboxAndScreenCover()
        {
            LetterboxParams lb = PpeGeometry.ComputeLetterbox(1280, 720, 90, 640); // upright 720x1280
            Vector2 upPx = new Vector2(360f, 640f);
            Vector2 modelPx = PpeGeometry.UprightPixelToModelInput(upPx, lb);
            Vector2 backPx = PpeGeometry.ModelInputToUprightPixel(modelPx, lb);
            if (Vector2.Distance(upPx, backPx) > 0.01f) return false;

            Vector2[] viewports = { new Vector2(1080f, 1920f), new Vector2(1920f, 1080f) };
            foreach (Vector2 vp in viewports)
            {
                Vector2 normPt = new Vector2(0.42f, 0.68f);
                Vector2 scr = PpeGeometry.UprightNormPointToScreenCover(normPt, 720, 1280, vp.x, vp.y);
                Vector2 back = PpeGeometry.ScreenCoverPointToUprightNorm(scr, 720, 1280, vp.x, vp.y);
                if (Vector2.Distance(normPt, back) > Tol) return false;
            }
            return true;
        }

        private static bool TestDecoderBothLayoutsAndNms()
        {
            string[] classes = { "person", "helmet" };
            float[] thresholds = { 0.4f, 0.35f };
            LetterboxParams lb = PpeGeometry.ComputeLetterbox(640, 640, 0, 640);
            PpeDecoder decoder = new PpeDecoder();
            PpeDetection[] resA = new PpeDetection[10];
            PpeDetection[] resB = new PpeDetection[10];

            // 3 anchors, 6 channels (4+2): two overlapping helmets + 1 person
            int nc = 2; int anchors = 3; int ch = 4 + nc;
            float[] cf = new float[ch * anchors]; // [1, 6, 3]
            float[] cl = new float[anchors * ch]; // [1, 3, 6]

            void SetAnchor(int a, float cx, float cy, float w, float h, float s0, float s1)
            {
                cf[0 * anchors + a] = cx; cf[1 * anchors + a] = cy; cf[2 * anchors + a] = w; cf[3 * anchors + a] = h;
                cf[4 * anchors + a] = s0; cf[5 * anchors + a] = s1;
                int o = a * ch;
                cl[o + 0] = cx; cl[o + 1] = cy; cl[o + 2] = w; cl[o + 3] = h; cl[o + 4] = s0; cl[o + 5] = s1;
            }

            SetAnchor(0, 320, 120, 80, 80, 0.05f, 0.90f); // helmet high
            SetAnchor(1, 324, 122, 80, 80, 0.05f, 0.70f); // overlapping helmet suppressed by NMS
            SetAnchor(2, 320, 320, 200, 480, 0.88f, 0.02f); // person

            int cA = decoder.Decode(cf, ch, anchors, classes, thresholds, 0.35f, 0.45f, lb, resA);
            int cB = decoder.Decode(cl, anchors, ch, classes, thresholds, 0.35f, 0.45f, lb, resB);
            if (cA != 2 || cB != 2) return false;
            if (resA[0].classId != resB[0].classId || Mathf.Abs(resA[0].confidence - resB[0].confidence) > 1e-5f) return false;

            // Channel mismatch -> -1
            if (decoder.Decode(cf, 99, anchors, classes, thresholds, 0.35f, 0.45f, lb, resA) != -1) return false;
            return true;
        }

        private static PpeConfigLoadResult BuildTestConfig()
        {
            PpeConfigData cfg = new PpeConfigData
            {
                minConf = 0.35f,
                nmsIou = 0.45f,
                maxDetections = 50,
                personMinConf = 0.40f,
                personExpandFraction = 0.10f,
                windowSize = 10,
                confirmCount = 7,
                dropCount = 3,
                holdSeconds = 1.5f,
                timeoutSeconds = 60f,
                maxInferenceFps = 10,
                ppeTypes = new[]
                {
                    new PpeTypeConfig { id = "helmet", title = "Helmet", positiveClasses = new[] { "helmet" }, negativeClasses = new[] { "no_helmet" }, anchorMin = 0f, anchorMax = 0.30f, minConf = 0.35f },
                    new PpeTypeConfig { id = "vest", title = "Vest", positiveClasses = new[] { "vest" }, negativeClasses = new[] { "no_vest" }, anchorMin = 0.15f, anchorMax = 0.70f, minConf = 0.35f },
                    new PpeTypeConfig { id = "boots", title = "Boots", positiveClasses = new[] { "boots" }, negativeClasses = Array.Empty<string>(), anchorMin = 0.75f, anchorMax = 1.0f, minConf = 0.35f }
                },
                profiles = new[]
                {
                    new PpeProfileConfig { id = "test_prof", title = "Test", required = new[] { "helmet", "vest" }, advisory = new[] { "boots" } }
                }
            };
            return PpeConfigLoader.LoadConfigFromJson(JsonUtility.ToJson(cfg));
        }

        private static bool TestAssociationAndAnchorBands()
        {
            PpeConfigLoadResult cfg = BuildTestConfig();
            PpeComplianceEvaluator ev = new PpeComplianceEvaluator(cfg, cfg.ProfilesById["test_prof"], 0.0);
            Rect person = Rect.MinMaxRect(0.3f, 0.1f, 0.7f, 0.9f);

            // Helmet placed down by feet (vFrac ~0.90 > 0.30) must NOT match helmet; vest outside person xMin must NOT match
            PpeDetection[] badDets =
            {
                new PpeDetection { className = "person", confidence = 0.9f, normBox = person },
                new PpeDetection { className = "helmet", confidence = 0.9f, normBox = Rect.MinMaxRect(0.45f, 0.78f, 0.55f, 0.88f) },
                new PpeDetection { className = "vest", confidence = 0.9f, normBox = Rect.MinMaxRect(0.02f, 0.30f, 0.12f, 0.50f) }
            };
            PpeEvaluationSnapshot snap = ev.Evaluate(badDets, badDets.Length, 0.1);
            return snap.items[0].windowPresentCount == 0 && snap.items[1].windowPresentCount == 0;
        }

        private static bool TestNegativeClassSuppression()
        {
            PpeConfigLoadResult cfg = BuildTestConfig();
            PpeComplianceEvaluator ev = new PpeComplianceEvaluator(cfg, cfg.ProfilesById["test_prof"], 0.0);
            Rect person = Rect.MinMaxRect(0.3f, 0.1f, 0.7f, 0.9f);

            PpeDetection[] dets =
            {
                new PpeDetection { className = "person", confidence = 0.9f, normBox = person },
                new PpeDetection { className = "helmet", confidence = 0.65f, normBox = Rect.MinMaxRect(0.44f, 0.12f, 0.56f, 0.22f) },
                new PpeDetection { className = "no_helmet", confidence = 0.82f, normBox = Rect.MinMaxRect(0.44f, 0.12f, 0.56f, 0.22f) }
            };
            PpeEvaluationSnapshot snap = ev.Evaluate(dets, dets.Length, 0.1);
            return snap.items[0].windowPresentCount == 0;
        }

        private static bool TestSlidingWindowHysteresis()
        {
            PpeConfigLoadResult cfg = BuildTestConfig();
            PpeComplianceEvaluator ev = new PpeComplianceEvaluator(cfg, cfg.ProfilesById["test_prof"], 0.0);
            Rect person = Rect.MinMaxRect(0.3f, 0.1f, 0.7f, 0.9f);
            PpeDetection p = new PpeDetection { className = "person", confidence = 0.9f, normBox = person };
            PpeDetection h = new PpeDetection { className = "helmet", confidence = 0.9f, normBox = Rect.MinMaxRect(0.45f, 0.12f, 0.55f, 0.20f) };

            PpeDetection[] both = { p, h };
            PpeDetection[] onlyPerson = { p };

            // 7 frames present -> becomes Confirmed
            PpeEvaluationSnapshot s = null;
            for (int i = 0; i < 7; i++) s = ev.Evaluate(both, 2, i * 0.1);
            if (s.items[0].status != PpeItemStatus.Confirmed) return false;

            // 6 absent frames leave 4/10 present (> dropCount=3), so it must stay Confirmed
            for (int i = 7; i < 13; i++) s = ev.Evaluate(onlyPerson, 1, i * 0.1);
            if (s.items[0].status != PpeItemStatus.Confirmed) return false;
            // 7th absent frame drops to 3/10 present (<= dropCount=3) -> unconfirmed
            s = ev.Evaluate(onlyPerson, 1, 1.3);
            return s.items[0].status != PpeItemStatus.Confirmed;
        }

        private static bool TestHoldAndCleared()
        {
            PpeConfigLoadResult cfg = BuildTestConfig();
            PpeComplianceEvaluator ev = new PpeComplianceEvaluator(cfg, cfg.ProfilesById["test_prof"], 0.0);
            Rect person = Rect.MinMaxRect(0.3f, 0.1f, 0.7f, 0.9f);
            PpeDetection[] all =
            {
                new PpeDetection { className = "person", confidence = 0.9f, normBox = person },
                new PpeDetection { className = "helmet", confidence = 0.9f, normBox = Rect.MinMaxRect(0.45f, 0.12f, 0.55f, 0.20f) },
                new PpeDetection { className = "vest", confidence = 0.9f, normBox = Rect.MinMaxRect(0.40f, 0.30f, 0.60f, 0.55f) }
            };

            PpeEvaluationSnapshot s = null;
            for (int i = 0; i < 7; i++) s = ev.Evaluate(all, 3, i * 0.1);
            if (s.state != PpeCheckState.Scanning) return false;

            s = ev.Evaluate(all, 3, 0.6 + 1.6); // holdSeconds 1.5 elapsed cleanly
            return s.state == PpeCheckState.Cleared;
        }

        private static bool TestTimeoutAndMultiPerson()
        {
            PpeConfigLoadResult cfg = BuildTestConfig();
            PpeComplianceEvaluator ev = new PpeComplianceEvaluator(cfg, cfg.ProfilesById["test_prof"], 0.0);
            PpeDetection[] two =
            {
                new PpeDetection { className = "person", confidence = 0.85f, normBox = Rect.MinMaxRect(0.05f, 0.2f, 0.20f, 0.6f) }, // small
                new PpeDetection { className = "person", confidence = 0.92f, normBox = Rect.MinMaxRect(0.30f, 0.1f, 0.80f, 0.9f) }  // largest
            };
            PpeEvaluationSnapshot s = ev.Evaluate(two, 2, 1.0);
            if (!s.multiplePeople || Mathf.Abs(s.subjectBoxNorm.width - 0.5f) > 0.01f) return false;

            s = ev.Evaluate(two, 2, 61.0);
            return s.state == PpeCheckState.NotCleared && s.missingTitles.Count == 2;
        }

        private static bool TestNoPersonReset()
        {
            PpeConfigLoadResult cfg = BuildTestConfig();
            PpeComplianceEvaluator ev = new PpeComplianceEvaluator(cfg, cfg.ProfilesById["test_prof"], 0.0);
            PpeDetection[] dets =
            {
                new PpeDetection { className = "person", confidence = 0.9f, normBox = Rect.MinMaxRect(0.3f, 0.1f, 0.7f, 0.9f) },
                new PpeDetection { className = "helmet", confidence = 0.9f, normBox = Rect.MinMaxRect(0.45f, 0.12f, 0.55f, 0.20f) }
            };
            for (int i = 0; i < 7; i++) ev.Evaluate(dets, 2, i * 0.1);
            // No person for 2.5 seconds -> reset window + show hint
            PpeEvaluationSnapshot s = ev.Evaluate(Array.Empty<PpeDetection>(), 0, 0.6 + 2.5);
            return s.showPointAtWorkerHint && s.items[0].windowSampleCount == 0 && s.items[0].status == PpeItemStatus.Waiting;
        }
    }
}
