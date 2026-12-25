namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Centralized user-visible strings for the AR Inspection Engine.
    /// </summary>
    public static class InspectionStrings
    {
        // Mode Selector
        public const string SelectorTitle = "AR TRAINING MODES";
        public const string SelectorSubtitle = "Choose how you want to inspect mine equipment and signage.";
        public const string LastUsedBadge = "LAST USED";
        public const string UnavailableBadge = "UNAVAILABLE";
        public const string CatalogFallbackBanner = "Inspection catalog unavailable - Quick Scan only.";

        public const string ModeQuickTitle = "QUICK SCAN";
        public const string ModeQuickDesc = "Classic 6-item AR equipment & signage scan with quick quiz.";
        public const string ModeInspectionTitle = "INSPECTION";
        public const string ModeInspectionDesc = "Point at equipment or hazard signs to inspect checks, accept/reject defects, and answer SOP questions.";
        public const string ModeQrTitle = "QR EQUIPMENT SCAN";
        public const string ModeQrDesc = "Scan CoalMineVR QR tags on equipment and fixed plant for full pre-shift inspection.";

        // Common buttons
        public const string BtnBack = "BACK";
        public const string BtnMode = "MODE";
        public const string BtnFinishInspection = "FINISH INSPECTION";
        public const string BtnConfirm = "CONFIRM";
        public const string BtnCancel = "CANCEL";
        public const string BtnContinue = "CONTINUE";
        public const string BtnInspectDecide = "INSPECT & DECIDE";
        public const string BtnAccept = "ACCEPT (FIT FOR USE)";
        public const string BtnReject = "REJECT (TAG OUT)";
        public const string BtnNext = "NEXT";
        public const string BtnDone = "DONE";
        public const string BtnMainMenu = "MAIN MENU";

        // HUD & Prompts
        public const string PromptPointCamera = "Point camera at equipment or signage target...";
        public const string TargetScannedToast = "Scan confirmed - inspection started";
        public const string QuestionReadyToast = "Safety question ready - choose an answer";
        public const string QuickScanNewTargetToast = "This target is used in Inspection mode";
        public const string ConfirmModeSwitch = "End current inspection session and return to Mode Selector?";
        public const string ConfirmBackExit = "End current inspection session and return to Mode Selector?";
        public const string ConfirmTitle = "END INSPECTION?";

        // Item Flow
        public const string StepCardTag = "EQUIPMENT INSPECTION";
        public const string StepDecisionTag = "MAKE DECISION";
        public const string StepQuestionTag = "SAFETY QUESTION";
        public const string StepResultTag = "INSPECTION RESULT";
        public const string AlreadyInspectedTitle = "ALREADY INSPECTED";
        public const string AlreadyInspectedBody = "This item has already been inspected twice in this session and will not score again.";
        public const string DecisionPrompt = "Review the inspection checks above. Is this item fit for shift use, or must it be tagged out?";
        public const string ExplanationHeader = "EXPLANATION";

        public const string OutcomeCriticalMiss = "CRITICAL MISS - DEFECTIVE ITEM ACCEPTED";
        public const string OutcomeFalseReject = "FALSE REJECT - SERVICEABLE ITEM TAGGED OUT";
        public const string OutcomeDecisionCorrect = "INSPECTION DECISION CORRECT";
        public const string OutcomeQuizCorrect = "SAFETY QUESTION: CORRECT";
        public const string OutcomeQuizIncorrect = "SAFETY QUESTION: INCORRECT";

        // Report Screen
        public const string ReportTitle = "PRE-SHIFT INSPECTION REPORT";
        public const string VerdictPass = "PASS";
        public const string VerdictFail = "FAIL";
        public const string LabelItemsInspected = "ITEMS INSPECTED";
        public const string LabelTotalScore = "TOTAL SCORE";
        public const string LabelCriticalMisses = "CRITICAL MISSES";
        public const string LabelFalseRejects = "FALSE REJECTS";
        public const string LabelNone = "None";

        // QR Mode
        public const string QrHint = "Hold the phone 15-30 cm from the tag. Keep the tag flat and well lit.";
        public const string QrSearching = "Searching...";
        public const string QrInvalidTagToast = "Not a CoalMineVR tag";
        public const string QrNoCameraError = "Camera unavailable. Go back and check camera permission.";

        // Report helper copy
        public const string ReportPassSummary = "All required inspection checks passed.";
        public const string ReportNeedMoreItems = "More equipment needs to be inspected before a pass can be awarded.";
        public const string ReportScoreTooLow = "The inspection score is below the pass mark.";
        public const string ReportCriticalMiss = "Defective equipment was accepted for use.";
        public const string ReportTimeUp = "Time up";

        public static string FormatTagFound(string title) => "Tag found: " + title;
        public static string FormatHudCount(int count) => "INSPECTED: " + count;
        public static string FormatHudScore(int earned, int possible) => "SCORE: " + earned + " / " + possible;
        public static string FormatPointsAwarded(int earned, int max) => "SCORE: " + earned + " / " + max;
    }
}
