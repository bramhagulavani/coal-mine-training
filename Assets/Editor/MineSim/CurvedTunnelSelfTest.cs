using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace CoalMineVR.MineSim.Editor
{
    /// <summary>
    /// Checks the route of the Scenario 1 tunnel without a scene: positions, joins, conversions, walking and the
    /// bend pass, which gets a plain test tube instead of the mine. TunnelViewSelfTest.cs adds what is
    /// drawn, and MineFinishSelfTest.cs the shared textures.
    /// It cannot judge how the walk feels or looks.
    /// </summary>
    public static partial class CurvedTunnelSelfTest
    {
        private const float TunnelHalfWidth = 2.9f;     // rock surface at its widest
        private const float WalkHalfWidth = 1.85f;      // walking limit in the drill
        private const float XcutLeft = -18f, XcutRight = 17.5f;
        private const float WalkStep = 3.2f / 60f;      // one frame at the walking speed of the scene
        private const float TurnLimit = 45f;            // degrees per second, as in the drill

        [MenuItem("CoalMineVR/VR/Run Curved Tunnel Self-Test")]
        public static void Run()
        {
            int pass = 0, total = 0;
            foreach ((string name, bool ok, string detail) in Results())
            {
                total++;
                if (ok) pass++;
                string line = "[Curved Tunnel Self-Test] " + (ok ? "PASS" : "FAIL") + " - " + name + " (" + detail + ")";
                if (ok) Debug.Log(line);
                else Debug.LogError(line);
            }
            string summary = "[Curved Tunnel Self-Test] Total: " + pass + "/" + total + " passed.";
            if (pass == total) Debug.Log(summary);
            else Debug.LogError(summary);
        }

        public static IEnumerable<(string name, bool ok, string detail)> Results()
        {
            MinePath curved = MinePath.Curved();
            yield return RoutePoints(curved);
            yield return Joins(curved);
            yield return RoundTrip(curved);
            yield return JunctionBlock(curved);
            foreach (float x in new[] { 0f, WalkHalfWidth, -WalkHalfWidth }) yield return Walk(curved, x);
            yield return EqualSpeed(curved);
            yield return TurnHelp(curved);
            foreach ((string, bool, string) result in Clearance(curved)) yield return result;
            foreach ((string, bool, string) result in BendPass(curved)) yield return result;
            yield return FloorCover(curved);
            foreach ((string, bool, string) result in Drawing(curved)) yield return result;
            foreach ((string, bool, string) result in Finish()) yield return result;
            foreach ((string, bool, string) result in Effects()) yield return result;
            yield return StraightIsUnchanged(MinePath.Straight());
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // ------------------------------------------------------------------
        //  Shape of the route
        // ------------------------------------------------------------------
        /// <summary>The table in section 3 of docs/CURVED_TUNNEL_PLAN.md: z, world x, world z, yaw.</summary>
        private static (string, bool, string) RoutePoints(MinePath path)
        {
            float[,] expected =
            {
                { -8f, 0f, -8f, 0f }, { 4.3f, 7.3f, 0f, 90f }, { 15.5f, 18.5f, 0f, 90f }, { 27f, 30f, 0.07f, 82f },
                { 37f, 36f, 7f, 0f }, { 60.98f, 20f, 21f, 0f }, { 85.98f, 41f, 28f, 90f }
            };
            float offset = 0f, turn = 0f;
            for (int i = 0; i < expected.GetLength(0); i++)
            {
                float z = expected[i, 0];
                offset = Mathf.Max(offset, FlatDistance(path.ToWorld(new Vector3(0f, 0f, z)), new Vector3(expected[i, 1], 0f, expected[i, 2])));
                turn = Mathf.Max(turn, Mathf.Abs(Mathf.DeltaAngle(path.YawAt(z), expected[i, 3])));
            }
            bool ends = Mathf.Abs(path.DriftEndZ - 85.978f) < 0.001f && Mathf.Abs(path.XcutZ - 88.478f) < 0.001f;
            return ("Route matches the table in the plan", offset < 0.05f && turn < 0.5f && ends,
                    "largest error " + offset.ToString("F3") + " m and " + turn.ToString("F2") + " degrees, drift ends at " + path.DriftEndZ.ToString("F3"));
        }

        private static (string, bool, string) Joins(MinePath path)
        {
            const float step = 0.001f;
            float gap = 0f, kink = 0f;
            for (int i = 0; i < path.SectionCount - 1; i++)
            {
                float z = (float)path[i].To;
                for (float x = -TunnelHalfWidth; x <= TunnelHalfWidth; x += TunnelHalfWidth)
                {
                    float apart = FlatDistance(path.ToWorld(new Vector3(x, 0f, z - step)), path.ToWorld(new Vector3(x, 0f, z + step)));
                    gap = Mathf.Max(gap, apart);
                }
                kink = Mathf.Max(kink, Mathf.Abs(path.YawAt(z + step) - path.YawAt(z - step)));
            }
            // Two steps of 1 mm cover at most 2.9 mm on the outside of a bend and turn 0.02 degrees.
            return ("Sections join without a gap or a kink", gap < 0.003f && kink < 0.02f,
                    (path.SectionCount - 1) + " joins, " + (gap * 1000f).ToString("F2") + " mm and " + kink.ToString("F3") + " degrees over 2 mm");
        }

        // ------------------------------------------------------------------
        //  Conversions
        // ------------------------------------------------------------------
        private static (string, bool, string) RoundTrip(MinePath path)
        {
            float worst = 0f;
            int points = 0;
            for (float z = MinePath.StartZ; z <= path.XcutZ + 2.5f; z += 0.23f)
                for (int i = -10; i <= 10; i++)
                    foreach (float behind in new[] { -3f, -0.1f, 0f, 0.1f, 3f })
                    {
                        Vector3 mine = new Vector3(i * TunnelHalfWidth / 10f, 1.68f, z);
                        worst = Mathf.Max(worst, (path.ToMine(path.ToWorld(mine), z + behind) - mine).magnitude);
                        points++;
                    }
            return ("Mine to world and back returns the same point", worst < 0.001f,
                    points + " conversions, largest error " + (worst * 1000f).ToString("F3") + " mm");
        }

        /// <summary>The block must keep its shape, and its far ends must not be mistaken for another run.</summary>
        private static (string, bool, string) JunctionBlock(MinePath path)
        {
            float bent = 0f, lost = 0f;
            Vector3 centre = new Vector3(0f, 0f, path.XcutZ);
            Vector3 centreWorld = path.ToWorld(centre);
            for (float z = path.DriftEndZ; z <= path.XcutZ + 2.5f; z += 0.25f)
                for (float x = XcutLeft; x <= XcutRight; x += 0.5f)
                {
                    Vector3 mine = new Vector3(x, 0f, z), world = path.ToWorld(mine);
                    bent = Mathf.Max(bent, Mathf.Abs(FlatDistance(world, centreWorld) - FlatDistance(mine, centre)));
                    lost = Mathf.Max(lost, (path.ToMine(world, path.XcutZ) - mine).magnitude);
                }
            Vector3 lift = path.ToWorld(new Vector3(15.2f, 0f, path.XcutZ));
            bool placed = FlatDistance(lift, new Vector3(43.5f, 0f, 12.8f)) < 0.05f;
            return ("Junction, cross-cut and lift move as one rigid block", bent < 0.001f && lost < 0.001f && placed,
                    "shape error " + (bent * 1000f).ToString("F2") + " mm, lift at " + lift.x.ToString("F2") + ", " + lift.z.ToString("F2"));
        }

        // ------------------------------------------------------------------
        //  Walking
        // ------------------------------------------------------------------
        /// <summary>Walks from the start to the junction along one side, as the drill does it frame by frame.</summary>
        private static (string, bool, string) Walk(MinePath path, float x)
        {
            Vector3 mine = new Vector3(x, 1.68f, -8f);
            Vector3 world = path.ToWorld(mine);
            float largestJump = 0f, largestAdvance = 0f, smallestAdvance = float.MaxValue;
            int frames = 0;
            while (mine.z < path.XcutZ && frames < 20000)
            {
                Vector3 next = path.Move(mine, path.RotationAt(mine.z) * Vector3.forward * WalkStep);
                next.x = Mathf.Clamp(next.x, -WalkHalfWidth, WalkHalfWidth);
                Vector3 nextWorld = path.ToWorld(next);
                largestJump = Mathf.Max(largestJump, FlatDistance(world, nextWorld));
                float advance = next.z - mine.z;
                largestAdvance = Mathf.Max(largestAdvance, advance);
                smallestAdvance = Mathf.Min(smallestAdvance, advance);
                mine = next;
                world = nextWorld;
                frames++;
            }
            // Beside the inner limit one metre in the world is 7 / 5.15 m along the path.
            bool ok = mine.z >= path.XcutZ && largestJump < WalkStep * 1.01f && smallestAdvance > 0f && largestAdvance < WalkStep * 1.37f;
            return ("Walking the whole route has no jumps, x " + x.ToString("F2"), ok,
                    frames + " frames, largest step " + (largestJump * 100f).ToString("F2") + " cm of " + (WalkStep * 100f).ToString("F2") + " cm");
        }

        /// <summary>Compares each step with the formula in the plan: forward part / (1 - curvature * sideways position).</summary>
        private static (string, bool, string) EqualSpeed(MinePath path)
        {
            float speedError = 0f, formulaError = 0f, slowest = float.MaxValue, fastest = 0f;
            for (int i = 0; i < path.SectionCount - 1; i++)
            {
                if (path[i].Curvature == 0.0) continue;
                float z = (float)(path[i].From + path[i].To) * 0.5f;
                foreach (float x in new[] { -WalkHalfWidth, -1f, 0f, 1f, WalkHalfWidth })
                {
                    Vector3 mine = new Vector3(x, 1.68f, z);
                    Vector3 next = path.Move(mine, path.RotationAt(z) * Vector3.forward * WalkStep);
                    float walked = FlatDistance(path.ToWorld(mine), path.ToWorld(next));
                    speedError = Mathf.Max(speedError, Mathf.Abs(walked / WalkStep - 1f));
                    float formula = WalkStep / (1f - path.CurvatureAt(z) * x);
                    formulaError = Mathf.Max(formulaError, Mathf.Abs((next.z - z) / formula - 1f));
                    slowest = Mathf.Min(slowest, walked);
                    fastest = Mathf.Max(fastest, walked);
                }
            }
            return ("Walking speed is equal on both sides of a bend", speedError < 0.002f && formulaError < 0.002f,
                    (slowest * 60f).ToString("F3") + " to " + (fastest * 60f).ToString("F3") + " m/s, " + (formulaError * 100f).ToString("F2") + " % from the formula");
        }

        private static (string, bool, string) TurnHelp(MinePath path)
        {
            const float frame = 1f / 60f;
            float fastest = 0f, yaw = 0f;
            Vector3 mine = new Vector3(0f, 1.68f, -8f);
            for (int i = 0; i < 20000 && mine.z < path.XcutZ; i++)
            {
                Vector3 next = path.Move(mine, path.RotationAt(mine.z) * Vector3.forward * WalkStep);
                float turn = path.TurnBetween(mine.z, next.z, TurnLimit * frame);
                fastest = Mathf.Max(fastest, Mathf.Abs(turn) / frame);
                yaw += turn;
                mine = next;
            }
            bool limited = Mathf.Abs(path.TurnBetween(30f, 40f, 0.5f)) <= 0.5f;
            bool still = path.TurnBetween(37f, 37f, 1f) == 0f && path.TurnBetween(10f, 20f, 1f) == 0f;
            return ("Turn help follows the bends and stays below its limit", limited && still && fastest < TurnLimit && Mathf.Abs(yaw - 90f) < 0.1f,
                    "fastest " + fastest.ToString("F1") + " degrees per second, view ends at " + yaw.ToString("F2"));
        }

        // ------------------------------------------------------------------
        //  Rock between the runs
        // ------------------------------------------------------------------
        private static IEnumerable<(string, bool, string)> Clearance(MinePath path)
        {
            const float step = 0.25f, halfTurn = 21.99f;
            float runs = float.MaxValue, block = float.MaxValue, blockZ = 0f;

            float right = path.ToWorld(new Vector3(XcutRight, 0f, path.XcutZ)).z, left = path.ToWorld(new Vector3(XcutLeft, 0f, path.XcutZ)).z;
            float blockX = path.ToWorld(new Vector3(0f, 0f, path.XcutZ)).x;
            float lastBendEnd = (float)path[path.SectionCount - 3].To;

            for (float a = MinePath.StartZ; a <= path.DriftEndZ; a += step)
            {
                Vector3 here = path.ToWorld(new Vector3(0f, 0f, a));
                for (float b = a + halfTurn; b <= path.DriftEndZ; b += step)
                    runs = Mathf.Min(runs, FlatDistance(here, path.ToWorld(new Vector3(0f, 0f, b))) - 2f * TunnelHalfWidth);

                // The cross-cut runs along world z here. The last straight leads into it, so it is left out.
                if (a > lastBendEnd) continue;
                Vector3 nearest = new Vector3(blockX, 0f, Mathf.Clamp(here.z, Mathf.Min(left, right), Mathf.Max(left, right)));
                float rock = FlatDistance(here, nearest) - 2f * TunnelHalfWidth;
                if (rock < block) { block = rock; blockZ = a; }
            }
            yield return ("Rock remains between separate tunnel runs", runs > 7f, runs.ToString("F2") + " m at the narrowest place");
            yield return ("Rock remains between the cross-cut and the bends", block > 1.5f, block.ToString("F2") + " m at z " + blockZ.ToString("F1"));
        }

        // ------------------------------------------------------------------
        //  Bend pass
        // ------------------------------------------------------------------
        private const float TubeRadius = 2.5f;
        private const int TubeSides = 12;

        /// <summary>Bends a straight tube with inward triangles, and a small object beside its wall.</summary>
        private static List<(string, bool, string)> BendPass(MinePath path)
        {
            List<(string, bool, string)> results = new List<(string, bool, string)>();
            List<Object> assets = new List<Object>();
            GameObject root = new GameObject("CurvedTunnelSelfTest") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Mesh source = Tube(path.DriftEndZ);
                assets.Add(source);
                GameObject tube = new GameObject("Tube");
                tube.transform.SetParent(root.transform, false);
                tube.AddComponent<MeshFilter>().sharedMesh = source;
                tube.AddComponent<MeshRenderer>().sharedMaterials = new Material[1];

                const float signZ = 37f;
                Transform sign = new GameObject("Sign").transform;
                sign.SetParent(root.transform, false);
                sign.SetPositionAndRotation(new Vector3(2.1f, 1.7f, signZ), Quaternion.Euler(0f, 90f, 0f));

                MineBender bender = new MineBender(path, assets);
                bender.AddLong(MineBender.SurfacePieceLength, "Tube");
                bender.Apply(root.transform);

                Dictionary<(Vector3Int, Vector3Int), int> edges = new Dictionary<(Vector3Int, Vector3Int), int>();
                int triangles = 0, turned = 0, pieces = 0;
                float offWall = 0f, offCurve = 0f;
                float flatSide = TubeRadius * Mathf.Cos(Mathf.PI / TubeSides);      // middle of a side of the tube
                foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>())
                {
                    pieces++;
                    List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
                    filter.sharedMesh.GetVertices(points);
                    filter.sharedMesh.GetNormals(normals);
                    Vector3[] mine = new Vector3[points.Count];
                    for (int i = 0; i < mine.Length; i++)
                    {
                        mine[i] = path.ToMine(points[i], NearestZ(path, points[i]));
                        float radius = new Vector2(mine[i].x, mine[i].y).magnitude;
                        offWall = Mathf.Max(offWall, Mathf.Max(radius - TubeRadius, flatSide - radius));
                    }
                    int[] index = filter.sharedMesh.GetTriangles(0);
                    for (int i = 0; i < index.Length; i += 3)
                    {
                        Vector3 a = points[index[i]], b = points[index[i + 1]], c = points[index[i + 2]];
                        triangles++;
                        if (Vector3.Dot(Vector3.Cross(b - a, c - a), normals[index[i]] + normals[index[i + 1]] + normals[index[i + 2]]) <= 0f) turned++;
                        Vector3 centre = (a + b + c) / 3f, mineCentre = (mine[index[i]] + mine[index[i + 1]] + mine[index[i + 2]]) / 3f;
                        offCurve = Mathf.Max(offCurve, (path.ToWorld(mineCentre) - centre).magnitude);
                        Count(edges, a, b);
                        Count(edges, b, c);
                        Count(edges, c, a);
                    }
                }
                int open = 0;
                foreach (int count in edges.Values)
                    if (count % 2 != 0) open++;

                results.Add(("Bent walls have no gap", pieces > 20 && open == 2 * TubeSides,
                             pieces + " pieces, " + open + " open edges, " + 2 * TubeSides + " of them at the two ends"));
                results.Add(("Bent walls keep their side and their distance", turned == 0 && offWall < 0.002f && offCurve < 0.02f,
                             turned + " of " + triangles + " triangles turned, " + (offWall * 1000f).ToString("F2") + " mm from the wall, corners cut by " + (offCurve * 1000f).ToString("F1") + " mm"));

                Vector3 place = path.ToMine(sign.position, signZ);
                float moved = (place - new Vector3(2.1f, 1.7f, signZ)).magnitude;
                float angle = Quaternion.Angle(sign.rotation, Quaternion.Euler(0f, path.YawAt(signZ) + 90f, 0f));
                results.Add(("Small objects move and turn with the route", moved < 0.001f && angle < 0.1f && sign.lossyScale == Vector3.one,
                             (moved * 1000f).ToString("F2") + " mm and " + angle.ToString("F2") + " degrees off"));
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (Object asset in assets) Object.DestroyImmediate(asset);
            }
            return results;
        }

        private static Mesh Tube(float end)
        {
            List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
            List<int> triangles = new List<int>();
            const int rings = 40;
            for (int r = 0; r <= rings; r++)
                for (int s = 0; s < TubeSides; s++)
                {
                    float angle = s * 2f * Mathf.PI / TubeSides;
                    Vector3 outward = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                    points.Add(outward * TubeRadius + Vector3.forward * Mathf.Lerp(MinePath.StartZ, end, r / (float)rings));
                    normals.Add(-outward);
                    if (r == rings) continue;
                    int a = r * TubeSides + s, b = r * TubeSides + (s + 1) % TubeSides;
                    triangles.AddRange(new[] { a, a + TubeSides, b, b, a + TubeSides, b + TubeSides });
                }
            Mesh mesh = new Mesh { name = "Tube" };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        /// <summary>Counts the triangles at an edge. An odd number is an open edge. Points closer than 5 mm count as one.</summary>
        private static void Count(Dictionary<(Vector3Int, Vector3Int), int> edges, Vector3 a, Vector3 b)
        {
            Vector3Int from = Vector3Int.RoundToInt(a * 200f), to = Vector3Int.RoundToInt(b * 200f);
            if (from == to) return;
            bool swap = from.x != to.x ? from.x > to.x : from.y != to.y ? from.y > to.y : from.z > to.z;
            (Vector3Int, Vector3Int) key = swap ? (to, from) : (from, to);
            edges.TryGetValue(key, out int count);
            edges[key] = count + 1;
        }

        private static float NearestZ(MinePath path, Vector3 world)
        {
            float best = 0f, distance = float.MaxValue;
            for (float z = MinePath.StartZ; z <= path.DriftEndZ; z += 1f)
            {
                float d = FlatDistance(world, path.ToWorld(new Vector3(0f, 0f, z)));
                if (d >= distance) continue;
                distance = d;
                best = z;
            }
            return best;
        }

        private static (string, bool, string) FloorCover(MinePath path)
        {
            const float halfWidth = 2.8f;
            List<Vector2> boxes = MineBender.FloorBoxes(path, MinePath.StartZ, path.DriftEndZ, halfWidth);
            int points = 0, holes = 0;
            for (float z = MinePath.StartZ; z <= path.DriftEndZ; z += 0.1f)
                for (float x = -2.4f; x <= 2.41f; x += 0.2f)
                {
                    Vector3 world = path.ToWorld(new Vector3(x, 0f, z));
                    bool covered = false;
                    foreach (Vector2 box in boxes)
                    {
                        Vector3 local = Quaternion.Inverse(path.RotationAt(box.x)) * (world - path.ToWorld(new Vector3(0f, 0f, box.x)));
                        if (Mathf.Abs(local.x) <= halfWidth && Mathf.Abs(local.z) <= box.y * 0.5f) { covered = true; break; }
                    }
                    points++;
                    if (!covered) holes++;
                }
            return ("The floor collider covers the whole route", holes == 0, boxes.Count + " boxes, " + holes + " holes at " + points + " points");
        }

        // ------------------------------------------------------------------
        //  curvedTunnel off
        // ------------------------------------------------------------------
        /// <summary>The old code used mine coordinates as world coordinates. Every result must be exactly the same number.</summary>
        private static (string, bool, string) StraightIsUnchanged(MinePath path)
        {
            bool same = path.IsStraight && path.DriftEndZ == 34.5f && path.XcutZ == 37f;
            int points = 0;
            for (float z = -10f; z <= 39.5f; z += 0.37f)
                for (float x = XcutLeft; x <= XcutRight; x += 0.71f)
                {
                    Vector3 p = new Vector3(x, 1.68f, z), step = new Vector3(0.031f, 0f, -0.047f);
                    same &= path.ToWorld(p).Equals(p) && path.ToMine(p, z + 20f).Equals(p) && path.Move(p, step).Equals(p + step);
                    same &= path.RotationAt(z).Equals(Quaternion.identity) && path.YawAt(z) == 0f && path.CurvatureAt(z) == 0f;
                    same &= path.TurnBetween(z, z + 1f, 45f) == 0f;
                    points++;
                }
            return ("With curvedTunnel off every result equals the old code", same, points + " points, drift end 34.5, cross-cut 37");
        }
    }
}
