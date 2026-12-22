using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>
    /// Pooled screen-space detection box overlay (max 30 boxes) using cover-mapped coordinates
    /// and cached label strings for zero per-frame allocations.
    /// </summary>
    public sealed class PpeOverlayView
    {
        public const int MaxBoxes = 30;
        private const float NormalThickness = 4f;
        private const float SubjectThickness = 7f;

        private sealed class BoxSlot
        {
            public GameObject root;
            public RectTransform rt;
            public Image top;
            public Image bottom;
            public Image left;
            public Image right;
            public Image labelBg;
            public TextMeshProUGUI labelText;
            public string cachedLabelName;
            public int cachedPct = -1;
        }

        private readonly RectTransform containerRT;
        private readonly BoxSlot[] pool = new BoxSlot[MaxBoxes];
        private int activeCount;

        public PpeOverlayView(RectTransform fullCanvasParent)
        {
            containerRT = InspectionUiFactory.MakeRect("PpeOverlayBoxes", fullCanvasParent);
            InspectionUiFactory.Stretch(containerRT);
            containerRT.SetAsFirstSibling();

            for (int i = 0; i < MaxBoxes; i++)
            {
                BoxSlot slot = new BoxSlot();
                RectTransform rt = InspectionUiFactory.MakeRect("DetBox_" + i, containerRT);
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                slot.rt = rt;
                slot.root = rt.gameObject;

                slot.top = InspectionUiFactory.MakeImage("T", rt, Color.green, false);
                slot.top.rectTransform.anchorMin = new Vector2(0f, 1f);
                slot.top.rectTransform.anchorMax = new Vector2(1f, 1f);
                slot.top.rectTransform.pivot = new Vector2(0.5f, 1f);
                slot.top.rectTransform.anchoredPosition = Vector2.zero;
                slot.top.rectTransform.sizeDelta = new Vector2(0f, NormalThickness);

                slot.bottom = InspectionUiFactory.MakeImage("B", rt, Color.green, false);
                slot.bottom.rectTransform.anchorMin = new Vector2(0f, 0f);
                slot.bottom.rectTransform.anchorMax = new Vector2(1f, 0f);
                slot.bottom.rectTransform.pivot = new Vector2(0.5f, 0f);
                slot.bottom.rectTransform.anchoredPosition = Vector2.zero;
                slot.bottom.rectTransform.sizeDelta = new Vector2(0f, NormalThickness);

                slot.left = InspectionUiFactory.MakeImage("L", rt, Color.green, false);
                slot.left.rectTransform.anchorMin = new Vector2(0f, 0f);
                slot.left.rectTransform.anchorMax = new Vector2(0f, 1f);
                slot.left.rectTransform.pivot = new Vector2(0f, 0.5f);
                slot.left.rectTransform.anchoredPosition = Vector2.zero;
                slot.left.rectTransform.sizeDelta = new Vector2(NormalThickness, 0f);

                slot.right = InspectionUiFactory.MakeImage("R", rt, Color.green, false);
                slot.right.rectTransform.anchorMin = new Vector2(1f, 0f);
                slot.right.rectTransform.anchorMax = new Vector2(1f, 1f);
                slot.right.rectTransform.pivot = new Vector2(1f, 0.5f);
                slot.right.rectTransform.anchoredPosition = Vector2.zero;
                slot.right.rectTransform.sizeDelta = new Vector2(NormalThickness, 0f);

                slot.labelBg = InspectionUiFactory.MakeImage("LabelBg", rt, new Color(0.03f, 0.05f, 0.08f, 0.85f), false);
                slot.labelBg.rectTransform.anchorMin = new Vector2(0f, 1f);
                slot.labelBg.rectTransform.anchorMax = new Vector2(0f, 1f);
                slot.labelBg.rectTransform.pivot = new Vector2(0f, 0f);
                slot.labelBg.rectTransform.anchoredPosition = new Vector2(0f, 2f);
                slot.labelBg.rectTransform.sizeDelta = new Vector2(210f, 34f);

                slot.labelText = InspectionUiFactory.MakeText("LabelTxt", slot.labelBg.transform, string.Empty,
                    20f, Color.white, TextAlignmentOptions.Left, FontStyles.Bold, false);
                InspectionUiFactory.Stretch(slot.labelText.rectTransform, 6f);

                slot.root.SetActive(false);
                pool[i] = slot;
            }
        }

        public void SetVisible(bool visible)
        {
            if (containerRT != null) containerRT.gameObject.SetActive(visible);
            if (!visible) Clear();
        }

        public void Clear()
        {
            for (int i = 0; i < MaxBoxes; i++)
            {
                if (pool[i].root.activeSelf)
                    pool[i].root.SetActive(false);
            }
            activeCount = 0;
        }

        public void BeginFrame()
        {
            activeCount = 0;
        }

        public void PushBox(Rect uprightNormBox, int uprightW, int uprightH, string label, float conf, Color color, bool thick)
        {
            if (activeCount >= MaxBoxes || containerRT == null) return;

            float canvasW = containerRT.rect.width;
            float canvasH = containerRT.rect.height;
            if (canvasW <= 1f || canvasH <= 1f) return;

            Rect screenRect = PpeGeometry.UprightNormRectToScreenCover(uprightNormBox, uprightW, uprightH, canvasW, canvasH);
            if (screenRect.width < 4f || screenRect.height < 4f) return;

            BoxSlot slot = pool[activeCount++];
            if (!slot.root.activeSelf) slot.root.SetActive(true);

            slot.rt.anchoredPosition = new Vector2(screenRect.xMin, -screenRect.yMin);
            slot.rt.sizeDelta = new Vector2(screenRect.width, screenRect.height);

            float t = thick ? SubjectThickness : NormalThickness;
            slot.top.rectTransform.sizeDelta = new Vector2(0f, t);
            slot.bottom.rectTransform.sizeDelta = new Vector2(0f, t);
            slot.left.rectTransform.sizeDelta = new Vector2(t, 0f);
            slot.right.rectTransform.sizeDelta = new Vector2(t, 0f);

            slot.top.color = color;
            slot.bottom.color = color;
            slot.left.color = color;
            slot.right.color = color;
            slot.labelText.color = color;

            int pct = Mathf.Clamp(Mathf.RoundToInt(conf * 100f), 0, 100);
            if (!string.Equals(slot.cachedLabelName, label, System.StringComparison.Ordinal) || Mathf.Abs(slot.cachedPct - pct) >= 2)
            {
                slot.cachedLabelName = label;
                slot.cachedPct = pct;
                slot.labelText.text = label + " " + pct + "%";
            }
        }

        public void EndFrame()
        {
            for (int i = activeCount; i < MaxBoxes; i++)
            {
                if (pool[i].root.activeSelf)
                    pool[i].root.SetActive(false);
            }
        }
    }
}
