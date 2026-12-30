using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Small reflection probes for the polished and coated parts. Each one takes its picture once, when the trainee is
    /// near it, so that TunnelView shows what belongs in the picture. After that it costs nothing to update.
    /// Until then, and everywhere else, the generated underground reflections stay in use.
    /// </summary>
    internal sealed class MineReflections
    {
        private const int Resolution = 64, PatienceFrames = 240;

        private sealed class Spot
        {
            public ReflectionProbe Probe;
            public RenderTexture Picture;
            public Bounds Room;
            public Vector3 From, To;        // where the trainee has to be, in mine space
            public int Render, Frames;
            public bool Busy, Done;
        }

        private readonly List<Spot> spots = new List<Spot>();
        private readonly Transform parent;
        private readonly List<Object> assets;
        private bool switchedOn;

        public MineReflections(Transform parent, List<Object> assets)
        {
            this.parent = parent;
            this.assets = assets;
        }

        /// <param name="eye">Centre of the picture, in the world.</param>
        /// <param name="room">The space that reflects it, in the world.</param>
        /// <param name="from">The picture is taken when the trainee is between here and to, in mine space.</param>
        public void Add(string name, Vector3 eye, Bounds room, Vector3 from, Vector3 to, int layers)
        {
            GameObject item = new GameObject(name);
            item.transform.SetParent(parent, false);
            item.transform.position = eye;
            ReflectionProbe probe = item.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;     // one face in each frame
            probe.resolution = Resolution;
            probe.boxProjection = true;
            probe.size = Vector3.one * 0.01f;       // reflected by nothing before its picture is ready
            probe.nearClipPlane = 0.1f;
            probe.farClipPlane = 25f;
            probe.shadowDistance = 0f;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = new Color(0.012f, 0.01f, 0.008f);
            probe.cullingMask = layers;
            probe.hdr = true;
            probe.enabled = false;
            spots.Add(new Spot { Probe = probe, Room = room, From = from, To = to });
        }

        /// <summary>Call it every frame. Does nothing once all pictures are taken.</summary>
        public void Update(Vector3 trainee)
        {
            for (int i = 0; i < spots.Count; i++)
            {
                Spot spot = spots[i];
                if (spot.Done) continue;
                if (spot.Busy) Follow(spot);
                else if (Inside(trainee, spot.From, spot.To)) Start(spot);
                if (spot.Busy) return;      // one at a time
            }
        }

        private static bool Inside(Vector3 at, Vector3 from, Vector3 to)
        {
            return at.x >= from.x && at.x <= to.x && at.z >= from.z && at.z <= to.z;
        }

        private void Start(Spot spot)
        {
            RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            spot.Picture = new RenderTexture(Resolution, Resolution, 16, format)
            {
                name = spot.Probe.name, dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = false
            };
            assets.Add(spot.Picture);
            // The project has probes of this kind switched off. They are only needed until the picture is taken.
            if (!QualitySettings.realtimeReflectionProbes)
            {
                QualitySettings.realtimeReflectionProbes = true;
                switchedOn = true;
            }
            spot.Probe.enabled = true;
            spot.Render = spot.Probe.RenderProbe(spot.Picture);
            spot.Busy = true;
        }

        private void Follow(Spot spot)
        {
            spot.Frames++;
            bool ready = spot.Frames > 1 && spot.Probe.IsFinishedRendering(spot.Render);
            if (!ready && spot.Frames < PatienceFrames) return;
            spot.Busy = false;
            spot.Done = true;
            SwitchBack();
            if (!ready)
            {
                spot.Probe.enabled = false;
                return;
            }
            // From now on it is a finished picture like a baked one, and the quality setting does not matter any more.
            spot.Probe.mode = ReflectionProbeMode.Custom;
            spot.Probe.customBakedTexture = spot.Picture;
            spot.Probe.center = spot.Room.center - spot.Probe.transform.position;
            spot.Probe.size = spot.Room.size;
            spot.Probe.blendDistance = 1f;
        }

        private void SwitchBack()
        {
            if (switchedOn) QualitySettings.realtimeReflectionProbes = false;
            switchedOn = false;
        }

        /// <summary>Call it when the scene closes. The pictures belong to the owner of the asset list.</summary>
        public void Stop()
        {
            SwitchBack();
        }
    }
}
