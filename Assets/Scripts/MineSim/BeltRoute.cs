using System;
using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// The centre line of a conveyor that stands beside the tunnel centre line and follows its bends.
    /// Distances are measured along the belt itself. On the outside of a bend the belt is longer than the
    /// tunnel and on the inside shorter, so mine z cannot be used for its speed.
    /// Belt space: x across from the belt centre, y up, z the distance along the belt.
    /// </summary>
    public sealed class BeltRoute
    {
        /// <summary>Longest straight edge of a belt part in a bend. The edge is then at most 4 mm off the arc.</summary>
        public const float BendStep = 0.4f;

        /// <summary>A stretch of constant curvature. Curvature is that of the belt line, positive for a right bend.</summary>
        public readonly struct Stretch
        {
            public readonly float From, To;     // distance along the belt
            public readonly float Curvature;
            internal readonly double Z, S, Scale;   // mine z and distance at the start, metres of belt per metre of z

            internal Stretch(double z, double s, double length, double tunnelCurvature, double side)
            {
                Z = z;
                S = s;
                Scale = 1.0 - tunnelCurvature * side;
                From = (float)s;
                To = (float)(s + length * Scale);
                Curvature = (float)(tunnelCurvature / Scale);
            }
        }

        private readonly MinePath path;
        private readonly List<Stretch> stretches = new List<Stretch>();
        private readonly float[] borders, borderZ;
        private readonly Vector2[] low, high;       // world x and z of the belt centre in each section

        public float FromZ { get; }
        public float ToZ { get; }
        /// <summary>Sideways position of the belt centre in the tunnel.</summary>
        public float Side { get; }
        public float Length { get; }
        public IReadOnlyList<Stretch> Stretches { get { return stretches; } }

        public BeltRoute(MinePath path, float fromZ, float toZ, float side)
        {
            this.path = path;
            FromZ = fromZ;
            ToZ = toZ;
            Side = side;

            double s = 0.0;
            for (int i = 0; i < path.SectionCount; i++)
            {
                double a = i == 0 ? fromZ : Math.Max(fromZ, path[i].From), b = Math.Min(toZ, path[i].To);
                if (b - a < 0.0005) continue;
                stretches.Add(new Stretch(a, s, b - a, path[i].Curvature, side));
                s += (b - a) * (1.0 - path[i].Curvature * side);
            }
            Length = (float)s;

            // The sections use the same grid as the long parts of the mine, so each has a roof lamp in its middle.
            List<float> cuts = new List<float> { fromZ };
            for (float z = MinePath.StartZ + MineBender.PieceLength; z < toZ - 1f; z += MineBender.PieceLength)
                if (z > fromZ + 1f) cuts.Add(z);
            cuts.Add(toZ);
            borderZ = cuts.ToArray();
            borders = new float[borderZ.Length];
            for (int i = 0; i < borders.Length; i++) borders[i] = DistanceAt(borderZ[i]);

            low = new Vector2[Sections];
            high = new Vector2[Sections];
            for (int i = 0; i < Sections; i++)
            {
                low[i] = Vector2.positiveInfinity;
                high[i] = Vector2.negativeInfinity;
                foreach (float at in Steps(borders[i], borders[i + 1]))
                {
                    Vector3 world = ToWorld(new Vector3(0f, 0f, at));
                    low[i] = Vector2.Min(low[i], new Vector2(world.x, world.z));
                    high[i] = Vector2.Max(high[i], new Vector2(world.x, world.z));
                }
            }
        }

        // ------------------------------------------------------------------
        //  Sections: the units in which the conveyor is lit, hidden and drawn
        // ------------------------------------------------------------------
        public int Sections { get { return borders.Length - 1; } }
        /// <summary>Distance at which a section starts. The number of sections gives the end of the belt.</summary>
        public float Border(int index) { return borders[index]; }

        public int SectionAt(float distance)
        {
            int i = 0;
            while (i < borders.Length - 2 && distance >= borders[i + 1]) i++;
            return i;
        }

        /// <summary>True when the rock leaves a view of any part of a section. The coal and the ends of the belt stick out a little.</summary>
        public bool InSight(int section, SightLines sight)
        {
            const float margin = 0.75f;
            Vector2 room = Vector2.one * margin;
            return sight.Sees(borderZ[section] - margin, borderZ[section + 1] + margin, low[section] - room, high[section] + room);
        }

        // ------------------------------------------------------------------
        //  Conversions
        // ------------------------------------------------------------------
        /// <summary>Distance along the belt beside a mine z, limited to the belt.</summary>
        public float DistanceAt(float z)
        {
            if (z <= FromZ) return 0f;
            if (z >= ToZ) return Length;
            int i = stretches.Count - 1;
            while (i > 0 && z < stretches[i].Z) i--;
            return (float)(stretches[i].S + (z - stretches[i].Z) * stretches[i].Scale);
        }

        public float MineZ(float distance)
        {
            int i = stretches.Count - 1;
            while (i > 0 && distance < stretches[i].S) i--;
            return (float)(stretches[i].Z + (distance - stretches[i].S) / stretches[i].Scale);
        }

        public Vector3 ToMine(Vector3 belt)
        {
            return new Vector3(Side + belt.x, belt.y, MineZ(belt.z));
        }

        public Vector3 ToWorld(Vector3 belt)
        {
            return path.ToWorld(ToMine(belt));
        }

        /// <summary>The way back. Needs a distance near the point, because the tunnel passes itself.</summary>
        public Vector3 ToBelt(Vector3 world, float nearDistance)
        {
            Vector3 mine = path.ToMine(world, MineZ(nearDistance));
            return new Vector3(mine.x - Side, mine.y, DistanceAt(mine.z));
        }

        public Quaternion RotationAt(float distance)
        {
            return path.RotationAt(MineZ(distance));
        }

        // ------------------------------------------------------------------
        //  Bends
        // ------------------------------------------------------------------
        /// <summary>
        /// Smallest length that one metre of belt has at this distance from its centre, on the inside of the
        /// sharpest bend. 1 on a straight belt.
        /// </summary>
        public float Tightest(float across)
        {
            float tightest = 1f;
            foreach (Stretch stretch in stretches) tightest = Mathf.Min(tightest, 1f - Mathf.Abs(stretch.Curvature) * across);
            return tightest;
        }

        /// <summary>From, to, every join between them and steps no longer than BendStep in the bends.</summary>
        public List<float> Steps(float from, float to)
        {
            List<float> steps = new List<float> { from };
            foreach (Stretch stretch in stretches)
            {
                float a = Mathf.Max(from, stretch.From), b = Mathf.Min(to, stretch.To);
                if (b - a < 0.0005f) continue;
                int parts = stretch.Curvature == 0f ? 1 : Mathf.CeilToInt((b - a) / BendStep);
                for (int i = 1; i <= parts; i++) steps.Add(Mathf.Lerp(a, b, (float)i / parts));
            }
            return steps;
        }

        /// <summary>Turns points from belt space into world space.</summary>
        public void Bend(List<Vector3> points)
        {
            for (int i = 0; i < points.Count; i++) points[i] = ToWorld(points[i]);
        }
    }
}
