using System;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    public struct LetterboxParams
    {
        public int srcWidth;
        public int srcHeight;
        public int uprightWidth;
        public int uprightHeight;
        public int inputSize;
        public float scale;
        public float padX;
        public float padY;
    }

    /// <summary>
    /// Pure static coordinate transforms: letterbox, 0/90/180/270 rotation + horizontal mirror,
    /// AR background "cover" screen mapping, and IoU. All upright coordinates use top-left (0,0) origin.
    /// </summary>
    public static class PpeGeometry
    {
        public static int NormalizeRotation(int degrees)
        {
            int r = ((degrees % 360) + 360) % 360;
            if (r >= 45 && r < 135) return 90;
            if (r >= 135 && r < 225) return 180;
            if (r >= 225 && r < 315) return 270;
            return 0;
        }

        public static void GetUprightDimensions(int srcW, int srcH, int rotationDeg, out int upW, out int upH)
        {
            int rot = NormalizeRotation(rotationDeg);
            if (rot == 90 || rot == 270)
            {
                upW = srcH;
                upH = srcW;
            }
            else
            {
                upW = srcW;
                upH = srcH;
            }
        }

        public static LetterboxParams ComputeLetterbox(int srcW, int srcH, int rotationDeg, int inputSize)
        {
            int upW, upH;
            GetUprightDimensions(srcW, srcH, rotationDeg, out upW, out upH);

            float safeW = Mathf.Max(1, upW);
            float safeH = Mathf.Max(1, upH);
            float scale = Mathf.Min(inputSize / safeW, inputSize / safeH);
            float newW = upW * scale;
            float newH = upH * scale;

            return new LetterboxParams
            {
                srcWidth = srcW,
                srcHeight = srcH,
                uprightWidth = upW,
                uprightHeight = upH,
                inputSize = inputSize,
                scale = scale,
                padX = (inputSize - newW) * 0.5f,
                padY = (inputSize - newH) * 0.5f
            };
        }

        /// <summary>
        /// Maps normalized source coordinates (top-left origin 0..1) through clockwise rotation then optional mirrorX
        /// into normalized upright coordinates.
        /// </summary>
        public static Vector2 SourceNormToUprightNorm(Vector2 srcNorm, int rotationDeg, bool mirrorX)
        {
            int rot = NormalizeRotation(rotationDeg);
            float x, y;
            switch (rot)
            {
                case 90:
                    x = 1f - srcNorm.y;
                    y = srcNorm.x;
                    break;
                case 180:
                    x = 1f - srcNorm.x;
                    y = 1f - srcNorm.y;
                    break;
                case 270:
                    x = srcNorm.y;
                    y = 1f - srcNorm.x;
                    break;
                default:
                    x = srcNorm.x;
                    y = srcNorm.y;
                    break;
            }

            if (mirrorX)
                x = 1f - x;

            return new Vector2(x, y);
        }

        /// <summary>
        /// Exact inverse of SourceNormToUprightNorm for any rotation in {0, 90, 180, 270} and mirror flag.
        /// </summary>
        public static Vector2 UprightNormToSourceNorm(Vector2 upNorm, int rotationDeg, bool mirrorX)
        {
            float ux = mirrorX ? (1f - upNorm.x) : upNorm.x;
            float uy = upNorm.y;
            int rot = NormalizeRotation(rotationDeg);

            switch (rot)
            {
                case 90:
                    return new Vector2(uy, 1f - ux);
                case 180:
                    return new Vector2(1f - ux, 1f - uy);
                case 270:
                    return new Vector2(1f - uy, ux);
                default:
                    return new Vector2(ux, uy);
            }
        }

        public static Vector2 UprightPixelToModelInput(Vector2 upPx, LetterboxParams lb)
        {
            return new Vector2(upPx.x * lb.scale + lb.padX, upPx.y * lb.scale + lb.padY);
        }

        public static Vector2 ModelInputToUprightPixel(Vector2 modelPx, LetterboxParams lb)
        {
            float invScale = lb.scale > 1e-6f ? (1f / lb.scale) : 1f;
            return new Vector2((modelPx.x - lb.padX) * invScale, (modelPx.y - lb.padY) * invScale);
        }

        /// <summary>
        /// Converts YOLO cx,cy,w,h in model input pixels into normalized upright coordinates [0..1] (top-left origin).
        /// </summary>
        public static Rect ModelInputBoxToUprightNorm(float cx, float cy, float w, float h, LetterboxParams lb)
        {
            float invScale = lb.scale > 1e-6f ? (1f / lb.scale) : 1f;
            float invW = lb.uprightWidth > 0 ? (1f / lb.uprightWidth) : 1f;
            float invH = lb.uprightHeight > 0 ? (1f / lb.uprightHeight) : 1f;

            float x1Px = (cx - 0.5f * w - lb.padX) * invScale;
            float y1Px = (cy - 0.5f * h - lb.padY) * invScale;
            float x2Px = (cx + 0.5f * w - lb.padX) * invScale;
            float y2Px = (cy + 0.5f * h - lb.padY) * invScale;

            float x1 = Mathf.Clamp01(x1Px * invW);
            float y1 = Mathf.Clamp01(y1Px * invH);
            float x2 = Mathf.Clamp01(x2Px * invW);
            float y2 = Mathf.Clamp01(y2Px * invH);

            if (x2 < x1) x2 = x1;
            if (y2 < y1) y2 = y1;
            return Rect.MinMaxRect(x1, y1, x2, y2);
        }

        /// <summary>
        /// Maps normalized upright image point (0..1, top-left origin) to screen pixels (top-left origin)
        /// assuming the AR background uses center-crop ("cover") scaling to fill the viewport.
        /// </summary>
        public static Vector2 UprightNormPointToScreenCover(Vector2 upNorm, int uprightW, int uprightH, float screenW, float screenH)
        {
            if (uprightW <= 0 || uprightH <= 0 || screenW <= 0f || screenH <= 0f)
                return Vector2.zero;

            float coverScale = Mathf.Max(screenW / uprightW, screenH / uprightH);
            float drawnW = uprightW * coverScale;
            float drawnH = uprightH * coverScale;
            float cropX = (drawnW - screenW) * 0.5f;
            float cropY = (drawnH - screenH) * 0.5f;

            return new Vector2(upNorm.x * drawnW - cropX, upNorm.y * drawnH - cropY);
        }

        /// <summary>
        /// Exact inverse of UprightNormPointToScreenCover.
        /// </summary>
        public static Vector2 ScreenCoverPointToUprightNorm(Vector2 screenPt, int uprightW, int uprightH, float screenW, float screenH)
        {
            if (uprightW <= 0 || uprightH <= 0 || screenW <= 0f || screenH <= 0f)
                return Vector2.zero;

            float coverScale = Mathf.Max(screenW / uprightW, screenH / uprightH);
            float drawnW = uprightW * coverScale;
            float drawnH = uprightH * coverScale;
            float cropX = (drawnW - screenW) * 0.5f;
            float cropY = (drawnH - screenH) * 0.5f;

            return new Vector2((screenPt.x + cropX) / drawnW, (screenPt.y + cropY) / drawnH);
        }

        public static Rect UprightNormRectToScreenCover(Rect upNormRect, int uprightW, int uprightH, float screenW, float screenH)
        {
            Vector2 tl = UprightNormPointToScreenCover(new Vector2(upNormRect.xMin, upNormRect.yMin), uprightW, uprightH, screenW, screenH);
            Vector2 br = UprightNormPointToScreenCover(new Vector2(upNormRect.xMax, upNormRect.yMax), uprightW, uprightH, screenW, screenH);
            return Rect.MinMaxRect(tl.x, tl.y, br.x, br.y);
        }

        public static float ComputeIoU(Rect a, Rect b)
        {
            float ix1 = Mathf.Max(a.xMin, b.xMin);
            float iy1 = Mathf.Max(a.yMin, b.yMin);
            float ix2 = Mathf.Min(a.xMax, b.xMax);
            float iy2 = Mathf.Min(a.yMax, b.yMax);

            float iw = ix2 - ix1;
            float ih = iy2 - iy1;
            if (iw <= 0f || ih <= 0f) return 0f;

            float inter = iw * ih;
            float areaA = Mathf.Max(0f, a.width) * Mathf.Max(0f, a.height);
            float areaB = Mathf.Max(0f, b.width) * Mathf.Max(0f, b.height);
            float union = areaA + areaB - inter;
            return union > 1e-9f ? (inter / union) : 0f;
        }
    }
}
