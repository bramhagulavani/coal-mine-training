using System;
using UnityEngine;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// The centre line of the Scenario 1 tunnel, made of straight lines and arcs and calculated exactly.
    /// Mine space stays the coordinate system of the drill: x is sideways (right is positive), y is up and
    /// z is the distance along the centre line. This class converts between mine space and the world.
    /// Everything beyond DriftEndZ is one rigid block (junction, cross-cut and lift).
    /// On the straight route both spaces are the same and every conversion returns its input unchanged.
    /// </summary>
    public sealed class MinePath
    {
        /// <summary>Mine z where the drift begins. Mine space and world space are equal here on every route.</summary>
        public const float StartZ = -10f;
        /// <summary>Distance from the end of the drift to the centre line of the cross-cut.</summary>
        public const float JunctionOffset = 2.5f;

        private const float StraightDriftEndZ = 34.5f;
        private const double BendRadius = 7.0;
        private const double HalfTurn = Math.PI * BendRadius;

        /// <summary>
        /// How far ToMine looks on each side of the previous z. The ends of a half turn are 22 m apart along
        /// the path, so the search can never reach a neighbouring run.
        /// </summary>
        public const float SearchWindow = 6f;

        /// <summary>A stretch of constant curvature. Curvature is 1 / radius in 1/m, positive for a right bend.</summary>
        public readonly struct Section
        {
            public readonly double From, To, Curvature;
            internal readonly double X, Z, Yaw;     // world position and heading (radians) at From

            internal Section(double from, double to, double curvature, double x, double z, double yaw)
            {
                From = from; To = to; Curvature = curvature;
                X = x; Z = z; Yaw = yaw;
            }

            internal double YawAt(double z) { return Yaw + Curvature * (z - From); }

            internal void PointAt(double z, out double wx, out double wz)
            {
                double s = z - From;
                if (Curvature == 0.0)
                {
                    wx = X + Math.Sin(Yaw) * s;
                    wz = Z + Math.Cos(Yaw) * s;
                    return;
                }
                double r = 1.0 / Curvature, yaw = YawAt(z);
                wx = X + r * (Math.Cos(Yaw) - Math.Cos(yaw));
                wz = Z + r * (Math.Sin(yaw) - Math.Sin(Yaw));
            }

            /// <summary>Mine z of the cross-section through a world point. Can lie outside From and To.</summary>
            internal double Project(double wx, double wz)
            {
                if (Curvature == 0.0) return From + (wx - X) * Math.Sin(Yaw) + (wz - Z) * Math.Cos(Yaw);

                // Angle around the bend centre, measured from the middle of the arc so that it cannot wrap inside it.
                double r = 1.0 / Curvature, side = Math.Sign(Curvature);
                double dx = wx - (X + r * Math.Cos(Yaw)), dz = wz - (Z - r * Math.Sin(Yaw));
                double middle = (From + To) * 0.5, yaw = YawAt(middle);
                double ux = -side * Math.Cos(yaw), uz = side * Math.Sin(yaw);
                double turned = Math.Atan2(dx * uz - dz * ux, dx * ux + dz * uz);
                return middle + turned * r;
            }
        }

        private readonly Section[] sections;    // the last one is the junction block and has no end

        public bool IsStraight { get; }
        /// <summary>Where the drift meets the junction block.</summary>
        public float DriftEndZ { get; }
        /// <summary>Centre line of the cross-cut.</summary>
        public float XcutZ { get; }
        public int SectionCount { get { return sections.Length; } }
        public Section this[int index] { get { return sections[index]; } }

        /// <summary>The original straight tunnel.</summary>
        public static MinePath Straight()
        {
            return new MinePath(true, StraightDriftEndZ, (StraightDriftEndZ - StartZ, 0.0));
        }

        /// <summary>Three bends of 7 m radius: right 90, left 180 and right 180 degrees.</summary>
        public static MinePath Curved()
        {
            const double right = 1.0 / BendRadius, left = -right;
            return new MinePath(false, null,
                (3.0, 0.0), (HalfTurn * 0.5, right),
                (22.0, 0.0), (HalfTurn, left),
                (2.0, 0.0), (HalfTurn, right),
                (14.0, 0.0));
        }

        private MinePath(bool straight, float? driftEnd, params (double length, double curvature)[] parts)
        {
            sections = new Section[parts.Length + 1];
            double at = StartZ, x = 0.0, z = StartZ, yaw = 0.0;
            for (int i = 0; i < parts.Length; i++)
            {
                Section section = new Section(at, at + parts[i].length, parts[i].curvature, x, z, yaw);
                sections[i] = section;
                at = section.To;
                section.PointAt(at, out x, out z);
                yaw = section.YawAt(at);
            }
            sections[parts.Length] = new Section(at, double.PositiveInfinity, 0.0, x, z, yaw);

            IsStraight = straight;
            DriftEndZ = driftEnd ?? (float)at;
            XcutZ = DriftEndZ + JunctionOffset;
        }

        private int IndexAt(double z)
        {
            int i = 0;
            while (i < sections.Length - 1 && z >= sections[i].To) i++;
            return i;
        }

        /// <summary>World heading of the tunnel in degrees. Continuous along the route, never wrapped.</summary>
        public float YawAt(float z)
        {
            return IsStraight ? 0f : (float)(sections[IndexAt(z)].YawAt(z) * (180.0 / Math.PI));
        }

        /// <summary>Curvature in 1/m, positive for a right bend, zero on straights and in the junction block.</summary>
        public float CurvatureAt(float z)
        {
            return (float)sections[IndexAt(z)].Curvature;
        }

        public Quaternion RotationAt(float z)
        {
            if (IsStraight) return Quaternion.identity;
            double half = sections[IndexAt(z)].YawAt(z) * 0.5;
            return new Quaternion(0f, (float)Math.Sin(half), 0f, (float)Math.Cos(half));
        }

        public Vector3 ToWorld(Vector3 mine)
        {
            if (IsStraight) return mine;
            Section section = sections[IndexAt(mine.z)];
            section.PointAt(mine.z, out double wx, out double wz);
            double yaw = section.YawAt(mine.z);
            return new Vector3((float)(wx + Math.Cos(yaw) * mine.x), mine.y, (float)(wz - Math.Sin(yaw) * mine.x));
        }

        /// <summary>
        /// World to mine space. A world point can belong to several stretches of a winding route, so the
        /// previous z of the same object is needed. The result is never further than SearchWindow from it.
        /// </summary>
        public Vector3 ToMine(Vector3 world, float previousZ)
        {
            if (IsStraight) return world;

            double windowLow = previousZ - SearchWindow, windowHigh = previousZ + SearchWindow;
            double best = previousZ, bestMiss = double.MaxValue;
            for (int i = 0; i < sections.Length; i++)
            {
                double low = Math.Max(i == 0 ? double.NegativeInfinity : sections[i].From, windowLow);
                double high = Math.Min(sections[i].To, windowHigh);
                if (low > high) continue;

                double z = sections[i].Project(world.x, world.z);
                double inside = Math.Min(Math.Max(z, low), high), miss = Math.Abs(z - inside);
                bool closer = miss < bestMiss || (miss == bestMiss && Math.Abs(inside - previousZ) < Math.Abs(best - previousZ));
                if (!closer) continue;
                best = inside;
                bestMiss = miss;
            }

            Section section = sections[IndexAt(best)];
            section.PointAt(best, out double wx, out double wz);
            double yaw = section.YawAt(best);
            double x = (world.x - wx) * Math.Cos(yaw) - (world.z - wz) * Math.Sin(yaw);
            return new Vector3((float)x, world.y, (float)best);
        }

        /// <summary>
        /// Moves a mine position by a step given in world axes. The step keeps its length in the world, so
        /// walking speed is the same on the inside and the outside of a bend.
        /// </summary>
        public Vector3 Move(Vector3 mine, Vector3 worldStep)
        {
            return IsStraight ? mine + worldStep : ToMine(ToWorld(mine) + worldStep, mine.z);
        }

        /// <summary>Degrees the tunnel turns between two points, limited to maxDegrees either way.</summary>
        public float TurnBetween(float fromZ, float toZ, float maxDegrees)
        {
            return IsStraight ? 0f : Mathf.Clamp(YawAt(toZ) - YawAt(fromZ), -maxDegrees, maxDegrees);
        }
    }
}
