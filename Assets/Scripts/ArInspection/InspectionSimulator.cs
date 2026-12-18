#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Editor and Development-build simulation overlay for testing image/QR triggers, seeded defects,
    /// and session JSON inspection without a physical camera. Compiled out of release builds.
    /// </summary>
    public sealed class InspectionSimulator : MonoBehaviour
    {
        private enum DefectOverrideMode
        {
            Auto = 0,
            ForceOn = 1,
            ForceOff = 2
        }

        private ArInspectionHub ownerHub;
        private RectTransform safeAreaParent;
        private bool initialized;

        private Button cornerToggleBtn;
        private GameObject panelRoot;
        private TextMeshProUGUI triggerBtnLabel;
        private TextMeshProUGUI defectBtnLabel;
        private TextMeshProUGUI statusText;
        private RectTransform itemListContent;

        private bool useQrTrigger;
        private DefectOverrideMode defectMode = DefectOverrideMode.Auto;
        private bool threeFingerArmed = true;

        public void Initialize(ArInspectionHub hub, RectTransform safeArea)
        {
            if (initialized) return;
            ownerHub = hub;
            safeAreaParent = safeArea;
            BuildSimulatorUi();
            initialized = true;
        }

        private void Update()
        {
            if (!initialized) return;

            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
                TogglePanel();

            if (Touchscreen.current != null)
            {
                int pressedCount = 0;
                var touches = Touchscreen.current.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    if (touches[i].press.isPressed)
                        pressedCount++;
                }

                if (pressedCount >= 3 && threeFingerArmed)
                {
                    threeFingerArmed = false;
                    TogglePanel();
                }
                else if (pressedCount == 0)
                {
                    threeFingerArmed = true;
                }
            }
        }

        private void TogglePanel()
        {
            if (panelRoot == null) return;
            bool next = !panelRoot.activeSelf;
            panelRoot.SetActive(next);
            if (next)
                RefreshStatus("Ready (" + ownerHub.CurrentMode + ")");
        }

        private void CycleTrigger()
        {
            useQrTrigger = !useQrTrigger;
            if (triggerBtnLabel != null)
                triggerBtnLabel.text = useQrTrigger ? "TRIGGER: QR" : "TRIGGER: IMAGE";
        }

        private void CycleDefectMode()
        {
            defectMode = (DefectOverrideMode)(((int)defectMode + 1) % 3);
            if (defectBtnLabel != null)
            {
                switch (defectMode)
                {
                    case DefectOverrideMode.Auto: defectBtnLabel.text = "DEFECT: AUTO"; break;
                    case DefectOverrideMode.ForceOn: defectBtnLabel.text = "DEFECT: FORCE ON"; break;
                    case DefectOverrideMode.ForceOff: defectBtnLabel.text = "DEFECT: FORCE OFF"; break;
                }
            }
        }

        private void TriggerSimulatedItem(InspectionItem item)
        {
            if (ownerHub == null || item == null) return;

            if (ownerHub.CurrentMode != ArScanMode.Inspection && ownerHub.CurrentMode != ArScanMode.QrScan)
            {
                RefreshStatus("Pick INSPECTION or QR mode first.");
                ownerHub.ShowToast("Simulator: enter INSPECTION or QR mode first.", 2.2f);
                return;
            }

            bool? forceDefect = null;
            if (defectMode == DefectOverrideMode.ForceOn) forceDefect = true;
            else if (defectMode == DefectOverrideMode.ForceOff) forceDefect = false;

            string trigger = useQrTrigger ? "qr" : "image";
            bool started = ownerHub.TriggerItem(item.id, trigger, forceDefect);
            if (started)
            {
                RefreshStatus("Triggered: " + item.title + " (" + trigger + ")");
                if (panelRoot != null) panelRoot.SetActive(false);
            }
            else
            {
                RefreshStatus("Busy (close active item or report first).");
            }
        }

        private void PrintSessionJson()
        {
            if (ownerHub == null) return;
            try
            {
                InspectionReportSummary summary = ownerHub.Engine.BuildReportSummary();
                InspectionHistorySummary hist = ownerHub.Engine.ToHistorySummary(summary);
                string json = JsonUtility.ToJson(hist, true);
                Debug.Log("[ArInspection][Sim] Current Session JSON:\n" + json);
                RefreshStatus("Session JSON printed to Console (" + summary.itemsInspected + " items).");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArInspection][Sim] Failed serializing session JSON: " + ex.Message);
                RefreshStatus("Error building session JSON.");
            }
        }

        private void RefreshStatus(string msg)
        {
            if (statusText != null)
                statusText.text = msg;
        }

        private void BuildSimulatorUi()
        {
            // Small bottom-left corner toggle button
            cornerToggleBtn = InspectionUiFactory.MakeButton("BtnSimToggle", safeAreaParent, "SIM",
                new Color(0.18f, 0.14f, 0.05f, 0.88f), InspectionUiFactory.ColAmber, 22f, TogglePanel, out _);
            RectTransform btnRT = (RectTransform)cornerToggleBtn.transform;
            btnRT.anchorMin = new Vector2(0f, 0f);
            btnRT.anchorMax = new Vector2(0f, 0f);
            btnRT.pivot = new Vector2(0f, 0f);
            btnRT.anchoredPosition = new Vector2(18f, 18f);
            btnRT.sizeDelta = new Vector2(120f, 72f);

            // Overlay simulator panel
            Image dim = InspectionUiFactory.MakeImage("SimulatorModal", safeAreaParent, new Color(0f, 0f, 0f, 0.78f), true);
            InspectionUiFactory.Stretch(dim.rectTransform);
            panelRoot = dim.gameObject;

            RectTransform card = InspectionUiFactory.MakeBorderedPanel("SimCard", panelRoot.transform,
                InspectionUiFactory.ColAmber, InspectionUiFactory.ColPanel, 3f, true);
            InspectionUiFactory.Stretch(card, 36f);

            TextMeshProUGUI title = InspectionUiFactory.MakeText("SimTitle", card,
                "AR INSPECTION SIMULATOR (DEV / EDITOR)", 30f, InspectionUiFactory.ColAmber,
                TextAlignmentOptions.Left, FontStyles.Bold, true);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(24f, -84f);
            title.rectTransform.offsetMax = new Vector2(-180f, -18f);

            Button closeBtn = InspectionUiFactory.MakeButton("BtnSimClose", card, "CLOSE",
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColBorder, 24f, () => panelRoot.SetActive(false), out _);
            RectTransform cRT = (RectTransform)closeBtn.transform;
            cRT.anchorMin = new Vector2(1f, 1f);
            cRT.anchorMax = new Vector2(1f, 1f);
            cRT.pivot = new Vector2(1f, 1f);
            cRT.anchoredPosition = new Vector2(-18f, -16f);
            cRT.sizeDelta = new Vector2(150f, 72f);

            // Controls row (Trigger, Defect, Dump JSON)
            RectTransform ctrlRow = InspectionUiFactory.MakeRect("SimControls", card);
            ctrlRow.anchorMin = new Vector2(0f, 1f);
            ctrlRow.anchorMax = new Vector2(1f, 1f);
            ctrlRow.pivot = new Vector2(0.5f, 1f);
            ctrlRow.offsetMin = new Vector2(24f, -200f);
            ctrlRow.offsetMax = new Vector2(-24f, -100f);

            HorizontalLayoutGroup hlg = ctrlRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            InspectionUiFactory.MakeButton("BtnSimTrigger", ctrlRow, "TRIGGER: IMAGE",
                InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan, 22f, CycleTrigger, out triggerBtnLabel);
            InspectionUiFactory.MakeButton("BtnSimDefect", ctrlRow, "DEFECT: AUTO",
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColAmber, 22f, CycleDefectMode, out defectBtnLabel);
            InspectionUiFactory.MakeButton("BtnSimJson", ctrlRow, "LOG SESSION JSON",
                InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen, 22f, PrintSessionJson, out _);

            statusText = InspectionUiFactory.MakeText("SimStatus", card, "Tap any item below to simulate scan.",
                23f, InspectionUiFactory.ColMuted, TextAlignmentOptions.Left, FontStyles.Italic, true);
            statusText.rectTransform.anchorMin = new Vector2(0f, 1f);
            statusText.rectTransform.anchorMax = new Vector2(1f, 1f);
            statusText.rectTransform.offsetMin = new Vector2(24f, -252f);
            statusText.rectTransform.offsetMax = new Vector2(-24f, -208f);

            // Scrollable item list
            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("SimItemScroll", card, out itemListContent, 12f, 14);
            RectTransform sRT = (RectTransform)scroll.transform;
            sRT.anchorMin = new Vector2(0f, 0f);
            sRT.anchorMax = new Vector2(1f, 1f);
            sRT.offsetMin = new Vector2(20f, 20f);
            sRT.offsetMax = new Vector2(-20f, -260f);

            PopulateItemButtons();
            panelRoot.SetActive(false);
        }

        private void PopulateItemButtons()
        {
            if (itemListContent == null || ownerHub == null) return;
            CatalogLoadResult cat = ownerHub.Catalog;
            if (cat == null || !cat.Loaded || cat.Catalog == null || cat.Catalog.items == null)
            {
                TextMeshProUGUI empty = InspectionUiFactory.MakeText("NoCat", itemListContent,
                    "Catalog unavailable.", 24f, InspectionUiFactory.ColRed, TextAlignmentOptions.Center, FontStyles.Bold, true);
                InspectionUiFactory.AddLayoutElement(empty.gameObject, 80f, 80f);
                return;
            }

            InspectionItem[] items = cat.Catalog.items;
            for (int i = 0; i < items.Length; i++)
            {
                InspectionItem captured = items[i];
                if (captured == null) continue;
                string tags = string.IsNullOrEmpty(captured.imageName) ? "QR-only" : captured.imageName;
                string label = captured.title + "   <color=#94A3B8>[" + captured.id + " | " + tags + "]</color>";
                Button btn = InspectionUiFactory.MakeButton("SimItem_" + captured.id, itemListContent, label,
                    InspectionUiFactory.ColSubCard, InspectionUiFactory.ColBorder, 23f,
                    () => TriggerSimulatedItem(captured), out TextMeshProUGUI tmp);
                tmp.alignment = TextAlignmentOptions.MidlineLeft;
                InspectionUiFactory.AddLayoutElement(btn.gameObject, 96f, 102f);
            }
        }
    }
}
#endif
