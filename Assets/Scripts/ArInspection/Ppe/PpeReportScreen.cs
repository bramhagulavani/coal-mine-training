using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>Result view for PPE Check (PPE VERIFIED or NOT CLEARED).</summary>
    public sealed class PpeReportScreen
    {
        private readonly GameObject root;
        private readonly Image verdictCardBorder;
        private readonly TextMeshProUGUI verdictBannerText;
        private readonly TextMeshProUGUI profileLabel;
        private readonly TextMeshProUGUI metaText;
        private readonly TextMeshProUGUI disclaimerText;
        private readonly LayoutElement metaCardLayout;
        private readonly RectTransform listContent;

        public bool IsVisible => root != null && root.activeSelf;

        public PpeReportScreen(Transform safeParent, Action onRetry, Action onDone, Action onMainMenu)
        {
            Color bgColor = InspectionUiFactory.ColBg;
            bgColor.a = 1f;
            Image bg = InspectionUiFactory.MakeImage("PpeReportScreen", safeParent, bgColor, true);
            InspectionUiFactory.Stretch(bg.rectTransform);
            root = bg.gameObject;

            RectTransform header = InspectionUiFactory.MakeBorderedPanel("PpeReportHeader", root.transform,
                InspectionUiFactory.ColGreen, InspectionUiFactory.ColPanel, 3f, false);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(16f, -196f);
            header.offsetMax = new Vector2(-16f, -14f);
            verdictCardBorder = header.GetComponent<Image>();

            verdictBannerText = InspectionUiFactory.MakeText("VerdictBanner", header, PpeStrings.VerdictVerified,
                46f, InspectionUiFactory.ColGreen, TextAlignmentOptions.Center, FontStyles.Bold, true);
            verdictBannerText.rectTransform.anchorMin = new Vector2(0f, 0.38f);
            verdictBannerText.rectTransform.anchorMax = new Vector2(1f, 1f);
            verdictBannerText.rectTransform.offsetMin = new Vector2(20f, 4f);
            verdictBannerText.rectTransform.offsetMax = new Vector2(-20f, -10f);

            profileLabel = InspectionUiFactory.MakeText("ProfileLabel", header, string.Empty,
                26f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            profileLabel.rectTransform.anchorMin = new Vector2(0f, 0f);
            profileLabel.rectTransform.anchorMax = new Vector2(1f, 0.38f);
            profileLabel.rectTransform.offsetMin = new Vector2(20f, 8f);
            profileLabel.rectTransform.offsetMax = new Vector2(-20f, 2f);

            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("PpeReportScroll", root.transform, out listContent, 14f, 18);
            RectTransform scrollRT = (RectTransform)scroll.transform;
            scrollRT.anchorMin = Vector2.zero;
            scrollRT.anchorMax = Vector2.one;
            scrollRT.offsetMin = new Vector2(0f, 252f);
            scrollRT.offsetMax = new Vector2(0f, -204f);

            RectTransform metaCard = InspectionUiFactory.MakeBorderedPanel("MetaCard", listContent,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColCard, 2f, false);
            metaCardLayout = InspectionUiFactory.AddLayoutElement(metaCard.gameObject, 200f, 252f);
            metaText = InspectionUiFactory.MakeText("MetaText", metaCard, string.Empty, 26f,
                InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, false);
            metaText.overflowMode = TextOverflowModes.Overflow;
            InspectionUiFactory.Stretch(metaText.rectTransform, 18f);

            RectTransform discRT = InspectionUiFactory.MakeBorderedPanel("DisclaimerStrip", root.transform,
                InspectionUiFactory.ColAmber, new Color(0.20f, 0.14f, 0.04f, 1f), 2f, false);
            discRT.anchorMin = new Vector2(0f, 0f);
            discRT.anchorMax = new Vector2(1f, 0f);
            discRT.pivot = new Vector2(0.5f, 0f);
            discRT.offsetMin = new Vector2(16f, 166f);
            discRT.offsetMax = new Vector2(-16f, 236f);
            disclaimerText = InspectionUiFactory.MakeText("DisclaimerText", discRT, PpeStrings.Disclaimer,
                23f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(disclaimerText.rectTransform, 10f);

            RectTransform footer = InspectionUiFactory.MakeRect("PpeReportFooter", root.transform);
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.pivot = new Vector2(0.5f, 0f);
            footer.offsetMin = new Vector2(16f, 18f);
            footer.offsetMax = new Vector2(-16f, 152f);

            HorizontalLayoutGroup hlg = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 14f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            InspectionUiFactory.MakeButton("BtnPpeRetry", footer, PpeStrings.BtnRetry,
                InspectionUiFactory.ColAmber, InspectionUiFactory.ColAmber, 28f, () => onRetry?.Invoke(), out TextMeshProUGUI retryLbl);
            retryLbl.color = new Color(0.06f, 0.08f, 0.12f, 1f);

            InspectionUiFactory.MakeButton("BtnPpeDone", footer, PpeStrings.BtnDone,
                InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan, 28f, () => onDone?.Invoke(), out _);

            InspectionUiFactory.MakeButton("BtnPpeMenu", footer, PpeStrings.BtnMainMenu,
                InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen, 28f, () => onMainMenu?.Invoke(), out _);

            root.SetActive(false);
        }

        public void Show(PpeEvaluationSnapshot snap, PpeProfileConfig profile)
        {
            if (root == null || snap == null) return;

            bool cleared = snap.state == PpeCheckState.Cleared;
            Color accent = cleared ? InspectionUiFactory.ColGreen : InspectionUiFactory.ColRed;
            verdictCardBorder.color = accent;
            verdictBannerText.color = accent;
            verdictBannerText.text = cleared ? PpeStrings.VerdictVerified : PpeStrings.VerdictNotCleared;
            profileLabel.text = profile != null ? profile.title : string.Empty;

            string profileNote = profile != null && !string.IsNullOrEmpty(profile.note) ? profile.note : string.Empty;

            metaText.text =
                "<color=#FBBF24><b>Duration:</b></color>  " + snap.elapsedSeconds.ToString("F1") + " s\n" +
                "<color=#2ED573><b>Confirmed (" + snap.confirmedTitles.Count + "):</b></color>  " + (snap.confirmedTitles.Count > 0 ? string.Join(", ", snap.confirmedTitles) : PpeStrings.NoneText) + "\n" +
                "<color=#F87171><b>Missing (" + snap.missingTitles.Count + "):</b></color>  " + (snap.missingTitles.Count > 0 ? string.Join(", ", snap.missingTitles) : PpeStrings.NoneText) +
                (string.IsNullOrEmpty(profileNote) ? string.Empty : "\n<color=#FBBF24>" + profileNote + "</color>");

            float cardWidth = ((RectTransform)root.transform).rect.width;
            if (cardWidth < 100f) cardWidth = 1080f;
            float textWidth = Mathf.Max(240f, cardWidth - 72f);
            float textHeight = metaText.GetPreferredValues(metaText.text, textWidth, 0f).y;
            float metaCardHeight = Mathf.Max(200f, Mathf.Ceil(textHeight + 40f));
            metaCardLayout.minHeight = metaCardHeight;
            metaCardLayout.preferredHeight = metaCardHeight;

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
                InspectionUiFactory.AddLayoutElement(row.gameObject, 96f, 108f);

                Image sq = InspectionUiFactory.MakeImage("Sq", row, rowBorder, false);
                sq.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                sq.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                sq.rectTransform.pivot = new Vector2(0f, 0.5f);
                sq.rectTransform.anchoredPosition = new Vector2(20f, 0f);
                sq.rectTransform.sizeDelta = new Vector2(30f, 30f);

                string statusTxt = ok ? PpeStrings.StatusOk : (item.isRequired ? PpeStrings.StatusMissing : PpeStrings.StatusWaiting);

                TextMeshProUGUI txt = InspectionUiFactory.MakeText("Txt", row, "<b>" + item.title + "</b>",
                    26f, InspectionUiFactory.ColText, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true);
                txt.rectTransform.anchorMin = new Vector2(0f, 0f);
                txt.rectTransform.anchorMax = new Vector2(1f, 1f);
                txt.rectTransform.offsetMin = new Vector2(66f, 8f);
                txt.rectTransform.offsetMax = new Vector2(-168f, -8f);

                TextMeshProUGUI status = InspectionUiFactory.MakeText("Status", row, statusTxt,
                    26f, rowBorder, TextAlignmentOptions.MidlineRight, FontStyles.Bold, true);
                status.rectTransform.anchorMin = new Vector2(1f, 0f);
                status.rectTransform.anchorMax = new Vector2(1f, 1f);
                status.rectTransform.pivot = new Vector2(1f, 0.5f);
                status.rectTransform.offsetMin = new Vector2(-156f, 8f);
                status.rectTransform.offsetMax = new Vector2(-20f, -8f);
            }

            root.SetActive(true);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }
    }
}
