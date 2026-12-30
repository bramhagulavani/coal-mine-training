using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Depth of field for a trainee who stands still. Only what lies behind everything that must stay readable gets
    /// soft. The picture is processed only for that moment. Otherwise the camera works exactly as without this class.
    /// </summary>
    internal sealed class FocusBlur
    {
        /// <summary>A blur that starts further away than this would not be seen in the haze.</summary>
        public const float FarthestStart = 18f;

        private const float Transition = 0.45f;         // seconds
        private const float Depth = 7f;                 // metres from sharp to fully soft
        private const float FarAway = 60f;

        private readonly UniversalAdditionalCameraData camera;
        private readonly Volume volume;
        private readonly DepthOfField depth;
        private readonly bool processedBefore;
        private float amount, start;

        public bool Active { get; private set; }

        public FocusBlur(Camera cam, List<Object> assets)
        {
            camera = cam.GetUniversalAdditionalCameraData();
            processedBefore = camera.renderPostProcessing;

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "MineFocus";
            assets.Add(profile);
            depth = Part<DepthOfField>(profile, assets);
            depth.mode.Override(DepthOfFieldMode.Gaussian);
            depth.highQualitySampling.Override(false);
            // The scene has other effects in its profile, which are not used while the camera does not process its
            // picture. They must not appear together with the blur.
            Part<Bloom>(profile, assets).intensity.Override(0f);
            Part<Vignette>(profile, assets).intensity.Override(0f);
            Part<Tonemapping>(profile, assets).mode.Override(TonemappingMode.None);

            GameObject item = new GameObject("MineFocus") { layer = LowestLayer(camera.volumeLayerMask) };
            item.transform.SetParent(cam.transform, false);
            volume = item.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1000f;
            volume.sharedProfile = profile;
            volume.enabled = false;
        }

        private static T Part<T>(VolumeProfile profile, List<Object> assets) where T : VolumeComponent
        {
            T part = profile.Add<T>();
            assets.Add(part);
            return part;
        }

        // The camera only looks for volumes on these layers.
        private static int LowestLayer(LayerMask mask)
        {
            for (int layer = 0; layer < 32; layer++)
                if ((mask.value & (1 << layer)) != 0) return layer;
            return 0;
        }

        /// <param name="sharpTo">Everything nearer than this stays sharp, in metres in front of the camera.</param>
        public void Update(float seconds, bool wanted, float sharpTo)
        {
            wanted &= sharpTo <= FarthestStart;
            // What has to be sharp is sharp at once. The blur itself moves in slowly.
            if (wanted) start = Mathf.Max(sharpTo, Mathf.MoveTowards(start, sharpTo, seconds * 8f));
            amount = Mathf.MoveTowards(amount, wanted ? 1f : 0f, seconds / Transition);
            if (amount <= 0f)
            {
                start = 0f;
                Stop();
                return;
            }
            if (!Active)
            {
                Active = true;
                volume.enabled = true;
                camera.renderPostProcessing = true;
            }
            float eased = Mathf.SmoothStep(0f, 1f, amount);
            depth.gaussianStart.Override(start);
            depth.gaussianEnd.Override(start + Mathf.Lerp(FarAway, Depth, eased));
            depth.gaussianMaxRadius.Override(Mathf.Lerp(0.5f, 1f, eased));
        }

        /// <summary>Switches off at once, as it is needed when the trainee walks away or the scene closes.</summary>
        public void Stop()
        {
            amount = 0f;
            if (!Active) return;
            Active = false;
            if (volume != null) volume.enabled = false;
            if (camera != null) camera.renderPostProcessing = processedBefore;
        }
    }
}
