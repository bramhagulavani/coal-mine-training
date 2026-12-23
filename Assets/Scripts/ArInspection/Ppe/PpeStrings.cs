namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>
    /// Centralized basic-Latin UI strings for the PPE Check mode.
    /// Avoids non-ASCII glyphs unsupported by TMP default font.
    /// </summary>
    public static class PpeStrings
    {
        public const string CardTitle = "PPE CHECK";
        public const string CardDesc = "AI checks your PPE with the camera";
        public const string HeaderTitle = "AI PPE PRE-ENTRY CHECK";

        public const string Disclaimer = "AI-assisted training aid. It does not replace a supervisor's check.";

        public const string GuidanceDefault = "Stand 2 to 3 m away, head to boots in view, good lighting";
        public const string GuidanceCalibrating = "CALIBRATING: point the camera at a person";
        public const string GuidancePointAtWorker = "Point the camera at the worker";
        public const string GuidanceMultiplePeople = "Multiple people: checking the nearest";
        public const string GuidanceHoldSteady = "All required PPE detected - hold steady...";
        public const string GuidanceTimeoutFallback = "Calibration timed out; using default rotation.";

        public const string StatusWaiting = "WAITING";
        public const string StatusDetected = "DETECTED";
        public const string StatusConfirmed = "CONFIRMED";
        public const string StatusMissing = "MISSING";
        public const string StatusOk = "OK";
        public const string TagRequired = "REQ";
        public const string TagAdvisory = "ADV";

        public const string BtnFinish = "FINISH";
        public const string BtnRetry = "RETRY";
        public const string BtnBack = "BACK";
        public const string BtnDone = "DONE";
        public const string BtnMainMenu = "MAIN MENU";
        public const string BtnMode = "MODE";

        public const string VerdictVerified = "PPE VERIFIED";
        public const string VerdictNotCleared = "NOT CLEARED";
        public const string ConfirmedHeader = "CONFIRMED ITEMS";
        public const string MissingHeader = "MISSING ITEMS";
        public const string NoneText = "None";
        public const string BootstrapBadge = "DEMO MODEL (BOOTSTRAP)";

        public const string CpuFallbackToast = "Running on CPU: slower";
        public const string CameraUnavailable = "AR Camera unavailable. Return to Mode Selector.";
        public const string RepeatedFailureError = "PPE inference stopped after repeated failures. Return to Mode Selector.";
        public const string ClassMismatchError = "Model class list mismatches ppe_model_info.json. Re-export and reinstall model.";
        public const string GenericUnavailable = "PPE Check unavailable";
    }
}
