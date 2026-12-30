using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using CoalMineVR.MineSim;

namespace CoalMineVR.Conveyor.Editor
{
    /// <summary>
    /// The part of the conveyor self-test for the long belt of the curved tunnel. Positions are checked in the
    /// world, after the bends, because lumps that keep their distance on a straight belt can touch in a bend.
    /// </summary>
    public static partial class ConveyorSelfTest
    {
        // The floor space that Scenario 1 gives to the belt, and what stands next to it.
        private const float StripInner = 1.15f, StripOuter = 2f, BeltStartZ = 8f, BeltEndGap = 2.5f;
        private const float WalkLimit = 0.85f;
        private const float NearestRibPart = 2.03f;     // posts of the timber sets; arch legs and signs begin at 2.1
        private const float LowestSign = 1.5f;
        private const float PillarReach = 0.75f;        // coal pillar at the junction, from its middle at DriftEndZ
        private const float WorldGap = 0.01f;           // smallest gap allowed between two lumps
        private const float LongestStep = 0.5f;

        private static IEnumerable<(string, bool, string)> LongBelt(Vector3[][] shapes)
        {
            CoalConveyorSettings s = new CoalConveyorSettings();
            MinePath path = MinePath.Curved();
            BeltShape belt = BeltShape.Fit(s.beltWidth, s.sideOffset, StripOuter - StripInner);
            BeltRoute route = new BeltRoute(path, BeltStartZ, path.DriftEndZ - BeltEndGap, (StripInner + StripOuter) * 0.5f + belt.Centre);
            ConveyorBody body = new ConveyorBody(belt, route.Length, s.beltHeight, route);

            yield return RouteLength(route);
            yield return Parts(route, body);
            yield return FloorSpace(route, body);
            yield return JunctionCorner(path, route);
            yield return OneSpeed(route, body);
            foreach (float amount in new[] { 1f, 0.5f })
                foreach ((string, bool, string) result in LongRide(s, shapes, belt, route, body, amount)) yield return result;
            yield return LargestLumps(shapes, belt, route, body);
            yield return ("Instancing material is in the project", AssetDatabase.LoadAssetAtPath<Material>(InstancedCoalMenu.AssetPath) != null,
                          InstancedCoalMenu.AssetPath + ", made by CoalMineVR/VR/Create Instanced Coal Material");
        }

        // ------------------------------------------------------------------
        //  Route and parts
        // ------------------------------------------------------------------
        private static (string, bool, string) RouteLength(BeltRoute route)
        {
            const int steps = 20000;
            float measured = 0f, back = 0f;
            Vector3 last = route.ToWorld(Vector3.zero);
            for (int i = 1; i <= steps; i++)
            {
                float at = route.Length * i / steps;
                Vector3 point = route.ToWorld(new Vector3(0f, 0f, at));
                measured += (point - last).magnitude;
                last = point;
                back = Mathf.Max(back, Mathf.Abs(route.DistanceAt(route.MineZ(at)) - at));
            }
            return ("Long belt is measured along its own centre line", Mathf.Abs(measured - route.Length) < 0.02f && back < 0.001f && route.Length > 74f && route.Length < 77f,
                    route.Length.ToString("F2") + " m, " + measured.ToString("F2") + " m measured in the world");
        }

        /// <summary>Positions in belt space of all corners of one part, after the bends. Null when there is no such part.</summary>
        private static Vector3[] OnBelt(BeltRoute route, ConveyorBody body, int segment, ConveyorBody.Part part)
        {
            CmvrCaveKit.MeshBuilder builder = body.Get(segment, part);
            if (builder == null) return null;
            float middle = (route.Border(segment) + route.Border(segment + 1)) * 0.5f;
            Vector3[] points = new Vector3[builder.v.Count];
            for (int i = 0; i < points.Length; i++) points[i] = route.ToBelt(builder.v[i], middle);
            return points;
        }

        private static readonly ConveyorBody.Part[] AllParts = (ConveyorBody.Part[])System.Enum.GetValues(typeof(ConveyorBody.Part));

