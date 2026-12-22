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
        public ParityImageCase[] cases;
    }

    /// <summary>
    /// Runs the real C# preprocess + InferenceEngine(CPU) + decode/NMS pipeline on ParityData images
    /// and verifies parity (conf >= 0.5, IoU >= 0.80, |dConf| <= 0.05) against Python onnxruntime output.
    /// </summary>
    public static class PpeParityTest
    {
        public const string ParityDir = "Assets/Editor/ArInspection/Ppe/ParityData";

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
                int totalHighConfChecks = 0;
                int mismatches = 0;

                for (int cIdx = 0; cIdx < parityFile.cases.Length; cIdx++)
                {
                    ParityImageCase tc = parityFile.cases[cIdx];
                    string imgPath = Path.Combine(ParityDir, tc.imageFile);
                    if (!File.Exists(imgPath))
                    {
                        mismatches++;
                        Debug.LogError("[PPE][Parity] Missing image: " + imgPath);
                        continue;
                    }

                    Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        // markNonReadable=false keeps CPU access even when JPEG decodes to RGB24; GetPixels32() returns RGBA Color32 bottom-up.
                        if (!tex.LoadImage(File.ReadAllBytes(imgPath), false))
                        {
                            mismatches++;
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
                                mismatches++;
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
                                    if (pe.confidence < 0.50f) continue;
                                    totalHighConfChecks++;

                                    Rect pyNorm = Rect.MinMaxRect(pe.x1 / tc.width, pe.y1 / tc.height, pe.x2 / tc.width, pe.y2 / tc.height);
                                    bool matched = false;
                                    for (int cs = 0; cs < csCount; cs++)
                                    {
                                        if (!string.Equals(csBuf[cs].className, pe.className, StringComparison.OrdinalIgnoreCase)) continue;
                                        float iou = PpeGeometry.ComputeIoU(pyNorm, csBuf[cs].normBox);
                                        float dc = Mathf.Abs(csBuf[cs].confidence - pe.confidence);
                                        if (iou >= 0.80f && dc <= 0.05f)
                                        {
                                            matched = true;
                                            break;
                                        }
                                    }
                                    if (!matched)
                                    {
                                        mismatches++;
                                        Debug.LogError("[PPE][Parity] Python detection unmatched in C#: " + tc.imageFile + " " + pe.className + " conf=" + pe.confidence);
                                    }
                                }
                            }

                            // Reverse compare C# -> Python for all conf >= 0.50
                            for (int cs = 0; cs < csCount; cs++)
                            {
                                if (csBuf[cs].confidence < 0.50f) continue;
                                totalHighConfChecks++;
                                bool matched = false;
                                if (tc.detections != null)
                                {
                                    for (int py = 0; py < tc.detections.Length; py++)
                                    {
                                        ParityDetectionEntry pe = tc.detections[py];
                                        if (!string.Equals(csBuf[cs].className, pe.className, StringComparison.OrdinalIgnoreCase)) continue;
                                        Rect pyNorm = Rect.MinMaxRect(pe.x1 / tc.width, pe.y1 / tc.height, pe.x2 / tc.width, pe.y2 / tc.height);
                                        if (PpeGeometry.ComputeIoU(pyNorm, csBuf[cs].normBox) >= 0.80f &&
                                            Mathf.Abs(csBuf[cs].confidence - pe.confidence) <= 0.05f)
                                        {
                                            matched = true;
                                            break;
                                        }
                                    }
                                }
                                if (!matched)
                                {
                                    mismatches++;
                                    Debug.LogError("[PPE][Parity] C# detection unmatched in Python: " + tc.imageFile + " " + csBuf[cs].className + " conf=" + csBuf[cs].confidence);
                                }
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

                string msg = "[PPE][Parity] Checked " + parityFile.cases.Length + " image(s), " + totalHighConfChecks +
                             " high-conf assertions, mismatches=" + mismatches;
                Debug.Log(msg);
                EditorUtility.DisplayDialog("PPE Parity Test", msg, "OK");
            }
        }
    }
}
