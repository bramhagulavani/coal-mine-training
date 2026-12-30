using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// The interface of the curved route: colours, icons and sizes of Scenarios 3 to 5, and the debrief as a list that
/// scrolls. The straight route and marker mode keep the interface they always had.
/// </summary>
public partial class MineSimulationManager
{
    private static bool styled;                 // set again at every start

    private Sprite icoTick, icoCross, icoWarning;
    private Image cardResultIcon;
    private readonly Image[] dbRowIcon = new Image[TotalDecisions];
    private float cardScale = 1f, debriefScale = 1f;

    static string Hex(Color c) { return "#" + ColorUtility.ToHtmlStringRGB(c); }

    // A word for a value that otherwise only changes its colour.
    static string Word(bool show, string word) { return styled && show ? "<size=58%>" + word + " </size>" : ""; }

    // Before the first element of the interface is built.
    void StartInterface()
    {
        styled = !path.IsStraight && effects.interfaceStyle;
        if (path.IsStraight) return;
        const float s = 64f, line = 5f;
        icoTick = MakeSprite((int)s, (x, y) => line - Mathf.Min(ToLine(x, y, 12f, 31f, 26f, 17f), ToLine(x, y, 26f, 17f, 52f, 47f)));
        icoCross = MakeSprite((int)s, (x, y) => line - Mathf.Min(ToLine(x, y, 16f, 16f, 48f, 48f), ToLine(x, y, 16f, 48f, 48f, 16f)));
        icoWarning = MakeSprite((int)s, (x, y) =>
        {
            float frame = Mathf.Min(ToLine(x, y, 8f, 10f, 56f, 10f), Mathf.Min(ToLine(x, y, 8f, 10f, 32f, 54f), ToLine(x, y, 56f, 10f, 32f, 54f)));
            float mark = Mathf.Min(ToLine(x, y, 32f, 26f, 32f, 39f), new Vector2(x - 32f, y - 18f).magnitude);
            return 3.5f - Mathf.Min(frame, mark);
        });
    }

    static float ToLine(float x, float y, float ax, float ay, float bx, float by)
    {
        Vector2 a = new Vector2(ax, ay), along = new Vector2(bx, by) - a, to = new Vector2(x, y) - a;
        float t = Mathf.Clamp01(Vector2.Dot(to, along) / along.sqrMagnitude);
        return (to - along * t).magnitude;
    }

    Image Icon(Transform parent, Vector2 anchor, Vector2 at, float size, Sprite sprite, Color color)
    {
        return UIImage(UIRect("Icon", parent, anchor, new Vector2(0.5f, 0.5f), at, new Vector2(size, size)), sprite, color);
    }

    // ---------------------------------------------------------------- Fitting the screen
    // Size of the canvas in its own units. The scaler itself follows a frame later.
    static Vector2 CanvasSize(int width, int height)
    {
        float scale = width < height ? Mathf.Sqrt(width / 1080f * (height / 1920f)) : height / 1080f;
        return new Vector2(width, height) / scale;
    }

    // Phones are narrower than the 1080 units that the interface was drawn for, so the plates at the top and the
    // cards would overlap or reach over the edge.
    void FitInterface()
    {
        if (canvas == null || Screen.width <= 0 || Screen.height <= 0) return;
        Vector2 size = CanvasSize(Screen.width, Screen.height);
        if (styled) FitHud(size.x * (safeRoot.anchorMax.x - safeRoot.anchorMin.x));
        if (styled && cardRoot != null)
        {
            cardScale = FitCard((RectTransform)cardRoot.transform.GetChild(0), size);
            if (debriefRoot != null && debriefList == null) debriefScale = FitCard((RectTransform)debriefRoot.transform.GetChild(0), size);
        }
        if (debriefList != null) LayoutDebrief(size);
    }

    static float FitCard(RectTransform card, Vector2 screen)
    {
        const float edge = 20f;
        float scale = Mathf.Min(1f, Mathf.Min((screen.x - 2f * edge) / card.sizeDelta.x, (screen.y - 2f * edge) / card.sizeDelta.y));
        card.localScale = Vector3.one * scale;
        return scale;
    }