        /// <summary>No part has a long straight edge in a bend, and every section has the parts that run through.</summary>
        private static (string, bool, string) Parts(BeltRoute route, ConveyorBody body)
        {
            float longest = 0f;
            bool complete = body.Segments == route.Sections;
            for (int segment = 0; segment < body.Segments; segment++)
            {
                foreach (ConveyorBody.Part part in new[] { ConveyorBody.Part.Steel, ConveyorBody.Part.Belt, ConveyorBody.Part.Fines, ConveyorBody.Part.Rollers, ConveyorBody.Part.Red })
                    complete &= body.Get(segment, part) != null;
                foreach (ConveyorBody.Part part in AllParts)
                {
                    Vector3[] points = OnBelt(route, body, segment, part);
                    if (points == null) continue;
                    List<int> triangles = body.Get(segment, part).sub[0];
                    for (int i = 0; i < triangles.Count; i += 3)
                    {
                        float a = points[triangles[i]].z, b = points[triangles[i + 1]].z, c = points[triangles[i + 2]].z;
                        if (CurvatureAt(route, (a + b + c) / 3f) == 0f) continue;
                        longest = Mathf.Max(longest, Mathf.Max(a, Mathf.Max(b, c)) - Mathf.Min(a, Mathf.Min(b, c)));
                    }
                }
            }
            return ("Long belt has fine steps in the bends and no missing part", complete && longest > 0f && longest <= LongestStep,
                    body.Segments + " sections, longest step in a bend " + longest.ToString("F2") + " m");
        }

        private static (string, bool, string) FloorSpace(BeltRoute route, ConveyorBody body)
        {
            float inner = float.MaxValue, outer = float.MinValue, top = 0f;
            for (int segment = 0; segment < body.Segments; segment++)
                foreach (ConveyorBody.Part part in AllParts)
                    foreach (Vector3 point in OnBelt(route, body, segment, part) ?? new Vector3[0])
                    {
                        inner = Mathf.Min(inner, route.Side + point.x);
                        outer = Mathf.Max(outer, route.Side + point.x);
                        top = Mathf.Max(top, point.y);
                    }
            return ("Long belt keeps clear of walkway, arches, posts, signs and cabinet",
                    inner >= StripInner && inner > WalkLimit + 0.25f && outer <= StripOuter && outer < NearestRibPart && top < LowestSign,
                    "from " + inner.ToString("F2") + " to " + outer.ToString("F2") + " m beside the centre line, " + top.ToString("F2") + " m high");
        }

        private static (string, bool, string) JunctionCorner(MinePath path, BeltRoute route)
        {
            float free = path.DriftEndZ - route.ToZ, toPillar = free - PillarReach;
            // The walking limit is back at its full width 1.3 m behind the belt.
            return ("Corner at the junction stays free", free >= 2.4f && toPillar > 1.3f && path.CurvatureAt(route.ToZ) == 0f,
                    free.ToString("F2") + " m from the end chute to the junction, " + toPillar.ToString("F2") + " m to the coal pillar");
        }

        /// <summary>
        /// One metre of belt distance must be one metre in the world and move the belt picture and the fine coal by one
        /// metre as well. The rollers use the same scroll distance.
        /// </summary>
        private static (string, bool, string) OneSpeed(BeltRoute route, ConveyorBody body)
        {
            const float step = 0.05f;
            float slowest = float.MaxValue, fastest = 0f;
            for (float at = 0f; at + step <= route.Length; at += step)
            {
                float moved = (route.ToWorld(new Vector3(0f, 0f, at + step)) - route.ToWorld(new Vector3(0f, 0f, at))).magnitude / step;
                slowest = Mathf.Min(slowest, moved);
                fastest = Mathf.Max(fastest, moved);
            }

            float worst = 0f;
            for (int segment = 0; segment < body.Segments; segment++)
            {
                Vector3[] belt = OnBelt(route, body, segment, ConveyorBody.Part.Belt), fines = OnBelt(route, body, segment, ConveyorBody.Part.Fines);
                List<Vector2> beltUv = body.Get(segment, ConveyorBody.Part.Belt).uv, finesUv = body.Get(segment, ConveyorBody.Part.Fines).uv;
                for (int i = 0; i < belt.Length; i++)
                {
                    if (belt[i].y < body.Height - 0.01f || belt[i].z < 1f || belt[i].z > body.HeadZ - 1f) continue;    // the loaded run only
                    worst = Mathf.Max(worst, Mathf.Abs(beltUv[i].y * body.BeltTile + ConveyorBody.TailZ - belt[i].z));
                }
                for (int i = 0; i < fines.Length; i++) worst = Mathf.Max(worst, Mathf.Abs(finesUv[i].y * ConveyorBody.FinesTile - fines[i].z));
            }
            return ("Coal, belt and fine coal have one speed on straights and in bends", slowest > 0.999f && fastest < 1.001f && worst < 0.003f,
                    "speed " + slowest.ToString("F4") + " to " + fastest.ToString("F4") + " of the belt speed, picture off by " + (worst * 1000f).ToString("F1") + " mm at most");
        }

