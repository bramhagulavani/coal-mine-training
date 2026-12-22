using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>
    /// Full-screen result view for PPE Check mode (PPE VERIFIED or NOT CLEARED).
    /// Uses basic-Latin status text only (OK / MISSING) and displays the training-aid disclaimer.
    /// </summary>
    public sealed class PpeReportScreen
    {
        private readonly GameObject root;
        private readonly Image verdictCardBorder;
        private readonly TextMeshProUGUI verdictBannerText;
        private readonly TextMeshProUGUI bootstrapTagText;
        private readonly TextMeshProUGUI metaText;
        private readonly TextMeshProUGUI disclaimerText;
        private readonly RectTransform listContent;

        public bool IsVisible => root != null && root.activeSelf;

        public PpeReportScreen(Transform safeParent, Action onRetry, Action onDone, Action onMainMenu)
        {
            Image bg = InspectionUiFactory.MakeImage("PpeReportScreen", safeParent, InspectionUiFactory.ColBg, true);
            InspectionUiFactory.Stretch(bg.rectTransform);
            root = bg.gameObject;

            RectTransform header = InspectionUiFactory.MakeBorderedPanel("PpeReportHeader", root.transform,
                InspectionUiFactory.ColGreen, InspectionUiFactory.ColPanel, 3f, false);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(20f, -200f);
            header.offsetMax = new Vector2(-20f, -16f);
            verdictCardBorder = header.GetComponent<Image>();

            verdictBannerText = InspectionUiFactory.MakeText("VerdictBanner", header, PpeStrings.VerdictVerified,
                44f, InspectionUiFactory.ColGreen, TextAlignmentOptions.Center, FontStyles.Bold, true);
            verdictBannerText.rectTransform.anchorMin = new Vector2(0f, 0.36f);
            verdictBannerText.rectTransform.anchorMax = new Vector2(1f, 1f);
            verdictBannerText.rectTransform.offsetMin = new Vector2(20f, 4f);
            verdictBannerText.rectTransform.offsetMax = new Vector2(-20f, -12f);

            bootstrapTagText = InspectionUiFactory.MakeText("BootstrapBadge", header, string.Empty,
                22f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            bootstrapTagText.rectTransform.anchorMin = new Vector2(0f, 0f);
            bootstrapTagText.rectTransform.anchorMax = new Vector2(1f, 0.38f);
            bootstrapTagText.rectTransform.offsetMin = new Vector2(20f, 10f);
            bootstrapTagText.rectTransform.offsetMax = new Vector2(-20f, 0f);

            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("PpeReportScroll", root.transform, out listContent, 14f, 18);
            RectTransform scrollRT = (RectTransform)scroll.transform;
            scrollRT.anchorMin = Vector2.zero;
            scrollRT.anchorMax = Vector2.one;
            scrollRT.offsetMin = new Vector2(0f, 232f);
            scrollRT.offsetMax = new Vector2(0f, -210f);

            RectTransform metaCard = InspectionUiFactory.MakeBorderedPanel("MetaCard", listContent,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColCard, 2f, false);
            InspectionUiFactory.AddLayoutElement(metaCard.gameObject, 220f, 230f);
            metaText = InspectionUiFactory.MakeText("MetaText", metaCard, string.Empty, 23f,
                InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            InspectionUiFactory.Stretch(metaText.rectTransform, 16f);

            // Disclaimer strip above footer
            RectTransform discRT = InspectionUiFactory.MakeBorderedPanel("DisclaimerStrip", root.transform,
                InspectionUiFactory.ColAmber, new Color(0.18f, 0.12f, 0.04f, 0.94f), 2f, false);
            discRT.anchorMin = new Vector2(0f, 0f);
            discRT.anchorMax = new Vector2(1f, 0f);
            discRT.pivot = new Vector2(0.5f, 0f);
            discRT.offsetMin = new Vector2(20f, 158f);
            discRT.offsetMax = new Vector2(-20f, 222f);
            disclaimerText = InspectionUiFactory.MakeText("DisclaimerText", discRT, PpeStrings.Disclaimer,
                21f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(disclaimerText.rectTransform, 10f);

            // 3 Footer buttons (>= 120 px tall)
            RectTransform footer = InspectionUiFactory.MakeRect("PpeReportFooter", root.transform);
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.pivot = new Vector2(0.5f, 0f);
            footer.offsetMin = new Vector2(20f, 18f);
            footer.offsetMax = new Vector2(-20f, 144f);

            HorizontalLayoutGroup hlg = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            InspectionUiFactory.MakeButton("BtnPpeRetry", footer, PpeStrings.BtnRetry,
                InspectionUiFactory.ColAmber, InspectionUiFactory.ColAmber, 26f, () => onRetry?.Invoke(), out TextMeshProUGUI retryLbl);
            retryLbl.color = Color.black;

            InspectionUiFactory.MakeButton("BtnPpeDone", footer, PpeStrings.BtnDone,
                InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan, 26f, () => onDone?.Invoke(), out _);

            InspectionUiFactory.MakeButton("BtnPpeMenu", footer, PpeStrings.BtnMainMenu,
                InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen, 26f, () => onMainMenu?.Invoke(), out _);

            root.SetActive(false);
        }

        public void Show(PpeEvaluationSnapshot snap, PpeProfileConfig profile, PpeModelInfoData modelInfo, string backendLabel, float avgMs)
        {
            if (root == null || snap == null) return;

            bool cleared = snap.state == PpeCheckState.Cleared;
            Color accent = cleared ? InspectionUiFactory.ColGreen : InspectionUiFactory.ColRed;
            verdictCardBorder.color = accent;
            verdictBannerText.color = accent;
            verdictBannerText.text = cleared ? PpeStrings.VerdictVerified : PpeStrings.VerdictNotCleared;

            bool isBoot = modelInfo != null && modelInfo.isBootstrap;
            bootstrapTagText.text = isBoot
                ? PpeStrings.BootstrapBadge + "   |   " + (profile != null ? profile.title : "")
                : (profile != null ? profile.title : "");

            string modelVer = modelInfo != null
                ? (modelInfo.modelFile + " (" + modelInfo.inputSize + "px, " + backendLabel + ", " + avgMs.ToString("F1") + " ms)")
                : "-";
            string profileNote = (profile != null && !string.IsNullOrEmpty(profile.note)) ? profile.note : string.Empty;

            metaText.text =
                "<b>Profile:</b> " + (profile != null ? profile.title : "-") +
                (profile != null && !profile.reviewed ? " [Unreviewed Example]" : "") + "\n" +
                "<b>Duration:</b> " + snap.elapsedSeconds.ToString("F1") + " s\n" +
                "<b>Model:</b> " + modelVer + "\n" +
                "<b>Confirmed (" + snap.confirmedTitles.Count + "):</b> " + (snap.confirmedTitles.Count > 0 ? string.Join(", ", snap.confirmedTitles) : PpeStrings.NoneText) + "\n" +
                "<b>Missing (" + snap.missingTitles.Count + "):</b> " + (snap.missingTitles.Count > 0 ? string.Join(", ", snap.missingTitles) : PpeStrings.NoneText) + "\n" +
                "<color=#FBBF24>" + profileNote + "</color>";

            // Clear old item rows (index 0 is MetaCard)
            for (int i = listContent.childCount - 1; i >= 1; i--)
                UnityEngine.Object.Destroy(listContent.GetChild(i).gameObject);

            for (int i = 0; i < snap.items.Count; i++)
            {
                PpeItemEvaluation item = snap.items[i];
                bool ok = item.status == PpeItemStatus.Confirmed;
                Color rowBorder = ok
                    ? InspectionUiFactory.ColGreen
                    : (item.isRequired ? InspectionUiFactory.ColRed : InspectionUiFactory.ColAmber);

                RectTransform row = InspectionUiFactory.MakeBorderedPanel("PpeRow_" + i, listContent,
                    rowBorder, InspectionUiFactory.ColSubCard, 2f, false);
                InspectionUiFactory.AddLayoutElement(row.gameObject, 88f, 94f);

                Image sq = InspectionUiFactory.MakeImage("Sq", row, rowBorder, false);
                sq.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                sq.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                sq.rectTransform.pivot = new Vector2(0f, 0.5f);
                sq.rectTransform.anchoredPosition = new Vector2(18f, 0f);
                sq.rectTransform.sizeDelta = new Vector2(28f, 28f);

                string reqTag = item.isRequired ? PpeStrings.TagRequired : PpeStrings.TagAdvisory;
                string statusTxt = ok ? PpeStrings.StatusOk : (item.isRequired ? PpeStrings.StatusMissing : PpeStrings.StatusWaiting);
                string hex = ok ? "#2ED573" : (item.isRequired ? "#EB4D4B" : "#FBBF24");

                TextMeshProUGUI txt = InspectionUiFactory.MakeText("Txt", row,
                    "<b>" + item.title + "</b>  <color=#94A3B8>[" + reqTag + "]</color>   -   <color=" + hex + "><b>" + statusTxt + "</b></color>",
                    24f, InspectionUiFactory.ColText, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true);
                txt.rectTransform.anchorMin = new Vector2(0f, 0f);
                txt.rectTransform.anchorMax = new Vector2(1f, 1f);
                txt.rectTransform.offsetMin = new Vector2(62f, 8f);
                txt.rectTransform.offsetMax = new Vector2(-16f, -8f);
            }

            root.SetActive(true);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }
    }
}
