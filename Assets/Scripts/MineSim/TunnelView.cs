using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Leaves out everything that the rock hides from the trainee. Unity only leaves out what lies outside the
    /// picture and would draw the whole winding mine through the walls.
    /// Uses Renderer.forceRenderingOff, so the drill stays free to use enabled and SetActive for its own effects.
    /// An object that was never added is always drawn.
    /// </summary>
    public sealed class TunnelView
    {
        /// <summary>Extra room around objects that swing, slide or turn to the camera.</summary>
        public const float LooseMargin = 1.5f;

        private struct Item
        {
            public Renderer Renderer;
            public float From, To;      // along the path
            public Vector2 Low, High;   // world x and z
            public bool Hidden;
        }

        private struct Traveller
        {
            public Renderer Renderer;
            public Transform Place;
            public float Radius, Z;
            public bool Hidden;
        }

        private readonly List<Item> items = new List<Item>();
        private readonly List<Traveller> travellers = new List<Traveller>();
        private readonly MinePath path;

        public SightLines Sight { get; }

        public TunnelView(MinePath path)
        {
            this.path = path;
            Sight = new SightLines(path);
        }

        // ------------------------------------------------------------------
        //  What can be hidden
        // ------------------------------------------------------------------
        /// <summary>An object that stays where it is. Its size is taken from the corners of its box.</summary>
        public void Add(Renderer renderer, float margin)
        {
            Vector3 centre = Vector3.zero, half = Vector3.zero;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (renderer.transform is RectTransform label)
            {
                // The mesh of a text is made later. It lies inside its rectangle.
                centre = label.rect.center;
                half = label.rect.size * 0.5f;
            }
            else if (filter != null && filter.sharedMesh != null)
            {
                centre = filter.sharedMesh.bounds.center;
                half = filter.sharedMesh.bounds.extents;
            }

            Transform place = renderer.transform;
            Item item = Start(renderer, place.TransformPoint(centre));
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? half.x : -half.x, (i & 2) == 0 ? half.y : -half.y, (i & 4) == 0 ? half.z : -half.z);
                Extend(ref item, place.TransformPoint(centre + corner));
            }
            item.From -= margin;
            item.To += margin;
            item.Low -= Vector2.one * margin;
            item.High += Vector2.one * margin;
            items.Add(item);
        }

        /// <summary>The same for a mesh whose corners are known in the world, which is tighter in a bend.</summary>
        public void Add(Renderer renderer, List<Vector3> corners)
        {
            Item item = Start(renderer, corners[0]);
            for (int i = 1; i < corners.Count; i++) Extend(ref item, corners[i]);
            items.Add(item);
        }

        /// <summary>An object that can end up anywhere, such as a falling rock.</summary>
        public void AddTraveller(Renderer renderer)
        {
            Transform place = renderer.transform;
            Vector3 size = Vector3.Scale(renderer.GetComponent<MeshFilter>().sharedMesh.bounds.size, place.lossyScale);
            travellers.Add(new Traveller { Renderer = renderer, Place = place, Radius = size.magnitude, Z = Sight.Locate(place.position).z });
        }

        private Item Start(Renderer renderer, Vector3 world)
        {
            float z = Sight.Locate(world).z;
            Vector2 at = new Vector2(world.x, world.z);
            return new Item { Renderer = renderer, From = z, To = z, Low = at, High = at };
        }

        private void Extend(ref Item item, Vector3 world)
        {
            // ToMine looks only so far from the z it is given. An object can be longer than that.
            float z = path.ToMine(world, item.From).z;
            if (Mathf.Abs(z - item.From) > MinePath.SearchWindow - 0.01f) z = Sight.Locate(world).z;
            item.From = Mathf.Min(item.From, z);
            item.To = Mathf.Max(item.To, z);
            Vector2 at = new Vector2(world.x, world.z);
            item.Low = Vector2.Min(item.Low, at);
            item.High = Vector2.Max(item.High, at);
        }

        // ------------------------------------------------------------------
        //  Every frame
        // ------------------------------------------------------------------
        /// <summary>Call it after everything has moved, in the frame that is about to be drawn.</summary>
        public void Update(Vector3 eyeWorld)
        {
            Sight.LookFrom(eyeWorld);

            for (int i = 0; i < items.Count; i++)
            {
                Item item = items[i];
                bool hidden = !Sight.Sees(item.From, item.To, item.Low, item.High);
                if (hidden == item.Hidden || item.Renderer == null) continue;
                item.Renderer.forceRenderingOff = hidden;
                item.Hidden = hidden;
                items[i] = item;
            }

            for (int i = 0; i < travellers.Count; i++)
            {
                Traveller item = travellers[i];
                if (item.Renderer == null || !item.Renderer.gameObject.activeInHierarchy) continue;
                Vector3 world = item.Place.position;
                item.Z = path.ToMine(world, item.Z).z;
                Vector2 at = new Vector2(world.x, world.z), room = Vector2.one * item.Radius;
                // In a bend a metre in the world can be more than a metre along the path.
                bool hidden = !Sight.Sees(item.Z - 2f * item.Radius, item.Z + 2f * item.Radius, at - room, at + room);
                if (hidden != item.Hidden) item.Renderer.forceRenderingOff = hidden;
                item.Hidden = hidden;
                travellers[i] = item;
            }
        }
    }
}
