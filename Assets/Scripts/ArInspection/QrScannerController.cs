using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using TMPro;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Acquires grayscale AR camera frames into a persistent NativeArray&lt;byte&gt;, decodes QR tags
    /// at ~8 Hz on a dedicated single-slot background thread, and drives the QR viewfinder UI.
    /// </summary>
    public sealed class QrScannerController : MonoBehaviour
    {
        private const int MaxScanSide = 960;
        private const float CaptureIntervalSeconds = 0.125f; // ~8 Hz
        private const float ValidTagDebounceSeconds = 3.0f;
        private const float InvalidTagToastCooldown = 2.0f;
        private const float FoundStatusHoldSeconds = 2.0f;
        private const int WorkerJoinTimeoutMs = 500;

        private ArInspectionHub ownerHub;
        private CatalogLoadResult catalog;
        private ARCameraManager arCameraManager;
        private bool initialized;

        // UI elements
        private GameObject viewfinderRoot;
        private RectTransform scanLineRT;
        private TextMeshProUGUI statusText;
        private GameObject errorPanelRoot;

        // Persistent NativeArray conversion buffer + reusable managed buffers (zero per-frame allocs)
        private NativeArray<byte> conversionBuffer;
        private readonly object frameLock = new object();
        private byte[] pendingManagedBuffer;
        private int pendingLength;
        private int pendingWidth;
        private int pendingHeight;
        private bool hasPendingFrame;
        private byte[] workerDecodeBuffer;

        // Background worker & main-thread handoff
        private readonly ConcurrentQueue<string> decodedQueue = new ConcurrentQueue<string>();
        private readonly AutoResetEvent frameReadyEvent = new AutoResetEvent(false);
        private Thread workerThread;
        private volatile bool stopWorkerRequested;
        private readonly QrDecoder decoder = new QrDecoder();

        // Runtime state & debouncing
        private bool isScanning;
        private bool isFlowPaused;
        private float nextCaptureTime;
        private float nextInvalidToastTime;
        private float statusRevertAt;
        private readonly Dictionary<string, float> lastValidTagTimes = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        public void Initialize(ArInspectionHub hub, RectTransform safeAreaParent, CatalogLoadResult catalogResult)
        {
            if (initialized) return;
            ownerHub = hub;
            catalog = catalogResult;
            BuildQrUi(safeAreaParent);
            initialized = true;
        }

        public bool StartScanning()
        {
            if (!initialized || ownerHub == null) return false;

            catalog = ownerHub.Catalog;
            lastValidTagTimes.Clear();
            DrainDecodedQueue();

            if (arCameraManager == null)
                arCameraManager = FindFirstObjectByType<ARCameraManager>();

            if (arCameraManager == null)
            {
                isScanning = false;
                if (viewfinderRoot != null) viewfinderRoot.SetActive(false);
                if (errorPanelRoot != null) errorPanelRoot.SetActive(true);
                return false;
            }

            if (errorPanelRoot != null) errorPanelRoot.SetActive(false);
            if (viewfinderRoot != null) viewfinderRoot.SetActive(!isFlowPaused);
            SetStatusSearching();

            StartWorkerThread();
            isScanning = true;
            nextCaptureTime = 0f;
            return true;
        }

        public void StopScanning()
        {
            isScanning = false;
            StopWorkerThread();
            DisposeNativeBuffer();
            DrainDecodedQueue();

            if (viewfinderRoot != null) viewfinderRoot.SetActive(false);
            if (errorPanelRoot != null) errorPanelRoot.SetActive(false);
        }

        public void SetFlowPaused(bool paused)
        {
            isFlowPaused = paused;
            if (isScanning && viewfinderRoot != null && (errorPanelRoot == null || !errorPanelRoot.activeSelf))
                viewfinderRoot.SetActive(!paused);
        }

        private void Update()
        {
            if (!initialized || !isScanning) return;

            ProcessDecodedResults();

            if (statusRevertAt > 0f && Time.unscaledTime >= statusRevertAt)
                SetStatusSearching();

            AnimateScanLine();

            if (isFlowPaused || arCameraManager == null || !arCameraManager.enabled) return;
            if (Time.unscaledTime < nextCaptureTime) return;

            lock (frameLock)
            {
                if (hasPendingFrame) return;
            }

            nextCaptureTime = Time.unscaledTime + CaptureIntervalSeconds;
            TryAcquireAndSubmitFrame();
        }

        private void OnDisable()
        {
            StopScanning();
        }

        private void OnDestroy()
        {
            StopScanning();
            try { frameReadyEvent.Dispose(); }
            catch { }
        }

        private void OnApplicationQuit()
        {
            StopScanning();
        }

        // ------------------------------------------------------------------
        //  Frame Acquisition & Worker Thread
        // ------------------------------------------------------------------
        private void TryAcquireAndSubmitFrame()
        {
            XRCpuImage image;
            if (!arCameraManager.TryAcquireLatestCpuImage(out image))
                return;

            using (image)
            {
                if (!image.valid || image.width <= 0 || image.height <= 0) return;

                int outW = image.width;
                int outH = image.height;
                int maxSide = Mathf.Max(outW, outH);
                if (maxSide > MaxScanSide)
                {
                    float scale = (float)MaxScanSide / maxSide;
                    outW = Mathf.Max(64, Mathf.RoundToInt(outW * scale));
                    outH = Mathf.Max(64, Mathf.RoundToInt(outH * scale));
                }

                XRCpuImage.ConversionParams convParams = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, image.width, image.height),
                    outputDimensions = new Vector2Int(outW, outH),
                    outputFormat = TextureFormat.R8,
                    transformation = XRCpuImage.Transformation.None
                };

                int required;
                try
                {
                    required = image.GetConvertedDataSize(convParams);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ArInspection] QR GetConvertedDataSize failed: " + ex.Message);
                    return;
                }

                if (required <= 0) return;

                if (!conversionBuffer.IsCreated || conversionBuffer.Length < required)
                {
                    DisposeNativeBuffer();
                    conversionBuffer = new NativeArray<byte>(required, Allocator.Persistent);
                }

                try
                {
                    image.Convert(convParams, new NativeSlice<byte>(conversionBuffer, 0, required));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ArInspection] QR XRCpuImage.Convert failed: " + ex.Message);
                    return;
                }

                lock (frameLock)
                {
                    if (pendingManagedBuffer == null || pendingManagedBuffer.Length < required)
                        pendingManagedBuffer = new byte[required];

                    NativeArray<byte>.Copy(conversionBuffer, 0, pendingManagedBuffer, 0, required);
                    pendingLength = required;
                    pendingWidth = outW;
                    pendingHeight = outH;
                    hasPendingFrame = true;
                }

                frameReadyEvent.Set();
            }
        }

        private void StartWorkerThread()
        {
            if (workerThread != null && workerThread.IsAlive) return;

            stopWorkerRequested = false;
            workerThread = new Thread(WorkerLoop)
            {
                Name = "CMVR_QrDecoder",
                IsBackground = true
            };
            workerThread.Start();
        }

        private void StopWorkerThread()
        {
            stopWorkerRequested = true;
            try { frameReadyEvent.Set(); }
            catch { }

            if (workerThread != null)
            {
                try
                {
                    if (workerThread.IsAlive)
                        workerThread.Join(WorkerJoinTimeoutMs);
                }
                catch { }
                workerThread = null;
            }

            lock (frameLock)
            {
                hasPendingFrame = false;
            }
        }

        private void WorkerLoop()
        {
            while (!stopWorkerRequested)
            {
                frameReadyEvent.WaitOne(100);
                if (stopWorkerRequested) break;

                int width = 0;
                int height = 0;
                int len = 0;
                bool copied = false;

                lock (frameLock)
                {
                    if (hasPendingFrame && pendingManagedBuffer != null && pendingLength > 0)
                    {
                        if (workerDecodeBuffer == null || workerDecodeBuffer.Length < pendingLength)
                            workerDecodeBuffer = new byte[pendingLength];

                        Buffer.BlockCopy(pendingManagedBuffer, 0, workerDecodeBuffer, 0, pendingLength);
                        width = pendingWidth;
                        height = pendingHeight;
                        len = pendingLength;
                        hasPendingFrame = false;
                        copied = true;
                    }
                }

                if (!copied || len < width * height) continue;

                string decoded = decoder.DecodeGrayscale(workerDecodeBuffer, width, height);
                if (!string.IsNullOrEmpty(decoded))
                    decodedQueue.Enqueue(decoded);
            }
        }

        private void DisposeNativeBuffer()
        {
            if (conversionBuffer.IsCreated)
                conversionBuffer.Dispose();
        }

        // ------------------------------------------------------------------
        //  Result Processing
        // ------------------------------------------------------------------
        private void ProcessDecodedResults()
        {
            string raw;
            while (decodedQueue.TryDequeue(out raw))
            {
                if (!isScanning || isFlowPaused || ownerHub == null) continue;

                QrPayloadParseResult parsed = QrDecoder.ParsePayload(raw, catalog);
                if (!parsed.Valid)
                {
                    if (Time.unscaledTime >= nextInvalidToastTime)
                    {
                        nextInvalidToastTime = Time.unscaledTime + InvalidTagToastCooldown;
                        ownerHub.ShowToast(InspectionStrings.QrInvalidTagToast, 2.0f);
                    }
                    continue;
                }

                float lastAt;
                if (lastValidTagTimes.TryGetValue(parsed.ItemId, out lastAt) &&
                    Time.unscaledTime - lastAt < ValidTagDebounceSeconds)
                {
                    continue;
                }

                if (ownerHub.TriggerItem(parsed.ItemId, "qr"))
                {
                    lastValidTagTimes[parsed.ItemId] = Time.unscaledTime;
                    InspectionItem item = catalog != null ? catalog.FindById(parsed.ItemId) : null;
                    string title = item != null ? item.title : parsed.ItemId;
                    if (statusText != null)
                    {
                        statusText.text = InspectionStrings.FormatTagFound(title);
                        statusText.color = InspectionUiFactory.ColGreen;
                        statusRevertAt = Time.unscaledTime + FoundStatusHoldSeconds;
                    }
                }
            }
        }

        private void DrainDecodedQueue()
        {
            while (decodedQueue.TryDequeue(out _)) { }
        }

        // ------------------------------------------------------------------
        //  Viewfinder & Error UI
        // ------------------------------------------------------------------
        private void SetStatusSearching()
        {
            statusRevertAt = 0f;
            if (statusText != null)
            {
                statusText.text = InspectionStrings.QrSearching;
                statusText.color = InspectionUiFactory.ColAmber;
            }
        }

        private void AnimateScanLine()
        {
            if (scanLineRT == null || viewfinderRoot == null || !viewfinderRoot.activeSelf) return;
            float t = Mathf.PingPong(Time.unscaledTime * 0.85f, 1f);
            float y = Mathf.Lerp(210f, -210f, t);
            scanLineRT.anchoredPosition = new Vector2(0f, y);
        }

        private void BuildQrUi(RectTransform safeAreaParent)
        {
            // Viewfinder sits underneath HUD/modals so Mode & Finish remain clickable
            viewfinderRoot = InspectionUiFactory.MakeRect("QrViewfinderRoot", safeAreaParent).gameObject;
            InspectionUiFactory.Stretch((RectTransform)viewfinderRoot.transform);
            viewfinderRoot.transform.SetAsFirstSibling();

            RectTransform frame = InspectionUiFactory.MakeRect("QrReticleFrame", viewfinderRoot.transform);
            frame.anchorMin = new Vector2(0.5f, 0.5f);
            frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.pivot = new Vector2(0.5f, 0.5f);
            frame.anchoredPosition = new Vector2(0f, 10f);
            frame.sizeDelta = new Vector2(480f, 480f);

            // Soft translucent center tint
            Image inner = InspectionUiFactory.MakeImage("ReticleBg", frame, new Color(0.05f, 0.12f, 0.18f, 0.14f), false);
            InspectionUiFactory.Stretch(inner.rectTransform);

            // Four corner brackets
            Color bracketColor = InspectionUiFactory.ColCyan;
            BuildCornerBracket(frame, new Vector2(0f, 1f), new Vector2(1f, -1f), bracketColor);
            BuildCornerBracket(frame, new Vector2(1f, 1f), new Vector2(-1f, -1f), bracketColor);
            BuildCornerBracket(frame, new Vector2(0f, 0f), new Vector2(1f, 1f), bracketColor);
            BuildCornerBracket(frame, new Vector2(1f, 0f), new Vector2(-1f, 1f), bracketColor);

            // Scan line
            Image line = InspectionUiFactory.MakeImage("QrScanLine", frame, new Color(0.220f, 0.741f, 0.973f, 0.85f), false);
            scanLineRT = line.rectTransform;
            scanLineRT.anchorMin = new Vector2(0.5f, 0.5f);
            scanLineRT.anchorMax = new Vector2(0.5f, 0.5f);
            scanLineRT.pivot = new Vector2(0.5f, 0.5f);
            scanLineRT.sizeDelta = new Vector2(430f, 4f);

            // Status pill above reticle
            RectTransform statusPill = InspectionUiFactory.MakeBorderedPanel("QrStatusPill", viewfinderRoot.transform,
                InspectionUiFactory.ColAmber, InspectionUiFactory.ColPanel, 2f, false);
            statusPill.anchorMin = new Vector2(0.5f, 0.5f);
            statusPill.anchorMax = new Vector2(0.5f, 0.5f);
            statusPill.pivot = new Vector2(0.5f, 0f);
            statusPill.anchoredPosition = new Vector2(0f, 268f);
            statusPill.sizeDelta = new Vector2(700f, 64f);

            statusText = InspectionUiFactory.MakeText("QrStatusText", statusPill, InspectionStrings.QrSearching,
                25f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(statusText.rectTransform, 12f);

            // Hint pill below reticle
            RectTransform hintPill = InspectionUiFactory.MakeBorderedPanel("QrHintPill", viewfinderRoot.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColPanel, 2f, false);
            hintPill.anchorMin = new Vector2(0.5f, 0.5f);
            hintPill.anchorMax = new Vector2(0.5f, 0.5f);
            hintPill.pivot = new Vector2(0.5f, 1f);
            hintPill.anchoredPosition = new Vector2(0f, -248f);
            hintPill.sizeDelta = new Vector2(860f, 108f);

            TextMeshProUGUI hintTxt = InspectionUiFactory.MakeText("QrHintText", hintPill, InspectionStrings.QrHint,
                23f, InspectionUiFactory.ColText, TextAlignmentOptions.Center, FontStyles.Normal, true);
            InspectionUiFactory.Stretch(hintTxt.rectTransform, 14f);

            viewfinderRoot.SetActive(false);

            // Missing camera error panel
            Image errDim = InspectionUiFactory.MakeImage("QrCameraErrorPanel", safeAreaParent,
                new Color(0f, 0f, 0f, 0.85f), true);
            InspectionUiFactory.Stretch(errDim.rectTransform);
            errorPanelRoot = errDim.gameObject;

            RectTransform errBox = InspectionUiFactory.MakeBorderedPanel("ErrBox", errorPanelRoot.transform,
                InspectionUiFactory.ColRed, InspectionUiFactory.ColCard, 3f, true);
            errBox.anchorMin = new Vector2(0.5f, 0.5f);
            errBox.anchorMax = new Vector2(0.5f, 0.5f);
            errBox.pivot = new Vector2(0.5f, 0.5f);
            errBox.sizeDelta = new Vector2(860f, 440f);

            TextMeshProUGUI errMsg = InspectionUiFactory.MakeText("ErrMsg", errBox, InspectionStrings.QrNoCameraError,
                27f, InspectionUiFactory.ColText, TextAlignmentOptions.Center, FontStyles.Bold, true);
            errMsg.rectTransform.anchorMin = new Vector2(0f, 0f);
            errMsg.rectTransform.anchorMax = new Vector2(1f, 1f);
            errMsg.rectTransform.offsetMin = new Vector2(36f, 170f);
            errMsg.rectTransform.offsetMax = new Vector2(-36f, -36f);

            Button backBtn = InspectionUiFactory.MakeButton("BtnQrErrBack", errBox, InspectionStrings.BtnBack,
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColAmber, 28f,
                () => ownerHub?.ReturnToModeSelectorFromQrError(), out _);
            RectTransform bRT = (RectTransform)backBtn.transform;
            bRT.anchorMin = new Vector2(0.5f, 0f);
            bRT.anchorMax = new Vector2(0.5f, 0f);
            bRT.pivot = new Vector2(0.5f, 0f);
            bRT.anchoredPosition = new Vector2(0f, 28f);
            bRT.sizeDelta = new Vector2(380f, InspectionUiFactory.MinTouchSize);

            errorPanelRoot.SetActive(false);
        }

        private static void BuildCornerBracket(Transform parent, Vector2 anchor, Vector2 dir, Color col)
        {
            const float armLen = 78f;
            const float thickness = 10f;

            Image horiz = InspectionUiFactory.MakeImage("CornerH", parent, col, false);
            RectTransform hRT = horiz.rectTransform;
            hRT.anchorMin = anchor;
            hRT.anchorMax = anchor;
            hRT.pivot = new Vector2(dir.x > 0f ? 0f : 1f, dir.y < 0f ? 1f : 0f);
            hRT.anchoredPosition = Vector2.zero;
            hRT.sizeDelta = new Vector2(armLen, thickness);

            Image vert = InspectionUiFactory.MakeImage("CornerV", parent, col, false);
            RectTransform vRT = vert.rectTransform;
            vRT.anchorMin = anchor;
            vRT.anchorMax = anchor;
            vRT.pivot = new Vector2(dir.x > 0f ? 0f : 1f, dir.y < 0f ? 1f : 0f);
            vRT.anchoredPosition = Vector2.zero;
            vRT.sizeDelta = new Vector2(thickness, armLen);
        }
    }
}
