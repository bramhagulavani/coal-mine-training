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
        private const float QuestionTimeLimit = 30f;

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
        private float questionTimeRemaining;
        private int questionSecondsShown = -1;
        private bool questionTimerActive;

        private Canvas hubCanvas;
        private CanvasScaler hubScaler;
        private RectTransform safeAreaRT;
        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;

        private ArModeSelector modeSelector;
        private InspectionReportScreen reportScreen;

        private Button persistentModeBtn;

        private GameObject inspectionHudRoot;
        private TextMeshProUGUI hudStatsText;
        private TextMeshProUGUI hudPromptText;
        private GameObject toastPanel;
        private TextMeshProUGUI toastLabel;
        private float toastRemaining;

        private GameObject flowRoot;
        private RectTransform flowCardRT;
        private float flowCardWidth = -1f;
        private float flowCardHeight = -1f;
        private TextMeshProUGUI flowStepTag;
        private TextMeshProUGUI flowCategoryTag;
        private TextMeshProUGUI flowTriggerTag;
        private TextMeshProUGUI flowTitleText;
        private TextMeshProUGUI flowBodyText;
        private RectTransform flowScrollRT;
        private RectTransform flowListContent;
        private GameObject flowCardActions;
        private GameObject flowDecisionActions;
        private GameObject flowResultActions;
        private Button flowNextBtn;
        private TextMeshProUGUI flowNextLabel;
        private Image flowCardBorder;
        private GameObject flowTimerBar;
        private GameObject flowTimerChip;
        private Image flowTimerChipBorder;
        private Image flowTimerFill;
        private TextMeshProUGUI flowTimerText;

        private GameObject confirmRoot;
        private TextMeshProUGUI confirmMessageText;
        private Action confirmOnYes;

        public Func<bool> OnEnterQrModeHook;
        public Action OnExitQrModeHook;
        public Action<bool> OnFlowVisibilityChanged;
        private QrScannerController qrScanner;
        private CoalMineVR.ArInspection.Ppe.PpeModeController ppeController;

        public CatalogLoadResult Catalog => catalogResult;
        public InspectionEngine Engine => engine;
        public ArScanMode CurrentMode => currentMode;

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

        private void Initialize(ImageTargetHandler owner)
        {
            Instance = this;
            ownerHandler = owner;
            trackedImageManager = owner.trackedImageManager != null
                ? owner.trackedImageManager
                : FindAnyObjectByType<ARTrackedImageManager>();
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
                UpdateFlowCardLayout();
                if (flowRoot != null && flowRoot.activeSelf) LayoutFlowBody();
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

            if (questionTimerActive && engine.CurrentStep == ItemFlowStep.Question && flowRoot != null && flowRoot.activeSelf)
            {
                questionTimeRemaining -= Time.unscaledDeltaTime;
                if (questionTimeRemaining <= 0f)
                {
                    questionTimeRemaining = 0f;
                    questionTimerActive = false;
                    OnQuestionTimeout();
                }
                else
                {
                    RefreshQuestionTimerUi();
                }
            }
        }

        private void StartQuestionTimer()
        {
            questionTimeRemaining = QuestionTimeLimit;
            questionSecondsShown = -1;
            questionTimerActive = true;
            if (flowTimerBar != null) flowTimerBar.SetActive(true);
            if (flowTimerChip != null) flowTimerChip.SetActive(true);
            RefreshQuestionTimerUi();
        }

        private void StopQuestionTimer()
        {
            questionTimerActive = false;
            questionSecondsShown = -1;
            if (flowTimerBar != null) flowTimerBar.SetActive(false);
            if (flowTimerChip != null) flowTimerChip.SetActive(false);
            if (flowTimerText != null) flowTimerText.text = string.Empty;
        }

        private void RefreshQuestionTimerUi()
        {
            int secs = Mathf.CeilToInt(questionTimeRemaining);
            Color timerCol = questionTimeRemaining <= 10f
                ? InspectionUiFactory.ColRed
                : (questionTimeRemaining <= 20f ? InspectionUiFactory.ColAmber : InspectionUiFactory.ColGreen);

            if (flowTimerText != null && secs != questionSecondsShown)
            {
                questionSecondsShown = secs;
                flowTimerText.text = "TIME  " + secs + "s";
                flowTimerText.color = timerCol;
            }
            if (flowTimerChipBorder != null)
                flowTimerChipBorder.color = timerCol;
            if (flowTimerFill != null)
            {
                flowTimerFill.fillAmount = Mathf.Clamp01(questionTimeRemaining / QuestionTimeLimit);
                flowTimerFill.color = timerCol;
            }
        }

        private void OnQuestionTimeout()
        {
            StopQuestionTimer();
            SessionItemEntry entry = engine.SubmitAnswerTimeout();
            if (entry != null)
            {
                InspectionStorage.AppendItemLog(entry.record);
                RefreshInspectionHud();
                ShowToast(InspectionStrings.ReportTimeUp, 2.0f);
            }
            RenderFlowStep();
        }

        private void OnDisable()
        {
            ExitQrIfActive();
            if (ppeController != null) ppeController.StopPpeMode();
            RestoreTrackedImageManager();
        }

        private void OnDestroy()
        {
            ExitQrIfActive();
            if (ppeController != null) ppeController.StopPpeMode();
            RestoreTrackedImageManager();
            if (Instance == this) Instance = null;
        }

        private void EnterModeSelector()
        {
            ExitQrIfActive();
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
                PlacePersistentModeButton(true);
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
            PlacePersistentModeButton(false);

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

        private bool HandleTrackedImage(ARTrackedImage img)
        {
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
            ActiveItemPresentation pres = engine.ActivePresentation;
            RenderFlowStep();
            string title = pres != null && pres.item != null ? pres.item.title : string.Empty;
            ShowToast(string.IsNullOrEmpty(title)
                ? InspectionStrings.TargetScannedToast
                : InspectionStrings.TargetScannedToast + ": " + title, 2.2f);
            return true;
        }

        private bool HandleBackPressed()
        {
            if (currentMode == ArScanMode.QuickScan)
                return false;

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

        private void RenderFlowStep()
        {
            ActiveItemPresentation pres = engine.ActivePresentation;
            if (pres == null || flowRoot == null)
            {
                HideFlow();
                return;
            }

            ClearFlowList();
            StopQuestionTimer();
            flowCardActions.SetActive(false);
            flowDecisionActions.SetActive(false);
            flowResultActions.SetActive(false);
            flowCardBorder.color = InspectionUiFactory.ColBorder;

            flowTitleText.text = pres.item.title;
            flowCategoryTag.text = string.IsNullOrEmpty(pres.item.category) ? "EQUIPMENT" : pres.item.category.ToUpperInvariant();
            if (flowTriggerTag != null) flowTriggerTag.gameObject.SetActive(false);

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
                    StartQuestionTimer();
                    ShowToast(InspectionStrings.QuestionReadyToast, 1.8f);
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
            float cardW = CurrentFlowCardWidth();
            for (int i = 0; i < pres.checks.Count; i++)
            {
                PresentedCheck chk = pres.checks[i];
                RectTransform row = InspectionUiFactory.MakeBorderedPanel("CheckRow_" + i, flowListContent,
                    InspectionUiFactory.ColBorder, InspectionUiFactory.ColSubCard, 2f, false);

                TextMeshProUGUI txt = InspectionUiFactory.MakeText("CheckTxt", row,
                    "<color=#38BDF8><b>" + chk.label + ":</b></color>  " + chk.text,
                    25f, InspectionUiFactory.ColText, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true);
                txt.fontSizeMin = 20f;
                txt.fontSizeMax = 25f;
                txt.lineSpacing = 4f;
                txt.overflowMode = TextOverflowModes.Overflow;
                InspectionUiFactory.Stretch(txt.rectTransform, 14f);

                float pref = InspectionUiFactory.MeasureTextHeight(txt, txt.text, Mathf.Max(160f, cardW - 80f));
                float rowH = Mathf.Max(108f, pref + 34f);
                InspectionUiFactory.AddLayoutElement(row.gameObject, rowH, rowH);
            }
        }

        private void PopulateQuestionOptions(ActiveItemPresentation pres)
        {
            float cardW = CurrentFlowCardWidth();
            for (int i = 0; i < pres.shuffledOptions.Length; i++)
            {
                int slot = i;
                string optText = (char)('A' + i) + ".  " + pres.shuffledOptions[i];
                Button btn = InspectionUiFactory.MakeButton("OptionBtn_" + i, flowListContent, optText,
                    InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan, 28f, () => OnQuestionOptionPicked(slot), out TextMeshProUGUI lbl);
                lbl.alignment = TextAlignmentOptions.MidlineLeft;
                lbl.fontStyle = FontStyles.Normal;
                lbl.fontSizeMax = 28f;
                lbl.fontSizeMin = 22f;
                lbl.lineSpacing = 4f;
                lbl.overflowMode = TextOverflowModes.Overflow;
                lbl.rectTransform.offsetMin = new Vector2(26f, 12f);
                lbl.rectTransform.offsetMax = new Vector2(-20f, -12f);

                float pref = InspectionUiFactory.MeasureTextHeight(lbl, optText, Mathf.Max(140f, cardW - 100f));
                float rowH = Mathf.Max(InspectionUiFactory.MinTouchSize, pref + 42f);
                InspectionUiFactory.AddLayoutElement(btn.gameObject, rowH, rowH);
            }
        }

        private float CurrentFlowCardWidth()
        {
            if (flowCardWidth > 0f) return flowCardWidth;
            if (flowCardRT != null && flowCardRT.rect.width > 100f) return flowCardRT.rect.width;
            return 940f;
        }

        private void LayoutFlowBody()
        {
            if (flowBodyText == null || flowScrollRT == null) return;
            float bodyW = Mathf.Max(200f, CurrentFlowCardWidth() - 48f);
            string value = flowBodyText.text ?? string.Empty;
            float pref = string.IsNullOrEmpty(value) ? 0f : InspectionUiFactory.MeasureTextHeight(flowBodyText, value, bodyW);
            float bodyH = Mathf.Clamp(pref + 10f, 96f, 340f);
            flowBodyText.rectTransform.offsetMin = new Vector2(24f, -168f - bodyH);
            flowBodyText.rectTransform.offsetMax = new Vector2(-24f, -168f);
            flowScrollRT.offsetMax = new Vector2(-18f, -(168f + bodyH + 8f));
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
            TextMeshProUGUI expTxt = InspectionUiFactory.MakeText("ExpText", expBox,
                "<color=#FBBF24><b>" + InspectionStrings.ExplanationHeader + "</b></color>\n" + pres.question.explanation,
                25f, InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            expTxt.fontSizeMin = 20f;
            expTxt.fontSizeMax = 25f;
            expTxt.lineSpacing = 4f;
            expTxt.overflowMode = TextOverflowModes.Overflow;
            InspectionUiFactory.Stretch(expTxt.rectTransform, 16f);
            float expPref = InspectionUiFactory.MeasureTextHeight(expTxt, expTxt.text, Mathf.Max(160f, CurrentFlowCardWidth() - 84f));
            float expH = Mathf.Max(150f, expPref + 38f);
            InspectionUiFactory.AddLayoutElement(expBox.gameObject, expH, expH);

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
            StopQuestionTimer();
            ActiveItemPresentation pres = engine.ActivePresentation;
            if (pres == null || pres.question == null) return;

            // Brief colour feedback (green = correct, red = picked but wrong) before showing the result.
            int correctIndex = pres.question.correctIndex;
            if (flowListContent != null)
            {
                for (int i = 0; i < flowListContent.childCount; i++)
                {
                    Button b = flowListContent.GetChild(i).GetComponent<Button>();
                    if (b == null) continue;
                    b.interactable = false;
                    Color fb = i == correctIndex
                        ? InspectionUiFactory.ColGreen
                        : (i == slot ? InspectionUiFactory.ColRed : InspectionUiFactory.ColBorder);
                    Image borderImg = b.targetGraphic as Image;
                    if (borderImg != null) borderImg.color = fb;
                    Transform fill = b.transform.Find("Fill");
                    Image fillImg = fill != null ? fill.GetComponent<Image>() : null;
                    if (fillImg != null)
                        fillImg.color = new Color(fb.r * 0.28f, fb.g * 0.28f, fb.b * 0.28f, 1f);
                }
            }

            StartCoroutine(SubmitAnswerAfterFeedback(slot));
        }

        private System.Collections.IEnumerator SubmitAnswerAfterFeedback(int slot)
        {
            yield return new WaitForSecondsRealtime(0.35f);
            if (engine.CurrentStep != ItemFlowStep.Question) yield break;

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
            UpdateFlowCardLayout();
            LayoutFlowBody();
            if (flowRoot != null) flowRoot.SetActive(true);
            if (persistentModeBtn != null) persistentModeBtn.gameObject.SetActive(false);
            OnFlowVisibilityChanged?.Invoke(true);
        }

        private void UpdateFlowCardLayout()
        {
            if (flowCardRT == null || safeAreaRT == null) return;
            float safeW = safeAreaRT.rect.width;
            float safeH = safeAreaRT.rect.height;
            if (safeW < 100f || safeH < 100f) return;

            float width = Mathf.Clamp(safeW - 64f, 340f, 1000f);
            float height = Mathf.Clamp(safeH * 0.58f, 640f, 1040f);
            height = Mathf.Min(height, safeH - 24f);
            if (Mathf.Abs(width - flowCardWidth) < 0.5f && Mathf.Abs(height - flowCardHeight) < 0.5f) return;

            flowCardWidth = width;
            flowCardHeight = height;
            flowCardRT.sizeDelta = new Vector2(width, height);
            flowCardRT.anchoredPosition = new Vector2(0f, 6f);
        }

        private void HideFlow()
        {
            StopQuestionTimer();
            if (flowRoot != null) flowRoot.SetActive(false);
            if (persistentModeBtn != null && (currentMode == ArScanMode.Inspection || currentMode == ArScanMode.QrScan) &&
                reportScreen != null && !reportScreen.IsVisible)
                persistentModeBtn.gameObject.SetActive(true);
            OnFlowVisibilityChanged?.Invoke(false);
        }

        private void PlacePersistentModeButton(bool quickScanTopRow)
        {
            if (persistentModeBtn == null) return;
            RectTransform rt = (RectTransform)persistentModeBtn.transform;
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            if (quickScanTopRow)
            {
                rt.anchoredPosition = new Vector2(-14f, -14f);
                rt.sizeDelta = new Vector2(156f, 84f);
            }
            else
            {
                rt.anchoredPosition = new Vector2(-18f, -170f);
                rt.sizeDelta = new Vector2(160f, 96f);
            }
        }

        private void ClearFlowList()
        {
            if (flowListContent == null) return;
            for (int i = flowListContent.childCount - 1; i >= 0; i--)
                Destroy(flowListContent.GetChild(i).gameObject);
        }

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
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColCyan, 26f, RequestModeChange, out _);
            PlacePersistentModeButton(false);
            persistentModeBtn.gameObject.SetActive(false);
        }

        private void BuildInspectionHud()
        {
            inspectionHudRoot = InspectionUiFactory.MakeRect("InspectionHUD", safeAreaRT).gameObject;
            InspectionUiFactory.Stretch((RectTransform)inspectionHudRoot.transform);

            RectTransform topBar = InspectionUiFactory.MakeBorderedPanel("TopBar", inspectionHudRoot.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColPanel, 2f, false);
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.offsetMin = new Vector2(16f, -146f);
            topBar.offsetMax = new Vector2(-16f, -16f);

            hudStatsText = InspectionUiFactory.MakeText("StatsText", topBar, "INSPECTED: 0   |   SCORE: 0 / 0",
                26f, InspectionUiFactory.ColText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true);
            hudStatsText.fontSizeMin = 20f;
            hudStatsText.fontSizeMax = 26f;
            hudStatsText.rectTransform.anchorMin = new Vector2(0f, 0f);
            hudStatsText.rectTransform.anchorMax = new Vector2(1f, 1f);
            hudStatsText.rectTransform.offsetMin = new Vector2(20f, 8f);
            hudStatsText.rectTransform.offsetMax = new Vector2(-336f, -8f);

            Button finishBtn = InspectionUiFactory.MakeButton("BtnFinishInspection", topBar, InspectionStrings.BtnFinishInspection,
                InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen, 24f, FinishInspectionSession, out _);
            RectTransform fRT = (RectTransform)finishBtn.transform;
            fRT.anchorMin = new Vector2(1f, 0.5f);
            fRT.anchorMax = new Vector2(1f, 0.5f);
            fRT.pivot = new Vector2(1f, 0.5f);
            fRT.anchoredPosition = new Vector2(-12f, 0f);
            fRT.sizeDelta = new Vector2(304f, InspectionUiFactory.MinTouchSize);

            hudPromptText = InspectionUiFactory.MakeText("PromptText", inspectionHudRoot.transform, InspectionStrings.PromptPointCamera,
                27f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            hudPromptText.fontSizeMin = 22f;
            hudPromptText.fontSizeMax = 27f;
            hudPromptText.rectTransform.anchorMin = new Vector2(0f, 0f);
            hudPromptText.rectTransform.anchorMax = new Vector2(1f, 0f);
            hudPromptText.rectTransform.pivot = new Vector2(0.5f, 0f);
            hudPromptText.rectTransform.offsetMin = new Vector2(24f, 40f);
            hudPromptText.rectTransform.offsetMax = new Vector2(-24f, 118f);

            inspectionHudRoot.SetActive(false);
        }

        private void BuildFlowModal()
        {
            Image dim = InspectionUiFactory.MakeImage("FlowModal", safeAreaRT, new Color(0f, 0f, 0f, 0.78f), true);
            InspectionUiFactory.Stretch(dim.rectTransform);
            flowRoot = dim.gameObject;

            RectTransform card = InspectionUiFactory.MakeBorderedPanel("FlowCard", flowRoot.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColCard, 3f, true);
            flowCardRT = card;
            card.anchorMin = new Vector2(0.5f, 0.5f);
            card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = new Vector2(0f, 6f);
            card.sizeDelta = new Vector2(940f, 980f);
            flowCardBorder = card.GetComponent<Image>();

            flowStepTag = InspectionUiFactory.MakeText("StepTag", card, string.Empty, 23f,
                InspectionUiFactory.ColAmber, TextAlignmentOptions.Left, FontStyles.Bold, true);
            flowStepTag.fontSizeMin = 19f;
            flowStepTag.fontSizeMax = 23f;
            flowStepTag.rectTransform.anchorMin = new Vector2(0f, 1f);
            flowStepTag.rectTransform.anchorMax = new Vector2(1f, 1f);
            flowStepTag.rectTransform.offsetMin = new Vector2(24f, -48f);
            flowStepTag.rectTransform.offsetMax = new Vector2(-200f, -16f);

            flowCategoryTag = InspectionUiFactory.MakeText("CatTag", card, string.Empty, 21f,
                InspectionUiFactory.ColCyan, TextAlignmentOptions.Left, FontStyles.Bold, true);
            flowCategoryTag.fontSizeMin = 15f;
            flowCategoryTag.fontSizeMax = 21f;
            flowCategoryTag.rectTransform.anchorMin = new Vector2(0f, 1f);
            flowCategoryTag.rectTransform.anchorMax = new Vector2(1f, 1f);
            flowCategoryTag.rectTransform.offsetMin = new Vector2(24f, -146f);
            flowCategoryTag.rectTransform.offsetMax = new Vector2(-24f, -116f);

            // Prominent countdown chip in the top-right corner.
            RectTransform timerChip = InspectionUiFactory.MakeBorderedPanel("TimerChip", card,
                InspectionUiFactory.ColGreen, new Color(0.10f, 0.14f, 0.20f, 0.96f), 2f, false);
            timerChip.anchorMin = new Vector2(1f, 1f);
            timerChip.anchorMax = new Vector2(1f, 1f);
            timerChip.pivot = new Vector2(1f, 1f);
            timerChip.anchoredPosition = new Vector2(-16f, -8f);
            timerChip.sizeDelta = new Vector2(176f, 52f);
            flowTimerChip = timerChip.gameObject;
            flowTimerChipBorder = timerChip.GetComponent<Image>();
            flowTimerChip.SetActive(false);

            flowTimerText = InspectionUiFactory.MakeText("TimerText", timerChip, string.Empty, 24f,
                InspectionUiFactory.ColGreen, TextAlignmentOptions.Center, FontStyles.Bold, true);
            flowTimerText.enableAutoSizing = true;
            flowTimerText.fontSizeMin = 19f;
            flowTimerText.fontSizeMax = 24f;
            InspectionUiFactory.Stretch(flowTimerText.rectTransform, 6f);

            flowTitleText = InspectionUiFactory.MakeText("ItemTitle", card, string.Empty, 36f,
                Color.white, TextAlignmentOptions.Left, FontStyles.Bold, true);
            flowTitleText.fontSizeMin = 28f;
            flowTitleText.fontSizeMax = 36f;
            flowTitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            flowTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            flowTitleText.rectTransform.offsetMin = new Vector2(24f, -114f);
            flowTitleText.rectTransform.offsetMax = new Vector2(-200f, -58f);

            flowTriggerTag = InspectionUiFactory.MakeText("TriggerTag", card, string.Empty, 21f,
                InspectionUiFactory.ColMuted, TextAlignmentOptions.Left, FontStyles.Bold, true);
            flowTriggerTag.gameObject.SetActive(false);

            flowBodyText = InspectionUiFactory.MakeText("BodyText", card, string.Empty, 28f,
                InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            flowBodyText.fontSizeMin = 22f;
            flowBodyText.fontSizeMax = 28f;
            flowBodyText.lineSpacing = 4f;
            flowBodyText.overflowMode = TextOverflowModes.Overflow;
            flowBodyText.rectTransform.anchorMin = new Vector2(0f, 1f);
            flowBodyText.rectTransform.anchorMax = new Vector2(1f, 1f);
            flowBodyText.rectTransform.offsetMin = new Vector2(24f, -320f);
            flowBodyText.rectTransform.offsetMax = new Vector2(-24f, -168f);

            RectTransform timerBg = InspectionUiFactory.MakeBorderedPanel("TimerBar", card,
                InspectionUiFactory.ColBorder, new Color(0.12f, 0.16f, 0.22f, 0.95f), 2f, false);
            timerBg.anchorMin = new Vector2(0f, 1f);
            timerBg.anchorMax = new Vector2(1f, 1f);
            timerBg.pivot = new Vector2(0.5f, 1f);
            timerBg.offsetMin = new Vector2(24f, -162f);
            timerBg.offsetMax = new Vector2(-24f, -152f);
            flowTimerFill = InspectionUiFactory.MakeImage("TimerFill", timerBg, InspectionUiFactory.ColAmber, false);
            flowTimerFill.type = Image.Type.Filled;
            flowTimerFill.fillMethod = Image.FillMethod.Horizontal;
            flowTimerFill.fillAmount = 1f;
            InspectionUiFactory.Stretch(flowTimerFill.rectTransform, 1f);
            flowTimerBar = timerBg.gameObject;
            flowTimerBar.SetActive(false);

            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("FlowScroll", card, out flowListContent, 12f, 8);
            RectTransform scrollRT = (RectTransform)scroll.transform;
            flowScrollRT = scrollRT;
            scrollRT.anchorMin = new Vector2(0f, 0f);
            scrollRT.anchorMax = new Vector2(1f, 1f);
            scrollRT.offsetMin = new Vector2(18f, 168f);
            scrollRT.offsetMax = new Vector2(-18f, -326f);

            RectTransform actionArea = InspectionUiFactory.MakeRect("ActionArea", card);
            actionArea.anchorMin = new Vector2(0f, 0f);
            actionArea.anchorMax = new Vector2(1f, 0f);
            actionArea.pivot = new Vector2(0.5f, 0f);
            actionArea.offsetMin = new Vector2(24f, 24f);
            actionArea.offsetMax = new Vector2(-24f, 152f);

            flowCardActions = InspectionUiFactory.MakeRect("CardActions", actionArea).gameObject;
            InspectionUiFactory.Stretch((RectTransform)flowCardActions.transform);
            Button contBtn = InspectionUiFactory.MakeButton("BtnCardContinue", flowCardActions.transform,
                InspectionStrings.BtnInspectDecide, InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan,
                28f, OnCardContinue, out _);
            InspectionUiFactory.Stretch((RectTransform)contBtn.transform);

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
                34f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            title.fontSizeMin = 26f;
            title.fontSizeMax = 34f;
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(24f, -84f);
            title.rectTransform.offsetMax = new Vector2(-24f, -24f);

            confirmMessageText = InspectionUiFactory.MakeText("ConfirmMsg", box, string.Empty, 28f,
                InspectionUiFactory.ColText, TextAlignmentOptions.Center, FontStyles.Normal, true);
            confirmMessageText.fontSizeMin = 21f;
            confirmMessageText.fontSizeMax = 28f;
            confirmMessageText.lineSpacing = 4f;
            confirmMessageText.rectTransform.anchorMin = new Vector2(0f, 0f);
            confirmMessageText.rectTransform.anchorMax = new Vector2(1f, 1f);
            confirmMessageText.rectTransform.offsetMin = new Vector2(32f, 168f);
            confirmMessageText.rectTransform.offsetMax = new Vector2(-32f, -96f);

            Button cancelBtn = InspectionUiFactory.MakeButton("BtnCancel", box, InspectionStrings.BtnCancel,
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColBorder, 28f, HideConfirm, out _);
            RectTransform cRT = (RectTransform)cancelBtn.transform;
            cRT.anchorMin = new Vector2(0f, 0f);
            cRT.anchorMax = new Vector2(0.49f, 0f);
            cRT.pivot = new Vector2(0f, 0f);
            cRT.offsetMin = new Vector2(24f, 24f);
            cRT.offsetMax = new Vector2(-8f, 24f + InspectionUiFactory.MinTouchSize);

            Button okBtn = InspectionUiFactory.MakeButton("BtnConfirm", box, InspectionStrings.BtnConfirm,
                InspectionUiFactory.ColRedBtn, InspectionUiFactory.ColRed, 28f, () =>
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
                InspectionUiFactory.ColAmber, new Color(0.06f, 0.09f, 0.14f, 1f), 2f, false);
            rt.anchorMin = new Vector2(0.05f, 0f);
            rt.anchorMax = new Vector2(0.95f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 138f);
            rt.sizeDelta = new Vector2(0f, 84f);

            toastLabel = InspectionUiFactory.MakeText("ToastLabel", rt, string.Empty, 26f,
                Color.white, TextAlignmentOptions.Center, FontStyles.Bold, true);
            toastLabel.fontSizeMin = 20f;
            toastLabel.fontSizeMax = 26f;
            InspectionUiFactory.Stretch(toastLabel.rectTransform, 12f);
            toastPanel = rt.gameObject;
            toastPanel.SetActive(false);
        }
    }
}
