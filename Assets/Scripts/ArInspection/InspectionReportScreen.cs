using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Displays the Pre-Shift Inspection Report screen at the end of an inspection or QR session.
    /// </summary>
    public sealed class InspectionReportScreen
    {
        private readonly GameObject root;
        private readonly TextMeshProUGUI verdictBadge;
        private readonly Image verdictBorder;
        private readonly TextMeshProUGUI reasonsText;
        private readonly TextMeshProUGUI statsText;
        private readonly TextMeshProUGUI criticalText;
        private readonly TextMeshProUGUI falseRejectText;
        private readonly RectTransform itemsContent;
        private readonly LayoutElement summaryLayout;
        private readonly LayoutElement criticalLayout;
        private readonly LayoutElement falseRejectLayout;

        public bool IsVisible => root != null && root.activeSelf;

        public InspectionReportScreen(Transform safeParent, Action onDone, Action onMainMenu)
        {
            Image bg = InspectionUiFactory.MakeImage("InspectionReportScreen", safeParent, InspectionUiFactory.ColBg, true);
            InspectionUiFactory.Stretch(bg.rectTransform);
            root = bg.gameObject;

            // Header + Verdict
            RectTransform header = InspectionUiFactory.MakeBorderedPanel("ReportHeader", root.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColPanel, 2f, false);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(20f, -200f);
            header.offsetMax = new Vector2(-20f, -16f);

            TextMeshProUGUI title = InspectionUiFactory.MakeText("Title", header, InspectionStrings.ReportTitle,
                34f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Left, FontStyles.Bold, true);
            title.fontSizeMin = 27f;
            title.fontSizeMax = 34f;
            title.rectTransform.anchorMin = new Vector2(0f, 0.45f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(24f, 0f);
            title.rectTransform.offsetMax = new Vector2(-240f, -14f);

            reasonsText = InspectionUiFactory.MakeText("Reasons", header, string.Empty,
                23f, InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            reasonsText.fontSizeMin = 18f;
            reasonsText.fontSizeMax = 23f;
            reasonsText.lineSpacing = 2f;
            reasonsText.rectTransform.anchorMin = new Vector2(0f, 0f);
            reasonsText.rectTransform.anchorMax = new Vector2(1f, 0.48f);
            reasonsText.rectTransform.offsetMin = new Vector2(24f, 10f);
            reasonsText.rectTransform.offsetMax = new Vector2(-240f, -2f);

            RectTransform vPanel = InspectionUiFactory.MakeBorderedPanel("VerdictBox", header,
                InspectionUiFactory.ColGreen, InspectionUiFactory.ColCard, 3f, false);
            vPanel.anchorMin = new Vector2(1f, 0.5f);
            vPanel.anchorMax = new Vector2(1f, 0.5f);
            vPanel.pivot = new Vector2(1f, 0.5f);
            vPanel.anchoredPosition = new Vector2(-20f, 0f);
            vPanel.sizeDelta = new Vector2(200f, 110f);
            verdictBorder = vPanel.GetComponent<Image>();
            verdictBadge = InspectionUiFactory.MakeText("VerdictText", vPanel, "PASS",
                44f, InspectionUiFactory.ColGreen, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(verdictBadge.rectTransform, 8f);

            // Scrollable report body
            RectTransform bodyContent;
            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("ReportScroll", root.transform, out bodyContent, 18f, 20);
            RectTransform scrollRT = (RectTransform)scroll.transform;
            scrollRT.anchorMin = Vector2.zero;
            scrollRT.anchorMax = Vector2.one;
            scrollRT.offsetMin = new Vector2(0f, 170f);
            scrollRT.offsetMax = new Vector2(0f, -210f);

            // Summary card
            RectTransform sumCard = InspectionUiFactory.MakeBorderedPanel("SummaryCard", bodyContent,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColCard, 2f, false);
            summaryLayout = InspectionUiFactory.AddLayoutElement(sumCard.gameObject, 190f, 190f);
            statsText = InspectionUiFactory.MakeText("StatsText", sumCard, string.Empty,
                26f, InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            statsText.fontSizeMin = 21f;
            statsText.fontSizeMax = 26f;
            statsText.lineSpacing = 4f;
            statsText.overflowMode = TextOverflowModes.Overflow;
            InspectionUiFactory.Stretch(statsText.rectTransform, 18f);

            // Critical misses card
            RectTransform critCard = InspectionUiFactory.MakeBorderedPanel("CriticalCard", bodyContent,
                InspectionUiFactory.ColRed, new Color(0.24f, 0.08f, 0.08f, 0.95f), 2f, false);
            criticalLayout = InspectionUiFactory.AddLayoutElement(critCard.gameObject, 120f, 140f);
            criticalText = InspectionUiFactory.MakeText("CritText", critCard, string.Empty,
                24f, InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            criticalText.fontSizeMin = 20f;
            criticalText.fontSizeMax = 24f;
            criticalText.lineSpacing = 2f;
            criticalText.overflowMode = TextOverflowModes.Overflow;
            InspectionUiFactory.Stretch(criticalText.rectTransform, 16f);

            // False rejects card
            RectTransform falseCard = InspectionUiFactory.MakeBorderedPanel("FalseRejectCard", bodyContent,
                InspectionUiFactory.ColAmber, InspectionUiFactory.ColSubCard, 2f, false);
            falseRejectLayout = InspectionUiFactory.AddLayoutElement(falseCard.gameObject, 110f, 130f);
            falseRejectText = InspectionUiFactory.MakeText("FalseRejectText", falseCard, string.Empty,
                24f, InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            falseRejectText.fontSizeMin = 20f;
            falseRejectText.fontSizeMax = 24f;
            falseRejectText.lineSpacing = 2f;
            falseRejectText.overflowMode = TextOverflowModes.Overflow;
            InspectionUiFactory.Stretch(falseRejectText.rectTransform, 16f);

            // Per-item container inside the same scroll view
            RectTransform listHolder = InspectionUiFactory.MakeRect("ItemBreakdownHolder", bodyContent);
            VerticalLayoutGroup vlg = listHolder.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            ContentSizeFitter csf = listHolder.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            itemsContent = listHolder;

            // Footer buttons (>= 120 px tall)
            RectTransform footer = InspectionUiFactory.MakeRect("Footer", root.transform);
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.pivot = new Vector2(0.5f, 0f);
            footer.offsetMin = new Vector2(20f, 20f);
            footer.offsetMax = new Vector2(-20f, 152f);

            Button doneBtn = InspectionUiFactory.MakeButton("BtnDone", footer, InspectionStrings.BtnDone,
                InspectionUiFactory.ColCyanBtn, InspectionUiFactory.ColCyan, 30f, () => onDone?.Invoke(), out _);
            RectTransform dRT = (RectTransform)doneBtn.transform;
            dRT.anchorMin = new Vector2(0f, 0f);
            dRT.anchorMax = new Vector2(0.49f, 1f);
            dRT.offsetMin = Vector2.zero;
            dRT.offsetMax = new Vector2(-8f, 0f);

            Button menuBtn = InspectionUiFactory.MakeButton("BtnMainMenu", footer, InspectionStrings.BtnMainMenu,
                InspectionUiFactory.ColGreenBtn, InspectionUiFactory.ColGreen, 30f, () => onMainMenu?.Invoke(), out _);
            RectTransform mRT = (RectTransform)menuBtn.transform;
            mRT.anchorMin = new Vector2(0.51f, 0f);
            mRT.anchorMax = new Vector2(1f, 1f);
            mRT.offsetMin = new Vector2(8f, 0f);
            mRT.offsetMax = Vector2.zero;

            root.SetActive(false);
        }

        public void Show(InspectionReportSummary report)
        {
            if (root == null || report == null) return;

            Color vCol = report.passed ? InspectionUiFactory.ColGreen : InspectionUiFactory.ColRed;
            verdictBorder.color = vCol;
            verdictBadge.color = vCol;
            verdictBadge.text = report.passed ? InspectionStrings.VerdictPass : InspectionStrings.VerdictFail;

            reasonsText.text = report.passed
                ? InspectionStrings.ReportPassSummary
                : BuildFriendlyFailSummary(report);

            statsText.text =
                "<b>" + InspectionStrings.LabelItemsInspected + ":</b>  " + report.itemsInspected + " / " + report.minItemsForPass + "\n" +
                "<b>" + InspectionStrings.LabelTotalScore + ":</b>  " + report.earnedPoints + " / " + report.possiblePoints + " (" + report.percent + "%)\n" +
                "<b>" + InspectionStrings.LabelCriticalMisses + ":</b>  " + report.criticalMissTitles.Count + "\n" +
                "<b>" + InspectionStrings.LabelFalseRejects + ":</b>  " + report.falseRejectTitles.Count;

            criticalText.text = "<b><color=#EB4D4B>" + InspectionStrings.LabelCriticalMisses + ":</color></b>  " +
                (report.criticalMissTitles.Count > 0 ? string.Join(", ", report.criticalMissTitles) : InspectionStrings.LabelNone);

            falseRejectText.text = "<b><color=#FBBF24>" + InspectionStrings.LabelFalseRejects + ":</color></b>  " +
                (report.falseRejectTitles.Count > 0 ? string.Join(", ", report.falseRejectTitles) : InspectionStrings.LabelNone);

            float rootW = ((RectTransform)root.transform).rect.width;
            if (rootW < 200f) rootW = 1080f;
            float contentW = Mathf.Max(260f, rootW - 40f);
            SetCardHeight(summaryLayout, 170f, statsText, contentW - 40f, 40f);
            SetCardHeight(criticalLayout, 110f, criticalText, contentW - 36f, 38f);
            SetCardHeight(falseRejectLayout, 110f, falseRejectText, contentW - 36f, 38f);

            for (int i = itemsContent.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(itemsContent.GetChild(i).gameObject);

            for (int i = 0; i < report.items.Count; i++)
            {
                SessionItemEntry entry = report.items[i];
                Color rowEdge = entry.record.critical
                    ? InspectionUiFactory.ColRed
                    : (entry.record.decisionCorrect && entry.record.answerCorrect ? InspectionUiFactory.ColGreen : InspectionUiFactory.ColAmber);

                RectTransform row = InspectionUiFactory.MakeBorderedPanel("ItemRow_" + i, itemsContent,
                    rowEdge, InspectionUiFactory.ColSubCard, 2f, false);
                LayoutElement rowLayout = InspectionUiFactory.AddLayoutElement(row.gameObject, 108f, 118f);

                string decTag = entry.record.critical
                    ? "<color=#EB4D4B>CRITICAL MISS</color>"
                    : (entry.falseReject
                        ? "<color=#FBBF24>FALSE REJECT</color>"
                        : (entry.record.decisionCorrect ? "<color=#2ED573>DECISION OK</color>" : "<color=#EB4D4B>DECISION WRONG</color>"));
                string ansTag = entry.record.answerCorrect
                    ? "<color=#2ED573>QUIZ OK</color>"
                    : "<color=#F87171>QUIZ WRONG</color>";

                TextMeshProUGUI rowTxt = InspectionUiFactory.MakeText("RowText", row,
                    "<b>" + entry.itemTitle + "</b>\n" +
                    decTag + "   |   " + ansTag + "   |   <b>" + entry.record.points + " / " + entry.maxPoints + " points</b>",
                    24f, InspectionUiFactory.ColText, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true);
                rowTxt.fontSizeMin = 20f;
                rowTxt.fontSizeMax = 24f;
                rowTxt.lineSpacing = 2f;
                rowTxt.overflowMode = TextOverflowModes.Overflow;
                InspectionUiFactory.Stretch(rowTxt.rectTransform, 14f);
                float pref = InspectionUiFactory.MeasureTextHeight(rowTxt, rowTxt.text, contentW - 34f);
                float rowH = Mathf.Max(108f, pref + 32f);
                rowLayout.minHeight = rowH;
                rowLayout.preferredHeight = rowH;
            }

            root.SetActive(true);
        }

        private static string BuildFriendlyFailSummary(InspectionReportSummary report)
        {
            if (report.passFailReasons == null || report.passFailReasons.Count == 0)
                return string.Empty;

            // Reasons are generated by the engine; map each known failure to plain trainee-facing copy.
            System.Collections.Generic.List<string> lines = new System.Collections.Generic.List<string>();
            for (int i = 0; i < report.passFailReasons.Count; i++)
            {
                string reason = report.passFailReasons[i] ?? string.Empty;
                if (reason.IndexOf("Inspected ", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (!lines.Contains(InspectionStrings.ReportNeedMoreItems)) lines.Add(InspectionStrings.ReportNeedMoreItems);
                }
                else if (reason.IndexOf("below the", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (!lines.Contains(InspectionStrings.ReportScoreTooLow)) lines.Add(InspectionStrings.ReportScoreTooLow);
                }
                else if (reason.IndexOf("critical", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (!lines.Contains(InspectionStrings.ReportCriticalMiss)) lines.Add(InspectionStrings.ReportCriticalMiss);
                }
            }
            return lines.Count > 0 ? string.Join("  ", lines) : string.Empty;
        }

        private static void SetCardHeight(LayoutElement layout, float minHeight, TextMeshProUGUI text, float width, float pad)
        {
            if (layout == null || text == null) return;
            float pref = InspectionUiFactory.MeasureTextHeight(text, text.text, width);
            float h = Mathf.Max(minHeight, pref + pad);
            layout.minHeight = h;
            layout.preferredHeight = h;
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }
    }
}
