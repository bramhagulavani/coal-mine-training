using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using CoalMineVR.ArInspection.Ppe;

namespace CoalMineVR.ArInspection
{
    /// <summary>Full-screen mode picker for Quick Scan, Inspection, QR Scan, and PPE Check.</summary>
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
        private readonly Button ppeBtn;
        private readonly GameObject ppeLastBadge;
        private readonly TextMeshProUGUI ppeStatusLabel;

        public bool IsVisible => root != null && root.activeSelf;

        public ArModeSelector(Transform safeParent, Action<ArScanMode> onModeSelected, Action onBackClicked)
        {
            Image bg = InspectionUiFactory.MakeImage("ArModeSelector", safeParent, InspectionUiFactory.ColBg, true);
            InspectionUiFactory.Stretch(bg.rectTransform);
            root = bg.gameObject;

            RectTransform header = InspectionUiFactory.MakeBorderedPanel("Header", root.transform,
                InspectionUiFactory.ColBorder, InspectionUiFactory.ColPanel, 2f, false);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(16f, -134f);
            header.offsetMax = new Vector2(-16f, -14f);

            Button backBtn = InspectionUiFactory.MakeButton("BtnBack", header, InspectionStrings.BtnBack,
                InspectionUiFactory.ColMutedBtn, InspectionUiFactory.ColBorder, 24f, () => onBackClicked?.Invoke(), out _);
            RectTransform backRT = (RectTransform)backBtn.transform;
            backRT.anchorMin = new Vector2(0f, 0.5f);
            backRT.anchorMax = new Vector2(0f, 0.5f);
            backRT.pivot = new Vector2(0f, 0.5f);
            backRT.anchoredPosition = new Vector2(14f, 0f);
            backRT.sizeDelta = new Vector2(156f, 84f);

            TextMeshProUGUI title = InspectionUiFactory.MakeText("Title", header, InspectionStrings.SelectorTitle,
                32f, InspectionUiFactory.ColAmber, TextAlignmentOptions.Left, FontStyles.Bold, true);
            title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(190f, 2f);
            title.rectTransform.offsetMax = new Vector2(-16f, -10f);
            title.enableAutoSizing = true;
            title.fontSizeMin = 24f;
            title.fontSizeMax = 32f;

            TextMeshProUGUI sub = InspectionUiFactory.MakeText("Subtitle", header, InspectionStrings.SelectorSubtitle,
                20f, InspectionUiFactory.ColMuted, TextAlignmentOptions.Left, FontStyles.Normal, true);
            sub.rectTransform.anchorMin = new Vector2(0f, 0f);
            sub.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            sub.rectTransform.offsetMin = new Vector2(190f, 10f);
            sub.rectTransform.offsetMax = new Vector2(-16f, -2f);

            RectTransform bannerRT = InspectionUiFactory.MakeBorderedPanel("ErrorBanner", root.transform,
                InspectionUiFactory.ColRed, new Color(0.32f, 0.09f, 0.09f, 0.96f), 2f, false);
            bannerRT.anchorMin = new Vector2(0f, 1f);
            bannerRT.anchorMax = new Vector2(1f, 1f);
            bannerRT.pivot = new Vector2(0.5f, 1f);
            bannerRT.offsetMin = new Vector2(16f, -204f);
            bannerRT.offsetMax = new Vector2(-16f, -144f);
            TextMeshProUGUI errText = InspectionUiFactory.MakeText("ErrText", bannerRT, InspectionStrings.CatalogFallbackBanner,
                22f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(errText.rectTransform, 10f);
            errorBanner = bannerRT.gameObject;
            errorBanner.SetActive(false);

            RectTransform content;
            ScrollRect scroll = InspectionUiFactory.MakeVerticalScroll("ModeCardsScroll", root.transform, out content, 16f, 14);
            RectTransform scrollRT = (RectTransform)scroll.transform;
            scrollRT.anchorMin = Vector2.zero;
            scrollRT.anchorMax = Vector2.one;
            scrollRT.offsetMin = new Vector2(0f, 12f);
            scrollRT.offsetMax = new Vector2(0f, -210f);

            quickBtn = BuildModeCard(content, "CardQuickScan", InspectionStrings.ModeQuickTitle, InspectionStrings.ModeQuickDesc,
                InspectionUiFactory.ColAmber, () => SelectMode(ArScanMode.QuickScan, onModeSelected), out quickLastBadge, out _);

            inspectionBtn = BuildModeCard(content, "CardInspection", InspectionStrings.ModeInspectionTitle, InspectionStrings.ModeInspectionDesc,
                InspectionUiFactory.ColCyan, () => SelectMode(ArScanMode.Inspection, onModeSelected), out inspectionLastBadge, out inspectionStatusLabel);

            qrBtn = BuildModeCard(content, "CardQrScan", InspectionStrings.ModeQrTitle, InspectionStrings.ModeQrDesc,
                InspectionUiFactory.ColGreen, () => SelectMode(ArScanMode.QrScan, onModeSelected), out qrLastBadge, out qrStatusLabel);

            ppeBtn = BuildModeCard(content, "CardPpeCheck", PpeStrings.CardTitle, PpeStrings.CardDesc,
                new Color(0.659f, 0.333f, 0.969f, 1f), () => SelectMode(ArScanMode.Ppe, onModeSelected), out ppeLastBadge, out ppeStatusLabel);
        }

        private static Button BuildModeCard(Transform parent, string name, string title, string desc, Color accent,
            Action onClick, out GameObject lastUsedBadge, out TextMeshProUGUI statusLabel)
        {
            RectTransform card = InspectionUiFactory.MakeBorderedPanel(name, parent, accent, InspectionUiFactory.ColCard, 3f, true);
            InspectionUiFactory.AddLayoutElement(card.gameObject, 188f, 188f);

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

            Image bar = InspectionUiFactory.MakeImage("Accent", card, accent, false);
            bar.rectTransform.anchorMin = new Vector2(0f, 0f);
            bar.rectTransform.anchorMax = new Vector2(0f, 1f);
            bar.rectTransform.offsetMin = new Vector2(12f, 16f);
            bar.rectTransform.offsetMax = new Vector2(20f, -16f);

            TextMeshProUGUI tTxt = InspectionUiFactory.MakeText("Title", card, title, 28f, accent, TextAlignmentOptions.Left, FontStyles.Bold, true);
            tTxt.rectTransform.anchorMin = new Vector2(0f, 1f);
            tTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            tTxt.rectTransform.offsetMin = new Vector2(38f, -62f);
            tTxt.rectTransform.offsetMax = new Vector2(-172f, -14f);
            tTxt.enableAutoSizing = true;
            tTxt.fontSizeMin = 22f;
            tTxt.fontSizeMax = 28f;

            RectTransform badgeRT = InspectionUiFactory.MakeBorderedPanel("LastUsedBadge", card,
                accent, new Color(accent.r * 0.25f, accent.g * 0.25f, accent.b * 0.25f, 1f), 2f, false);
            badgeRT.anchorMin = new Vector2(1f, 1f);
            badgeRT.anchorMax = new Vector2(1f, 1f);
            badgeRT.pivot = new Vector2(1f, 1f);
            badgeRT.anchoredPosition = new Vector2(-16f, -14f);
            badgeRT.sizeDelta = new Vector2(146f, 40f);
            TextMeshProUGUI badgeTxt = InspectionUiFactory.MakeText("BadgeText", badgeRT, InspectionStrings.LastUsedBadge,
                18f, accent, TextAlignmentOptions.Center, FontStyles.Bold, true);
            InspectionUiFactory.Stretch(badgeTxt.rectTransform, 6f);
            lastUsedBadge = badgeRT.gameObject;
            lastUsedBadge.SetActive(false);

            statusLabel = InspectionUiFactory.MakeText("StatusLabel", card, string.Empty, 18f,
                InspectionUiFactory.ColRed, TextAlignmentOptions.Right, FontStyles.Bold, true);
            statusLabel.rectTransform.anchorMin = new Vector2(1f, 0f);
            statusLabel.rectTransform.anchorMax = new Vector2(1f, 0f);
            statusLabel.rectTransform.pivot = new Vector2(1f, 0f);
            statusLabel.rectTransform.anchoredPosition = new Vector2(-16f, 10f);
            statusLabel.rectTransform.sizeDelta = new Vector2(240f, 26f);

            TextMeshProUGUI dTxt = InspectionUiFactory.MakeText("Description", card, desc, 21f,
                InspectionUiFactory.ColText, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            dTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            dTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            dTxt.rectTransform.offsetMin = new Vector2(38f, 34f);
            dTxt.rectTransform.offsetMax = new Vector2(-18f, -66f);
            dTxt.enableAutoSizing = true;
            dTxt.fontSizeMin = 18f;
            dTxt.fontSizeMax = 21f;
            dTxt.overflowMode = TextOverflowModes.Overflow;

            return btn;
        }

        private void SelectMode(ArScanMode mode, Action<ArScanMode> onModeSelected)
        {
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

            bool ppeAvailable = PpeModeController.IsAvailable(out _);
            if (ppeBtn != null) ppeBtn.interactable = ppeAvailable;
            if (ppeStatusLabel != null)
                ppeStatusLabel.text = ppeAvailable ? string.Empty : InspectionStrings.UnavailableBadge;

            int saved = PlayerPrefs.GetInt(PrefKeyArMode, 0);
            if (quickLastBadge != null) quickLastBadge.SetActive(saved == (int)ArScanMode.QuickScan);
            if (inspectionLastBadge != null) inspectionLastBadge.SetActive(catalogLoaded && saved == (int)ArScanMode.Inspection);
            if (qrLastBadge != null) qrLastBadge.SetActive(catalogLoaded && saved == (int)ArScanMode.QrScan);
            if (ppeLastBadge != null) ppeLastBadge.SetActive(ppeAvailable && saved == (int)ArScanMode.Ppe);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }
    }
}
