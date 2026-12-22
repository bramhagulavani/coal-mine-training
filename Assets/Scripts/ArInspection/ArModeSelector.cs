using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
// [PPE]
using CoalMineVR.ArInspection.Ppe;

namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Full-screen mode picker allowing the trainee to choose Quick Scan, Inspection, or QR Scan.
    /// </summary>
    public sealed class ArModeSelector
    {
        public const string PrefKeyArMode = "CMVR_ArMode";

        private readonly GameObject root;
        private readonly GameObject errorBanner;
        private readonly Button quickBtn;
        private readonly Button inspectionBtn;
        private readonly Button qrBtn;
        private readonly GameObject quickLastBadge;
        private readonly GameObject inspectionLastBadge;
        private readonly GameObject qrLastBadge;
        private readonly TextMeshProUGUI inspectionStatusLabel;
        private readonly TextMeshProUGUI qrStatusLabel;
        // [PPE]
        private readonly Button ppeBtn;
        private readonly GameObject ppeLastBadge;
        private readonly TextMeshProUGUI ppeStatusLabel;

        public bool IsVisible => root != null && root.activeSelf;

        public ArModeSelector(Transform safeParent, Action<ArScanMode> onModeSelected, Action onBackClicked)
        {
            Image bg = InspectionUiFactory.MakeImage("ArModeSelector", safeParent, InspectionUiFactory.ColBg, true);
            InspectionUiFactory.Stretch(bg.rectTransform);
            root = bg.gameObject;

            // Top header bar
            RectTransform header = InspectionUiFactory.MakeBorderedPanel("Header", root.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColPanel, 2f, false);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(24f, -190f);
            header.offsetMax = new Vector2(-24f, -20f);

            Button backBtn = InspectionUiFactory.MakeButton("BtnBack", header, InspectionStrings.BtnBack,
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColBorder, 26f, () => onBackClicked?.Invoke(), out _);
            RectTransform backRT = (RectTransform)backBtn.transform;
            backRT.anchorMin = new Vector2(0f, 0.5f);
            backRT.anchorMax = new Vector2(0f, 0.5f);
            backRT.pivot = new Vector2(0f, 0.5f);
            backRT.anchoredPosition = new Vector2(20f, 0f);
            backRT.sizeDelta = new Vector2(180f, InspectionUiFactory.MinTouchSize);

            TextMeshProUGUI title = InspectionUiFactory.MakeText("Title", header, InspectionStrings.SelectorTitle,
                34f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Left, FontStyles.Bold, true);
            title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(224f, 4f);
            title.rectTransform.offsetMax = new Vector2(-20f, -14f);

            TextMeshProUGUI sub = InspectionUiFactory.MakeText("Subtitle", header, InspectionStrings.SelectorSubtitle,
                22f, InspectionUiFactory.ColMuted, TextAlignmentOptions.Left, FontStyles.Normal, true);
            sub.rectTransform.anchorMin = new Vector2(0f, 0f);
            sub.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            sub.rectTransform.offsetMin = new Vector2(224f, 14f);
            sub.rectTransform.offsetMax = new Vector2(-20f, -2f);

            // Catalog error banner
            RectTransform bannerRT = InspectionUiFactory.MakeBorderedPanel("ErrorBanner", root.transform,
                InspectionUiFactory.ColRed, new Color(0.32f, 0.09f, 0.09f, 0.96f), 2f, false);
            bannerRT.anchorMin = new Vector2(0f, 1f);
            bannerRT.anchorMax = new Vector2(1f, 1f);
            bannerRT.pivot = new Vector2(0.5f, 1f);
            bannerRT.offsetMin = new Vector2(24f, -280f);
            bannerRT.offsetMax = new Vector2(-24f, -204f);
            TextMeshProUGUI errText = InspectionUiFactory.MakeText("ErrText", bannerRT, InspectionStrings.CatalogFallbackBanner,
                24f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(errText.rectTransform, 12f);
            errorBanner = bannerRT.gameObject;
            errorBanner.SetActive(false);

            // Scrollable cards body
            RectTransform content;
            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("ModeCardsScroll", root.transform, out content, 24f, 24);
            RectTransform scrollRT = (RectTransform)scroll.transform;
            scrollRT.anchorMin = Vector2.zero;
            scrollRT.anchorMax = Vector2.one;
            scrollRT.offsetMin = new Vector2(0f, 20f);
            scrollRT.offsetMax = new Vector2(0f, -210f);

            quickBtn = BuildModeCard(content, "CardQuickScan", InspectionStrings.ModeQuickTitle, InspectionStrings.ModeQuickDesc,
                InspectionUiFactory.ColAmber, () => SelectMode(ArScanMode.QuickScan, onModeSelected), out quickLastBadge, out _);

            inspectionBtn = BuildModeCard(content, "CardInspection", InspectionStrings.ModeInspectionTitle, InspectionStrings.ModeInspectionDesc,
                InspectionUiFactory.ColCyan, () => SelectMode(ArScanMode.Inspection, onModeSelected), out inspectionLastBadge, out inspectionStatusLabel);

            qrBtn = BuildModeCard(content, "CardQrScan", InspectionStrings.ModeQrTitle, InspectionStrings.ModeQrDesc,
                InspectionUiFactory.ColGreen, () => SelectMode(ArScanMode.QrScan, onModeSelected), out qrLastBadge, out qrStatusLabel);

            // [PPE]
            ppeBtn = BuildModeCard(content, "CardPpeCheck", PpeStrings.CardTitle, PpeStrings.CardDesc,
                new Color(0.659f, 0.333f, 0.969f, 1f), () => SelectMode(ArScanMode.Ppe, onModeSelected), out ppeLastBadge, out ppeStatusLabel);
        }

        private static Button BuildModeCard(Transform parent, string name, string title, string desc, Color accent,
            Action onClick, out GameObject lastUsedBadge, out TextMeshProUGUI statusLabel)
        {
            RectTransform card = InspectionUiFactory.MakeBorderedPanel(name, parent, accent, InspectionUiFactory.ColCard, 3f, true);
            // [PPE] Slightly more compact height so 4 cards fit comfortably in portrait & scroll cleanly in landscape
            InspectionUiFactory.AddLayoutElement(card.gameObject, 236f, 250f);

            Image target = card.GetComponent<Image>();
            Button btn = card.gameObject.AddComponent<Button>();
            btn.targetGraphic = target;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
            cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.6f);
            btn.colors = cb;
            Navigation nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            btn.onClick.AddListener(() => onClick?.Invoke());

            // Left accent bar
            Image bar = InspectionUiFactory.MakeImage("Accent", card, accent, false);
            bar.rectTransform.anchorMin = new Vector2(0f, 0f);
            bar.rectTransform.anchorMax = new Vector2(0f, 1f);
            bar.rectTransform.offsetMin = new Vector2(12f, 20f);
            bar.rectTransform.offsetMax = new Vector2(22f, -20f);

            // Title
            TextMeshProUGUI tTxt = InspectionUiFactory.MakeText("Title", card, title, 34f, accent, TextAlignmentOptions.Left, FontStyles.Bold, true);
            tTxt.rectTransform.anchorMin = new Vector2(0f, 1f);
            tTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            tTxt.rectTransform.offsetMin = new Vector2(44f, -82f);
            tTxt.rectTransform.offsetMax = new Vector2(-240f, -22f);

            // Last used badge (top-right)
            RectTransform badgeRT = InspectionUiFactory.MakeBorderedPanel("LastUsedBadge", card,
                accent, new Color(accent.r * 0.25f, accent.g * 0.25f, accent.b * 0.25f, 1f), 2f, false);
            badgeRT.anchorMin = new Vector2(1f, 1f);
            badgeRT.anchorMax = new Vector2(1f, 1f);
            badgeRT.pivot = new Vector2(1f, 1f);
            badgeRT.anchoredPosition = new Vector2(-24f, -22f);
            badgeRT.sizeDelta = new Vector2(190f, 48f);
            TextMeshProUGUI badgeTxt = InspectionUiFactory.MakeText("BadgeText", badgeRT, InspectionStrings.LastUsedBadge,
                20f, accent, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(badgeTxt.rectTransform, 6f);
            lastUsedBadge = badgeRT.gameObject;
            lastUsedBadge.SetActive(false);

            // Status / Unavailable label
            statusLabel = InspectionUiFactory.MakeText("StatusLabel", card, string.Empty, 20f,
                InspectionUiFactory.ColRed, TextAlignmentOptions.Right, FontStyles.Bold, true);
            statusLabel.rectTransform.anchorMin = new Vector2(1f, 0f);
            statusLabel.rectTransform.anchorMax = new Vector2(1f, 0f);
            statusLabel.rectTransform.pivot = new Vector2(1f, 0f);
            statusLabel.rectTransform.anchoredPosition = new Vector2(-24f, 20f);
            statusLabel.rectTransform.sizeDelta = new Vector2(220f, 36f);

            // Description
            TextMeshProUGUI dTxt = InspectionUiFactory.MakeText("Description", card, desc, 25f,
                InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            dTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            dTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            dTxt.rectTransform.offsetMin = new Vector2(44f, 64f);
            dTxt.rectTransform.offsetMax = new Vector2(-28f, -94f);

            return btn;
        }

        private void SelectMode(ArScanMode mode, Action<ArScanMode> onModeSelected)
        {
            // [PPE]
            if (mode == ArScanMode.Ppe)
                PlayerPrefs.SetString(PrefKeyArMode, "PPE");
            else
                PlayerPrefs.SetInt(PrefKeyArMode, (int)mode);
            PlayerPrefs.Save();
            onModeSelected?.Invoke(mode);
        }

        public void Show(bool catalogLoaded)
        {
            if (root == null) return;
            root.SetActive(true);

            if (errorBanner != null) errorBanner.SetActive(!catalogLoaded);

            if (inspectionBtn != null) inspectionBtn.interactable = catalogLoaded;
            if (qrBtn != null) qrBtn.interactable = catalogLoaded;

            if (inspectionStatusLabel != null)
                inspectionStatusLabel.text = catalogLoaded ? string.Empty : InspectionStrings.UnavailableBadge;
            if (qrStatusLabel != null)
                qrStatusLabel.text = catalogLoaded ? string.Empty : InspectionStrings.UnavailableBadge;

            // [PPE]
            string ppeReason;
            bool ppeAvailable = PpeModeController.IsAvailable(out ppeReason);
            if (ppeBtn != null) ppeBtn.interactable = ppeAvailable;
            if (ppeStatusLabel != null)
                ppeStatusLabel.text = ppeAvailable ? string.Empty : (string.IsNullOrEmpty(ppeReason) ? InspectionStrings.UnavailableBadge : ppeReason);

            string savedStr = PlayerPrefs.GetString(PrefKeyArMode, string.Empty);
            bool isPpeLast = string.Equals(savedStr, "PPE", StringComparison.OrdinalIgnoreCase);
            int saved = isPpeLast ? 0 : PlayerPrefs.GetInt(PrefKeyArMode, 0);
            if (quickLastBadge != null) quickLastBadge.SetActive(saved == (int)ArScanMode.QuickScan);
            if (inspectionLastBadge != null) inspectionLastBadge.SetActive(catalogLoaded && saved == (int)ArScanMode.Inspection);
            if (qrLastBadge != null) qrLastBadge.SetActive(catalogLoaded && saved == (int)ArScanMode.QrScan);
            if (ppeLastBadge != null) ppeLastBadge.SetActive(ppeAvailable && isPpeLast);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }
    }
}
