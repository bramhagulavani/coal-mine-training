using System;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    public struct PpeDetection
    {
        public int classId;
        public string className;
        public float confidence;
        public Rect normBox; // Normalized upright coords [0..1], top-left origin
    }

    /// <summary>
    /// Decodes YOLO11 [1, 4+nc, N] or [1, N, 4+nc] outputs with preallocated candidate buffers
    /// and class-aware NMS (zero per-frame heap allocations after warmup).
    /// </summary>
    public sealed class PpeDecoder
    {
        private const int MaxCandidateCapacity = 1024;
        private readonly PpeDetection[] candidates = new PpeDetection[MaxCandidateCapacity];
        private readonly bool[] suppressed = new bool[MaxCandidateCapacity];

        /// <summary>
        /// Decodes model output into <paramref name="resultsBuffer"/>. Returns number of final detections,
        /// or -1 if tensor channel count mismatches <paramref name="classNames"/>.
        /// </summary>
        public int Decode(
            float[] output,
            int dim1,
            int dim2,
            string[] classNames,
            float[] classThresholds,
            float fallbackMinConf,
            float nmsIouThreshold,
            LetterboxParams lb,
            PpeDetection[] resultsBuffer)
        {
            if (output == null || classNames == null || resultsBuffer == null || resultsBuffer.Length == 0)
                return 0;

            int nc = classNames.Length;
            int expectedCh = 4 + nc;
            bool channelsFirst;
            int numAnchors;

            if (dim1 == expectedCh)
            {
                channelsFirst = true;
                numAnchors = dim2;
            }
            else if (dim2 == expectedCh)
            {
                channelsFirst = false;
                numAnchors = dim1;
            }
            else
            {
                return -1;
            }

            if (numAnchors <= 0 || output.Length < expectedCh * numAnchors)
                return -1;

            int candCount = 0;

            for (int a = 0; a < numAnchors; a++)
            {
                int bestCid = -1;
                float bestScore = -1f;

                if (channelsFirst)
                {
                    for (int c = 0; c < nc; c++)
                    {
                        float s = output[(4 + c) * numAnchors + a];
                        if (s > bestScore)
                        {
                            bestScore = s;
                            bestCid = c;
                        }
                    }
                }
                else
                {
                    int rowOffset = a * expectedCh;
                    for (int c = 0; c < nc; c++)
                    {
                        float s = output[rowOffset + 4 + c];
                        if (s > bestScore)
                        {
                            bestScore = s;
                            bestCid = c;
                        }
                    }
                }

                if (bestCid < 0) continue;

                float threshold = (classThresholds != null && bestCid < classThresholds.Length)
                    ? classThresholds[bestCid]
                    : fallbackMinConf;
                if (bestScore < threshold) continue;

                float cx, cy, w, h;
                if (channelsFirst)
                {
                    cx = output[0 * numAnchors + a];
                    cy = output[1 * numAnchors + a];
                    w = output[2 * numAnchors + a];
                    h = output[3 * numAnchors + a];
                }
                else
                {
                    int rowOffset = a * expectedCh;
                    cx = output[rowOffset + 0];
                    cy = output[rowOffset + 1];
                    w = output[rowOffset + 2];
                    h = output[rowOffset + 3];
                }

                Rect normBox = PpeGeometry.ModelInputBoxToUprightNorm(cx, cy, w, h, lb);
                if (normBox.width <= 0.001f || normBox.height <= 0.001f) continue;

                if (candCount < MaxCandidateCapacity)
                {
                    candidates[candCount] = new PpeDetection
                    {
                        classId = bestCid,
                        className = classNames[bestCid],
                        confidence = bestScore,
                        normBox = normBox
                    };
                    suppressed[candCount] = false;
                    candCount++;
                }
            }

            if (candCount == 0) return 0;

            // Sort candidates descending by confidence (in-place insertion/selection avoids LINQ/List allocs)
            for (int i = 1; i < candCount; i++)
            {
                PpeDetection key = candidates[i];
                int j = i - 1;
                while (j >= 0 && candidates[j].confidence < key.confidence)
                {
                    candidates[j + 1] = candidates[j];
                    j--;
                }
                candidates[j + 1] = key;
            }

            // Class-aware NMS
            int outCount = 0;
            int maxOut = resultsBuffer.Length;
            for (int i = 0; i < candCount && outCount < maxOut; i++)
            {
                if (suppressed[i]) continue;

                PpeDetection kept = candidates[i];
                resultsBuffer[outCount++] = kept;

                for (int j = i + 1; j < candCount; j++)
                {
                    if (suppressed[j] || candidates[j].classId != kept.classId)
                        continue;

                    if (PpeGeometry.ComputeIoU(kept.normBox, candidates[j].normBox) > nmsIouThreshold)
                        suppressed[j] = true;
                }
            }

            return outCount;
        }
    }
}
