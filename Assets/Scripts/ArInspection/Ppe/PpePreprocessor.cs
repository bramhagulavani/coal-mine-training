using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>
    /// Burst-accelerated RGBA32-to-NCHW letterbox preprocessor.
    /// Produces RGB [0..1] NCHW floats padded with 114/255, matching Python preprocessing byte-for-byte in layout.
    /// </summary>
    public sealed class PpePreprocessor : IDisposable
    {
        private const float PadGray = 114f / 255f;

        [BurstCompile]
        private struct LetterboxRotateNchwJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<byte> srcRgba;
            [WriteOnly, NativeDisableParallelForRestriction]
            public NativeArray<float> dstNchw;

            public int srcW;
            public int srcH;
            public int uprightW;
            public int uprightH;
            public int inputSize;
            public int planeSize;
            public int rotationDeg;
            public bool mirrorX;
            public int padXInt;
            public int padYInt;
            public int newW;
            public int newH;
            public float padVal;

            public void Execute(int idx)
            {
                int y = idx / inputSize;
                int x = idx - y * inputSize;

                int localX = x - padXInt;
                int localY = y - padYInt;

                if (localX < 0 || localX >= newW || localY < 0 || localY >= newH)
                {
                    dstNchw[idx] = padVal;
                    dstNchw[planeSize + idx] = padVal;
                    dstNchw[2 * planeSize + idx] = padVal;
                    return;
                }

                // Normalized upright coords (0..1) matching PIL.Image.resize(BILINEAR) center sampling
                float upX = ((localX + 0.5f) / newW) * uprightW - 0.5f;
                float upY = ((localY + 0.5f) / newH) * uprightH - 0.5f;

                float uNorm = (upX + 0.5f) / uprightW;
                float vNorm = (upY + 0.5f) / uprightH;
                if (mirrorX) uNorm = 1f - uNorm;

                float sxNorm, syNorm;
                switch (rotationDeg)
                {
                    case 90:
                        sxNorm = vNorm;
                        syNorm = 1f - uNorm;
                        break;
                    case 180:
                        sxNorm = 1f - uNorm;
                        syNorm = 1f - vNorm;
                        break;
                    case 270:
                        sxNorm = 1f - vNorm;
                        syNorm = uNorm;
                        break;
                    default:
                        sxNorm = uNorm;
                        syNorm = vNorm;
                        break;
                }

                float sx = sxNorm * srcW - 0.5f;
                float sy = syNorm * srcH - 0.5f;

                int x0 = (int)sx;
                if (x0 < 0) x0 = 0; else if (x0 >= srcW) x0 = srcW - 1;
                int y0 = (int)sy;
                if (y0 < 0) y0 = 0; else if (y0 >= srcH) y0 = srcH - 1;
                int x1 = x0 + 1 < srcW ? x0 + 1 : srcW - 1;
                int y1 = y0 + 1 < srcH ? y0 + 1 : srcH - 1;

                float fx = sx - x0;
                if (fx < 0f) fx = 0f; else if (fx > 1f) fx = 1f;
                float fy = sy - y0;
                if (fy < 0f) fy = 0f; else if (fy > 1f) fy = 1f;

                int p00 = (y0 * srcW + x0) * 4;
                int p10 = (y0 * srcW + x1) * 4;
                int p01 = (y1 * srcW + x0) * 4;
                int p11 = (y1 * srcW + x1) * 4;

                float w00 = (1f - fx) * (1f - fy);
                float w10 = fx * (1f - fy);
                float w01 = (1f - fx) * fy;
                float w11 = fx * fy;

                const float inv255 = 1f / 255f;
                float r = (srcRgba[p00 + 0] * w00 + srcRgba[p10 + 0] * w10 + srcRgba[p01 + 0] * w01 + srcRgba[p11 + 0] * w11) * inv255;
                float g = (srcRgba[p00 + 1] * w00 + srcRgba[p10 + 1] * w10 + srcRgba[p01 + 1] * w01 + srcRgba[p11 + 1] * w11) * inv255;
                float b = (srcRgba[p00 + 2] * w00 + srcRgba[p10 + 2] * w10 + srcRgba[p01 + 2] * w01 + srcRgba[p11 + 2] * w11) * inv255;

                dstNchw[idx] = r;
                dstNchw[planeSize + idx] = g;
                dstNchw[2 * planeSize + idx] = b;
            }
        }

        private NativeArray<float> nchwBuffer;
        private int cachedSrcW = -1;
        private int cachedSrcH = -1;
        private int cachedRot = -1;
        private int cachedInputSize = -1;
        private LetterboxParams cachedLb;

        public NativeArray<float> NchwBuffer => nchwBuffer;

        /// <summary>
        /// Rotates, mirrors, letterboxes, and normalizes top-down RGBA32 bytes into NCHW floats.
        /// Note: <paramref name="srcRgba"/> must use Allocator.TempJob or Allocator.Persistent (never Allocator.Temp)
        /// because LetterboxRotateNchwJob is scheduled via the Unity Job System.
        /// </summary>
        public LetterboxParams Preprocess(NativeArray<byte> srcRgba, int srcW, int srcH, int rotationDeg, bool mirrorX, int inputSize)
        {
            if (!srcRgba.IsCreated)
                throw new ArgumentException("srcRgba NativeArray is not created. Allocate with TempJob or Persistent (never Temp).", nameof(srcRgba));
            int expectedBytes = srcW * srcH * 4;
            if (srcW <= 0 || srcH <= 0 || srcRgba.Length < expectedBytes)
                throw new ArgumentException($"srcRgba length ({srcRgba.Length}) is smaller than required {srcW}x{srcH}x4 ({expectedBytes}).", nameof(srcRgba));

            int rot = PpeGeometry.NormalizeRotation(rotationDeg);
            if (srcW != cachedSrcW || srcH != cachedSrcH || rot != cachedRot || inputSize != cachedInputSize)
            {
                cachedSrcW = srcW;
                cachedSrcH = srcH;
                cachedRot = rot;
                cachedInputSize = inputSize;
                cachedLb = PpeGeometry.ComputeLetterbox(srcW, srcH, rot, inputSize);
            }

            int plane = inputSize * inputSize;
            int required = 3 * plane;
            if (!nchwBuffer.IsCreated || nchwBuffer.Length != required)
            {
                if (nchwBuffer.IsCreated) nchwBuffer.Dispose();
                nchwBuffer = new NativeArray<float>(required, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }

            int newW = Mathf.Max(1, Mathf.RoundToInt(cachedLb.uprightWidth * cachedLb.scale));
            int newH = Mathf.Max(1, Mathf.RoundToInt(cachedLb.uprightHeight * cachedLb.scale));
            int padXInt = Mathf.RoundToInt((inputSize - newW) * 0.5f);
            int padYInt = Mathf.RoundToInt((inputSize - newH) * 0.5f);

            LetterboxRotateNchwJob job = new LetterboxRotateNchwJob
            {
                srcRgba = srcRgba,
                dstNchw = nchwBuffer,
                srcW = srcW,
                srcH = srcH,
                uprightW = cachedLb.uprightWidth,
                uprightH = cachedLb.uprightHeight,
                inputSize = inputSize,
                planeSize = plane,
                rotationDeg = rot,
                mirrorX = mirrorX,
                padXInt = padXInt,
                padYInt = padYInt,
                newW = newW,
                newH = newH,
                padVal = PadGray
            };

            JobHandle handle = job.Schedule(plane, 128);
            handle.Complete();

            return cachedLb;
        }

        public void Dispose()
        {
            if (nchwBuffer.IsCreated) nchwBuffer.Dispose();
            cachedSrcW = -1;
        }
    }
}
