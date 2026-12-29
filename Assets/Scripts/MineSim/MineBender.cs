using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Bends the finished Scenario 1 mine along the route, once, before static batching.
    /// The mine is built straight, in mine space. Long objects get bent copies of their meshes. Everything
    /// else is moved and turned as a unit, so props and text keep their shape.
    /// </summary>
    public sealed class MineBender
    {
        /// <summary>
        /// Long thin objects are split into pieces of this length. It equals the lamp spacing and every piece
        /// has a roof lamp in its middle, so the lamp, its two neighbours and the cap lamp are the four lights
        /// that URP allows per object.
        /// </summary>
        public const float PieceLength = 6f;

        /// <summary>
        /// Pieces of the shell and the ballast. Shorter, because a lamp that one piece has and its neighbour
        /// lacks shows as an edge on a large surface.
        /// </summary>
        public const float SurfacePieceLength = 3f;

        /// <summary>Longest straight edge along a bend. The arc is then at most 6 mm away from the edge.</summary>
        public const float BendStep = 0.5f;

        private const float Tolerance = 0.0005f;

        private readonly MinePath path;
        private readonly List<Object> assets;
        private readonly Dictionary<string, float> longObjects = new Dictionary<string, float>();
        private readonly HashSet<Transform> containers = new HashSet<Transform>();
        private readonly Dictionary<Transform, float> anchors = new Dictionary<Transform, float>();
        private readonly HashSet<Mesh> bentSources = new HashSet<Mesh>();
        private readonly HashSet<Mesh> keptSources = new HashSet<Mesh>();

        /// <param name="assets">List of the owner. Bent meshes are added, straight originals that are no longer used are removed.</param>
        public MineBender(MinePath path, List<Object> assets)
        {
            this.path = path;
            this.assets = assets;
        }

        // ------------------------------------------------------------------
        //  What belongs together
        // ------------------------------------------------------------------
        /// <summary>Objects with these names follow the curve with their vertices, in pieces of the given length.</summary>
        public void AddLong(float pieceLength, params string[] names)
        {
            foreach (string name in names) longObjects[name] = pieceLength;
        }

        /// <summary>A parent at the origin whose children are placed one by one.</summary>
        public void AddContainer(Transform parent)
        {
            containers.Add(parent);
        }

        /// <summary>Moves an object about this z instead of about its own pivot.</summary>
        public void Anchor(Transform item, float z)
        {
            anchors[item] = z;
        }

        /// <summary>Everything created under these parents until Dispose moves as one unit about z.</summary>
        public Group Rigid(float z, params Transform[] parents)
        {
            return new Group(this, z, parents);
        }

        public readonly struct Group : IDisposable
        {
            private readonly MineBender owner;
            private readonly float z;
            private readonly Transform[] parents;
            private readonly int[] counts;

            internal Group(MineBender owner, float z, Transform[] parents)
            {
                this.owner = owner;
                this.z = z;
                this.parents = parents;
                counts = new int[parents.Length];
                for (int i = 0; i < parents.Length; i++) counts[i] = parents[i].childCount;
            }

            public void Dispose()
            {
                for (int i = 0; i < parents.Length; i++)
                    for (int k = counts[i]; k < parents[i].childCount; k++) owner.Anchor(parents[i].GetChild(k), z);
            }
        }

        // ------------------------------------------------------------------
        //  Stretches of the route
        // ------------------------------------------------------------------
        /// <summary>Cuts a range of z at every section join, and bends into equal parts no longer than longestInBend.</summary>
        public static List<Vector2> Spans(MinePath path, float from, float to, float longestInBend)
        {
            List<Vector2> spans = new List<Vector2>();
            for (int i = 0; i < path.SectionCount; i++)
            {
                float a = i == 0 ? from : Mathf.Max(from, (float)path[i].From);
                float b = Mathf.Min(to, (float)path[i].To);
                if (b - a < Tolerance) continue;
                int parts = path[i].Curvature == 0.0 ? 1 : Mathf.CeilToInt((b - a) / longestInBend - 0.001f);
                for (int k = 0; k < parts; k++)
                    spans.Add(new Vector2(Mathf.Lerp(a, b, (float)k / parts), Mathf.Lerp(a, b, (k + 1f) / parts)));
            }
            return spans;
        }

        /// <summary>
        /// Flat floor boxes that cover the route: x of each result is the middle z, y the length of the box.
        /// In a bend the boxes are longer than their span, because the outside of the floor is stretched.
        /// </summary>
        public static List<Vector2> FloorBoxes(MinePath path, float from, float to, float halfWidth)
        {
            const float boxInBend = 1.1f, overlap = 0.1f;
            List<Vector2> boxes = new List<Vector2>();
            foreach (Vector2 span in Spans(path, from, to, boxInBend))
            {
                float middle = (span.x + span.y) * 0.5f;
                boxes.Add(new Vector2(middle, (span.y - span.x) * (1f + Mathf.Abs(path.CurvatureAt(middle)) * halfWidth) + overlap));
            }
            return boxes;
        }

        // ------------------------------------------------------------------
        //  The bend pass
        // ------------------------------------------------------------------
        public void Apply(Transform root)
        {
            containers.Add(root);
            PlaceChildren(root);

            // The straight originals are only needed as a source. Meshes from Resources are not in the list and stay.
            foreach (Mesh source in bentSources)
                if (!keptSources.Contains(source) && assets.Remove(source))
                {
                    if (Application.isPlaying) Object.Destroy(source);
                    else Object.DestroyImmediate(source);
                }
        }

        private void PlaceChildren(Transform parent)
        {
            Transform[] children = new Transform[parent.childCount];
            for (int i = 0; i < children.Length; i++) children[i] = parent.GetChild(i);
            foreach (Transform child in children)
            {
                if (anchors.TryGetValue(child, out float z)) Move(child, z);
                else if (containers.Contains(child)) PlaceChildren(child);
                else if (longObjects.TryGetValue(child.name, out float length)) Bend(child, length);
                else Move(child, child.position.z);
            }
        }

        private void Move(Transform item, float z)
        {
            Vector3 centre = new Vector3(0f, 0f, z);
            Quaternion turn = path.RotationAt(z);
            item.SetPositionAndRotation(path.ToWorld(centre) + turn * (item.position - centre), turn * item.rotation);
        }

        private void Bend(Transform item, float pieceLength)
        {
            MeshFilter filter = item.GetComponent<MeshFilter>();
            MeshRenderer renderer = item.GetComponent<MeshRenderer>();
            Mesh source = filter.sharedMesh;
            Shape shape = new Shape(source, item.localToWorldMatrix);
            shape.Range(out float low, out float high);

            // A short object that lies on one straight only has to be moved, and can keep the shared mesh.
            if (high - low <= pieceLength && StraightBetween(low, high))
            {
                keptSources.Add(source);
                Move(item, low);
                return;
            }

            bentSources.Add(source);
            if (shape.LongestTriangle() > BendStep * 1.02f) shape.Slice(Cuts(low, high, pieceLength));

            Material[] materials = renderer.sharedMaterials;
            Transform target = item;
            foreach (List<int>[] piece in shape.Split(high - low <= PieceLength ? 0f : pieceLength))
            {
                Mesh mesh = shape.Bent(path, piece, materials, source.name, out Material[] used);
                assets.Add(mesh);
                if (target == null) CmvrCaveKit.Spawn(item.name, item.parent, mesh, used, Vector3.zero, Quaternion.identity, Vector3.one);
                else
                {
                    target.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    target.localScale = Vector3.one;
                    filter.sharedMesh = mesh;
                    renderer.sharedMaterials = used;
                    target = null;
                }
            }
        }

        private bool StraightBetween(float low, float high)
        {
            for (int i = 0; i < path.SectionCount; i++)
                if (path[i].Curvature != 0.0 && high > (float)path[i].From && low < (float)path[i].To) return false;
            return true;
        }

        /// <summary>Planes of constant z where long triangles are cut: section joins, steps in the bends and piece borders.</summary>
        private List<float> Cuts(float low, float high, float pieceLength)
        {
            List<float> all = new List<float>();
            foreach (Vector2 span in Spans(path, low, high, BendStep)) all.Add(span.y);
            for (float z = MinePath.StartZ + pieceLength; z < high; z += pieceLength) all.Add(z);
            all.Sort();
            List<float> cuts = new List<float>();
            foreach (float z in all)
            {
                bool inside = z > low + Tolerance && z < high - Tolerance;
                if (inside && (cuts.Count == 0 || z - cuts[cuts.Count - 1] > 2f * Tolerance)) cuts.Add(z);
            }
            return cuts;
        }

        // ------------------------------------------------------------------
        //  One mesh in mine space
        // ------------------------------------------------------------------
        private sealed class Shape
        {
            private readonly List<Vector3> position = new List<Vector3>(), normal = new List<Vector3>();
            private readonly List<Vector4> tangent = new List<Vector4>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<Color> color = new List<Color>();
            private readonly List<int>[] triangles;

            /// <param name="toMine">Position and rotation of the object. Long objects are not scaled.</param>
            public Shape(Mesh mesh, Matrix4x4 toMine)
            {
                mesh.GetVertices(position);
                mesh.GetNormals(normal);
                mesh.GetTangents(tangent);
                mesh.GetUVs(0, uv);
                mesh.GetColors(color);
                triangles = new List<int>[mesh.subMeshCount];
                for (int i = 0; i < triangles.Length; i++) triangles[i] = new List<int>(mesh.GetTriangles(i));

                for (int i = 0; i < position.Count; i++) position[i] = toMine.MultiplyPoint3x4(position[i]);
                for (int i = 0; i < normal.Count; i++) normal[i] = toMine.MultiplyVector(normal[i]);
                for (int i = 0; i < tangent.Count; i++)
                {
                    Vector3 t = toMine.MultiplyVector(new Vector3(tangent[i].x, tangent[i].y, tangent[i].z));
                    tangent[i] = new Vector4(t.x, t.y, t.z, tangent[i].w);
                }
            }

            public void Range(out float low, out float high)
            {
                low = float.MaxValue;
                high = float.MinValue;
                for (int i = 0; i < position.Count; i++)
                {
                    low = Mathf.Min(low, position[i].z);
                    high = Mathf.Max(high, position[i].z);
                }
            }

            public float LongestTriangle()
            {
                float longest = 0f;
                foreach (List<int> list in triangles)
                    for (int i = 0; i < list.Count; i += 3)
                    {
                        float a = position[list[i]].z, b = position[list[i + 1]].z, c = position[list[i + 2]].z;
                        longest = Mathf.Max(longest, Mathf.Max(a, Mathf.Max(b, c)) - Mathf.Min(a, Mathf.Min(b, c)));
                    }
                return longest;
            }

            // Every triangle is cut from low to high z. Triangles that share an edge therefore get exactly the
            // same new points on it, and no gap can open between them.
            public void Slice(List<float> cuts)
            {
                Dictionary<(int, int, int), int> made = new Dictionary<(int, int, int), int>();
                List<int> rest = new List<int>(8), below = new List<int>(8), above = new List<int>(8);
                for (int s = 0; s < triangles.Length; s++)
                {
                    List<int> source = triangles[s], result = new List<int>(source.Count * 2);
                    for (int i = 0; i < source.Count; i += 3)
                    {
                        rest.Clear();
                        for (int k = 0; k < 3; k++) rest.Add(source[i + k]);
                        for (int c = 0; c < cuts.Count; c++)
                        {
                            if (!Divide(rest, cuts[c], c, below, above, made)) continue;
                            Fan(result, below);
                            (rest, above) = (above, rest);
                        }
                        Fan(result, rest);
                    }
                    triangles[s] = result;
                }
            }

            /// <summary>False when the polygon lies on one side of the plane.</summary>
            private bool Divide(List<int> polygon, float z, int cut, List<int> below, List<int> above, Dictionary<(int, int, int), int> made)
            {
                bool under = false, over = false;
                foreach (int i in polygon)
                {
                    under |= position[i].z < z - Tolerance;
                    over |= position[i].z > z + Tolerance;
                }
                if (!under || !over) return false;

                below.Clear();
                above.Clear();
                for (int k = 0; k < polygon.Count; k++)
                {
                    int a = polygon[k], b = polygon[(k + 1) % polygon.Count];
                    float za = position[a].z, zb = position[b].z;
                    if (za <= z + Tolerance) below.Add(a);
                    if (za >= z - Tolerance) above.Add(a);
                    if ((za < z - Tolerance && zb > z + Tolerance) || (za > z + Tolerance && zb < z - Tolerance))
                    {
                        int middle = za < zb ? Between(a, b, z, cut, made) : Between(b, a, z, cut, made);
                        below.Add(middle);
                        above.Add(middle);
                    }
                }
                return true;
            }

            private int Between(int low, int high, float z, int cut, Dictionary<(int, int, int), int> made)
            {
                if (made.TryGetValue((low, high, cut), out int index)) return index;
                float t = (z - position[low].z) / (position[high].z - position[low].z);
                index = position.Count;
                Vector3 p = Vector3.Lerp(position[low], position[high], t);
                position.Add(new Vector3(p.x, p.y, z));
                if (normal.Count > 0) normal.Add(Vector3.Lerp(normal[low], normal[high], t).normalized);
                if (uv.Count > 0) uv.Add(Vector2.Lerp(uv[low], uv[high], t));
                if (color.Count > 0) color.Add(Color.Lerp(color[low], color[high], t));
                if (tangent.Count > 0)
                {
                    Vector4 a = tangent[low], b = tangent[high];
                    tangent.Add(new Vector4(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), Mathf.Lerp(a.z, b.z, t), a.w));
                }
                made[(low, high, cut)] = index;
                return index;
            }

            private static void Fan(List<int> result, List<int> polygon)
            {
                for (int k = 1; k < polygon.Count - 1; k++)
                {
                    result.Add(polygon[0]);
                    result.Add(polygon[k]);
                    result.Add(polygon[k + 1]);
                }
            }

            /// <summary>Triangles by piece and submesh. A triangle belongs to the piece that holds its centre. 0 = one piece.</summary>
            public IEnumerable<List<int>[]> Split(float pieceLength)
            {
                if (pieceLength <= 0f) return new[] { triangles };
                SortedDictionary<int, List<int>[]> pieces = new SortedDictionary<int, List<int>[]>();
                for (int s = 0; s < triangles.Length; s++)
                {
                    List<int> list = triangles[s];
                    for (int i = 0; i < list.Count; i += 3)
                    {
                        float centre = (position[list[i]].z + position[list[i + 1]].z + position[list[i + 2]].z) / 3f;
                        int key = Mathf.Max(0, Mathf.FloorToInt((centre - MinePath.StartZ) / pieceLength));
                        if (!pieces.TryGetValue(key, out List<int>[] piece))
                        {
                            pieces[key] = piece = new List<int>[triangles.Length];
                            for (int k = 0; k < piece.Length; k++) piece[k] = new List<int>();
                        }
                        for (int k = 0; k < 3; k++) piece[s].Add(list[i + k]);
                    }
                }
                return pieces.Values;
            }

            /// <summary>Builds one piece in world space. Submeshes without triangles are left out, with their material.</summary>
            public Mesh Bent(MinePath path, List<int>[] piece, Material[] materials, string name, out Material[] used)
            {
                Dictionary<int, int> index = new Dictionary<int, int>();
                List<Vector3> p = new List<Vector3>(), n = new List<Vector3>();
                List<Vector4> t = new List<Vector4>();
                List<Vector2> u = new List<Vector2>();
                List<Color> c = new List<Color>();
                List<List<int>> lists = new List<List<int>>();
                List<Material> kept = new List<Material>();

                for (int s = 0; s < piece.Length; s++)
                {
                    if (piece[s].Count == 0) continue;
                    List<int> list = new List<int>(piece[s].Count);
                    foreach (int old in piece[s])
                    {
                        if (!index.TryGetValue(old, out int fresh))
                        {
                            index[old] = fresh = p.Count;
                            Vector3 mine = position[old];
                            Quaternion turn = path.RotationAt(mine.z);
                            // The bend stretches the outside and compresses the inside by this factor.
                            float stretch = 1f - path.CurvatureAt(mine.z) * mine.x;
                            p.Add(path.ToWorld(mine));
                            if (normal.Count > 0)
                                n.Add(turn * new Vector3(normal[old].x, normal[old].y, normal[old].z / stretch).normalized);
                            if (tangent.Count > 0)
                            {
                                Vector3 along = turn * new Vector3(tangent[old].x, tangent[old].y, tangent[old].z * stretch).normalized;
                                t.Add(new Vector4(along.x, along.y, along.z, tangent[old].w));
                            }
                            if (uv.Count > 0) u.Add(uv[old]);
                            if (color.Count > 0) c.Add(color[old]);
                        }
                        list.Add(fresh);
                    }
                    lists.Add(list);
                    kept.Add(materials[Mathf.Min(s, materials.Length - 1)]);
                }

                Mesh mesh = new Mesh { name = name + "_Bent" };
                if (p.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(p);
                if (n.Count > 0) mesh.SetNormals(n);
                if (t.Count > 0) mesh.SetTangents(t);
                if (u.Count > 0) mesh.SetUVs(0, u);
                if (c.Count > 0) mesh.SetColors(c);
                mesh.subMeshCount = lists.Count;
                for (int i = 0; i < lists.Count; i++) mesh.SetTriangles(lists[i], i, false);
                mesh.RecalculateBounds();
                used = kept.ToArray();
                return mesh;
            }
        }
    }
}