    void FitHud(float width)
    {
        const float edge = 20f, gap = 10f, detector = 290f;
        float clock = width < 1040f ? 240f : 280f, inner = width - 2f * edge;
        RectTransform status = Plate("StatusPlate", Mathf.Min(680f, inner - gap - clock));
        foreach (Transform child in status)
            if (child.TryGetComponent(out TextMeshProUGUI line))
            {
                line.rectTransform.sizeDelta = new Vector2(status.sizeDelta.x - 44f, line.rectTransform.sizeDelta.y);
                line.textWrappingMode = TextWrappingModes.NoWrap;
                line.overflowMode = TextOverflowModes.Ellipsis;
            }
        Plate("TimerPlate", clock);
        timerText.rectTransform.sizeDelta = new Vector2(clock - 20f, timerText.rectTransform.sizeDelta.y);

        RectTransform objective = Plate("ObjectiveStrip", Mathf.Min(980f, inner));
        objectiveText.rectTransform.sizeDelta = new Vector2(objective.sizeDelta.x - 206f, objectiveText.rectTransform.sizeDelta.y);

        float air = Mathf.Min(650f, inner - gap - detector);
        o2Group.sizeDelta = new Vector2(air, o2Group.sizeDelta.y);
        o2Label.rectTransform.sizeDelta = new Vector2(air - 214f, o2Label.rectTransform.sizeDelta.y);
        o2Label.enableAutoSizing = true;
        o2Label.fontSizeMin = 17f;
        o2Label.fontSizeMax = 23f;
        o2Label.textWrappingMode = TextWrappingModes.NoWrap;
        o2Frame.rectTransform.sizeDelta = new Vector2(air - 40f, o2Frame.rectTransform.sizeDelta.y);

        // On a narrow screen it lies above the mask button, which must stay free.
        const float maskButtonRoom = 390f;
        toastRT.sizeDelta = new Vector2(Mathf.Min(960f, inner), toastRT.sizeDelta.y);
        toastRT.anchoredPosition = new Vector2(0f, width < 960f + 2f * maskButtonRoom ? 400f : 300f);
        toastText.rectTransform.sizeDelta = new Vector2(toastRT.sizeDelta.x - 40f, 80f);
        toastText.enableAutoSizing = true;
        toastText.fontSizeMin = 24f;
        toastText.fontSizeMax = 31f;
        hintText.rectTransform.sizeDelta = new Vector2(Mathf.Min(1300f, inner), 60f);
        focusLabel.rectTransform.sizeDelta = new Vector2(Mathf.Min(840f, inner), focusLabel.rectTransform.sizeDelta.y);
    }

    RectTransform Plate(string plate, float width)
    {
        RectTransform rt = (RectTransform)safeRoot.Find(plate);
        rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
        return rt;
    }

    // ---------------------------------------------------------------- Debrief as a list
    private sealed class DebriefRow
    {
        public RectTransform Place;
        public CanvasGroup Group;
        public TextMeshProUGUI Text;            // decides the height, or null for a fixed height
        public float Above, Below, Height;      // room above and below the text, or the fixed height
        public float Top, Shown;
    }

    private RectTransform debriefPanel, debriefView, debriefContent;
    private ScrollRect debriefList;             // null when the fixed certificate is used
    private readonly List<DebriefRow> debriefRows = new List<DebriefRow>();
    private const float DebriefEdge = 36f, DebriefHeader = 172f, DebriefFooter = 150f, DebriefGap = 12f;

