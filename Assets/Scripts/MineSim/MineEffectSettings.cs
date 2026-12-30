using System;
using UnityEngine;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// One switch for each effect of the curved mine, to find a slow one on the phone. The straight tunnel and AR
    /// marker mode use none of them. Read once, when Scenario 1 starts.
    /// </summary>
    [Serializable]
    public sealed class MineEffectSettings
    {
        [Header("High quality only")]
        [Tooltip("Shadows of the cap lamp. Needs the asset from CoalMineVR > VR > Create Mine Shadow Settings. Without it the mine has no shadows.")]
        public bool capLampShadows = true;
        [Tooltip("Softens the far end of the drift while the trainee stands still in front of a question or an object. Never while walking or in smoke.")]
        public bool depthOfField = true;
        [Tooltip("Slowly running water in the drain and on two wet walls.")]
        public bool flowingWater = true;
        [Tooltip("The coal dust in the lamp beam drifts with the air of the main fan, until the fan stops.")]
        public bool driftingDust = true;
        [Tooltip("Reflections of the mine on polished and coated parts. When off, the general underground reflection stays.")]
        public bool reflections = true;
        [Tooltip("Clear coat on the mine car, the signs and the lift.")]
        public bool clearCoat = true;

        [Header("High and low quality")]
        [Tooltip("Debrief as a list that scrolls, with rows that fade in. When off, the debrief is the fixed certificate.")]
        public bool scrollingDebrief = true;
        [Tooltip("Colours, icons and sizes of Scenarios 3 to 5 on the instruments, the question cards and the debrief.")]
        public bool interfaceStyle = true;
        [Tooltip("Lamps and alarms fade instead of flashing quickly.")]
        public bool calmFlashes = true;
    }
}
