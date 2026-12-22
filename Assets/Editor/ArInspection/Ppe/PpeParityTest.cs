using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe.Editor
{
    [Serializable]
    internal class ParityDetectionEntry
    {
        public string className;
        public float confidence;
        public float x1;
        public float y1;
        public float x2;
        public float y2;
    }

    [Serializable]
    internal class ParityImageCase
    {
        public string imageFile;
        public int width;
        public int height;
        public int inputSize;
        public ParityDetectionEntry[] detections;
    }

    [Serializable]
    internal class ParityCasesFile
    {
        public int inputSize;
        public float confThreshold;
        public float iouThreshold;
        public int downscaleMaxSide;
        public string downscaleMethod;
        public ParityImageCase[] cases;
    }

    /// <summary>
    /// Runs the real C# preprocess + InferenceEngine(CPU) + decode/NMS pipeline on ParityData images
    /// and verifies parity against Python onnxruntime output (strict: IoU>=0.80 & |dConf|<=0.05;
    /// relaxed: IoU>=0.70 & |dConf|<=0.10; 0.50..0.55 treated as borderline).
    /// Passes when relaxed mismatches == 0 and strict mismatch rate < 5%.
    /// </summary>
    public static class PpeParityTest
    {
        public const string ParityDir = "Assets/Editor/ArInspection/Ppe/ParityData";
        private const float HighConfThreshold = 0.50f;
        private const float BorderlineUpper = 0.55f;
        private const float StrictMinIoU = 0.80f;
        private const float StrictMaxDConf = 0.05f;
        private const float RelaxedMinIoU = 0.70f;
        private const float RelaxedMaxDConf = 0.10f;

        [MenuItem("CoalMineVR/AR/PPE/Run Parity Test")]
        public static void RunMenu()
        {
            string parityJsonPath = Path.Combine(ParityDir, "parity_cases.json");
            if (!File.Exists(parityJsonPath))
            {
                string msg = "parity_cases.json missing in " + ParityDir + ". Place test images in ml/ppe_detector/test_images/, run 05_parity_cases.py and 06_install_to_unity.py first.";
                Debug.LogWarning("[PPE][Parity] " + msg);
                EditorUtility.DisplayDialog("PPE Parity Test", msg, "OK");
                return;
            }

            if (!File.Exists(PpeConfigValidator.ConfigPath) || !File.Exists(PpeConfigValidator.ModelInfoPath))
            {
                EditorUtility.DisplayDialog("PPE Parity Test", "Missing PpeConfig.json or ppe_model_info.json.", "OK");
                return;
            }

            PpeConfigLoadResult cfgRes = PpeConfigLoader.LoadConfigFromJson(File.ReadAllText(PpeConfigValidator.ConfigPath, Encoding.UTF8));
            PpeModelInfoLoadResult infoRes = PpeConfigLoader.LoadModelInfoFromJson(File.ReadAllText(PpeConfigValidator.ModelInfoPath, Encoding.UTF8));
            if (!cfgRes.Loaded || !infoRes.Loaded)
            {
                EditorUtility.DisplayDialog("PPE Parity Test", "Invalid config or model info.", "OK");
                return;
            }

            ParityCasesFile parityFile = JsonUtility.FromJson<ParityCasesFile>(File.ReadAllText(parityJsonPath, Encoding.UTF8));
            if (parityFile == null || parityFile.cases == null || parityFile.cases.Length == 0)
            {
                EditorUtility.DisplayDialog("PPE Parity Test", "No parity cases in parity_cases.json.", "OK");
                return;
            }

            using (PpePreprocessor prep = new PpePreprocessor())
            using (PpeInferenceRunner runner = new PpeInferenceRunner())
            {
                if (!runner.Initialize(cfgRes.Config.modelResourcePath, infoRes.Info.inputSize, infoRes.Info.classes.Length, false))
                {
                    Debug.LogError("[PPE][Parity] Failed initializing CPU inference runner: " + runner.LastError);
                    EditorUtility.DisplayDialog("PPE Parity Test", "Runner init failed: " + runner.LastError, "OK");
                    return;
                }

                float[] equalThresholds = new float[infoRes.Info.classes.Length];
                for (int i = 0; i < equalThresholds.Length; i++) equalThresholds[i] = parityFile.confThreshold > 0f ? parityFile.confThreshold : 0.35f;

                PpeDecoder decoder = new PpeDecoder();
                PpeDetection[] csBuf = new PpeDetection[50];
                int fatalErrors = 0;
                int totalAssertions = 0;
                int strictMatched = 0;
                int strictUnmatched = 0;
                int relaxedMatched = 0;
                int relaxedUnmatched = 0;
                int borderlineCount = 0;
                int matchedPairCount = 0;
                double sumIoU = 0.0;
                double sumAbsDConf = 0.0;
                float maxAbsDConf = 0f;

                void EvaluateOne(string direction, string otherLabel, string imageFile, string className, float conf, Rect srcNorm,
                    Func<int> getCount, Func<int, (string cls, float c, Rect box)> getCandidate)
                {
                    totalAssertions++;
                    bool anyFound = false;
                    float bestAnyIoU = -1f;
                    float bestAnyDc = float.MaxValue;
                    float bestAnyOtherConf = 0f;

                    bool strictFound = false;
                    float bestStrictIoU = -1f;
                    float bestStrictDc = float.MaxValue;

                    bool relaxedFound = false;
                    float bestRelaxedIoU = -1f;
                    float bestRelaxedDc = float.MaxValue;

                    int n = getCount();
                    for (int idx = 0; idx < n; idx++)
                    {
                        var cand = getCandidate(idx);
                        if (!string.Equals(cand.cls, className, StringComparison.OrdinalIgnoreCase)) continue;

                        float iou = PpeGeometry.ComputeIoU(srcNorm, cand.box);
                        float dc = Mathf.Abs(cand.c - conf);

                        if (!anyFound || iou > bestAnyIoU || (Mathf.Approximately(iou, bestAnyIoU) && dc < bestAnyDc))
                        {
                            anyFound = true;
                            bestAnyIoU = iou;
                            bestAnyDc = dc;
                            bestAnyOtherConf = cand.c;
                        }

                        if (iou >= StrictMinIoU && dc <= StrictMaxDConf)
                        {
                            if (!strictFound || iou > bestStrictIoU || (Mathf.Approximately(iou, bestStrictIoU) && dc < bestStrictDc))
                            {
                                strictFound = true;
                                bestStrictIoU = iou;
                                bestStrictDc = dc;
                            }
                        }

                        if (iou >= RelaxedMinIoU && dc <= RelaxedMaxDConf)
                        {
                            if (!relaxedFound || iou > bestRelaxedIoU || (Mathf.Approximately(iou, bestRelaxedIoU) && dc < bestRelaxedDc))
                            {
                                relaxedFound = true;
                                bestRelaxedIoU = iou;
                                bestRelaxedDc = dc;
                            }
                        }
                    }

                    bool isBorderline = conf <= BorderlineUpper;
                    if (strictFound)
                    {
                        strictMatched++;
                        relaxedMatched++;
                        matchedPairCount++;
                        sumIoU += bestStrictIoU;
                        sumAbsDConf += bestStrictDc;
                        if (bestStrictDc > maxAbsDConf) maxAbsDConf = bestStrictDc;
                        return;
                    }

                    string candMsg = anyFound
                        ? string.Format("best {0} candidate: conf={1:F3}, IoU={2:F3}, |dConf|={3:F3}", otherLabel, bestAnyOtherConf, bestAnyIoU, bestAnyDc)
                        : ("no same-class candidate in " + otherLabel);

                    if (relaxedFound)
                    {
                        relaxedMatched++;
                        matchedPairCount++;
                        sumIoU += bestRelaxedIoU;
                        sumAbsDConf += bestRelaxedDc;
                        if (bestRelaxedDc > maxAbsDConf) maxAbsDConf = bestRelaxedDc;

                        if (isBorderline)
                        {
                            borderlineCount++;
                            Debug.Log(string.Format("[PPE][Parity][Borderline] {0} {1}: {2} conf={3:F3} ({4})",
                                direction, imageFile, className, conf, candMsg));
                        }
                        else
                        {
                            strictUnmatched++;
                            Debug.LogWarning(string.Format("[PPE][Parity][StrictMismatch] {0} {1}: {2} conf={3:F3} ({4})",
                                direction, imageFile, className, conf, candMsg));
                        }
                    }
                    else
                    {
                        if (isBorderline)
                        {
                            borderlineCount++;
                            Debug.Log(string.Format("[PPE][Parity][Borderline] {0} {1}: {2} conf={3:F3} ({4})",
                                direction, imageFile, className, conf, candMsg));
                        }
                        else
                        {
                            strictUnmatched++;
                            relaxedUnmatched++;
                            Debug.LogError(string.Format("[PPE][Parity][RelaxedMismatch] {0} {1}: {2} conf={3:F3} ({4})",
                                direction, imageFile, className, conf, candMsg));
                        }
                    }
                }

                for (int cIdx = 0; cIdx < parityFile.cases.Length; cIdx++)
                {
                    ParityImageCase tc = parityFile.cases[cIdx];
                    string imgPath = Path.Combine(ParityDir, tc.imageFile);
                    if (!File.Exists(imgPath))
                    {
                        fatalErrors++;
                        Debug.LogError("[PPE][Parity] Missing image: " + imgPath);
                        continue;
                    }

                    Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        // markNonReadable=false keeps CPU access even when JPEG decodes to RGB24; GetPixels32() returns RGBA Color32 bottom-up.
                        if (!tex.LoadImage(File.ReadAllBytes(imgPath), false))
                        {
                            fatalErrors++;
                            Debug.LogError("[PPE][Parity] Failed to decode image: " + imgPath);
                            continue;
                        }
                        int w = tex.width;
                        int h = tex.height;
                        Color32[] pixels = tex.GetPixels32();
                        // TempJob is required because PpePreprocessor schedules LetterboxRotateNchwJob via IJobParallelFor.
                        NativeArray<byte> rgba = new NativeArray<byte>(w * h * 4, Allocator.TempJob);
                        try
                        {
                            // Flip Y so row 0 is the top of the image, matching PIL / 05_parity_cases.py top-down coordinates.
                            for (int y = 0; y < h; y++)
                            {
                                int srcRow = (h - 1 - y) * w;
                                int dstRow = y * w * 4;
                                for (int x = 0; x < w; x++)
                                {
                                    Color32 p = pixels[srcRow + x];
                                    rgba[dstRow + x * 4 + 0] = p.r;
                                    rgba[dstRow + x * 4 + 1] = p.g;
                                    rgba[dstRow + x * 4 + 2] = p.b;
                                    rgba[dstRow + x * 4 + 3] = p.a;
                                }
                            }

                            LetterboxParams lb = prep.Preprocess(rgba, w, h, 0, false, infoRes.Info.inputSize);
                            float[] rawOut;
                            int d1, d2;
                            if (!runner.TryRunSynchronousEditor(prep.NchwBuffer, out rawOut, out d1, out d2))
                            {
                                fatalErrors++;
                                Debug.LogError("[PPE][Parity] Inference failed on " + tc.imageFile);
                                continue;
                            }

                            int csCount = decoder.Decode(rawOut, d1, d2, infoRes.Info.classes, equalThresholds,
                                parityFile.confThreshold, parityFile.iouThreshold > 0f ? parityFile.iouThreshold : 0.45f, lb, csBuf);

                            // Compare Python -> C# for all conf >= 0.50
                            if (tc.detections != null)
                            {
                                for (int py = 0; py < tc.detections.Length; py++)
                                {
                                    ParityDetectionEntry pe = tc.detections[py];
                                    if (pe.confidence < HighConfThreshold) continue;
                                    Rect pyNorm = Rect.MinMaxRect(pe.x1 / tc.width, pe.y1 / tc.height, pe.x2 / tc.width, pe.y2 / tc.height);
                                    EvaluateOne("Py->C#", "C#", tc.imageFile, pe.className, pe.confidence, pyNorm,
                                        () => csCount,
                                        i => (csBuf[i].className, csBuf[i].confidence, csBuf[i].normBox));
                                }
                            }

                            // Reverse compare C# -> Python for all conf >= 0.50
                            for (int cs = 0; cs < csCount; cs++)
                            {
                                if (csBuf[cs].confidence < HighConfThreshold) continue;
                                EvaluateOne("C#->Py", "Py", tc.imageFile, csBuf[cs].className, csBuf[cs].confidence, csBuf[cs].normBox,
                                    () => tc.detections != null ? tc.detections.Length : 0,
                                    i =>
                                    {
                                        ParityDetectionEntry pe = tc.detections[i];
                                        Rect r = Rect.MinMaxRect(pe.x1 / tc.width, pe.y1 / tc.height, pe.x2 / tc.width, pe.y2 / tc.height);
                                        return (pe.className, pe.confidence, r);
                                    });
                            }
                        }
                        finally
                        {
                            if (rgba.IsCreated) rgba.Dispose();
                        }
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                }

                int strictDenom = strictMatched + strictUnmatched;
                float strictMismatchRate = strictDenom > 0 ? (float)strictUnmatched / strictDenom : 0f;
                float meanIoU = matchedPairCount > 0 ? (float)(sumIoU / matchedPairCount) : 0f;
                float meanAbsDConf = matchedPairCount > 0 ? (float)(sumAbsDConf / matchedPairCount) : 0f;
                bool passed = (fatalErrors == 0) && (relaxedUnmatched == 0) && (strictMismatchRate < 0.05f);

                string summary = string.Format(
                    "[PPE][Parity] {0} | Images={1} Assertions={2} Borderline(0.50-0.55)={3}\n" +
                    "Strict (IoU>={4:F2}, |dConf|<={5:F2}): matched={6}, unmatched={7} ({8:P1})\n" +
                    "Relaxed (IoU>={9:F2}, |dConf|<={10:F2}): matched={11}, unmatched={12}\n" +
                    "Matched Stats (n={13}): meanIoU={14:F4}, mean|dConf|={15:F4}, max|dConf|={16:F4}",
                    passed ? "PASS" : "FAIL",
                    parityFile.cases.Length,
                    totalAssertions,
                    borderlineCount,
                    StrictMinIoU, StrictMaxDConf, strictMatched, strictUnmatched, strictMismatchRate,
                    RelaxedMinIoU, RelaxedMaxDConf, relaxedMatched, relaxedUnmatched,
                    matchedPairCount, meanIoU, meanAbsDConf, maxAbsDConf);

                if (passed) Debug.Log(summary);
                else Debug.LogError(summary);
                EditorUtility.DisplayDialog("PPE Parity Test (" + (passed ? "PASS" : "FAIL") + ")", summary, "OK");
            }
        }
    }
}