    void BuildDebriefList(RectTransform backdrop)
    {
        Vector2 mid = new Vector2(0.5f, 0.5f), tl = new Vector2(0f, 1f);
        debriefPanel = UIPanel("CertPanel", backdrop, mid, mid, Vector2.zero, new Vector2(1000f, 1000f), UIPanelSolid, true);
        HazardStripe(debriefPanel, 18f);

        // The verdict and the buttons stay in place. Everything between them scrolls.
        TextMeshProUGUI org = UIText("Org", debriefPanel, tl, tl, new Vector2(DebriefEdge, -26f), new Vector2(0f, 50f),
                                     "DIRECTORATE GENERAL OF MINES SAFETY  -  EMERGENCY EVACUATION DRILL", 20f, UIMuted, TextAlignmentOptions.Left, FontStyles.Bold);
        org.enableAutoSizing = true;
        org.fontSizeMin = 17f;
        org.fontSizeMax = 20f;
        WidthOf(org.rectTransform, DebriefEdge, 356f);
        TextMeshProUGUI title = UIText("Title", debriefPanel, tl, tl, new Vector2(DebriefEdge, -80f), new Vector2(0f, 84f),
                                       "DGMS COMPETENCY ASSESSMENT CERTIFICATE", 34f, UIAmber, TextAlignmentOptions.Left, FontStyles.Bold);
        WidthOf(title.rectTransform, DebriefEdge, 356f);

        RectTransform stamp = UIRect("Stamp", debriefPanel, Vector2.one, mid, new Vector2(-180f, -96f), new Vector2(300f, 114f));
        stamp.localRotation = Quaternion.Euler(0f, 0f, 5f);
        dbStampFrame = UIImage(stamp, sprRoundLine, UIGreen);
        dbStamp = UIText("StampText", stamp, mid, mid, Vector2.zero, new Vector2(280f, 96f), "", 44f, UIGreen, TextAlignmentOptions.Center, FontStyles.Bold);
        dbStamp.enableAutoSizing = true;
        dbStamp.fontSizeMin = 26f;
        dbStamp.fontSizeMax = 44f;

        debriefView = UIRect("List", debriefPanel, mid, mid, Vector2.zero, Vector2.zero);
        Stretch(debriefView);
        debriefView.offsetMin = new Vector2(DebriefEdge - 12f, DebriefFooter);
        debriefView.offsetMax = new Vector2(12f - DebriefEdge, -DebriefHeader);
        UIImage(debriefView, null, Color.clear, true);      // the finger can also drag between the rows
        debriefView.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(0, 30);

        debriefContent = UIRect("Content", debriefView, tl, tl, Vector2.zero, Vector2.zero);
        WidthOf(debriefContent, 0f, 0f);
        debriefList = debriefView.gameObject.AddComponent<ScrollRect>();
        debriefList.content = debriefContent;
        debriefList.viewport = debriefView;
        debriefList.horizontal = false;
        debriefList.movementType = ScrollRect.MovementType.Elastic;
        debriefList.elasticity = 0.12f;
        debriefList.inertia = true;
        debriefList.decelerationRate = 0.12f;
        debriefList.scrollSensitivity = 40f;
        AddScrollbar();

        dbMeta = UIText("Meta", Row(false).Place, tl, tl, new Vector2(4f, 0f), Vector2.zero, "", 22f, UIMuted, TextAlignmentOptions.TopLeft);
        TextRow(dbMeta, 4f, 4f, 0f, 6f);

        DebriefRow tiles = Row(false);
        tiles.Height = 138f;
        string[] names = { "ESCAPE TIME", "DECISIONS", "SAFETY SCORE", "O2 RESERVE" };
        TextMeshProUGUI[] values = new TextMeshProUGUI[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            RectTransform tile = UIPanel("Tile" + i, tiles.Place, mid, mid, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.04f));
            tile.anchorMin = new Vector2(i / 4f, 0f);
            tile.anchorMax = new Vector2((i + 1) / 4f, 1f);
            tile.offsetMin = new Vector2(i == 0 ? 0f : 6f, 0f);
            tile.offsetMax = new Vector2(i == 3 ? 0f : -6f, 0f);
            WidthOf(UIText("TileLabel", tile, tl, tl, new Vector2(14f, -10f), new Vector2(0f, 26f), names[i], 19f, UIMuted, TextAlignmentOptions.Left, FontStyles.Bold).rectTransform, 14f, 8f);
            values[i] = UIText("TileValue", tile, tl, tl, new Vector2(14f, -36f), new Vector2(0f, 96f), "--", 50f, UITextCol, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            WidthOf(values[i].rectTransform, 14f, 6f);
        }
        dbTime = values[0]; dbDecisions = values[1]; dbScore = values[2]; dbO2 = values[3];

        TextRow(UIText("TableHeader", Row(false).Place, tl, tl, Vector2.zero, Vector2.zero, "COMPETENCY ASSESSMENT", 22f, UIMuted, TextAlignmentOptions.TopLeft, FontStyles.Bold), 4f, 4f, 8f, 0f);

        for (int i = 0; i < TotalDecisions; i++)
        {
            RectTransform row = Row(true).Place;
            RectTransform chip = UIRect("Chip", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), Vector2.zero);
            chip.anchorMin = Vector2.zero;
            chip.anchorMax = new Vector2(0f, 1f);
            chip.offsetMin = new Vector2(12f, 14f);
            chip.offsetMax = new Vector2(20f, -14f);
            dbRowChip[i] = UIImage(chip, sprRound, UIMuted);
            dbRowIcon[i] = Icon(row, tl, new Vector2(56f, -38f), 44f, icoTick, UIMuted);
            UIText("Title", row, tl, tl, new Vector2(90f, -16f), new Vector2(560f, 44f), "<color=" + Hex(UIMuted) + ">" + comps[i].code + "</color>  " + comps[i].title, 27f, UITextCol, TextAlignmentOptions.Left, FontStyles.Bold);
            dbRowStatus[i] = UIText("Status", row, Vector2.one, Vector2.one, new Vector2(-18f, -16f), new Vector2(190f, 44f), "", 26f, UIMuted, TextAlignmentOptions.Right, FontStyles.Bold);
            dbRowNote[i] = UIText("Note", row, tl, tl, Vector2.zero, Vector2.zero, "", 25f, UITextCol, TextAlignmentOptions.TopLeft);
            TextRow(dbRowNote[i], 90f, 20f, 66f, 18f);
        }

