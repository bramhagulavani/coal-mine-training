namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>Basic-Latin UI strings for PPE Check (safe for TMP's default font).</summary>
    public static class PpeStrings
    {
        public const string CardTitle = "PPE CHECK";
        public const string CardDesc = "Check that your safety gear is worn correctly.";

        public const string Disclaimer = "Training aid only. A supervisor's check is still required.";

        public const string GuidanceDefault = "Stand 2-3 m away with head to boots in view";
        public const string GuidanceCalibrating = "Hold the camera on the person";
        public const string GuidancePointAtWorker = "Point the camera at the person";
        public const string GuidanceMultiplePeople = "Checking the nearest person";
        public const string GuidanceHoldSteady = "All clear - hold steady";
        public const string GuidanceTimeoutFallback = "Looking for a person";

        public const string StatusWaiting = "Waiting";
        public const string StatusDetected = "Detected";
        public const string StatusConfirmed = "Confirmed";
        public const string StatusMissing = "Missing";
        public const string StatusOk = "Confirmed";
        public const string StatusNotSeen = "Not detected";

        public const string BtnFinish = "FINISH CHECK";
        public const string BtnRetry = "SCAN AGAIN";
        public const string BtnBack = "BACK";
        public const string BtnDone = "DONE";
        public const string BtnMainMenu = "MAIN MENU";
        public const string BtnMode = "MODE";

        public const string VerdictVerified = "PPE VERIFIED";
        public const string VerdictNotCleared = "PPE NOT CLEARED";
        public const string NoneText = "None";

        public const string ReportSubtitle = "PPE CHECK RESULT";
        public const string ReportTimeLabel = "Time taken";
        public const string ReportRequiredLabel = "Required PPE confirmed";
        public const string ReportNotSeenLabel = "Not detected";
        public const string ReportAllConfirmed = "All required PPE was confirmed.";
        public const string ReportItemsHeader = "ITEM BREAKDOWN";

        public const string CameraUnavailable = "Camera unavailable. Go back and check camera permission.";
        public const string RepeatedFailureError = "PPE check stopped. Please try again.";
        public const string ClassMismatchError = "PPE check is unavailable right now. Please try again later.";
        public const string GenericUnavailable = "PPE Check unavailable";
    }
}
