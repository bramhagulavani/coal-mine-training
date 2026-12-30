using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.MineSim.Editor
{
    /// <summary>
    /// The part of the curved tunnel self-test for what is drawn. It walks the whole route, looks in every
    /// direction and follows each line of sight in small steps until it meets the rock. That is slow, but it
    /// shares nothing with the way SightLines finds the view. Nothing that a line reaches may be hidden.
    /// </summary>
    public static partial class CurvedTunnelSelfTest
    {
        // The real rock at its widest, without the margins of SightLines.
        private const float Rock = 2.75f, RecessRock = 4.6f, RecessStart = 48.3f, RecessEnd = 51.4f;
        private const float BlockStart = 85.85f, BlockHalf = 2.65f, BlockLeftRock = -18.55f, BlockRightRock = 17.7f;
        private const float EyeHeight = 1.68f, LiftX = 15.2f, Shake = 0.5f;
        private const float RayStep = 0.1f;
        private const int Rays = 240;

        private struct Section
        {
            public string Name;
            public float From, To;
            public Vector2 Low, High;
        }

        private static IEnumerable<(string, bool, string)> Drawing(MinePath path)
        {
            List<Section> sections = Sections(path);
            yield return Sight(path, sections, "Walking the route hides no section in sight", RoutePlaces(path));
            yield return Sight(path, sections, "The same with the camera shake of the roof fall", ShakenPlaces(path));
            yield return Sight(path, sections, "The same in the cross-cut and in the lift", CrossCutPlaces(path));
            foreach ((string, bool, string) result in ViewOfObjects(path)) yield return result;
            yield return Merging();
        }

        // ------------------------------------------------------------------
        //  Where the eye can be
        // ------------------------------------------------------------------
        // The developer jumps lead to places on this list too.
        private static List<(Vector3 eye, float z)> RoutePlaces(MinePath path)
        {
            List<(Vector3, float)> places = new List<(Vector3, float)>();
            for (float z = MinePath.StartZ + 0.9f; z < path.XcutZ + 2.4f; z += 0.93f)
                foreach (float x in new[] { -WalkHalfWidth, 0f, WalkHalfWidth }) places.Add((path.ToWorld(new Vector3(x, EyeHeight, z)), z));
            return places;
        }

        private static List<(Vector3 eye, float z)> ShakenPlaces(MinePath path)
        {
            List<(Vector3, float)> places = new List<(Vector3, float)>();
            for (float z = 8f; z < 30f; z += 1.1f)
                for (int i = 0; i < 4; i++)
                {
                    Vector3 offset = Quaternion.Euler(0f, i * 90f + z * 40f, 0f) * Vector3.forward * Shake;
                    places.Add((path.ToWorld(new Vector3(i % 2 == 0 ? WalkHalfWidth - 0.1f : 0.1f - WalkHalfWidth, EyeHeight, z)) + offset, z));
                }
            return places;
        }

        private static List<(Vector3 eye, float z)> CrossCutPlaces(MinePath path)
        {
            List<(Vector3, float)> places = new List<(Vector3, float)>();
            for (float x = -1.8f; x <= LiftX; x += 0.85f)
                foreach (float side in new[] { -2f, 0f, 2f }) places.Add((path.ToWorld(new Vector3(x, EyeHeight, path.XcutZ + side)), path.XcutZ + side));
            // The shaft is closed on all sides, so from above there is less to see, but never more.
            for (float rise = 0f; rise <= 30f; rise += 10f) places.Add((path.ToWorld(new Vector3(LiftX, EyeHeight + rise, path.XcutZ)), path.XcutZ));
            return places;
        }

        // ------------------------------------------------------------------
        //  Lines of sight
        // ------------------------------------------------------------------
        private static List<Section> Sections(MinePath path)
        {
            List<Section> sections = new List<Section>();
            for (float z = MinePath.StartZ; z < path.DriftEndZ; z += MineBender.PieceLength)
                sections.Add(SectionOf(path, "z " + z.ToString("F0"), -Rock, Rock, z, Mathf.Min(z + MineBender.PieceLength, path.DriftEndZ)));
            for (float x = BlockLeftRock; x < BlockRightRock; x += MineBender.PieceLength)
                sections.Add(SectionOf(path, "cross-cut x " + x.ToString("F0"), x, Mathf.Min(x + MineBender.PieceLength, BlockRightRock), path.XcutZ - BlockHalf, path.XcutZ + BlockHalf));
            return sections;
        }

        private static Section SectionOf(MinePath path, string name, float fromX, float toX, float fromZ, float toZ)
        {
            Section section = new Section { Name = name, From = fromZ, To = toZ, Low = Vector2.positiveInfinity, High = Vector2.negativeInfinity };
            for (int i = 0; i <= 12; i++)
                foreach (float x in new[] { fromX, toX })
                {
                    Vector2 corner = Flat(path.ToWorld(new Vector3(x, 0f, Mathf.Lerp(fromZ, toZ, i / 12f))));
                    section.Low = Vector2.Min(section.Low, corner);
                    section.High = Vector2.Max(section.High, corner);
                }
            return section;
        }

        private static Vector2 Flat(Vector3 world)
        {
            return new Vector2(world.x, world.z);
        }

        private static bool InTheOpen(MinePath path, Vector3 mine)
        {
            if (mine.z >= BlockStart) return Mathf.Abs(mine.z - path.XcutZ) < BlockHalf && mine.x > BlockLeftRock && mine.x < BlockRightRock;
            bool recess = mine.z > RecessStart && mine.z < RecessEnd;
            return mine.z > MinePath.StartZ && mine.x < Rock && mine.x > (recess ? -RecessRock : -Rock);
        }

        private static (string, bool, string) Sight(MinePath path, List<Section> sections, string name, List<(Vector3 eye, float z)> places)
        {
            SightLines sight = new SightLines(path);
            int points = 0, wrongPoints = 0, wrongSections = 0, hidden = 0;
            string first = "";
            bool[] reached = new bool[sections.Count];
            foreach ((Vector3 eye, float z) in places)
            {
                sight.LookFrom(eye);
                System.Array.Clear(reached, 0, reached.Length);
                float eyeZ = path.ToMine(eye, z).z;
                for (int ray = 0; ray < Rays; ray++)
                {
                    float angle = ray * 2f * Mathf.PI / Rays;
                    Vector3 step = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * RayStep, at = eye;
                    float nearZ = eyeZ;
                    while (true)
                    {
                        at += step;
                        Vector3 mine = path.ToMine(at, nearZ);
                        if (!InTheOpen(path, mine)) break;
                        nearZ = mine.z;
                        points++;
                        if (!sight.Sees(mine.z, mine.z, Flat(at), Flat(at)))
                        {
                            wrongPoints++;
                            if (first == "") first = ", first from z " + eyeZ.ToString("F1") + " to z " + mine.z.ToString("F1");
                        }
                        for (int i = 0; i < sections.Count; i++)
                            if (!reached[i] && mine.z >= sections[i].From && mine.z <= sections[i].To && Inside(sections[i], Flat(at))) reached[i] = true;
                    }
                }
                for (int i = 0; i < sections.Count; i++)
                {
                    if (sight.Sees(sections[i].From, sections[i].To, sections[i].Low, sections[i].High)) continue;
                    hidden++;
                    if (reached[i]) wrongSections++;
                }
            }
            float share = hidden / (float)(places.Count * sections.Count);
            return (name, wrongPoints == 0 && wrongSections == 0 && share > 0.3f,
                    places.Count + " places, " + points + " points in sight, " + wrongPoints + " of them and " + wrongSections + " sections wrongly hidden" + first +
                    "; " + (share * 100f).ToString("F0") + " % of the sections hidden");
        }

        private static bool Inside(Section section, Vector2 at)
        {
            return at.x >= section.Low.x && at.x <= section.High.x && at.y >= section.Low.y && at.y <= section.High.y;
        }

        // ------------------------------------------------------------------
        //  Hiding and merging real objects
        // ------------------------------------------------------------------
        private static List<(string, bool, string)> ViewOfObjects(MinePath path)
        {
            List<(string, bool, string)> results = new List<(string, bool, string)>();
            GameObject root = new GameObject("TunnelViewSelfTest") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                // Longer than the search window of MinePath, on the straight between the first two bends.
                const float from = 9f, to = 23f;
                MeshRenderer pipe = Cube(root.transform, path.ToWorld(new Vector3(-2f, 1f, (from + to) * 0.5f)), path.RotationAt((from + to) * 0.5f), new Vector3(0.1f, 0.1f, to - from));
                MeshRenderer rock = Cube(root.transform, path.ToWorld(new Vector3(0f, 0.3f, 12f)), Quaternion.identity, Vector3.one * 0.5f);
                TunnelView view = new TunnelView(path);
                view.Add(pipe, 0f);
                view.AddTraveller(rock);

                int lost = 0, shown = 0, places = 0;
                bool untouched = true;
                for (float z = MinePath.StartZ + 1f; z < path.XcutZ; z += 0.5f)
                {
                    // The rock travels ahead of the trainee and must be followed. It lies on the centre line, 2 m away.
                    float rockZ = Mathf.Min(z + 2f, path.DriftEndZ);
                    rock.transform.position = path.ToWorld(new Vector3(0f, 0.3f, rockZ));
                    view.Update(path.ToWorld(new Vector3(0f, EyeHeight, z)));
                    bool inSight = false;
                    for (float at = from; at <= to; at += 0.25f)
                    {
                        Vector2 point = Flat(path.ToWorld(new Vector3(-2f, 1f, at)));
                        inSight |= view.Sight.Sees(at, at, point, point);
                    }
                    if (inSight && pipe.forceRenderingOff) lost++;
                    if (rock.forceRenderingOff) lost++;
                    if (!pipe.forceRenderingOff) shown++;
                    untouched &= pipe.enabled && pipe.gameObject.activeSelf;
                    places++;
                }
                results.Add(("Objects are hidden and shown again with their section", lost == 0 && shown > 0 && shown < places && untouched,
                             "a 14 m pipe is drawn at " + shown + " of " + places + " places, " + lost + " objects wrongly hidden"));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            return results;
        }

        private static (string, bool, string) Merging()
        {
            List<Object> assets = new List<Object>();
            GameObject root = new GameObject("SectionMergerSelfTest") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                root.transform.SetPositionAndRotation(new Vector3(3f, 1f, -2f), Quaternion.Euler(0f, 35f, 0f));
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                Material steel = new Material(shader) { color = Color.grey }, sameSteel = new Material(shader) { color = Color.grey }, paint = new Material(shader) { color = Color.red };
                assets.AddRange(new Object[] { steel, sameSteel, paint });

                // Section 0: three steel parts, one of them with another material object. Section 1: one steel part. One painted part.
                List<MeshRenderer> parts = new List<MeshRenderer>();
                for (int i = 0; i < 5; i++)
                {
                    MeshRenderer part = Cube(root.transform, new Vector3(i, 0.4f * i, 5f), Quaternion.Euler(20f * i, 50f * i, 0f), new Vector3(1f, 0.2f + i, 0.5f));
                    part.sharedMaterial = i == 1 ? sameSteel : i == 4 ? paint : steel;
                    parts.Add(part);
                }
                List<Vector3> expected = new List<Vector3>();
                for (int i = 0; i < 3; i++)
                    foreach (Vector3 corner in parts[i].GetComponent<MeshFilter>().sharedMesh.vertices) expected.Add(parts[i].transform.TransformPoint(corner));

                SectionMerger merger = new SectionMerger(assets);
                MeshRenderer made = null;
                int count = 0;
                float moved = float.MaxValue;
                merger.Merge(root.transform, parts, part => part == parts[3] ? 1 : 0, true, (renderer, corners) =>
                {
                    made = renderer;
                    count++;
                    if (corners.Count != expected.Count) return;
                    moved = 0f;
                    for (int i = 0; i < corners.Count; i++) moved = Mathf.Max(moved, (renderer.transform.TransformPoint(corners[i]) - expected[i]).magnitude);
                });
                bool kept = !merger.IsGone(parts[3]) && !merger.IsGone(parts[4]) && merger.IsGone(parts[0]) && merger.IsGone(parts[1]) && merger.IsGone(parts[2]);
                int triangles = made == null ? 0 : (int)made.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3;
                return ("Small meshes of one section and material are joined in place", count == 1 && kept && moved < 0.0001f && triangles == 36,
                        "3 boxes in " + count + " mesh with " + triangles + " triangles, corners moved by " + (moved * 1000f).ToString("F3") + " mm");
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (Object asset in assets) Object.DestroyImmediate(asset);
            }
        }

        private static MeshRenderer Cube(Transform parent, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.hideFlags = HideFlags.HideAndDontSave;
            cube.transform.SetParent(parent, false);
            cube.transform.SetPositionAndRotation(position, rotation);
            cube.transform.localScale = scale;
            return cube.GetComponent<MeshRenderer>();
        }
    }
}