        dbOutcome = UIText("Outcome", Row(true).Place, tl, tl, Vector2.zero, Vector2.zero, "", 26f, UITextCol, TextAlignmentOptions.TopLeft);
        TextRow(dbOutcome, 24f, 20f, 18f, 20f);

        // The whole row opens the report. It has no press effect, because that would catch the finger that scrolls.
        DebriefRow sync = Row(true);
        dbSyncPill = sync.Place;
        dbSyncLed = Icon(dbSyncPill, new Vector2(0f, 0.5f), new Vector2(30f, 0f), 18f, sprCircle, UIAmber);
        dbSync = UIText("Sync", dbSyncPill, tl, tl, Vector2.zero, Vector2.zero, "", 23f, UIMuted, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        TextRow(dbSync, 56f, 20f, 31f, 31f);
        sync.Height = 118f;
        Image face = dbSyncPill.GetComponent<Image>();
        face.raycastTarget = true;
        Button report = dbSyncPill.gameObject.AddComponent<Button>();
        report.targetGraphic = face;
        report.transition = Selectable.Transition.None;
        report.onClick.AddListener(OpenSessionReport);

        FooterButton("RetryBtn", 0f, "RETRY DRILL", new Color(0.075f, 0.36f, 0.52f, 1f)).onClick.AddListener(RetryDrill);
        FooterButton("ReturnBtn", 1f, "RETURN TO DISPATCH", new Color(0.10f, 0.48f, 0.27f, 1f)).onClick.AddListener(SaveAndReturn);
    }

    Button FooterButton(string buttonName, float side, string label, Color color)
    {
        Button button = UIButton(buttonName, debriefPanel, Vector2.zero, Vector2.zero, new Vector2(400f, 118f), label, color, 28f, out TextMeshProUGUI text);
        RectTransform rt = (RectTransform)button.transform;
        rt.anchorMin = new Vector2(side * 0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f + side * 0.5f, 0f);
        rt.offsetMin = new Vector2(side == 0f ? DebriefEdge : 10f, 16f);
        rt.offsetMax = new Vector2(side == 0f ? -10f : -DebriefEdge, 134f);
        Stretch(text.rectTransform, 12f);
        return button;
    }

