#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>
    /// Development and Editor simulator for PPE Check mode: injects scripted PPE scenarios
    /// (all present, missing helmet, flicker, two people, no person, timeout) through the real
    /// PpeComplianceEvaluator and UI without requiring a camera or ONNX model.
    /// </summary>
    public sealed class PpeSimulator : MonoBehaviour
    {
        private enum ScriptedScenario
        {
            None = 0,
            AllPresent = 1,
            MissingHelmet = 2,
            Flicker = 3,
            TwoPeople = 4,
            NoPerson = 5,
            Timeout = 6
        }

        private PpeModeController controller;
        private Button toggleBtn;
        private GameObject panelRoot;
        private TextMeshProUGUI statusText;

        private ScriptedScenario activeScenario = ScriptedScenario.None;
        private double simClock;
        private int stepCounter;
        private float nextTickTime;
        private readonly PpeDetection[] simDetections = new PpeDetection[8];

        public void Initialize(PpeModeController ppeController, RectTransform safeAreaParent)
        {
            controller = ppeController;
            BuildUi(safeAreaParent);
        }

        private void Update()
        {
            if (controller == null) return;

            bool modeOn = controller.IsActive && !controller.IsReportVisible;
            if (toggleBtn != null && toggleBtn.gameObject.activeSelf != modeOn)
                toggleBtn.gameObject.SetActive(modeOn);

            if (!modeOn)
            {
                if (activeScenario != ScriptedScenario.None)
                    activeScenario = ScriptedScenario.None;
                return;
            }

            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame && panelRoot != null)
                panelRoot.SetActive(!panelRoot.activeSelf);

            if (activeScenario == ScriptedScenario.None) return;

            if (Time.unscaledTime < nextTickTime) return;
            nextTickTime = Time.unscaledTime + 0.1f;

            simClock += 0.1;
            stepCounter++;
            RunScenarioStep();
        }

        private void RunScenarioStep()
        {
            int count = 0;
            Rect personMain = Rect.MinMaxRect(0.25f, 0.10f, 0.75f, 0.92f);

            switch (activeScenario)
            {
                case ScriptedScenario.AllPresent:
                    count = FillPersonWithGear(personMain, helmet: true, vest: true, boots: true);
                    break;

                case ScriptedScenario.MissingHelmet:
                    count = FillPersonWithGear(personMain, helmet: false, vest: true, boots: true);
                    break;

                case ScriptedScenario.Flicker:
                    bool helmetVisible = (stepCounter % 10) < 8; // 80% visible >= confirmCount 7
                    count = FillPersonWithGear(personMain, helmet: helmetVisible, vest: true, boots: true);
                    break;

                case ScriptedScenario.TwoPeople:
                    count = FillPersonWithGear(personMain, helmet: true, vest: true, boots: true);
                    // Add smaller second person in corner (should be ignored)
                    simDetections[count++] = MakeDet(0, "person", 0.85f, Rect.MinMaxRect(0.02f, 0.35f, 0.22f, 0.80f));
                    break;

                case ScriptedScenario.NoPerson:
                    count = 0;
                    break;

                case ScriptedScenario.Timeout:
                    simClock += 15.0; // Fast-forward simulated clock past 60s
                    count = FillPersonWithGear(personMain, helmet: true, vest: false, boots: true);
                    break;
            }

            controller.InjectSimulatedFrame(simDetections, count, simClock);
            if (controller.IsReportVisible)
                activeScenario = ScriptedScenario.None;
        }

        private int FillPersonWithGear(Rect pBox, bool helmet, bool vest, bool boots)
        {
            int idx = 0;
            simDetections[idx++] = MakeDet(0, "person", 0.92f, pBox);
            if (helmet)
                simDetections[idx++] = MakeDet(1, "helmet", 0.88f, Rect.MinMaxRect(0.41f, 0.11f, 0.59f, 0.22f));
            if (vest)
                simDetections[idx++] = MakeDet(2, "vest", 0.85f, Rect.MinMaxRect(0.35f, 0.28f, 0.65f, 0.54f));
            if (boots)
                simDetections[idx++] = MakeDet(4, "boots", 0.82f, Rect.MinMaxRect(0.36f, 0.78f, 0.62f, 0.90f));
            return idx;
        }

        private static PpeDetection MakeDet(int cid, string cname, float conf, Rect normBox)
        {
            return new PpeDetection
            {
                classId = cid,
                className = cname,
                confidence = conf,
                normBox = normBox
            };
        }

        private void StartScenario(ScriptedScenario scenario)
        {
            if (controller == null) return;
            simClock = 0.0;
            stepCounter = 0;
            nextTickTime = 0f;
            activeScenario = scenario;
            controller.RestartFromSimulator(simClock);
            if (statusText != null) statusText.text = "Running scenario: " + scenario;
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void PrintLastSnapshotJson()
        {
            if (controller == null || controller.LastSnapshot == null)
            {
                Debug.Log("[PPE][Sim] No evaluation snapshot recorded yet.");
                return;
            }
            string json = JsonUtility.ToJson(controller.LastSnapshot, true);
            Debug.Log("[PPE][Sim] Last Snapshot JSON:\n" + json);
            if (statusText != null) statusText.text = "Logged snapshot JSON (" + controller.LastSnapshot.state + ").";
        }

        private void BuildUi(RectTransform safeAreaParent)
        {
            toggleBtn = InspectionUiFactory.MakeButton("BtnPpeSim", safeAreaParent, "PPE SIM",
                new Color(0.18f, 0.14f, 0.05f, 0.9f), InspectionUiFactory.ColAmber, 21f,
                () => panelRoot?.SetActive(!panelRoot.activeSelf), out _);
            RectTransform tRT = (RectTransform)toggleBtn.transform;
            tRT.anchorMin = new Vector2(0f, 1f);
            tRT.anchorMax = new Vector2(0f, 1f);
            tRT.pivot = new Vector2(0f, 1f);
            tRT.anchoredPosition = new Vector2(18f, -320f);
            tRT.sizeDelta = new Vector2(138f, 70f);
            toggleBtn.gameObject.SetActive(false);

            Image dim = InspectionUiFactory.MakeImage("PpeSimModal", safeAreaParent, new Color(0f, 0f, 0f, 0.78f), true);
            InspectionUiFactory.Stretch(dim.rectTransform);
            panelRoot = dim.gameObject;

            RectTransform card = InspectionUiFactory.MakeBorderedPanel("PpeSimCard", panelRoot.transform,
                InspectionUiFactory.ColAmber, InspectionUiFactory.ColPanel, 3f, true);
            InspectionUiFactory.Stretch(card, 40f);

            TextMeshProUGUI title = InspectionUiFactory.MakeText("Title", card, "PPE SIMULATOR (DEV)",
                30f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Left, FontStyles.Bold, true);
            title.rectTransform.anchorMin = new Vector2(0f, 1f); title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(24f, -84f); title.rectTransform.offsetMax = new Vector2(-180f, -18f);

            Button closeBtn = InspectionUiFactory.MakeButton("BtnClose", card, "CLOSE",
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColBorder, 24f, () => panelRoot.SetActive(false), out _);
            RectTransform cRT = (RectTransform)closeBtn.transform;
            cRT.anchorMin = new Vector2(1f, 1f); cRT.anchorMax = new Vector2(1f, 1f);
            cRT.pivot = new Vector2(1f, 1f);
            cRT.anchoredPosition = new Vector2(-18f, -16f); cRT.sizeDelta = new Vector2(150f, 72f);

            statusText = InspectionUiFactory.MakeText("SimStatus", card, "Pick a scripted scenario:",
                23f, InspectionUiFactory.ColMuted, TextAlignmentOptions.Left, FontStyles.Italic, true);
            statusText.rectTransform.anchorMin = new Vector2(0f, 1f); statusText.rectTransform.anchorMax = new Vector2(1f, 1f);
            statusText.rectTransform.offsetMin = new Vector2(24f, -142f); statusText.rectTransform.offsetMax = new Vector2(-24f, -94f);

            RectTransform content;
            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("SimScroll", card, out content, 12f, 16);
            RectTransform sRT = (RectTransform)scroll.transform;
            sRT.anchorMin = Vector2.zero; sRT.anchorMax = Vector2.one;
            sRT.offsetMin = new Vector2(18f, 18f); sRT.offsetMax = new Vector2(-18f, -150f);

            AddSimButton(content, "1. ALL PPE PRESENT (CLEARED)", () => StartScenario(ScriptedScenario.AllPresent), InspectionUiFactory.ColGreenBtn);
            AddSimButton(content, "2. MISSING HELMET (NOT CLEARED)", () => StartScenario(ScriptedScenario.MissingHelmet), InspectionUiFactory.ColRedBtn);
            AddSimButton(content, "3. FLICKER 80% (HYSTERESIS PASS)", () => StartScenario(ScriptedScenario.Flicker), InspectionUiFactory.ColCyanBtn);
            AddSimButton(content, "4. TWO PEOPLE (PICK LARGEST)", () => StartScenario(ScriptedScenario.TwoPeople), InspectionUiFactory.ColCyanBtn);
            AddSimButton(content, "5. NO PERSON (RESET AT 2s)", () => StartScenario(ScriptedScenario.NoPerson), InspectionUiFactory.ColMutedBtn);
            AddSimButton(content, "6. FAST TIMEOUT (NOT CLEARED)", () => StartScenario(ScriptedScenario.Timeout), InspectionUiFactory.ColRedBtn);
            AddSimButton(content, "TOGGLE RAW DETECTIONS", () => controller?.ToggleRawDetections(), InspectionUiFactory.ColMutedBtn);
            AddSimButton(content, "PRINT SNAPSHOT JSON", PrintLastSnapshotJson, InspectionUiFactory.ColAmber);

            panelRoot.SetActive(false);
        }

        private static void AddSimButton(Transform parent, string label, Action onClick, Color bg)
        {
            Button b = InspectionUiFactory.MakeButton("SimBtn", parent, label, bg, InspectionUiFactory.ColBorder, 24f, () => onClick?.Invoke(), out _);
            InspectionUiFactory.AddLayoutElement(b.gameObject, 96f, 102f);
        }
    }
}
#endif
