using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Switches off the real-time lights that are far away along the tunnel. The distance is measured along
    /// the route, not through the rock. Only Light.enabled is used, so the drill keeps control of the intensity.
    /// </summary>
    public sealed class TunnelLights
    {
        /// <summary>
        /// Longer than the longest view along the tunnel plus the distance at which a lamp still lights a wall.
        /// Where a lamp can still be seen from this far, the haze has already hidden its light, so it needs no fade.
        /// </summary>
        public const float Reach = 38f;

        private readonly struct Item
        {
            public readonly Light Light;
            public readonly float X, Z;

            public Item(Light light, Vector3 mine)
            {
                Light = light;
                X = mine.x;
                Z = mine.z;
            }
        }

        private readonly List<Item> items = new List<Item>();

        /// <summary>Registers every light below root. Call it while the mine is still straight, so that positions are mine space.</summary>
        public TunnelLights(Transform root)
        {
            foreach (Light light in root.GetComponentsInChildren<Light>(true)) items.Add(new Item(light, light.transform.position));
        }

        public void Update(Vector3 traineeMine)
        {
            for (int i = 0; i < items.Count; i++)
            {
                Item item = items[i];
                if (item.Light == null) continue;
                bool near = Mathf.Abs(item.Z - traineeMine.z) + Mathf.Abs(item.X - traineeMine.x) < Reach;
                bool on = near && item.Light.intensity > 0.001f;
                if (item.Light.enabled != on) item.Light.enabled = on;
            }
        }
    }
}