        // ------------------------------------------------------------------
        //  Coal
        // ------------------------------------------------------------------
        private static CoalFlow LongFlow(CoalConveyorSettings s, Vector3[][] shapes, BeltShape belt, BeltRoute route, ConveyorBody body, float amount)
        {
            int count = CoalConveyor.PoolSize(s.maximumPieces, amount, route);
            return new CoalFlow(count, body.HeadZ - ConveyorBody.LoadZ, belt, s.pieceSizeMin, s.pieceSizeMax, shapes,
                                tightest: route.Tightest(belt.TroughHalf), shapeRun: CoalConveyor.ShapeRun(count, route));
        }

        private static IEnumerable<(string, bool, string)> LongRide(CoalConveyorSettings s, Vector3[][] shapes, BeltShape belt, BeltRoute route,
                                                                    ConveyorBody body, float amount)
        {
            string quality = amount < 1f ? "Low quality" : "High quality";
            CoalFlow flow = LongFlow(s, shapes, belt, route, body, amount);
            flow.Prefill(flow.Density(s.spawnRate, s.beltSpeed));
            BeltDrive drive = new BeltDrive();
            drive.Start(true);

            float left = float.MaxValue, right = float.MaxValue, straight = float.MaxValue;
            bool constant = true, endsRight = true;
            int fewest = int.MaxValue, groups = 0, largest = 0;
            for (int frame = 0; frame < 5400; frame++)    // three minutes: every lump rides more than twice
            {
                Advance(flow, drive, s, FrameTime);
                constant &= PoolIsComplete(flow);
                fewest = Mathf.Min(fewest, flow.Count - flow.Pooled);
                for (int i = 0; i < flow.Count; i++)
                {
                    if (flow[i].state != CoalFlow.State.Falling) continue;
                    float at = body.PlaceOf(flow[i]).z;
                    endsRight &= at >= body.HeadZ - 0.001f && at < route.Length;
                }
                if (frame % 30 != 0) continue;
                WorldGaps(flow, route, body, ref straight, ref left, ref right);
                Groups(flow, route, shapes.Length, ref groups, ref largest);
            }
            int leastUsed = int.MaxValue;
            for (int i = 0; i < flow.Count; i++) leastUsed = Mathf.Min(leastUsed, flow[i].uses);

            yield return (quality + ": lumps never touch on the long belt", Mathf.Min(straight, Mathf.Min(left, right)) >= WorldGap,
                          "smallest gap " + Centimetres(straight) + " on straights, " + Centimetres(left) + " in the left bend, " + Centimetres(right) + " in the right bend");
            yield return (quality + ": long belt has a constant pool", constant && fewest > flow.Count * 0.8f, flow.Count + " lumps in every frame, at least " + fewest + " in use");
            yield return (quality + ": lumps return to the pool at the new end", endsRight && leastUsed >= 2,
                          flow.Recycled + " returns, least used lump loaded " + leastUsed + " times");
            yield return (quality + ": coal needs few draw calls", groups <= route.Sections * 2 + 1 && largest <= 511,
                          "at most " + groups + " groups for the whole belt, up to " + largest + " lumps in one");
            yield return LongSeating(quality + ": lumps lie in the trough in the bends", flow, belt, route, body);
        }

        private static string Centimetres(float metres)
        {
            return (metres * 100f).ToString("F1") + " cm";
        }

