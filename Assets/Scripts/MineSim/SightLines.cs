using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Works out how much of the winding tunnel can be seen from a point. The tunnel is cut across every half
    /// metre. A line of sight has to pass through all cuts between the eye and what it reaches, so the view is
    /// narrowed cut by cut until nothing is left. Only the rock hides something here: arches, rubble and
    /// machines do not. The tunnel is taken wider than it is, so the result is never too short.
    /// Allocates nothing after construction.
    /// </summary>
    public sealed class SightLines
    {
        /// <summary>The rock reaches 2.71 m from the centre line. The rest is margin.</summary>
        public const float HalfWidth = 3f;
        // The refuge bay, a recess in the left rib. It is taken as present for all heights.
        public const float RecessFrom = 47.9f, RecessTo = 51.8f, RecessDepth = 4.8f;
        // The junction block, measured from the centre lines of the drift and the cross-cut.
        public const float BlockLeft = -18.8f, BlockRight = 18.2f, BlockHalfDepth = 3.2f;

        private const float Step = 0.5f;
        private const float EyeMargin = 0.2f;   // an eye in or beside the rock is moved this far inside
        private const float Beside = 0.01f;     // a cut this close to the eye is skipped, which only lengthens the view

        private readonly MinePath path;
        private readonly float[] cutZ;          // the last cut is the opening to the junction block
        private readonly Vector2[] left, right, middle;
        private readonly Vector2 blockCentre, blockSide, blockAhead;

        // The view of the moment. What can be seen beyond a cut lies between two directions from the eye.
        private readonly Vector2[] viewLeft, viewRight;
        private Vector2 eye;
        private float eyeZ;
        private int nearAhead, farAhead, nearBack, farBack;     // first and last cut that can be seen on each side

        /// <summary>The mine z at which the junction block begins for this class.</summary>
        public float BlockZ { get; }

        public SightLines(MinePath path)
        {
            this.path = path;
            BlockZ = path.XcutZ - BlockHalfDepth;

            List<float> cuts = new List<float>();
            for (float z = MinePath.StartZ; z < BlockZ - Step * 0.5f; z += Step) cuts.Add(z);
            cuts.Add(BlockZ);
            cutZ = cuts.ToArray();
            left = new Vector2[cutZ.Length];
            right = new Vector2[cutZ.Length];
            middle = new Vector2[cutZ.Length];
            viewLeft = new Vector2[cutZ.Length];
            viewRight = new Vector2[cutZ.Length];
            for (int i = 0; i < cutZ.Length; i++)
            {
                left[i] = Flat(path.ToWorld(new Vector3(-LeftOf(cutZ[i]), 0f, cutZ[i])));
                right[i] = Flat(path.ToWorld(new Vector3(HalfWidth, 0f, cutZ[i])));
                middle[i] = Flat(path.ToWorld(new Vector3(0f, 0f, cutZ[i])));
            }

            blockCentre = Flat(path.ToWorld(new Vector3(0f, 0f, path.XcutZ)));
            blockAhead = Flat(path.RotationAt(path.XcutZ) * Vector3.forward);
            blockSide = new Vector2(blockAhead.y, -blockAhead.x);
        }

        /// <summary>Distance from the centre line to the rock on the left, with the margin.</summary>
        public static float LeftOf(float z)
        {
            return z > RecessFrom && z < RecessTo ? RecessDepth : HalfWidth;
        }

        // ------------------------------------------------------------------
        //  The view
        // ------------------------------------------------------------------
        /// <summary>Works out the view. Only the eye counts, so it is right in the same frame as any jump.</summary>
        public void LookFrom(Vector3 eyeWorld)
        {
            Vector3 mine = Locate(eyeWorld);
            if (mine.z < BlockZ)
            {
                mine.x = Mathf.Clamp(mine.x, EyeMargin - LeftOf(mine.z), HalfWidth - EyeMargin);
                eyeWorld = path.ToWorld(mine);
            }
            eye = Flat(eyeWorld);
            eyeZ = mine.z;

            int next = CutBefore(eyeZ) + 1;
            nearAhead = next;
            if (nearAhead < cutZ.Length && OnLine(nearAhead)) nearAhead++;
            farAhead = nearAhead - 1;
            while (farAhead + 1 < cutZ.Length && Narrow(farAhead + 1, farAhead, farAhead < nearAhead, left, right)) farAhead++;

            // Looking back, the right rib is on the left.
            nearBack = next - 1;
            if (nearBack >= 0 && OnLine(nearBack)) nearBack--;
            farBack = nearBack + 1;
            while (farBack > 0 && Narrow(farBack - 1, farBack, farBack > nearBack, right, left)) farBack--;
        }

        /// <summary>Index of the last cut at or before a mine z, or -1.</summary>
        private int CutBefore(float z)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt((z - MinePath.StartZ) / Step), 0, cutZ.Length - 1);
            while (i >= 0 && cutZ[i] > z) i--;
            while (i + 1 < cutZ.Length && cutZ[i + 1] <= z) i++;    // the last cut does not lie on the grid
            return i;
        }

        /// <summary>Limits the view behind the previous cut to what passes through one more. False when nothing is left.</summary>
        private bool Narrow(int cut, int previous, bool first, Vector2[] leftEnds, Vector2[] rightEnds)
        {
            Vector2 a = leftEnds[cut] - eye, b = rightEnds[cut] - eye;
            if (Turn(a, b) <= 0f) return false;     // seen from behind: the tunnel has turned away
            if (!first)
            {
                if (Turn(viewLeft[previous], a) < 0f) a = viewLeft[previous];
                if (Turn(viewRight[previous], b) > 0f) b = viewRight[previous];
            }
            viewLeft[cut] = a;
            viewRight[cut] = b;
            return Turn(a, b) > 0f;
        }

        /// <summary>Positive when to lies clockwise of from, seen from above.</summary>
        private static float Turn(Vector2 from, Vector2 to)
        {
            return from.y * to.x - from.x * to.y;
        }

        private bool OnLine(int cut)
        {
            Vector2 along = right[cut] - left[cut];
            return Mathf.Abs(Turn(along, eye - left[cut])) < Beside * along.magnitude;
        }

        private static Vector2 Flat(Vector3 world)
        {
            return new Vector2(world.x, world.z);
        }

        // ------------------------------------------------------------------
        //  Questions
        // ------------------------------------------------------------------
        /// <summary>True when the rock leaves a view of any part of a box.</summary>
        /// <param name="fromZ">Where the content of the box begins along the path.</param>
        /// <param name="toZ">Where it ends.</param>
        /// <param name="low">Smallest world x and z of the box.</param>
        /// <param name="high">Largest world x and z of the box.</param>
        public bool Sees(float fromZ, float toZ, Vector2 low, Vector2 high)
        {
            int cut;
            if (fromZ > eyeZ)
            {
                cut = CutBefore(fromZ);
                if (cut < nearAhead) return true;
                if (cut > farAhead) return false;
            }
            else if (toZ < eyeZ)
            {
                cut = CutBefore(toZ) + 1;       // a box that ends exactly at a cut only counts as visible for longer
                if (cut > nearBack) return true;
                if (cut < farBack) return false;
            }
            else return true;

            // The view behind this cut is never wider. The box is out of sight when it lies beside one of its two edges.
            low -= eye;
            high -= eye;
            Vector2 a = viewLeft[cut], b = viewRight[cut];
            float mostRight = Mathf.Max(a.y * low.x, a.y * high.x) - Mathf.Min(a.x * low.y, a.x * high.y);
            float mostLeft = Mathf.Min(b.y * low.x, b.y * high.x) - Mathf.Max(b.x * low.y, b.x * high.y);
            return mostRight >= 0f && mostLeft <= 0f;
        }

        /// <summary>
        /// Mine position of any point in the mine, without a z to start from. Points in the junction block are
        /// found first; the others belong to the nearest run, because the runs are further apart than wide.
        /// </summary>
        public Vector3 Locate(Vector3 world)
        {
            Vector2 at = Flat(world), fromBlock = at - blockCentre;
            float x = Vector2.Dot(fromBlock, blockSide), z = Vector2.Dot(fromBlock, blockAhead);
            if (Mathf.Abs(z) <= BlockHalfDepth && x > BlockLeft && x < BlockRight) return new Vector3(x, world.y, path.XcutZ + z);

            int nearest = 0;
            for (int i = 1; i < middle.Length; i++)
                if ((middle[i] - at).sqrMagnitude < (middle[nearest] - at).sqrMagnitude) nearest = i;
            return path.ToMine(world, cutZ[nearest]);
        }
    }
}