    void AddScrollbar()
    {
        RectTransform track = UIRect("Scrollbar", debriefPanel, Vector2.one, Vector2.one, Vector2.zero, Vector2.zero);
        track.anchorMin = new Vector2(1f, 0f);
        track.offsetMin = new Vector2(-20f, DebriefFooter + 16f);
        track.offsetMax = new Vector2(-12f, -DebriefHeader - 16f);
        UIImage(track, null, new Color(1f, 1f, 1f, 0.05f));
        RectTransform handle = UIRect("Handle", track, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        Stretch(handle);
        Image face = UIImage(handle, null, UIAmber);
        Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.handleRect = handle;
        bar.targetGraphic = face;
        bar.interactable = false;       // it only shows the place
        bar.transition = Selectable.Transition.None;
        debriefList.verticalScrollbar = bar;
        debriefList.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    DebriefRow Row(bool plate)
    {
        Vector2 tl = new Vector2(0f, 1f);
        RectTransform rt = plate ? UIPanel("Row" + debriefRows.Count, debriefContent, tl, tl, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.04f))
                                 : UIRect("Row" + debriefRows.Count, debriefContent, tl, tl, Vector2.zero, Vector2.zero);
        WidthOf(rt, 12f, 12f);
        DebriefRow row = new DebriefRow { Place = rt, Group = rt.gameObject.AddComponent<CanvasGroup>() };
        debriefRows.Add(row);
        return row;
    }

    // Spreads an element over the width of its parent and leaves its height as it is.
    static void WidthOf(RectTransform rt, float left, float right)
    {
        rt.anchorMin = new Vector2(0f, rt.anchorMin.y);
        rt.anchorMax = new Vector2(1f, rt.anchorMax.y);
        rt.offsetMin = new Vector2(left, rt.offsetMin.y);
        rt.offsetMax = new Vector2(-right, rt.offsetMax.y);
    }

    // The last row gets the height that this text needs.
    void TextRow(TextMeshProUGUI text, float left, float right, float above, float below)
    {
        DebriefRow row = debriefRows[debriefRows.Count - 1];
        row.Text = text;
        row.Above = above;
        row.Below = below;
        text.rectTransform.anchoredPosition = new Vector2(left, -above);
        WidthOf(text.rectTransform, left, right);
    }

    void LayoutDebrief(Vector2 screen)
    {
        const float edge = 20f, widest = 1240f, tallest = 1640f;
        Vector2 size = new Vector2(Mathf.Min(widest, screen.x - 2f * edge), Mathf.Min(tallest, screen.y - 4f * edge));
        float width = size.x - 2f * (DebriefEdge - 12f) - 24f, y = 6f;
        foreach (DebriefRow row in debriefRows)
        {
            float height = row.Height;
            if (row.Text != null)
            {
                RectTransform rt = row.Text.rectTransform;
                float room = width - rt.offsetMin.x + rt.offsetMax.x, needed = row.Text.GetPreferredValues(row.Text.text, room, 0f).y;
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, needed);
                height = Mathf.Max(height, row.Above + needed + row.Below);
            }
            row.Top = y;
            row.Place.sizeDelta = new Vector2(row.Place.sizeDelta.x, height);
            row.Place.anchoredPosition = new Vector2(row.Place.anchoredPosition.x, -y);
            y += height + DebriefGap;
        }
        debriefContent.sizeDelta = new Vector2(debriefContent.sizeDelta.x, y + 6f);
        size.y = Mathf.Min(size.y, y + 6f + DebriefHeader + DebriefFooter);     // no empty space on a tall screen
        debriefPanel.sizeDelta = size;
        debriefPanel.localScale = Vector3.one;
    }

    void OpenDebriefList()
    {
        foreach (DebriefRow row in debriefRows)
        {
            row.Shown = 0f;
            row.Group.alpha = 0f;
        }
        FitInterface();
        debriefList.velocity = Vector2.zero;
        debriefContent.anchoredPosition = new Vector2(debriefContent.anchoredPosition.x, 0f);
    }

    // Each row fades in when it comes into view, one after the other.
    void UpdateDebriefList(float dt)
    {
        const float fade = 0.4f, slide = 22f;
        if (debriefList == null || !debriefOpen) return;
        float bottom = debriefContent.anchoredPosition.y + debriefView.rect.height;
        bool ready = true;
        foreach (DebriefRow row in debriefRows)
        {
            if (row.Shown < 1f && ready && row.Top < bottom - 20f)
            {
                row.Shown = Mathf.Min(1f, row.Shown + Mathf.Min(dt, 0.05f) / fade);
                float eased = Mathf.SmoothStep(0f, 1f, row.Shown);
                row.Group.alpha = eased;
                row.Place.anchoredPosition = new Vector2(row.Place.anchoredPosition.x, -row.Top - slide * (1f - eased));
            }
            ready = row.Shown > 0.3f;
        }
    }

    void RetryDrill()
    {
        StopEffects();
        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }
}
