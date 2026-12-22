using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using TMPro;

namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Scene coordinator for ARMode: manages mode selection, image/QR routing, item inspection flow,
    /// reporting, storage, and BackendSync reporting while preserving Quick Scan behavior.
    /// </summary>
    public sealed class ArInspectionHub : MonoBehaviour
    {
        public const string PrefKeyTraineeId = "CMVR_TraineeId";
        private const float ImageDebounceSeconds = 3.0f;
        private const float QuickScanToastCooldown = 3.0f;
        private const float ResultMinReadSeconds = 2.0f;

        public static ArInspectionHub Instance { get; private set; }

        private ImageTargetHandler ownerHandler;
        private ARTrackedImageManager trackedImageManager;
        private GameObject classicHudCanvas;
        private CatalogLoadResult catalogResult;
        private readonly InspectionEngine engine = new InspectionEngine();

        private ArScanMode currentMode = ArScanMode.None;
        private readonly Dictionary<string, float> lastImageTriggerTimes = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private float nextQuickScanToastTime;
        private float resultWaitRemaining;

        // UI references
        private Canvas hubCanvas;
        private CanvasScaler hubScaler;
        private RectTransform safeAreaRT;
        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;

        private ArModeSelector modeSelector;
        private InspectionReportScreen reportScreen;

        // Persistent Mode button (visible in Quick Scan too)
        private Button persistentModeBtn;

        // Active Inspection HUD
        private GameObject inspectionHudRoot;
        private TextMeshProUGUI hudStatsText;
        private TextMeshProUGUI hudPromptText;
        private GameObject toastPanel;
        private TextMeshProUGUI toastLabel;
        private float toastRemaining;

        // Item Flow Modal
        private GameObject flowRoot;
        private TextMeshProUGUI flowStepTag;
        private TextMeshProUGUI flowCategoryTag;
        private TextMeshProUGUI flowTriggerTag;
        private TextMeshProUGUI flowTitleText;
        private TextMeshProUGUI flowBodyText;
        private RectTransform flowListContent;
        private GameObject flowCardActions;
        private GameObject flowDecisionActions;
        private GameObject flowResultActions;
        private Button flowNextBtn;
        private TextMeshProUGUI flowNextLabel;
        private Image flowCardBorder;

        // Confirm Modal
        private GameObject confirmRoot;
        private TextMeshProUGUI confirmMessageText;
        private Action confirmOnYes;

        // Extension hooks for M5 (QR) and M6 (Simulator)
        public Func<bool> OnEnterQrModeHook;
        public Action OnExitQrModeHook;
        public Action<bool> OnFlowVisibilityChanged;
        private QrScannerController qrScanner;
        // [PPE]
        private CoalMineVR.ArInspection.Ppe.PpeModeController ppeController;

        public CatalogLoadResult Catalog => catalogResult;
        public InspectionEngine Engine => engine;
        public ArScanMode CurrentMode => currentMode;

        // ------------------------------------------------------------------
        //  Static Hooks for ImageTargetHandler.cs
        // ------------------------------------------------------------------
        public static ArInspectionHub Create(ImageTargetHandler owner)
        {
            if (owner == null) return null;
            if (Instance != null) return Instance;

            GameObject go = new GameObject("ArInspectionHub");
            ArInspectionHub hub = go.AddComponent<ArInspectionHub>();
            hub.Initialize(owner);
            return hub;
        }

        public static bool TryHandleTrackedImage(ARTrackedImage img)
        {
            if (Instance == null) return false;
            return Instance.HandleTrackedImage(img);
        }

        public static bool TryHandleBack()
        {
            if (Instance == null) return false;
            return Instance.HandleBackPressed();
        }

        // ------------------------------------------------------------------
        //  Lifecycle
        // ------------------------------------------------------------------
        private void Initialize(ImageTargetHandler owner)
        {
            Instance = this;
            ownerHandler = owner;
            trackedImageManager = owner.trackedImageManager != null
                ? owner.trackedImageManager
                : FindFirstObjectByType<ARTrackedImageManager>();
            classicHudCanvas = GameObject.Find("ARScannerHUDCanvas");

            catalogResult = InspectionCatalogLoader.Load();
            InspectionUiFactory.EnsureEventSystem();
            BuildUi();

            qrScanner = gameObject.AddComponent<QrScannerController>();
            qrScanner.Initialize(this, safeAreaRT, catalogResult);
            OnEnterQrModeHook = qrScanner.StartScanning;
            OnExitQrModeHook = qrScanner.StopScanning;
            OnFlowVisibilityChanged = qrScanner.SetFlowPaused;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            InspectionSimulator sim = gameObject.AddComponent<InspectionSimulator>();
            sim.Initialize(this, safeAreaRT);
#endif

            // [PPE]
            ppeController = gameObject.AddComponent<CoalMineVR.ArInspection.Ppe.PpeModeController>();
            ppeController.Initialize(this, hubCanvas, safeAreaRT, EnterModeSelector, LoadMainMenu);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            CoalMineVR.ArInspection.Ppe.PpeSimulator ppeSim = gameObject.AddComponent<CoalMineVR.ArInspection.Ppe.PpeSimulator>();
            ppeSim.Initialize(ppeController, safeAreaRT);
#endif

            EnterModeSelector();
            if (!catalogResult.Loaded)
                ShowToast(InspectionStrings.CatalogFallbackBanner, 4.0f);
        }

        private void Update()
        {
            if (safeAreaRT != null && (Screen.safeArea != lastSafeArea || Screen.width != lastScreenSize.x || Screen.height != lastScreenSize.y))
            {
                lastSafeArea = Screen.safeArea;
                lastScreenSize = new Vector2Int(Screen.width, Screen.height);
                InspectionUiFactory.ApplySafeArea(safeAreaRT);
            }

            if (toastRemaining > 0f && toastPanel != null)
            {
                toastRemaining -= Time.unscaledDeltaTime;
                if (toastRemaining <= 0f) toastPanel.SetActive(false);
            }

            if (resultWaitRemaining > 0f && engine.CurrentStep == ItemFlowStep.Result && flowNextBtn != null)
            {
                resultWaitRemaining -= Time.unscaledDeltaTime;
                if (resultWaitRemaining <= 0f)
                {
                    resultWaitRemaining = 0f;
                    flowNextBtn.interactable = true;
                    if (flowNextLabel != null) flowNextLabel.text = InspectionStrings.BtnNext;
                }
                else if (flowNextLabel != null)
                {
                    flowNextLabel.text = InspectionStrings.BtnNext + " (" + Mathf.CeilToInt(resultWaitRemaining) + "s)";
                }
            }
        }

        private void OnDisable()
        {
            ExitQrIfActive();
            // [PPE]
            if (ppeController != null) ppeController.StopPpeMode();
            RestoreTrackedImageManager();
        }

        private void OnDestroy()
        {
            ExitQrIfActive();
            // [PPE]
            if (ppeController != null) ppeController.StopPpeMode();
            RestoreTrackedImageManager();
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------
        //  Mode Routing
        // ------------------------------------------------------------------
        private void EnterModeSelector()
        {
            ExitQrIfActive();
            // [PPE]
            if (ppeController != null) ppeController.StopPpeMode();
            RestoreTrackedImageManager();
            engine.CloseActiveItem();
            HideAllOverlays();

            currentMode = ArScanMode.None;
            SetClassicHudActive(false);
            if (persistentModeBtn != null) persistentModeBtn.gameObject.SetActive(false);
            modeSelector.Show(catalogResult.Loaded);
        }

        private void OnModeSelected(ArScanMode mode)
        {
            if (mode == ArScanMode.None) return;

            // [PPE]
            if (mode == ArScanMode.Ppe)
            {
                modeSelector.Hide();
                reportScreen.Hide();
                HideFlow();
                ExitQrIfActive();
                SetTrackedImageManagerEnabled(false);
                SetClassicHudActive(false);
                if (inspectionHudRoot != null) inspectionHudRoot.SetActive(false);
                if (persistentModeBtn != null) persistentModeBtn.gameObject.SetActive(false);
                currentMode = ArScanMode.Ppe;
                if (ppeController != null) ppeController.StartPpeMode();
                return;
            }

            if (mode != ArScanMode.QuickScan && !catalogResult.Loaded)
            {
                ShowToast(InspectionStrings.CatalogFallbackBanner, 3.0f);
                return;
            }

            modeSelector.Hide();
            reportScreen.Hide();
            HideFlow();

            if (mode == ArScanMode.QuickScan)
            {
                ExitQrIfActive();
                RestoreTrackedImageManager();
                currentMode = ArScanMode.QuickScan;
                if (inspectionHudRoot != null) inspectionHudRoot.SetActive(false);
                SetClassicHudActive(true);
                if (persistentModeBtn != null) persistentModeBtn.gameObject.SetActive(true);
                return;
            }

            SetClassicHudActive(false);
            StartInspectionSession(mode);
        }

        private void StartInspectionSession(ArScanMode mode)
        {
            lastImageTriggerTimes.Clear();
            string traineeId = PlayerPrefs.GetString(PrefKeyTraineeId, "EMP-1042").Trim();
            if (string.IsNullOrEmpty(traineeId)) traineeId = "EMP-1042";

            try
            {
                BackendSync sync = BackendSync.EnsureInstance();
                if (sync != null)
                {
                    sync.traineeId = traineeId;
                    sync.EnsureActiveSession("AR_PPE_INSPECTION", "AR", "AR Equipment Inspection");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArInspection] Failed starting BackendSync session: " + ex.Message);
            }

            engine.StartSession(catalogResult, mode, traineeId);
            currentMode = mode;

            if (mode == ArScanMode.QrScan)
            {
                SetTrackedImageManagerEnabled(false);
                if (inspectionHudRoot != null) inspectionHudRoot.SetActive(true);
                if (hudPromptText != null) hudPromptText.gameObject.SetActive(false);
                if (persistentModeBtn != null) persistentModeBtn.gameObject.SetActive(true);

                bool qrReady = OnEnterQrModeHook == null || OnEnterQrModeHook();
                if (!qrReady)
                {
                    if (hudPromptText != null) hudPromptText.gameObject.SetActive(false);
                }
            }
            else
            {
                ExitQrIfActive();
                RestoreTrackedImageManager();
                if (inspectionHudRoot != null) inspectionHudRoot.SetActive(true);
                if (hudPromptText != null)
                {
                    hudPromptText.text = InspectionStrings.PromptPointCamera;
                    hudPromptText.gameObject.SetActive(true);
                }
                if (persistentModeBtn != null) persistentModeBtn.gameObject.SetActive(true);
            }

            RefreshInspectionHud();
        }

        private void ExitQrIfActive()
        {
            try
            {
                OnExitQrModeHook?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArInspection] Error exiting QR mode: " + ex.Message);
            }
        }

        private void SetTrackedImageManagerEnabled(bool enabled)
        {
            if (trackedImageManager != null && trackedImageManager.enabled != enabled)
                trackedImageManager.enabled = enabled;
        }

        private void RestoreTrackedImageManager()
        {
            SetTrackedImageManagerEnabled(true);
        }

        private void SetClassicHudActive(bool active)
        {
            if (classicHudCanvas != null && classicHudCanvas.activeSelf != active)
                classicHudCanvas.SetActive(active);
        }

        private void HideAllOverlays()
        {
            if (inspectionHudRoot != null) inspectionHudRoot.SetActive(false);
            if (flowRoot != null) flowRoot.SetActive(false);
            if (confirmRoot != null) confirmRoot.SetActive(false);
            if (reportScreen != null) reportScreen.Hide();
            if (modeSelector != null) modeSelector.Hide();
        }

        // ------------------------------------------------------------------
        //  Tracked Image & QR Trigger Handling
        // ------------------------------------------------------------------
        private bool HandleTrackedImage(ARTrackedImage img)
        {
            // [PPE]
            if (currentMode == ArScanMode.Ppe) return true;

            if (!catalogResult.Loaded) return false;

            if (currentMode == ArScanMode.None || currentMode == ArScanMode.QrScan)
                return true;

            if (currentMode == ArScanMode.QuickScan)
            {
                if (img == null) return false;
                InspectionItem item = catalogResult.FindByImageName(img.referenceImage.name);
                if (item != null && !InspectionCatalogLoader.IsClassicItemId(item.id))
                {
                    if (img.trackingState == TrackingState.Tracking && Time.unscaledTime >= nextQuickScanToastTime)
                    {
                        nextQuickScanToastTime = Time.unscaledTime + QuickScanToastCooldown;
                        ShowToast(InspectionStrings.QuickScanNewTargetToast, 2.5f);
                    }
                    return true;
                }
                return false;
            }

            if (currentMode == ArScanMode.Inspection)
            {
                if (img == null || img.trackingState != TrackingState.Tracking) return true;
                if (engine.IsFlowOpen || reportScreen.IsVisible || (confirmRoot != null && confirmRoot.activeSelf))
                    return true;

                InspectionItem item = ResolveInspectionImage(img.referenceImage.name);
                if (item == null) return true;

                float lastTime;
                if (lastImageTriggerTimes.TryGetValue(item.id, out lastTime) &&
                    Time.unscaledTime - lastTime < ImageDebounceSeconds)
                {
                    return true;
                }
                lastImageTriggerTimes[item.id] = Time.unscaledTime;

                TriggerItem(item.id, "image");
                return true;
            }

            return false;
        }

        private InspectionItem ResolveInspectionImage(string rawName)
        {
            if (string.IsNullOrEmpty(rawName) || catalogResult == null) return null;

            // 1. Exact normalized match first
            InspectionItem item = catalogResult.FindByImageName(rawName);
            if (item != null) return item;

            // 2. Fallback to classic ResolveKey rules for the 6 legacy items
            string n = rawName.ToLowerInvariant();
            if (n.Contains("detector") || n.Contains("methane")) return catalogResult.FindById("gas_detector");
            if (n.Contains("helmet")) return catalogResult.FindById("helmet");
            if (n.Contains("mask") || n.Contains("respirator")) return catalogResult.FindById("mask");
            if (n.Contains("danger")) return catalogResult.FindById("danger_sign");
            if (n.Contains("roof") || n.Contains("fragile")) return catalogResult.FindById("roof_sign");
            if (n.Contains("escape") || n.Contains("exit")) return catalogResult.FindById("escape_route");
            return null;
        }

        public bool TriggerItem(string itemId, string trigger, bool? forceDefect = null)
        {
            if (currentMode != ArScanMode.Inspection && currentMode != ArScanMode.QrScan) return false;
            if (engine.IsFlowOpen || reportScreen.IsVisible) return false;

            if (!engine.BeginItem(itemId, trigger, forceDefect)) return false;
            RenderFlowStep();
            return true;
        }

        // ------------------------------------------------------------------
        //  Back & Mode Button Handling
        // ------------------------------------------------------------------
        private bool HandleBackPressed()
        {
            if (currentMode == ArScanMode.QuickScan)
                return false;

            // [PPE]
            if (currentMode == ArScanMode.Ppe && ppeController != null && ppeController.HandleBackPressed())
                return true;

            if (confirmRoot != null && confirmRoot.activeSelf)
            {
                HideConfirm();
                return true;
            }

            if (reportScreen != null && reportScreen.IsVisible)
            {
                OnReportDone();
                return true;
            }

            if (currentMode == ArScanMode.None)
            {
                LoadMainMenu();
                return true;
            }

            RequestModeChange();
            return true;
        }

        public void ReturnToModeSelectorFromQrError()
        {
            EnterModeSelector();
        }

        private void RequestModeChange()
        {
            if (currentMode == ArScanMode.QuickScan || engine.ItemsInspectedCount == 0)
            {
                EnterModeSelector();
                return;
            }

            ShowConfirm(InspectionStrings.ConfirmModeSwitch, EnterModeSelector);
        }

        private void LoadMainMenu()
        {
            ExitQrIfActive();
            // [PPE]
            if (ppeController != null) ppeController.StopPpeMode();
            RestoreTrackedImageManager();

            string menuScene = ownerHandler != null && !string.IsNullOrEmpty(ownerHandler.mainMenuSceneName)
                ? ownerHandler.mainMenuSceneName
                : "MainMenu";

            if (Application.CanStreamedLevelBeLoaded(menuScene))
                SceneManager.LoadScene(menuScene);
            else
                Debug.LogError("[ArInspection] Scene '" + menuScene + "' is not in Build Profiles.");
        }

        // ------------------------------------------------------------------
        //  Item Flow Rendering & Actions
        // ------------------------------------------------------------------
        private void RenderFlowStep()
        {
            ActiveItemPresentation pres = engine.ActivePresentation;
            if (pres == null || flowRoot == null)
            {
                HideFlow();
                return;
            }

            ClearFlowList();
            flowCardActions.SetActive(false);
            flowDecisionActions.SetActive(false);
            flowResultActions.SetActive(false);
            flowCardBorder.color = InspectionUiFactory.ColBorder;

            flowTitleText.text = pres.item.title;
            flowCategoryTag.text = string.IsNullOrEmpty(pres.item.category) ? "EQUIPMENT" : pres.item.category.ToUpperInvariant();
            flowTriggerTag.text = InspectionStrings.FormatTriggerBadge(pres.trigger);

            if (pres.alreadyInspected)
            {
                flowStepTag.text = InspectionStrings.AlreadyInspectedTitle;
                flowBodyText.text = InspectionStrings.AlreadyInspectedBody;
                flowCardBorder.color = InspectionUiFactory.ColAmber;
                flowCardActions.SetActive(true);
                ShowFlow();
                return;
            }

            switch (engine.CurrentStep)
            {
                case ItemFlowStep.Card:
                    flowStepTag.text = InspectionStrings.StepCardTag;
                    flowBodyText.text = pres.item.description;
                    PopulateChecksList(pres);
                    flowCardActions.SetActive(true);
                    break;

                case ItemFlowStep.Decision:
                    flowStepTag.text = InspectionStrings.StepDecisionTag;
                    flowBodyText.text = InspectionStrings.DecisionPrompt;
                    PopulateChecksList(pres);
                    flowDecisionActions.SetActive(true);
                    break;

                case ItemFlowStep.Question:
                    flowStepTag.text = InspectionStrings.StepQuestionTag;
                    flowBodyText.text = "<b>" + pres.question.prompt + "</b>";
                    PopulateQuestionOptions(pres);
                    break;

                case ItemFlowStep.Result:
                    flowStepTag.text = InspectionStrings.StepResultTag;
                    RenderResultStep(pres);
                    break;
            }

            ShowFlow();
        }

        private void PopulateChecksList(ActiveItemPresentation pres)
        {
            for (int i = 0; i < pres.checks.Count; i++)
            {
                PresentedCheck chk = pres.checks[i];
                RectTransform row = InspectionUiFactory.MakeBorderedPanel("CheckRow_" + i, flowListContent,
                    InspectionUiFactory.ColBorder, InspectionUiFactory.ColSubCard, 2f, false);
                InspectionUiFactory.AddLayoutElement(row.gameObject, 110f, 128f);

                TextMeshProUGUI txt = InspectionUiFactory.MakeText("CheckTxt", row,
                    "<color=#38BDF8><b>" + chk.label + ":</b></color>  " + chk.text,
                    24f, InspectionUiFactory.ColText, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true);
                InspectionUiFactory.Stretch(txt.rectTransform, 14f);
            }
        }

        private void PopulateQuestionOptions(ActiveItemPresentation pres)
        {
            for (int i = 0; i < pres.shuffledOptions.Length; i++)
            {
                int slot = i;
                string optText = (char)('A' + i) + ".  " + pres.shuffledOptions[i];
                Button btn = InspectionUiFactory.MakeButton("OptionBtn_" + i, flowListContent, optText,
                    InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan, 25f, () => OnQuestionOptionPicked(slot), out TextMeshProUGUI lbl);
                lbl.alignment = TextAlignmentOptions.MidlineLeft;
                InspectionUiFactory.AddLayoutElement(btn.gameObject, InspectionUiFactory.MinTouchSize, 136f);
            }
        }

        private void RenderResultStep(ActiveItemPresentation pres)
        {
            string decLine;
            if (pres.criticalMiss)
            {
                flowCardBorder.color = InspectionUiFactory.ColRed;
                decLine = "<color=#EB4D4B><b>" + InspectionStrings.OutcomeCriticalMiss + "</b></color>";
            }
            else if (pres.falseReject)
            {
                flowCardBorder.color = InspectionUiFactory.ColAmber;
                decLine = "<color=#FBBF24><b>" + InspectionStrings.OutcomeFalseReject + "</b></color>";
            }
            else
            {
                flowCardBorder.color = InspectionUiFactory.ColGreen;
                decLine = "<color=#2ED573><b>" + InspectionStrings.OutcomeDecisionCorrect + "</b></color>";
            }

            string quizLine = pres.answerCorrect
                ? "<color=#2ED573><b>" + InspectionStrings.OutcomeQuizCorrect + "</b></color>"
                : "<color=#F87171><b>" + InspectionStrings.OutcomeQuizIncorrect + "</b></color>\nCorrect answer: <b>" +
                  pres.question.options[pres.question.correctIndex] + "</b>";

            string ptsLine = "<color=#38BDF8><b>" + InspectionStrings.FormatPointsAwarded(pres.earnedPoints, pres.maxPoints) + "</b></color>";

            flowBodyText.text = decLine + "\n\n" + quizLine + "\n\n" + ptsLine;

            RectTransform expBox = InspectionUiFactory.MakeBorderedPanel("ExplanationBox", flowListContent,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColSubCard, 2f, false);
            InspectionUiFactory.AddLayoutElement(expBox.gameObject, 180f, 220f);
            TextMeshProUGUI expTxt = InspectionUiFactory.MakeText("ExpText", expBox,
                "<color=#FBBF24><b>" + InspectionStrings.ExplanationHeader + "</b></color>\n" + pres.question.explanation,
                24f, InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            InspectionUiFactory.Stretch(expTxt.rectTransform, 16f);

            flowResultActions.SetActive(true);
            resultWaitRemaining = ResultMinReadSeconds;
            flowNextBtn.interactable = false;
            if (flowNextLabel != null) flowNextLabel.text = InspectionStrings.BtnNext + " (2s)";
        }

        private void OnCardContinue()
        {
            engine.AdvanceFromCard();
            if (!engine.IsFlowOpen)
                HideFlow();
            else
                RenderFlowStep();
        }

        private void OnDecisionSelected(ItemDecision decision)
        {
            engine.SubmitDecision(decision);
            RenderFlowStep();
        }

        private void OnQuestionOptionPicked(int slot)
        {
            SessionItemEntry entry = engine.SubmitAnswer(slot);
            if (entry != null)
            {
                InspectionStorage.AppendItemLog(entry.record);
                RefreshInspectionHud();
            }
            RenderFlowStep();
        }

        private void OnResultNext()
        {
            engine.CloseActiveItem();
            HideFlow();
            RefreshInspectionHud();
        }

        private void ShowFlow()
        {
            if (flowRoot != null) flowRoot.SetActive(true);
            OnFlowVisibilityChanged?.Invoke(true);
        }

        private void HideFlow()
        {
            if (flowRoot != null) flowRoot.SetActive(false);
            OnFlowVisibilityChanged?.Invoke(false);
        }

        private void ClearFlowList()
        {
            if (flowListContent == null) return;
            for (int i = flowListContent.childCount - 1; i >= 0; i--)
                Destroy(flowListContent.GetChild(i).gameObject);
        }

        // ------------------------------------------------------------------
        //  Session Finish, Report & BackendSync
        // ------------------------------------------------------------------
        private void FinishInspectionSession()
        {
            if (engine.IsFlowOpen) return;

            ExitQrIfActive();
            RestoreTrackedImageManager();

            InspectionReportSummary report = engine.BuildReportSummary();
            InspectionStorage.AppendHistorySummary(engine.ToHistorySummary(report));
            SyncSessionToBackend(report);

            if (inspectionHudRoot != null) inspectionHudRoot.SetActive(false);
            if (persistentModeBtn != null) persistentModeBtn.gameObject.SetActive(false);
            reportScreen.Show(report);
        }

        private void SyncSessionToBackend(InspectionReportSummary report)
        {
            if (report == null || engine.BackendSynced) return;
            engine.BackendSynced = true;

            try
            {
                BackendSync sync = BackendSync.Instance != null ? BackendSync.Instance : BackendSync.EnsureInstance();
                if (sync == null) return;

                sync.EnsureActiveSession("AR_PPE_INSPECTION", "AR", "AR Equipment Inspection");

                for (int i = 0; i < report.items.Count; i++)
                {
                    SessionItemEntry entry = report.items[i];
                    if (entry.record.critical)
                    {
                        sync.LogEvent("inspection", "critical_miss", entry.itemTitle,
                            "Defective item accepted during pre-shift inspection (" + entry.record.trigger + ").",
                            "warning", 0);
                    }
                }

                string verdictTag = report.passed ? "PASS" : "FAIL";
                string summaryDetail =
                    "Verdict=" + verdictTag +
                    " | Mode=" + report.mode +
                    " | Items=" + report.itemsInspected + "/" + report.minItemsForPass +
                    " | Score=" + report.earnedPoints + "/" + report.possiblePoints + " (" + report.percent + "%)" +
                    " | CriticalMisses=" + report.criticalMissTitles.Count +
                    " | FalseRejects=" + report.falseRejectTitles.Count;
                if (!report.passed && report.passFailReasons.Count > 0)
                    summaryDetail += " | Reasons=" + string.Join("; ", report.passFailReasons);

                sync.LogEvent("inspection", "summary", "Pre-Shift Inspection " + verdictTag,
                    summaryDetail, report.passed ? "info" : "warning", report.earnedPoints);

                sync.SaveAndSyncScore(report.earnedPoints, report.possiblePoints);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArInspection] BackendSync failed (offline data preserved): " + ex.Message);
            }
        }

        private void OnReportDone()
        {
            reportScreen.Hide();
            EnterModeSelector();
        }

        private void RefreshInspectionHud()
        {
            if (hudStatsText == null) return;
            int count = engine.ItemsInspectedCount;
            int earned = 0;
            int possible = 0;
            for (int i = 0; i < engine.CompletedEntries.Count; i++)
            {
                earned += engine.CompletedEntries[i].record.points;
                possible += engine.CompletedEntries[i].maxPoints;
            }
            hudStatsText.text = InspectionStrings.FormatHudCount(count) + "   |   " +
                                InspectionStrings.FormatHudScore(earned, possible);
        }

        // ------------------------------------------------------------------
        //  Toast & Confirm Dialog
        // ------------------------------------------------------------------
        public void ShowToast(string msg, float seconds = 2.5f)
        {
            if (toastPanel == null || toastLabel == null) return;
            toastLabel.text = msg;
            toastRemaining = seconds;
            toastPanel.SetActive(true);
        }

        private void ShowConfirm(string message, Action onYes)
        {
            if (confirmRoot == null) return;
            confirmMessageText.text = message;
            confirmOnYes = onYes;
            confirmRoot.SetActive(true);
        }

        private void HideConfirm()
        {
            if (confirmRoot != null) confirmRoot.SetActive(false);
            confirmOnYes = null;
        }

        // ------------------------------------------------------------------
        //  UI Construction
        // ------------------------------------------------------------------
        private void BuildUi()
        {
            hubCanvas = InspectionUiFactory.CreateOverlayCanvas("ArInspectionCanvas", 50, out hubScaler, out safeAreaRT);
            lastSafeArea = Screen.safeArea;
            lastScreenSize = new Vector2Int(Screen.width, Screen.height);

            BuildInspectionHud();
            BuildFlowModal();
            BuildConfirmModal();
            BuildToastBanner();

            modeSelector = new ArModeSelector(safeAreaRT, OnModeSelected, LoadMainMenu);
            reportScreen = new InspectionReportScreen(safeAreaRT, OnReportDone, LoadMainMenu);

            // Small persistent Mode button on top layer (used in Quick Scan, Inspection, and QR)
            persistentModeBtn = InspectionUiFactory.MakeButton("BtnPersistentMode", safeAreaRT, InspectionStrings.BtnMode,
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColCyan, 24f, RequestModeChange, out _);
            RectTransform pmRT = (RectTransform)persistentModeBtn.transform;
            pmRT.anchorMin = new Vector2(1f, 1f);
            pmRT.anchorMax = new Vector2(1f, 1f);
            pmRT.pivot = new Vector2(1f, 1f);
            pmRT.anchoredPosition = new Vector2(-18f, -196f);
            pmRT.sizeDelta = new Vector2(170f, InspectionUiFactory.MinTouchSize);
            persistentModeBtn.gameObject.SetActive(false);
        }

        private void BuildInspectionHud()
        {
            inspectionHudRoot = InspectionUiFactory.MakeRect("InspectionHUD", safeAreaRT).gameObject;
            InspectionUiFactory.Stretch((RectTransform)inspectionHudRoot.transform);

            // Top bar
            RectTransform topBar = InspectionUiFactory.MakeBorderedPanel("TopBar", inspectionHudRoot.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColPanel, 2f, false);
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.offsetMin = new Vector2(18f, -162f);
            topBar.offsetMax = new Vector2(-18f, -16f);

            hudStatsText = InspectionUiFactory.MakeText("StatsText", topBar, "INSPECTED: 0   |   SCORE: 0 / 0",
                26f, InspectionUiFactory.ColText, TextAlignmentOptions.Left, FontStyles.Bold, true);
            hudStatsText.rectTransform.anchorMin = new Vector2(0f, 0f);
            hudStatsText.rectTransform.anchorMax = new Vector2(1f, 1f);
            hudStatsText.rectTransform.offsetMin = new Vector2(22f, 12f);
            hudStatsText.rectTransform.offsetMax = new Vector2(-360f, -12f);

            Button finishBtn = InspectionUiFactory.MakeButton("BtnFinishInspection", topBar, InspectionStrings.BtnFinishInspection,
                InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen, 22f, FinishInspectionSession, out _);
            RectTransform fRT = (RectTransform)finishBtn.transform;
            fRT.anchorMin = new Vector2(1f, 0.5f);
            fRT.anchorMax = new Vector2(1f, 0.5f);
            fRT.pivot = new Vector2(1f, 0.5f);
            fRT.anchoredPosition = new Vector2(-16f, 0f);
            fRT.sizeDelta = new Vector2(320f, InspectionUiFactory.MinTouchSize);

            // Bottom prompt pill (image mode)
            hudPromptText = InspectionUiFactory.MakeText("PromptText", inspectionHudRoot.transform, InspectionStrings.PromptPointCamera,
                26f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            hudPromptText.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            hudPromptText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            hudPromptText.rectTransform.pivot = new Vector2(0.5f, 0f);
            hudPromptText.rectTransform.anchoredPosition = new Vector2(0f, 44f);
            hudPromptText.rectTransform.sizeDelta = new Vector2(920f, 76f);

            inspectionHudRoot.SetActive(false);
        }

        private void BuildFlowModal()
        {
            Image dim = InspectionUiFactory.MakeImage("FlowModal", safeAreaRT, new Color(0f, 0f, 0f, 0.78f), true);
            InspectionUiFactory.Stretch(dim.rectTransform);
            flowRoot = dim.gameObject;

            RectTransform card = InspectionUiFactory.MakeBorderedPanel("FlowCard", flowRoot.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColCard, 3f, true);
            card.anchorMin = new Vector2(0.04f, 0.05f);
            card.anchorMax = new Vector2(0.96f, 0.95f);
            card.offsetMin = Vector2.zero;
            card.offsetMax = Vector2.zero;
            flowCardBorder = card.GetComponent<Image>();

            // Top tags row
            flowStepTag = InspectionUiFactory.MakeText("StepTag", card, string.Empty, 21f,
                InspectionUiFactory.ColAmber, TextAlignmentOptions.Left, FontStyles.Bold, true);
            flowStepTag.rectTransform.anchorMin = new Vector2(0f, 1f);
            flowStepTag.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            flowStepTag.rectTransform.offsetMin = new Vector2(24f, -48f);
            flowStepTag.rectTransform.offsetMax = new Vector2(-8f, -16f);

            flowCategoryTag = InspectionUiFactory.MakeText("CatTag", card, string.Empty, 20f,
                InspectionUiFactory.ColCyan, TextAlignmentOptions.Right, FontStyles.Bold, true);
            flowCategoryTag.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            flowCategoryTag.rectTransform.anchorMax = new Vector2(1f, 1f);
            flowCategoryTag.rectTransform.offsetMin = new Vector2(8f, -48f);
            flowCategoryTag.rectTransform.offsetMax = new Vector2(-24f, -16f);

            // Title + trigger badge
            flowTitleText = InspectionUiFactory.MakeText("ItemTitle", card, string.Empty, 34f,
                Color.white, TextAlignmentOptions.Left, FontStyles.Bold, true);
            flowTitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            flowTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            flowTitleText.rectTransform.offsetMin = new Vector2(24f, -108f);
            flowTitleText.rectTransform.offsetMax = new Vector2(-24f, -52f);

            flowTriggerTag = InspectionUiFactory.MakeText("TriggerTag", card, string.Empty, 19f,
                InspectionUiFactory.ColMuted, TextAlignmentOptions.Left, FontStyles.Bold, true);
            flowTriggerTag.rectTransform.anchorMin = new Vector2(0f, 1f);
            flowTriggerTag.rectTransform.anchorMax = new Vector2(1f, 1f);
            flowTriggerTag.rectTransform.offsetMin = new Vector2(24f, -140f);
            flowTriggerTag.rectTransform.offsetMax = new Vector2(-24f, -110f);

            // Prompt / description text
            flowBodyText = InspectionUiFactory.MakeText("BodyText", card, string.Empty, 25f,
                InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            flowBodyText.rectTransform.anchorMin = new Vector2(0f, 1f);
            flowBodyText.rectTransform.anchorMax = new Vector2(1f, 1f);
            flowBodyText.rectTransform.offsetMin = new Vector2(24f, -310f);
            flowBodyText.rectTransform.offsetMax = new Vector2(-24f, -148f);

            // Scrollable checks / options / explanation area
            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("FlowScroll", card, out flowListContent, 14f, 8);
            RectTransform scrollRT = (RectTransform)scroll.transform;
            scrollRT.anchorMin = new Vector2(0f, 0f);
            scrollRT.anchorMax = new Vector2(1f, 1f);
            scrollRT.offsetMin = new Vector2(18f, 168f);
            scrollRT.offsetMax = new Vector2(-18f, -316f);

            // Bottom action containers (>= 120 px tall)
            RectTransform actionArea = InspectionUiFactory.MakeRect("ActionArea", card);
            actionArea.anchorMin = new Vector2(0f, 0f);
            actionArea.anchorMax = new Vector2(1f, 0f);
            actionArea.pivot = new Vector2(0.5f, 0f);
            actionArea.offsetMin = new Vector2(24f, 24f);
            actionArea.offsetMax = new Vector2(-24f, 152f);

            // Card continue
            flowCardActions = InspectionUiFactory.MakeRect("CardActions", actionArea).gameObject;
            InspectionUiFactory.Stretch((RectTransform)flowCardActions.transform);
            Button contBtn = InspectionUiFactory.MakeButton("BtnCardContinue", flowCardActions.transform,
                InspectionStrings.BtnInspectDecide, InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan,
                28f, OnCardContinue, out _);
            InspectionUiFactory.Stretch((RectTransform)contBtn.transform);

            // Decision Accept / Reject
            flowDecisionActions = InspectionUiFactory.MakeRect("DecisionActions", actionArea).gameObject;
            InspectionUiFactory.Stretch((RectTransform)flowDecisionActions.transform);
            Button accBtn = InspectionUiFactory.MakeButton("BtnAccept", flowDecisionActions.transform,
                InspectionStrings.BtnAccept, InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen,
                24f, () => OnDecisionSelected(ItemDecision.Accept), out _);
            RectTransform aRT = (RectTransform)accBtn.transform;
            aRT.anchorMin = new Vector2(0f, 0f);
            aRT.anchorMax = new Vector2(0.49f, 1f);
            aRT.offsetMin = Vector2.zero;
            aRT.offsetMax = new Vector2(-6f, 0f);

            Button rejBtn = InspectionUiFactory.MakeButton("BtnReject", flowDecisionActions.transform,
                InspectionStrings.BtnReject, InspectionUiFactory.ColRedBtn, InspectionUiFactory.ColRed,
                24f, () => OnDecisionSelected(ItemDecision.Reject), out _);
            RectTransform rRT = (RectTransform)rejBtn.transform;
            rRT.anchorMin = new Vector2(0.51f, 0f);
            rRT.anchorMax = new Vector2(1f, 1f);
            rRT.offsetMin = new Vector2(6f, 0f);
            rRT.offsetMax = Vector2.zero;

            // Result Next
            flowResultActions = InspectionUiFactory.MakeRect("ResultActions", actionArea).gameObject;
            InspectionUiFactory.Stretch((RectTransform)flowResultActions.transform);
            flowNextBtn = InspectionUiFactory.MakeButton("BtnResultNext", flowResultActions.transform,
                InspectionStrings.BtnNext, InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen,
                28f, OnResultNext, out flowNextLabel);
            InspectionUiFactory.Stretch((RectTransform)flowNextBtn.transform);

            flowRoot.SetActive(false);
        }

        private void BuildConfirmModal()
        {
            Image dim = InspectionUiFactory.MakeImage("ConfirmModal", safeAreaRT, new Color(0f, 0f, 0f, 0.78f), true);
            InspectionUiFactory.Stretch(dim.rectTransform);
            confirmRoot = dim.gameObject;

            RectTransform box = InspectionUiFactory.MakeBorderedPanel("ConfirmBox", confirmRoot.transform,
                InspectionUiFactory.ColAmber, InspectionUiFactory.ColCard, 3f, true);
            box.anchorMin = new Vector2(0.5f, 0.5f);
            box.anchorMax = new Vector2(0.5f, 0.5f);
            box.pivot = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(860f, 440f);

            TextMeshProUGUI title = InspectionUiFactory.MakeText("ConfirmTitle", box, InspectionStrings.ConfirmTitle,
                32f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(24f, -84f);
            title.rectTransform.offsetMax = new Vector2(-24f, -24f);

            confirmMessageText = InspectionUiFactory.MakeText("ConfirmMsg", box, string.Empty, 26f,
                InspectionUiFactory.ColText, TextAlignmentOptions.Center, FontStyles.Normal, true);
            confirmMessageText.rectTransform.anchorMin = new Vector2(0f, 0f);
            confirmMessageText.rectTransform.anchorMax = new Vector2(1f, 1f);
            confirmMessageText.rectTransform.offsetMin = new Vector2(32f, 168f);
            confirmMessageText.rectTransform.offsetMax = new Vector2(-32f, -96f);

            Button cancelBtn = InspectionUiFactory.MakeButton("BtnCancel", box, InspectionStrings.BtnCancel,
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColBorder, 26f, HideConfirm, out _);
            RectTransform cRT = (RectTransform)cancelBtn.transform;
            cRT.anchorMin = new Vector2(0f, 0f);
            cRT.anchorMax = new Vector2(0.49f, 0f);
            cRT.pivot = new Vector2(0f, 0f);
            cRT.offsetMin = new Vector2(24f, 24f);
            cRT.offsetMax = new Vector2(-8f, 24f + InspectionUiFactory.MinTouchSize);

            Button okBtn = InspectionUiFactory.MakeButton("BtnConfirm", box, InspectionStrings.BtnConfirm,
                InspectionUiFactory.ColRedBtn, InspectionUiFactory.ColRed, 26f, () =>
                {
                    Action cb = confirmOnYes;
                    HideConfirm();
                    cb?.Invoke();
                }, out _);
            RectTransform oRT = (RectTransform)okBtn.transform;
            oRT.anchorMin = new Vector2(0.51f, 0f);
            oRT.anchorMax = new Vector2(1f, 0f);
            oRT.pivot = new Vector2(1f, 0f);
            oRT.offsetMin = new Vector2(8f, 24f);
            oRT.offsetMax = new Vector2(-24f, 24f + InspectionUiFactory.MinTouchSize);

            confirmRoot.SetActive(false);
        }

        private void BuildToastBanner()
        {
            RectTransform rt = InspectionUiFactory.MakeBorderedPanel("ArInspectionToast", safeAreaRT,
                InspectionUiFactory.ColAmber, InspectionUiFactory.ColPanel, 2f, false);
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 150f);
            rt.sizeDelta = new Vector2(860f, 88f);

            toastLabel = InspectionUiFactory.MakeText("ToastLabel", rt, string.Empty, 25f,
                Color.white, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(toastLabel.rectTransform, 14f);
            toastPanel = rt.gameObject;
            toastPanel.SetActive(false);
        }
    }
}
