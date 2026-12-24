namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>Basic-Latin UI strings for PPE Check (safe for TMP's default font).</summary>
    public static class PpeStrings
    {
        public const string CardTitle = "PPE CHECK";
        public const string CardDesc = "AI checks your PPE with the camera";

        public const string Disclaimer = "AI-assisted training aid. It does not replace a supervisor's check.";

        public const string GuidanceDefault = "Stand 2-3 m away, head to boots in view";
        public const string GuidanceCalibrating = "Point the camera at the person";
        public const string GuidancePointAtWorker = "Point the camera at the person";
        public const string GuidanceMultiplePeople = "Checking the nearest person";
        public const string GuidanceHoldSteady = "All required PPE seen - hold steady";
        public const string GuidanceTimeoutFallback = "Scanning for a person";

        public const string StatusWaiting = "WAIT";
        public const string StatusDetected = "SEEN";
        public const string StatusConfirmed = "OK";
        public const string StatusMissing = "MISS";
        public const string StatusOk = "OK";

        public const string BtnFinish = "FINISH";
        public const string BtnRetry = "RETRY";
        public const string BtnBack = "BACK";
        public const string BtnDone = "DONE";
        public const string BtnMainMenu = "MAIN MENU";
        public const string BtnMode = "MODE";

        public const string VerdictVerified = "PPE VERIFIED";
        public const string VerdictNotCleared = "NOT CLEARED";
        public const string NoneText = "None";

        public const string CameraUnavailable = "AR camera unavailable. Return to Mode Selector.";
        public const string RepeatedFailureError = "PPE check stopped. Please try again.";
        public const string ClassMismatchError = "PPE check is unavailable right now. Please try again later.";
        public const string GenericUnavailable = "PPE Check unavailable";
    }
}
