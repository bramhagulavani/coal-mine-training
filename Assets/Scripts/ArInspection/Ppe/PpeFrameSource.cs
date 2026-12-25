using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace CoalMineVR.ArInspection.Ppe
{
    public interface IPpeFrameSource : IDisposable
    {
        bool IsReady { get; }
        bool IsCameraMissing { get; }
        bool IsMirrorDefault { get; }
        string ErrorMessage { get; }
        bool TryAcquireRgba32(int maxSide, ref NativeArray<byte> persistentBuffer, out int width, out int height);
    }

    /// <summary>
    /// Acquires RGBA32 frames from ARCameraManager via XRCpuImage into a persistent NativeArray&lt;byte&gt;.
    /// Never allocates per frame and never opens a conflicting WebCamTexture on device.
    /// </summary>
    public sealed class ArCpuImageSource : IPpeFrameSource
    {
        private ARCameraManager arCameraManager;
        private bool missing;
        private string errorMsg = string.Empty;

        // Readiness only needs the manager; an enabled manager can still be warming up for a few frames.
        public bool IsReady => !missing && arCameraManager != null;
        public bool IsCameraMissing => missing;
        public bool IsMirrorDefault => false;
        public string ErrorMessage => errorMsg;

        public ArCpuImageSource()
        {
            arCameraManager = UnityEngine.Object.FindAnyObjectByType<ARCameraManager>(FindObjectsInactive.Include);
            if (arCameraManager == null)
            {
                missing = true;
                errorMsg = PpeStrings.CameraUnavailable;
            }
        }

        public bool TryAcquireRgba32(int maxSide, ref NativeArray<byte> persistentBuffer, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (missing || arCameraManager == null)
                return false;

            XRCpuImage image;
            if (!arCameraManager.TryAcquireLatestCpuImage(out image))
                return false;

            using (image)
            {
                if (!image.valid || image.width <= 0 || image.height <= 0)
                    return false;

                int outW = image.width;
                int outH = image.height;
                int longest = Mathf.Max(outW, outH);
                if (maxSide > 0 && longest > maxSide)
                {
                    float scale = (float)maxSide / longest;
                    outW = Mathf.Max(64, Mathf.RoundToInt(outW * scale));
                    outH = Mathf.Max(64, Mathf.RoundToInt(outH * scale));
                }

                XRCpuImage.ConversionParams convParams = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, image.width, image.height),
                    outputDimensions = new Vector2Int(outW, outH),
                    outputFormat = TextureFormat.RGBA32,
                    transformation = XRCpuImage.Transformation.None
                };

                int required;
                try
                {
                    required = image.GetConvertedDataSize(convParams);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[PPE] GetConvertedDataSize failed: " + ex.Message);
                    return false;
                }

                if (required <= 0) return false;

                if (!persistentBuffer.IsCreated || persistentBuffer.Length < required)
                {
                    if (persistentBuffer.IsCreated) persistentBuffer.Dispose();
                    persistentBuffer = new NativeArray<byte>(required, Allocator.Persistent);
                }

                try
                {
                    image.Convert(convParams, new NativeSlice<byte>(persistentBuffer, 0, required));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[PPE] XRCpuImage.Convert failed: " + ex.Message);
                    return false;
                }

                width = outW;
                height = outH;
                return true;
            }
        }

        public void Dispose()
        {
            arCameraManager = null;
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// Editor-only webcam source so inference can be tested live on laptop hardware.
    /// </summary>
    public sealed class EditorWebcamSource : IPpeFrameSource
    {
        private WebCamTexture webcam;
        private Color32[] pixelCache;
        private bool missing;
        private string errorMsg = string.Empty;

        public bool IsReady => !missing && webcam != null && webcam.isPlaying && webcam.width > 16;
        public bool IsCameraMissing => missing;
        public bool IsMirrorDefault => false;
        public string ErrorMessage => errorMsg;

        public EditorWebcamSource(int reqW = 1280, int reqH = 720, int reqFps = 30)
        {
            WebCamDevice[] devices = WebCamTexture.devices;
            if (devices == null || devices.Length == 0)
            {
                missing = true;
                errorMsg = PpeStrings.CameraUnavailable;
                return;
            }

            webcam = new WebCamTexture(devices[0].name, reqW, reqH, reqFps);
            webcam.Play();
        }

        public bool TryAcquireRgba32(int maxSide, ref NativeArray<byte> persistentBuffer, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (!IsReady || !webcam.didUpdateThisFrame)
                return false;

            int w = webcam.width;
            int h = webcam.height;
            int total = w * h;
            if (pixelCache == null || pixelCache.Length != total)
                pixelCache = new Color32[total];

            webcam.GetPixels32(pixelCache);

            int required = total * 4;
            if (!persistentBuffer.IsCreated || persistentBuffer.Length < required)
            {
                if (persistentBuffer.IsCreated) persistentBuffer.Dispose();
                persistentBuffer = new NativeArray<byte>(required, Allocator.Persistent);
            }

            // Flip Y so output matches top-left (0,0) row order used by XRCpuImage
            for (int y = 0; y < h; y++)
            {
                int srcRow = (h - 1 - y) * w;
                int dstRow = y * w * 4;
                for (int x = 0; x < w; x++)
                {
                    Color32 px = pixelCache[srcRow + x];
                    int dst = dstRow + x * 4;
                    persistentBuffer[dst + 0] = px.r;
                    persistentBuffer[dst + 1] = px.g;
                    persistentBuffer[dst + 2] = px.b;
                    persistentBuffer[dst + 3] = px.a;
                }
            }

            width = w;
            height = h;
            return true;
        }

        public void Dispose()
        {
            if (webcam != null)
            {
                if (webcam.isPlaying) webcam.Stop();
                UnityEngine.Object.Destroy(webcam);
                webcam = null;
            }
            pixelCache = null;
        }
    }
#endif
}