        private static void WorldGaps(CoalFlow flow, BeltRoute route, ConveyorBody body, ref float straight, ref float left, ref float right)
        {
            Vector3[] places = new Vector3[flow.Count];
            for (int i = 0; i < places.Length; i++)
            {
                Vector3 place = body.PlaceOf(flow[i]);
                place.y = 0f;
                places[i] = route.ToWorld(place);
            }
            for (int i = 0; i < places.Length; i++)
            {
                if (flow[i].state != CoalFlow.State.Riding) continue;
                for (int j = i + 1; j < places.Length; j++)
                {
                    if (flow[j].state != CoalFlow.State.Riding || Mathf.Abs(flow[i].distance - flow[j].distance) > 1f) continue;
                    float gap = (places[i] - places[j]).magnitude - (flow[i].size + flow[j].size) * 0.5f;
                    float bend = CurvatureAt(route, ConveyorBody.LoadZ + flow[i].distance);
                    if (bend == 0f) straight = Mathf.Min(straight, gap);
                    else if (bend < 0f) left = Mathf.Min(left, gap);
                    else right = Mathf.Min(right, gap);
                }
            }
        }

        private static float CurvatureAt(BeltRoute route, float distance)
        {
            foreach (BeltRoute.Stretch stretch in route.Stretches)
                if (distance >= stretch.From && distance < stretch.To) return stretch.Curvature;
            return 0f;
        }

        private static void Groups(CoalFlow flow, BeltRoute route, int shapeCount, ref int groups, ref int largest)
        {
            int[] count = new int[route.Sections * shapeCount];
            for (int i = 0; i < flow.Count; i++)
                if (flow[i].state != CoalFlow.State.Pooled) count[route.SectionAt(ConveyorBody.LoadZ + flow[i].distance) * shapeCount + flow[i].shape]++;
            int used = 0;
            foreach (int n in count)
            {
                if (n > 0) used++;
                largest = Mathf.Max(largest, n);
            }
            groups = Mathf.Max(groups, used);
        }

        /// <summary>Corners of the lumps as they are drawn, compared with the bent belt surface.</summary>
        private static (string, bool, string) LongSeating(string name, CoalFlow flow, BeltShape belt, BeltRoute route, ConveyorBody body)
        {
            float above = 0f, below = 0f;
            int seen = 0;
            for (int i = 0; i < flow.Count; i++)
            {
                CoalFlow.Piece piece = flow[i];
                Vector3 place = body.PlaceOf(piece);
                if (piece.state != CoalFlow.State.Riding || CurvatureAt(route, place.z) == 0f || body.Trough(place.z) < 1f) continue;
                seen++;
                Vector3 centre = route.ToWorld(place);
                Quaternion turn = route.RotationAt(place.z) * piece.rotation;
                float lowest = float.MaxValue;
                foreach (Vector3 vertex in flow.ShapeOf(i))
                {
                    Vector3 point = route.ToBelt(centre + turn * vertex * piece.size, place.z);
                    lowest = Mathf.Min(lowest, point.y - body.Height - belt.Surface(point.x, 1f));
                }
                above = Mathf.Max(above, lowest);
                below = Mathf.Max(below, -lowest);
            }
            return (name, seen > 20 && above < 0.002f && below < 0.002f,
                    seen + " lumps, at most " + (above * 1000f).ToString("F1") + " mm above and " + (below * 1000f).ToString("F1") + " mm in the belt");
        }

        private static (string, bool, string) LargestLumps(Vector3[][] shapes, BeltShape belt, BeltRoute route, ConveyorBody body)
        {
            CoalConveyorSettings s = new CoalConveyorSettings { spawnRate = 20f, beltSpeed = 0.5f, maximumPieces = 150, pieceSizeMin = 0.25f, pieceSizeMax = 0.25f };
            CoalFlow flow = LongFlow(s, shapes, belt, route, body, 1f);
            flow.Prefill(flow.Density(s.spawnRate, s.beltSpeed));
            float straight = float.MaxValue, left = float.MaxValue, right = float.MaxValue;
            WorldGaps(flow, route, body, ref straight, ref left, ref right);
            float smallest = Mathf.Min(straight, Mathf.Min(left, right));
            return ("Largest lumps at the tightest loading never touch in the bends", smallest >= WorldGap,
                    flow.Count - flow.Pooled + " of " + flow.Count + " lumps on the belt, smallest gap " + Centimetres(smallest));
        }
    }
}
