using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>Runs PPE Check: camera capture, inference, compliance evaluation, HUD, report, and sync.</summary>
    public sealed class PpeModeController : MonoBehaviour
    {
        public const string PrefKeyPpeProfile = "CMVR_PpeProfile";
        private const int MaxChecklistRows = 12;

        private sealed class ChecklistRowUi
        {
            public GameObject root;
            public Image border;
            public Image pill;
            public TextMeshProUGUI labelText;
            public TextMeshProUGUI statusText;
            public PpeItemStatus lastStatus = (PpeItemStatus)(-1);
            public int lastPresent = -1;
            public int lastSample = -1;
            public string lastId;
        }

        private const float DockBottomMargin = 16f;
        private const float DockSideMargin = 16f;
        private const float DockFooterBottom = 10f;
        private const float DockFooterHeight = 28f;
        private const float DockActionsBottom = 46f;
        private const float DockActionsHeight = 104f;
        private const float DockHoldBottom = 160f;
        private const float DockHoldHeight = 10f;
        private const float DockRowsBottom = 178f;
        private const float DockRowHeight = 58f;
        private const float DockRowSpacing = 6f;
        private const float DockTopPad = 14f;
        private const int TimerWarningSeconds = 10;

        private ArInspectionHub ownerHub;
        private Canvas parentCanvas;
        private RectTransform safeAreaParent;
        private Action onExitToSelector;
        private Action onMainMenu;
        private bool uiBuilt;

        private PpeConfigLoadResult configResult;
        private PpeModelInfoLoadResult modelInfoResult;
        private float[] effectiveThresholds;
        private readonly List<PpeProfileConfig> visibleProfiles = new List<PpeProfileConfig>();
        private int activeProfileIdx;

        private IPpeFrameSource frameSource;
        private NativeArray<byte> rgbaBuffer;
        private PpePreprocessor preprocessor;
        private PpeInferenceRunner inferenceRunner;
        private readonly PpeDecoder decoder = new PpeDecoder();
        private readonly PpeOrientationController orientation = new PpeOrientationController();
        private PpeComplianceEvaluator evaluator;
        private readonly PpeDetection[] decodedBuffer = new PpeDetection[50];

        private bool isModeActive;
        private bool isPaused;
        private bool simulationDriven;
        private bool resultFinalized;
        private float nextCaptureTime;
        private float frameInterval = 0.1f;
        private int lastUprightW = 640;
        private int lastUprightH = 480;
        private string activeSessionId;
        private double simFakeClock;
        private PpeEvaluationSnapshot lastSnapshot;

        private string cachedGuidance = string.Empty;
        private int cachedSecondsLeft = -1;

        private PpeOverlayView overlayView;
        private PpeReportScreen reportScreen;
        private GameObject ppeHudRoot;
        private TextMeshProUGUI profileBtnLabel;
        private TextMeshProUGUI timerText;
        private Image timerChipBorder;
        private TextMeshProUGUI guidanceText;
        private float nextDiagnosticLogTime;
        private int diagnosticFrames;
        private GameObject holdBarRoot;
        private Image holdFillImg;
        private GameObject errorRoot;
        private TextMeshProUGUI errorMessageText;
        private readonly ChecklistRowUi[] checklistRows = new ChecklistRowUi[MaxChecklistRows];
        private RectTransform bottomDockRT;
        private int dockRowCount = -1;

        private bool showRawDetections;

        public bool IsActive => isModeActive;
        public bool IsReportVisible => reportScreen != null && reportScreen.IsVisible;
        public PpeConfigLoadResult ConfigResult => configResult;
        public PpeModelInfoLoadResult ModelInfoResult => modelInfoResult;
        public PpeEvaluationSnapshot LastSnapshot => lastSnapshot;
        public bool ShowRawDetections => showRawDetections;

        public static bool IsAvailable(out string reason)
        {
            PpeConfigLoadResult cfg = PpeConfigLoader.LoadConfig();
            if (!cfg.Loaded)
            {
                reason = string.IsNullOrEmpty(cfg.ErrorMessage) ? PpeStrings.GenericUnavailable : cfg.ErrorMessage;
                return false;
            }

            PpeModelInfoLoadResult info = PpeConfigLoader.LoadModelInfo(cfg.Config.modelInfoResourcePath);
            if (!info.Loaded)
            {
                reason = string.IsNullOrEmpty(info.ErrorMessage) ? PpeStrings.GenericUnavailable : info.ErrorMessage;
                return false;
            }

            if (!PpeInferenceRunner.HasModelAsset(cfg.Config.modelResourcePath))
            {
                reason = PpeStrings.GenericUnavailable;
                return false;
            }

            reason = string.Empty;
            return true;
        }

        public void Initialize(ArInspectionHub hub, Canvas canvas, RectTransform safeArea, Action onBackToSelector, Action onLoadMainMenu)
        {
            ownerHub = hub;
            parentCanvas = canvas;
            safeAreaParent = safeArea;
            onExitToSelector = onBackToSelector;
            onMainMenu = onLoadMainMenu;

            if (!uiBuilt)
            {
                BuildUi();
                uiBuilt = true;
            }
        }

        public bool StartPpeMode()
        {
            configResult = PpeConfigLoader.LoadConfig();
            if (!configResult.Loaded)
            {
                ShowErrorPanel(PpeStrings.GenericUnavailable);
                return false;
            }

            modelInfoResult = PpeConfigLoader.LoadModelInfo(configResult.Config.modelInfoResourcePath);
            if (!modelInfoResult.Loaded)
            {
                ShowErrorPanel(PpeStrings.GenericUnavailable);
                return false;
            }

            effectiveThresholds = PpeConfigLoader.BuildEffectiveClassThresholds(configResult.Config, modelInfoResult.Info);
            visibleProfiles.Clear();
            visibleProfiles.AddRange(PpeConfigLoader.GetVisibleProfiles(configResult.Config, modelInfoResult.Info.isBootstrap));
            if (visibleProfiles.Count == 0)
            {
                ShowErrorPanel(PpeStrings.GenericUnavailable);
                return false;
            }

            activeProfileIdx = 0;
            string savedProf = PlayerPrefs.GetString(PrefKeyPpeProfile, string.Empty);
            for (int i = 0; i < visibleProfiles.Count; i++)
            {
                if (string.Equals(visibleProfiles[i].id, savedProf, StringComparison.OrdinalIgnoreCase))
                {
                    activeProfileIdx = i;
                    break;
                }
            }

            frameInterval = 1f / Mathf.Max(1, configResult.Config.maxInferenceFps);

            DisposeRuntimeResources();
#if UNITY_EDITOR
            if (WebCamTexture.devices != null && WebCamTexture.devices.Length > 0)
                frameSource = new EditorWebcamSource();
            else
                frameSource = new ArCpuImageSource();
#else
            frameSource = new ArCpuImageSource();
#endif

            if (frameSource.IsCameraMissing)
            {
#if !(UNITY_EDITOR || DEVELOPMENT_BUILD)
                ShowErrorPanel(PpeStrings.CameraUnavailable);
                return false;
#endif
            }

            preprocessor = new PpePreprocessor();
            inferenceRunner = new PpeInferenceRunner();
            if (!frameSource.IsCameraMissing)
            {
                if (!inferenceRunner.Initialize(configResult.Config.modelResourcePath,
                    modelInfoResult.Info.inputSize, modelInfoResult.Info.classes.Length))
                {
                    ShowErrorPanel(PpeStrings.GenericUnavailable);
                    DisposeRuntimeResources();
                    return false;
                }
            }

            StartNewCheckSession(false);
            return true;
        }

        public void StopPpeMode()
        {
            isModeActive = false;
            simulationDriven = false;
            DisposeRuntimeResources();

            if (overlayView != null) overlayView.SetVisible(false);
            if (ppeHudRoot != null) ppeHudRoot.SetActive(false);
            if (errorRoot != null) errorRoot.SetActive(false);
            if (reportScreen != null) reportScreen.Hide();
        }

        public bool HandleBackPressed()
        {
            if (errorRoot != null && errorRoot.activeSelf)
            {
                StopPpeMode();
                onExitToSelector?.Invoke();
                return true;
            }

            if (reportScreen != null && reportScreen.IsVisible)
            {
                StopPpeMode();
                onExitToSelector?.Invoke();
                return true;
            }

            if (isModeActive)
            {
                StopPpeMode();
                onExitToSelector?.Invoke();
                return true;
            }

            return false;
        }

        public void ToggleRawDetections()
        {
            showRawDetections = !showRawDetections;
        }

        /// <summary>Drives the PPE check from PpeSimulator in editor/dev builds without a camera.</summary>
        public void InjectSimulatedFrame(PpeDetection[] detections, int count, double simTimeSec)
        {
            if (!isModeActive) return;
            simulationDriven = true;
            simFakeClock = simTimeSec;

            if (evaluator == null)
                evaluator = new PpeComplianceEvaluator(configResult, visibleProfiles[activeProfileIdx], simTimeSec);

            PpeEvaluationSnapshot snap = evaluator.Evaluate(detections, count, simTimeSec);
            lastSnapshot = snap;

            RenderDetectionsOverlay(detections, count, 640, 480, snap);
            UpdateChecklistAndBannerUi(snap, simTimeSec);
            CheckVerdictTransition(snap);
        }

        public void RestartFromSimulator(double simStartClock = 0.0)
        {
            simulationDriven = true;
            simFakeClock = simStartClock;
            StartNewCheckSession(true, simStartClock);
        }

        public void FinishCheckNow()
        {
            if (!isModeActive || evaluator == null || resultFinalized) return;
            double clock = simulationDriven ? simFakeClock : (double)Time.realtimeSinceStartup;
            evaluator.FinishEarly(clock);
            PpeEvaluationSnapshot snap = evaluator.Evaluate(null, 0, clock);
            lastSnapshot = snap;
            CheckVerdictTransition(snap);
        }

        public void RetryCheck()
        {
            if (reportScreen != null) reportScreen.Hide();
            if (errorRoot != null) errorRoot.SetActive(false);

            if (frameSource == null || (!frameSource.IsCameraMissing && inferenceRunner == null))
            {
                StartPpeMode();
                return;
            }

            StartNewCheckSession(false);
        }

        private void StartNewCheckSession(bool simMode, double initialClock = 0.0)
        {
            resultFinalized = false;
            simulationDriven = simMode;
            isModeActive = true;
            activeSessionId = "PPE-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + UnityEngine.Random.Range(0x1000, 0xFFFF).ToString("X4");

            PpeProfileConfig profile = visibleProfiles[activeProfileIdx];
            PlayerPrefs.SetString(PrefKeyPpeProfile, profile.id);
            PlayerPrefs.Save();

            double clock = simMode ? initialClock : (double)Time.realtimeSinceStartup;
            evaluator = new PpeComplianceEvaluator(configResult, profile, clock);
            orientation.Begin(Screen.orientation, frameSource != null && frameSource.IsMirrorDefault);

            if (errorRoot != null) errorRoot.SetActive(false);
            if (reportScreen != null) reportScreen.Hide();
            if (ppeHudRoot != null) ppeHudRoot.SetActive(true);
            if (overlayView != null)
            {
                overlayView.SetVisible(true);
                overlayView.Clear();
            }

            if (profileBtnLabel != null)
                profileBtnLabel.text = "PROFILE: " + profile.title;

            cachedGuidance = string.Empty;
            cachedSecondsLeft = -1;
            dockRowCount = -1;
            nextDiagnosticLogTime = 0f;
            diagnosticFrames = 0;
            ResetChecklistRows(profile);
            nextCaptureTime = 0f;
        }

        private void CycleProfile()
        {
            if (visibleProfiles.Count <= 1 || !isModeActive) return;
            activeProfileIdx = (activeProfileIdx + 1) % visibleProfiles.Count;
            StartNewCheckSession(simulationDriven, simFakeClock);
        }

        private void Update()
        {
            if (!isModeActive || isPaused || resultFinalized || simulationDriven) return;

            if (inferenceRunner == null || !inferenceRunner.IsReady)
                return;

            float[] rawOut;
            int dim1, dim2;
            float inferMs;
            if (inferenceRunner.TryCollectResult(out rawOut, out dim1, out dim2, out inferMs))
            {
                if (inferenceRunner.HasClassMismatchError)
                {
                    StopModeKeepError(PpeStrings.ClassMismatchError);
                    return;
                }

                LetterboxParams lb = currentLetterbox;

                int detCount = decoder.Decode(
                    rawOut,
                    dim1,
                    dim2,
                    modelInfoResult.Info.classes,
                    effectiveThresholds,
                    configResult.Config.minConf,
                    configResult.Config.nmsIou,
                    lb,
                    decodedBuffer);

                if (detCount < 0)
                {
                    StopModeKeepError(PpeStrings.ClassMismatchError);
                    return;
                }

                orientation.ObserveDetections(decodedBuffer, detCount, Screen.orientation);
                double now = Time.realtimeSinceStartup;
                PpeEvaluationSnapshot snap = evaluator.Evaluate(decodedBuffer, detCount, now);
                lastSnapshot = snap;

                RenderDetectionsOverlay(decodedBuffer, detCount, lb.uprightWidth, lb.uprightHeight, snap);
                UpdateChecklistAndBannerUi(snap, now);
                LogDiagnostics(decodedBuffer, detCount, lb, inferMs, snap);
                CheckVerdictTransition(snap);
                if (resultFinalized) return;
            }

            if (inferenceRunner.TooManyFailures)
            {
                StopModeKeepError(PpeStrings.RepeatedFailureError);
                return;
            }

            if (!inferenceRunner.IsInFlight && Time.unscaledTime >= nextCaptureTime &&
                frameSource != null && frameSource.IsReady)
            {
                nextCaptureTime = Time.unscaledTime + frameInterval;
                int srcW, srcH;
                int maxSide = modelInfoResult.Info.inputSize;
                if (frameSource.TryAcquireRgba32(maxSide, ref rgbaBuffer, out srcW, out srcH))
                {
                    currentLetterbox = preprocessor.Preprocess(
                        rgbaBuffer,
                        srcW,
                        srcH,
                        orientation.CurrentRotation,
                        orientation.CurrentMirror,
                        modelInfoResult.Info.inputSize);
                    lastUprightW = currentLetterbox.uprightWidth;
                    lastUprightH = currentLetterbox.uprightHeight;

                    if (!inferenceRunner.TryBeginInference(preprocessor.NchwBuffer))
                    {
                        if (inferenceRunner.HasClassMismatchError)
                            StopModeKeepError(PpeStrings.ClassMismatchError);
                        else if (inferenceRunner.TooManyFailures)
                            StopModeKeepError(PpeStrings.RepeatedFailureError);
                    }
                }
            }
        }

        private LetterboxParams currentLetterbox;

        /// <summary>
        /// Periodic Logcat diagnostics (no on-screen debug text): calibration state, rotation,
        /// top detection, backend, and timing. Runs at most once every 2 seconds on device/editor.
        /// </summary>
        private void LogDiagnostics(PpeDetection[] dets, int detCount, LetterboxParams lb, float inferMs, PpeEvaluationSnapshot snap)
        {
#if UNITY_ANDROID || UNITY_EDITOR || DEVELOPMENT_BUILD
            diagnosticFrames++;
            float now = Time.realtimeSinceStartup;
            if (now < nextDiagnosticLogTime) return;
            nextDiagnosticLogTime = now + 2f;

            string top = "none";
            float topConf = 0f;
            for (int i = 0; i < detCount; i++)
            {
                if (dets[i].confidence > topConf)
                {
                    topConf = dets[i].confidence;
                    top = dets[i].className;
                }
            }

            Debug.Log("[PPE][Diag] frames=" + diagnosticFrames +
                      " calib=" + orientation.IsCalibrating +
                      " rot=" + orientation.CurrentRotation +
                      " mirror=" + orientation.CurrentMirror +
                      " probe=" + orientation.ProbeFrameCount +
                      " src=" + lb.srcWidth + "x" + lb.srcHeight +
                      " up=" + lb.uprightWidth + "x" + lb.uprightHeight +
                      " dets=" + detCount +
                      " top=" + top + ":" + topConf.ToString("F2") +
                      " person=" + (snap != null && snap.subjectFound) +
                      " backend=" + (inferenceRunner != null ? inferenceRunner.ActiveBackend.ToString() : "none") +
                      " ms=" + inferMs.ToString("F0"));
#endif
        }

        private void OnApplicationPause(bool pause)
        {
            isPaused = pause;
        }

        private void OnDisable()
        {
            StopPpeMode();
        }

        private void OnDestroy()
        {
            StopPpeMode();
        }

        private void CheckVerdictTransition(PpeEvaluationSnapshot snap)
        {
            if (snap == null || resultFinalized || snap.state == PpeCheckState.Scanning)
                return;

            resultFinalized = true;
            isModeActive = false;

            if (overlayView != null) overlayView.SetVisible(false);
            if (ppeHudRoot != null) ppeHudRoot.SetActive(false);

            PpeProfileConfig profile = visibleProfiles[activeProfileIdx];
            string traineeId = PlayerPrefs.GetString(ArInspectionHub.PrefKeyTraineeId, "EMP-1042").Trim();
            if (string.IsNullOrEmpty(traineeId)) traineeId = "EMP-1042";

            bool cleared = snap.state == PpeCheckState.Cleared;
            string verdictStr = cleared ? "PPE_VERIFIED" : "NOT_CLEARED";
            string backendLabel = inferenceRunner != null ? inferenceRunner.ActiveBackend.ToString() : "SIM";
            float avgMs = inferenceRunner != null ? inferenceRunner.AverageInferenceMs : 0f;

            PpeCheckRecord record = new PpeCheckRecord
            {
                timestamp = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                traineeId = traineeId,
                sessionId = activeSessionId,
                profileId = profile.id,
                verdict = verdictStr,
                durationSeconds = snap.elapsedSeconds,
                required = profile.required ?? Array.Empty<string>(),
                confirmed = snap.confirmedTitles.ToArray(),
                missing = snap.missingTitles.ToArray(),
                modelFile = modelInfoResult != null && modelInfoResult.Info != null ? modelInfoResult.Info.modelFile : "none",
                isBootstrap = modelInfoResult != null && modelInfoResult.Info != null && modelInfoResult.Info.isBootstrap,
                inputSize = modelInfoResult != null && modelInfoResult.Info != null ? modelInfoResult.Info.inputSize : 0,
                rotationUsed = orientation.CurrentRotation,
                backendType = backendLabel,
                avgInferenceMs = avgMs
            };

            PpeStorage.SaveCheckResult(record);
            SendBackendEvent(record, cleared, traineeId);

            reportScreen.Show(snap, profile);
        }

        private static void SendBackendEvent(PpeCheckRecord rec, bool cleared, string traineeId)
        {
            try
            {
                BackendSync sync = BackendSync.Instance != null ? BackendSync.Instance : BackendSync.EnsureInstance();
                if (sync == null) return;

                sync.traineeId = traineeId;
                sync.EnsureActiveSession("AR_PPE_INSPECTION", "AR", "AR Equipment Inspection");

                string title = "PPE Check: " + (cleared ? PpeStrings.VerdictVerified : PpeStrings.VerdictNotCleared);
                string detail =
                    "Profile=" + rec.profileId +
                    " | Verdict=" + rec.verdict +
                    " | Duration=" + rec.durationSeconds.ToString("F1") + "s" +
                    " | Confirmed=" + string.Join(",", rec.confirmed ?? Array.Empty<string>()) +
                    " | Missing=" + (rec.missing != null && rec.missing.Length > 0 ? string.Join(",", rec.missing) : "none") +
                    " | Model=" + rec.modelFile + (rec.isBootstrap ? "(bootstrap)" : "") +
                    " | Backend=" + rec.backendType;

                sync.LogEvent("ppe_check", "ppe_summary", title, detail, cleared ? "info" : "warning", 0);
                sync.TriggerManualSync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PPE] BackendSync LogEvent failed (offline log preserved): " + ex.Message);
            }
        }

        private void RenderDetectionsOverlay(PpeDetection[] dets, int count, int upW, int upH, PpeEvaluationSnapshot snap)
        {
            if (overlayView == null) return;
            overlayView.BeginFrame();

            if (snap != null && snap.subjectFound)
            {
                Color subCol = snap.holdProgress > 0f ? InspectionUiFactory.ColGreen : InspectionUiFactory.ColCyan;
                overlayView.PushBox(snap.subjectBoxNorm, upW, upH, "PERSON", 1.0f, subCol, true);
            }

            if (dets != null)
            {
                for (int i = 0; i < count; i++)
                {
                    PpeDetection d = dets[i];
                    if (string.Equals(d.className, "person", StringComparison.OrdinalIgnoreCase)) continue;

                    bool mapped = IsConfiguredClass(d.className, out bool isNeg);
                    if (!mapped)
                    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        if (showRawDetections)
                            overlayView.PushBox(d.normBox, upW, upH, d.className, d.confidence, Color.gray, false);
#endif
                        continue;
                    }

                    Color c = isNeg ? InspectionUiFactory.ColRed : InspectionUiFactory.ColGreen;
                    overlayView.PushBox(d.normBox, upW, upH, d.className, d.confidence, c, false);
                }
            }

            overlayView.EndFrame();
        }

        private bool IsConfiguredClass(string className, out bool isNegative)
        {
            isNegative = false;
            if (configResult == null || configResult.Config == null || configResult.Config.ppeTypes == null)
                return false;

            PpeTypeConfig[] types = configResult.Config.ppeTypes;
            for (int i = 0; i < types.Length; i++)
            {
                PpeTypeConfig t = types[i];
                if (t == null) continue;
                if (ContainsIgnoreCase(t.positiveClasses, className))
                {
                    isNegative = false;
                    return true;
                }
                if (ContainsIgnoreCase(t.negativeClasses, className))
                {
                    isNegative = true;
                    return true;
                }
            }
            return false;
        }

        private static bool ContainsIgnoreCase(string[] arr, string val)
        {
            if (arr == null || string.IsNullOrEmpty(val)) return false;
            for (int i = 0; i < arr.Length; i++)
            {
                if (string.Equals(arr[i], val, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private void UpdateChecklistAndBannerUi(PpeEvaluationSnapshot snap, double nowSec)
        {
            if (snap == null) return;

            int secsLeft = Mathf.Max(0, Mathf.CeilToInt(configResult.Config.timeoutSeconds - snap.elapsedSeconds));
            if (secsLeft != cachedSecondsLeft)
            {
                cachedSecondsLeft = secsLeft;
                if (timerText != null)
                {
                    int mins = secsLeft / 60;
                    int secs = secsLeft % 60;
                    timerText.text = mins > 0 ? mins + ":" + secs.ToString("00") : secs + "s";
                    bool warn = secsLeft <= TimerWarningSeconds;
                    timerText.color = warn ? InspectionUiFactory.ColRed : InspectionUiFactory.ColAmber;
                    if (timerChipBorder != null)
                        timerChipBorder.color = warn ? InspectionUiFactory.ColRed : InspectionUiFactory.ColBorder;
                }
            }

            string nextGuidance;
            if (orientation.IsCalibrating) nextGuidance = PpeStrings.GuidanceCalibrating;
            else if (snap.showPointAtWorkerHint) nextGuidance = PpeStrings.GuidancePointAtWorker;
            else if (snap.holdProgress > 0f) nextGuidance = PpeStrings.GuidanceHoldSteady;
            else if (snap.multiplePeople) nextGuidance = PpeStrings.GuidanceMultiplePeople;
            else if (orientation.TimedOutFallbackHint) nextGuidance = PpeStrings.GuidanceTimeoutFallback;
            else nextGuidance = PpeStrings.GuidanceDefault;

            if (!string.Equals(nextGuidance, cachedGuidance, StringComparison.Ordinal) && guidanceText != null)
            {
                cachedGuidance = nextGuidance;
                guidanceText.text = nextGuidance;
            }

            if (holdBarRoot != null)
            {
                bool showHold = snap.holdProgress > 0.01f;
                if (holdBarRoot.activeSelf != showHold) holdBarRoot.SetActive(showHold);
                if (showHold && holdFillImg != null) holdFillImg.fillAmount = snap.holdProgress;
            }

            int count = Mathf.Min(snap.items.Count, MaxChecklistRows);
            for (int i = 0; i < count; i++)
            {
                PpeItemEvaluation eval = snap.items[i];
                ChecklistRowUi row = checklistRows[i];
                if (row == null) continue;

                if (row.lastStatus != eval.status || row.lastPresent != eval.windowPresentCount ||
                    row.lastSample != eval.windowSampleCount || !string.Equals(row.lastId, eval.id, StringComparison.Ordinal))
                {
                    row.lastStatus = eval.status;
                    row.lastPresent = eval.windowPresentCount;
                    row.lastSample = eval.windowSampleCount;
                    row.lastId = eval.id;

                    Color col;
                    string sText;
                    switch (eval.status)
                    {
                        case PpeItemStatus.Confirmed:
                            col = InspectionUiFactory.ColGreen;
                            sText = PpeStrings.StatusConfirmed;
                            break;
                        case PpeItemStatus.Detected:
                            col = InspectionUiFactory.ColAmber;
                            sText = PpeStrings.StatusDetected;
                            break;
                        case PpeItemStatus.Missing:
                            col = InspectionUiFactory.ColRed;
                            sText = PpeStrings.StatusMissing;
                            break;
                        default:
                            col = InspectionUiFactory.ColMuted;
                            sText = PpeStrings.StatusWaiting;
                            break;
                    }

                    row.border.color = Color.Lerp(InspectionUiFactory.ColBorder, col, 0.55f);
                    if (row.pill != null)
                        row.pill.color = new Color(col.r * 0.24f, col.g * 0.24f, col.b * 0.24f, 0.96f);
                    row.statusText.color = col;
                    row.statusText.text = sText;
                }
            }
        }

        private void ResetChecklistRows(PpeProfileConfig profile)
        {
            if (evaluator == null) return;
            PpeEvaluationSnapshot initSnap = evaluator.Evaluate(null, 0, simFakeClock > 0.0 ? simFakeClock : (double)Time.realtimeSinceStartup);
            lastSnapshot = initSnap;

            int count = Mathf.Min(initSnap.items.Count, MaxChecklistRows);
            for (int i = 0; i < MaxChecklistRows; i++)
            {
                ChecklistRowUi row = checklistRows[i];
                if (row == null) continue;
                bool active = i < count;
                if (row.root.activeSelf != active) row.root.SetActive(active);
                if (!active) continue;

                PpeItemEvaluation eval = initSnap.items[i];
                row.lastId = null;
                row.labelText.text = eval.title;
            }

            ApplyDockLayout(Mathf.Max(1, count));
            UpdateChecklistAndBannerUi(initSnap, simFakeClock);
        }

        private void ApplyDockLayout(int rowCount)
        {
            if (bottomDockRT == null || rowCount == dockRowCount) return;
            dockRowCount = rowCount;
            float rowsHeight = rowCount * DockRowHeight + Mathf.Max(0, rowCount - 1) * DockRowSpacing;
            float dockHeight = DockRowsBottom + rowsHeight + DockTopPad;
            bottomDockRT.offsetMin = new Vector2(DockSideMargin, DockBottomMargin);
            bottomDockRT.offsetMax = new Vector2(-DockSideMargin, dockHeight + DockBottomMargin);
        }

        private void StopModeKeepError(string message)
        {
            isModeActive = false;
            DisposeRuntimeResources();
            if (overlayView != null) overlayView.SetVisible(false);
            if (ppeHudRoot != null) ppeHudRoot.SetActive(false);
            ShowErrorPanel(message);
        }

        private void ShowErrorPanel(string message)
        {
            if (ppeHudRoot != null) ppeHudRoot.SetActive(false);
            if (errorRoot != null)
            {
                errorMessageText.text = message;
                errorRoot.SetActive(true);
            }
        }

        private void DisposeRuntimeResources()
        {
            if (frameSource != null)
            {
                frameSource.Dispose();
                frameSource = null;
            }
            if (rgbaBuffer.IsCreated)
                rgbaBuffer.Dispose();

            if (preprocessor != null)
            {
                preprocessor.Dispose();
                preprocessor = null;
            }
            if (inferenceRunner != null)
            {
                inferenceRunner.Dispose();
                inferenceRunner = null;
            }
        }

        private void BuildUi()
        {
            overlayView = new PpeOverlayView((RectTransform)parentCanvas.transform);
            overlayView.SetVisible(false);

            ppeHudRoot = InspectionUiFactory.MakeRect("PpeHudRoot", safeAreaParent).gameObject;
            InspectionUiFactory.Stretch((RectTransform)ppeHudRoot.transform);
            ppeHudRoot.transform.SetAsFirstSibling();

            RectTransform topBar = InspectionUiFactory.MakeBorderedPanel("PpeTopBar", ppeHudRoot.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColPanel, 2f, false);
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.offsetMin = new Vector2(16f, -138f);
            topBar.offsetMax = new Vector2(-16f, -14f);

            Button profileBtn = InspectionUiFactory.MakeButton("BtnProfileCycle", topBar, "PROFILE",
                InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan, 21f, CycleProfile, out profileBtnLabel);
            RectTransform pRT = (RectTransform)profileBtn.transform;
            pRT.anchorMin = new Vector2(0f, 0.5f);
            pRT.anchorMax = new Vector2(1f, 0.5f);
            pRT.pivot = new Vector2(0f, 0.5f);
            pRT.offsetMin = new Vector2(10f, -46f);
            pRT.offsetMax = new Vector2(-276f, 46f);

            RectTransform timerChip = InspectionUiFactory.MakeBorderedPanel("TimerChip", topBar,
                InspectionUiFactory.ColBorder, new Color(0.12f, 0.16f, 0.22f, 0.95f), 2f, false);
            timerChipBorder = timerChip.GetComponent<Image>();
            timerChip.anchorMin = new Vector2(1f, 0.5f);
            timerChip.anchorMax = new Vector2(1f, 0.5f);
            timerChip.pivot = new Vector2(1f, 0.5f);
            timerChip.anchoredPosition = new Vector2(-170f, 0f);
            timerChip.sizeDelta = new Vector2(102f, 84f);

            timerText = InspectionUiFactory.MakeText("TimerText", timerChip, "60s", 28f,
                InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            timerText.enableAutoSizing = true;
            timerText.fontSizeMin = 22f;
            timerText.fontSizeMax = 28f;
            InspectionUiFactory.Stretch(timerText.rectTransform, 6f);

            Button modeBtn = InspectionUiFactory.MakeButton("BtnPpeMode", topBar, PpeStrings.BtnMode,
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColBorder, 21f, () =>
                {
                    StopPpeMode();
                    onExitToSelector?.Invoke();
                }, out _);
            RectTransform mRT = (RectTransform)modeBtn.transform;
            mRT.anchorMin = new Vector2(1f, 0.5f);
            mRT.anchorMax = new Vector2(1f, 0.5f);
            mRT.pivot = new Vector2(1f, 0.5f);
            mRT.anchoredPosition = new Vector2(-8f, 0f);
            mRT.sizeDelta = new Vector2(152f, InspectionUiFactory.MinTouchSize);

            RectTransform guidRT = InspectionUiFactory.MakeBorderedPanel("GuidanceStrip", ppeHudRoot.transform,
                InspectionUiFactory.ColAmber, new Color(0.059f, 0.082f, 0.125f, 0.86f), 2f, false);
            guidRT.anchorMin = new Vector2(0f, 1f);
            guidRT.anchorMax = new Vector2(1f, 1f);
            guidRT.pivot = new Vector2(0.5f, 1f);
            guidRT.offsetMin = new Vector2(16f, -204f);
            guidRT.offsetMax = new Vector2(-16f, -146f);
            guidanceText = InspectionUiFactory.MakeText("GuidanceTxt", guidRT, PpeStrings.GuidanceDefault,
                21f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(guidanceText.rectTransform, 10f);

            RectTransform bottomPanel = InspectionUiFactory.MakeBorderedPanel("PpeBottomDock", ppeHudRoot.transform,
                InspectionUiFactory.ColBorder, new Color(0.04f, 0.06f, 0.10f, 0.88f), 2f, false);
            bottomPanel.anchorMin = new Vector2(0f, 0f);
            bottomPanel.anchorMax = new Vector2(1f, 0f);
            bottomPanel.pivot = new Vector2(0.5f, 0f);
            bottomPanel.offsetMin = new Vector2(DockSideMargin, DockBottomMargin);
            bottomPanel.offsetMax = new Vector2(-DockSideMargin, 382f);
            bottomDockRT = bottomPanel;

            RectTransform checklistRT = InspectionUiFactory.MakeRect("ChecklistRows", bottomPanel);
            checklistRT.anchorMin = new Vector2(0f, 0f);
            checklistRT.anchorMax = new Vector2(1f, 1f);
            checklistRT.offsetMin = new Vector2(14f, DockRowsBottom);
            checklistRT.offsetMax = new Vector2(-14f, -DockTopPad);

            VerticalLayoutGroup vlg = checklistRT.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = DockRowSpacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            for (int i = 0; i < MaxChecklistRows; i++)
            {
                RectTransform rowRT = InspectionUiFactory.MakeBorderedPanel("Row_" + i, checklistRT,
                    InspectionUiFactory.ColBorder, new Color(0.075f, 0.105f, 0.155f, 0.92f), 2f, false);
                ChecklistRowUi ui = new ChecklistRowUi
                {
                    root = rowRT.gameObject,
                    border = rowRT.GetComponent<Image>()
                };

                ui.labelText = InspectionUiFactory.MakeText("Title", rowRT, string.Empty, 25f,
                    InspectionUiFactory.ColText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true);
                ui.labelText.enableAutoSizing = true;
                ui.labelText.fontSizeMin = 20f;
                ui.labelText.fontSizeMax = 25f;
                ui.labelText.rectTransform.anchorMin = new Vector2(0f, 0f);
                ui.labelText.rectTransform.anchorMax = new Vector2(1f, 1f);
                ui.labelText.rectTransform.offsetMin = new Vector2(20f, 4f);
                ui.labelText.rectTransform.offsetMax = new Vector2(-196f, -4f);

                RectTransform pillRT = InspectionUiFactory.MakeBorderedPanel("StatusPill", rowRT,
                    InspectionUiFactory.ColBorder, new Color(0.16f, 0.20f, 0.28f, 0.96f), 1.5f, false);
                pillRT.anchorMin = new Vector2(1f, 0.5f);
                pillRT.anchorMax = new Vector2(1f, 0.5f);
                pillRT.pivot = new Vector2(1f, 0.5f);
                pillRT.anchoredPosition = new Vector2(-14f, 0f);
                pillRT.sizeDelta = new Vector2(170f, 42f);
                ui.pill = pillRT.GetComponent<Image>();

                ui.statusText = InspectionUiFactory.MakeText("Status", pillRT, PpeStrings.StatusWaiting, 21f,
                    InspectionUiFactory.ColMuted, TextAlignmentOptions.Center, FontStyles.Bold, true);
                ui.statusText.enableAutoSizing = true;
                ui.statusText.fontSizeMin = 17f;
                ui.statusText.fontSizeMax = 21f;
                InspectionUiFactory.Stretch(ui.statusText.rectTransform, 6f);

                ui.root.SetActive(false);
                checklistRows[i] = ui;
            }

            RectTransform holdBg = InspectionUiFactory.MakeBorderedPanel("HoldProgress", bottomPanel,
                InspectionUiFactory.ColGreen, new Color(0.12f, 0.17f, 0.24f, 0.90f), 2f, false);
            holdBg.anchorMin = new Vector2(0f, 0f);
            holdBg.anchorMax = new Vector2(1f, 0f);
            holdBg.pivot = new Vector2(0.5f, 0f);
            holdBg.offsetMin = new Vector2(16f, DockHoldBottom);
            holdBg.offsetMax = new Vector2(-16f, DockHoldBottom + DockHoldHeight);
            holdFillImg = InspectionUiFactory.MakeImage("FillBar", holdBg, InspectionUiFactory.ColGreen, false);
            holdFillImg.type = Image.Type.Filled;
            holdFillImg.fillMethod = Image.FillMethod.Horizontal;
            holdFillImg.fillAmount = 0f;
            InspectionUiFactory.Stretch(holdFillImg.rectTransform, 1f);
            holdBarRoot = holdBg.gameObject;
            holdBarRoot.SetActive(false);

            RectTransform btnRow = InspectionUiFactory.MakeRect("PpeActionRow", bottomPanel);
            btnRow.anchorMin = new Vector2(0f, 0f);
            btnRow.anchorMax = new Vector2(1f, 0f);
            btnRow.pivot = new Vector2(0.5f, 0f);
            btnRow.offsetMin = new Vector2(16f, DockActionsBottom);
            btnRow.offsetMax = new Vector2(-16f, DockActionsBottom + DockActionsHeight);

            Button finishBtn = InspectionUiFactory.MakeButton("BtnPpeFinish", btnRow, PpeStrings.BtnFinish,
                InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen, 28f, FinishCheckNow, out _);
            InspectionUiFactory.Stretch((RectTransform)finishBtn.transform);

            TextMeshProUGUI disc = InspectionUiFactory.MakeText("FooterDisclaimer", bottomPanel, PpeStrings.Disclaimer,
                16f, InspectionUiFactory.ColMuted, TextAlignmentOptions.Center, FontStyles.Normal, true);
            disc.rectTransform.anchorMin = new Vector2(0f, 0f);
            disc.rectTransform.anchorMax = new Vector2(1f, 0f);
            disc.rectTransform.pivot = new Vector2(0.5f, 0f);
            disc.rectTransform.offsetMin = new Vector2(12f, DockFooterBottom);
            disc.rectTransform.offsetMax = new Vector2(-12f, DockFooterBottom + DockFooterHeight);

            ppeHudRoot.SetActive(false);

            Image errDim = InspectionUiFactory.MakeImage("PpeErrorPanel", safeAreaParent, new Color(0f, 0f, 0f, 0.85f), true);
            InspectionUiFactory.Stretch(errDim.rectTransform);
            errorRoot = errDim.gameObject;
            RectTransform errBox = InspectionUiFactory.MakeBorderedPanel("ErrBox", errorRoot.transform,
                InspectionUiFactory.ColRed, InspectionUiFactory.ColCard, 3f, true);
            errBox.anchorMin = new Vector2(0.5f, 0.5f);
            errBox.anchorMax = new Vector2(0.5f, 0.5f);
            errBox.pivot = new Vector2(0.5f, 0.5f);
            errBox.sizeDelta = new Vector2(860f, 440f);
            errorMessageText = InspectionUiFactory.MakeText("ErrMsg", errBox, string.Empty, 26f,
                InspectionUiFactory.ColText, TextAlignmentOptions.Center, FontStyles.Bold, true);
            errorMessageText.rectTransform.anchorMin = new Vector2(0f, 0f);
            errorMessageText.rectTransform.anchorMax = new Vector2(1f, 1f);
            errorMessageText.rectTransform.offsetMin = new Vector2(36f, 168f);
            errorMessageText.rectTransform.offsetMax = new Vector2(-36f, -32f);

            Button errBackBtn = InspectionUiFactory.MakeButton("BtnPpeErrBack", errBox, PpeStrings.BtnBack,
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColAmber, 28f, () =>
                {
                    StopPpeMode();
                    onExitToSelector?.Invoke();
                }, out _);
            RectTransform ebRT = (RectTransform)errBackBtn.transform;
            ebRT.anchorMin = new Vector2(0.5f, 0f); ebRT.anchorMax = new Vector2(0.5f, 0f);
            ebRT.pivot = new Vector2(0.5f, 0f);
            ebRT.anchoredPosition = new Vector2(0f, 24f);
            ebRT.sizeDelta = new Vector2(360f, InspectionUiFactory.MinTouchSize);
            errorRoot.SetActive(false);

            reportScreen = new PpeReportScreen(safeAreaParent, RetryCheck, () =>
            {
                StopPpeMode();
                onExitToSelector?.Invoke();
            }, () =>
            {
                StopPpeMode();
                onMainMenu?.Invoke();
            });
        }
    }
}
