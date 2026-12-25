using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using TMPro;

namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Procedural uGUI and TextMeshPro factory for the AR Inspection Engine.
    /// </summary>
    public static class InspectionUiFactory
    {
        public static readonly Color ColBg = new Color(0.039f, 0.055f, 0.082f, 0.96f);
        public static readonly Color ColPanel = new Color(0.059f, 0.082f, 0.125f, 0.96f);
        public static readonly Color ColCard = new Color(0.086f, 0.118f, 0.176f, 0.98f);
        public static readonly Color ColSubCard = new Color(0.110f, 0.149f, 0.220f, 0.95f);
        public static readonly Color ColBorder = new Color(0.200f, 0.275f, 0.392f, 1f);
        public static readonly Color ColAmber = new Color(0.984f, 0.749f, 0.141f, 1f);
        public static readonly Color ColCyan = new Color(0.220f, 0.741f, 0.973f, 1f);
        public static readonly Color ColGreen = new Color(0.180f, 0.835f, 0.451f, 1f);
        public static readonly Color ColRed = new Color(0.922f, 0.302f, 0.294f, 1f);
        public static readonly Color ColGreenBtn = new Color(0.114f, 0.471f, 0.267f, 1f);
        public static readonly Color ColRedBtn = new Color(0.541f, 0.145f, 0.145f, 1f);
        public static readonly Color ColCyanBtn = new Color(0.075f, 0.361f, 0.522f, 1f);
        public static readonly Color ColMutedBtn = new Color(0.165f, 0.212f, 0.290f, 1f);
        public static readonly Color ColText = new Color(0.937f, 0.957f, 0.980f, 1f);
        public static readonly Color ColMuted = new Color(0.620f, 0.690f, 0.776f, 1f);

        public const float MinTouchSize = 120f;

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            EventSystem existing = Object.FindAnyObjectByType<EventSystem>();
            if (existing != null) return;

            GameObject go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        public static Canvas CreateOverlayCanvas(string name, int sortingOrder, out CanvasScaler scaler, out RectTransform safeArea)
        {
            GameObject go = new GameObject(name);
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            go.AddComponent<GraphicRaycaster>();

            safeArea = MakeRect("SafeArea", go.transform);
            ApplySafeArea(safeArea);
            return canvas;
        }

        public static void ApplySafeArea(RectTransform safeArea)
        {
            if (safeArea == null) return;
            int w = Screen.width;
            int h = Screen.height;
            if (w <= 0 || h <= 0)
            {
                Stretch(safeArea);
                return;
            }
            Rect sa = Screen.safeArea;
            safeArea.anchorMin = new Vector2(sa.xMin / w, sa.yMin / h);
            safeArea.anchorMax = new Vector2(sa.xMax / w, sa.yMax / h);
            safeArea.offsetMin = Vector2.zero;
            safeArea.offsetMax = Vector2.zero;
        }

        public static RectTransform MakeRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Stretch(RectTransform rt, float pad = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
        }

        public static Image MakeImage(string name, Transform parent, Color color, bool raycast = false)
        {
            RectTransform rt = MakeRect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public static RectTransform MakeBorderedPanel(string name, Transform parent, Color borderCol, Color fillCol, float borderWidth = 2f, bool raycast = false)
        {
            Image outer = MakeImage(name, parent, borderCol, raycast);
            Image inner = MakeImage("Fill", outer.transform, fillCol, false);
            Stretch(inner.rectTransform, borderWidth);
            return outer.rectTransform;
        }

        public static TextMeshProUGUI MakeText(string name, Transform parent, string text, float fontSize, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Left, FontStyles style = FontStyles.Normal, bool autoSize = false)
        {
            RectTransform rt = MakeRect(name, parent);
            TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            tmp.richText = true;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            if (autoSize)
            {
                tmp.enableAutoSizing = true;
                tmp.fontSizeMax = fontSize;
                tmp.fontSizeMin = Mathf.Max(16f, fontSize * 0.6f);
            }
            return tmp;
        }

        public static Button MakeButton(string name, Transform parent, string label, Color bgCol, Color borderCol, float fontSize,
            UnityEngine.Events.UnityAction onClick, out TextMeshProUGUI labelOut)
        {
            RectTransform rt = MakeBorderedPanel(name, parent, borderCol, bgCol, 2f, true);
            Image target = rt.GetComponent<Image>();
            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = target;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            cb.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.55f);
            cb.fadeDuration = 0.06f;
            btn.colors = cb;

            Navigation nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;

            if (onClick != null) btn.onClick.AddListener(onClick);

            labelOut = MakeText("Label", rt, label, fontSize, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, true);
            labelOut.fontSizeMax = fontSize;
            labelOut.fontSizeMin = Mathf.Max(18f, fontSize * 0.72f);
            labelOut.lineSpacing = 2f;
            Stretch(labelOut.rectTransform, 14f);
            return btn;
        }

        public static float MeasureTextHeight(TextMeshProUGUI text, string value, float width)
        {
            if (text == null) return 0f;
            bool auto = text.enableAutoSizing;
            float min = text.fontSizeMin;
            float max = text.fontSizeMax;
            float size = auto ? Mathf.Max(max, text.fontSize) : text.fontSize;
            if (auto) text.enableAutoSizing = false;
            text.fontSize = size;
            float height = text.GetPreferredValues(value ?? text.text ?? string.Empty, Mathf.Max(40f, width), 0f).y;
            if (auto)
            {
                text.fontSizeMin = min;
                text.fontSizeMax = max;
                text.enableAutoSizing = true;
            }
            return height;
        }

        public static ScrollRect MakeVerticalScroll(string name, Transform parent, out RectTransform contentRT, float spacing = 16f, int pad = 16)
        {
            RectTransform scrollRT = MakeRect(name, parent);
            ScrollRect sr = scrollRT.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30f;

            Image viewportImg = MakeImage("Viewport", scrollRT, new Color(0f, 0f, 0f, 0.01f), true);
            Stretch(viewportImg.rectTransform);
            viewportImg.gameObject.AddComponent<RectMask2D>();
            sr.viewport = viewportImg.rectTransform;

            contentRT = MakeRect("Content", viewportImg.transform);
            contentRT.anchorMin = new Vector2(0f, 1f);
            contentRT.anchorMax = new Vector2(1f, 1f);
            contentRT.pivot = new Vector2(0.5f, 1f);
            contentRT.anchoredPosition = Vector2.zero;
            contentRT.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup vlg = contentRT.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = new RectOffset(pad, pad, pad, pad);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = contentRT.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sr.content = contentRT;
            return sr;
        }

        public static LayoutElement AddLayoutElement(GameObject go, float minHeight, float preferredHeight = -1f)
        {
            LayoutElement le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.minHeight = minHeight;
            if (preferredHeight >= 0f) le.preferredHeight = preferredHeight;
            return le;
        }
    }
}
