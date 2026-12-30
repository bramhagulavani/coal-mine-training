using UnityEngine;
using UnityEngine.Rendering;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Lends Scenario 1 its own URP asset, the only place where shadows of a cap lamp can be switched on. The
    /// project setting is remembered and has to be given back on every way out: in the Editor it would otherwise
    /// be changed for good.
    /// </summary>
    internal static class ShadowPipeline
    {
        /// <summary>Below Resources. Created by CoalMineVR > VR > Create Mine Shadow Settings.</summary>
        public const string AssetName = "MineSim/MineHigh_RPAsset";

        private static RenderPipelineAsset ours, original;

        /// <summary>True while the scenario runs with its own asset.</summary>
        public static bool Active { get; private set; }

        /// <summary>False when the asset has not been created. The scenario then runs without shadows.</summary>
        public static bool TryStart()
        {
            if (Active) return true;
            if (ours == null) ours = Resources.Load<RenderPipelineAsset>(AssetName);
            if (ours == null) return false;
            // Never remember our own asset as the original.
            if (QualitySettings.renderPipeline != ours) original = QualitySettings.renderPipeline;
            QualitySettings.renderPipeline = ours;
            Active = true;
            return true;
        }

        /// <summary>Gives the project setting back. Safe to call more than once.</summary>
        public static void Stop()
        {
            if (!Active) return;
            Active = false;
            // Somebody else may have changed the setting in the meantime. That change stays.
            if (QualitySettings.renderPipeline == ours) QualitySettings.renderPipeline = original;
            original = null;
        }
    }
}
