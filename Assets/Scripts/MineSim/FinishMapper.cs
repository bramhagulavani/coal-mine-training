using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Lays the parts of a merged mesh on their place in a shared texture. Sizes are taken from the finished part in
    /// metres, so a stretched box shows the same grain of rust as a small one. The long side of a part follows the strip.
    /// </summary>
    internal sealed class FinishMapper
    {
        // A side may be this much wider than its place before the texture is repeated, mirrored, next to itself.
        private const float Stretch = 1.5f;
        private static readonly Color Dust = new Color(0.62f, 0.57f, 0.5f).linear;
        private static readonly float RailLength, RailHeadFrom, RailHeadTo;     // metres around the profile

        /// <summary>The pieces of a mesh that hang together on its texture, for example one side of a beam.</summary>
        private sealed class Shape
        {
            public bool Cube;
            public int[] Island;            // of each corner
            public Vector2[] Low, High;     // of each island, on the original texture
        }

        private readonly Dictionary<(Mesh, int), Shape> shapes = new Dictionary<(Mesh, int), Shape>();

        // The part that is being added.
        private readonly List<Vector3> sourcePoints = new List<Vector3>(), sourceNormals = new List<Vector3>();
        private readonly List<Vector4> sourceTangents = new List<Vector4>();
        private readonly List<Vector2> sourceUvs = new List<Vector2>();
        private readonly List<int> sourceTriangles = new List<int>();

        static FinishMapper()
        {
            Vector2[] profile = CmvrCaveKit.RailProfile();
            for (int i = 0; i < profile.Length; i++)
            {
                Vector2 from = profile[i], to = profile[(i + 1) % profile.Length];
                float length = Vector2.Distance(from, to);
                if (from.y > 0.099f && to.y > 0.099f)
                {
                    RailHeadFrom = RailLength;
                    RailHeadTo = RailLength + length;
                }
                RailLength += length;
            }
        }

        /// <summary>The mesh that is being put together.</summary>
        public readonly List<Vector3> Points = new List<Vector3>(), Normals = new List<Vector3>();
        public readonly List<Vector4> Tangents = new List<Vector4>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<Color32> Colours = new List<Color32>();
        public readonly List<int> Triangles = new List<int>();

        public void Clear()
        {
            Points.Clear();
            Normals.Clear();
            Tangents.Clear();
            Uvs.Clear();
            Colours.Clear();
            Triangles.Clear();
        }

        public void Append(Mesh mesh, int submesh, Matrix4x4 place, FinishSlot slot)
        {
            mesh.GetVertices(sourcePoints);
            mesh.GetNormals(sourceNormals);
            mesh.GetTangents(sourceTangents);
            mesh.GetUVs(0, sourceUvs);
            mesh.GetTriangles(sourceTriangles, submesh);
            if (sourceTriangles.Count == 0) return;

            // Each part starts at another place on the texture. Taken from its position, so every start looks the same.
            Vector3 at = place.GetColumn(3);
            int seed = Mathf.RoundToInt(at.x * 97f) * 73 + Mathf.RoundToInt(at.y * 89f) * 179 + Mathf.RoundToInt(at.z * 83f) * 283;

            if (!shapes.TryGetValue((mesh, submesh), out Shape shape)) shapes[(mesh, submesh)] = shape = Study(mesh);
            int first = Points.Count;
            if (shape.Cube) AppendBox(place, slot, seed);
            else AppendMesh(place, slot, seed, shape);
            if (slot.Tinted)
                for (int i = first; i < Points.Count; i++) Colours.Add(Shade(slot.Tint, Points[i], Normals[i]));
        }

        // ------------------------------------------------------------------
        //  Boxes
        // ------------------------------------------------------------------
        private void AppendBox(Matrix4x4 place, FinishSlot slot, int seed)
        {
            Vector3 centre = place.GetColumn(3);
            for (int axis = 0; axis < 3; axis++)
            {
                Vector3 outward = place.GetColumn(axis), u = place.GetColumn((axis + 1) % 3), v = place.GetColumn((axis + 2) % 3);
                Vector3 normal = Vector3.Cross(u, v).normalized;
                if (Vector3.Dot(normal, outward) < 0f) normal = -normal;
                float width = u.magnitude, height = v.magnitude;
                // Along a strip, but across a painted cell, which is wider than high.
                if (width > height == slot.Strip)
                {
                    (u, v) = (v, u);
                    (width, height) = (height, width);
                }
                if (v.y < 0f) v = -v;
                for (int side = -1; side <= 1; side += 2, seed += 7)
                    AppendSide(centre + outward * (0.5f * side), normal * side, u, v, width, height, slot, seed);
            }
        }

        private void AppendSide(Vector3 centre, Vector3 normal, Vector3 u, Vector3 v, float width, float height, FinishSlot slot, int seed)
        {
            int columns = slot.Free ? 1 : Mathf.CeilToInt(width / (slot.Size.x * Stretch)), rows = slot.Strip ? 1 : Mathf.CeilToInt(height / (slot.Size.y * Stretch));
            columns = Mathf.Max(columns, 1);
            rows = Mathf.Max(rows, 1);
            Vector2 across = Window(width / columns, slot.Size.x, slot.Strip && slot.Free, seed), along = Window(height / rows, slot.Size.y, slot.Strip, seed + 1);
            Vector3 corner = centre - (u + v) * 0.5f, stepU = u / columns, stepV = v / rows;
            // The texture is mirrored in every second column and row, so that it has no seams.
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    bool flipU = (column & 1) == 1, flipV = (row & 1) == 1;
                    Vector3 tangent = (flipU ? -u : u).normalized, bitangent = flipV ? -v : v;
                    Vector4 sign = new Vector4(tangent.x, tangent.y, tangent.z, Vector3.Dot(Vector3.Cross(normal, tangent), bitangent) < 0f ? -1f : 1f);
                    int first = Points.Count;
                    for (int i = 0; i < 4; i++)
                    {
                        int right = i & 1, up = i >> 1;
                        Points.Add(corner + stepU * (column + right) + stepV * (row + up));
                        Normals.Add(normal);
                        Tangents.Add(sign);
                        Uvs.Add(new Vector2(slot.Area.x + slot.Area.width * ((right == 1) != flipU ? across.y : across.x),
                                            slot.Area.y + slot.Area.height * ((up == 1) != flipV ? along.y : along.x)));
                    }
                    bool front = Vector3.Dot(Vector3.Cross(stepV, stepU), normal) > 0f;
                    AddTriangle(first, first + 2, first + 1, front);
                    AddTriangle(first + 1, first + 2, first + 3, front);
                }
        }

        private void AddTriangle(int a, int b, int c, bool front)
        {
            Triangles.Add(a);
            Triangles.Add(front ? b : c);
            Triangles.Add(front ? c : b);
        }

        /// <summary>From where to where a side lies on its place, from 0 to 1. A repeating place has no end.</summary>
        private static Vector2 Window(float length, float size, bool repeats, int seed)
        {
            float random = CmvrCaveKit.Hash01(seed, 5, 257), part = length / size;
            if (repeats) return new Vector2(random, random + part);
            // A large painted side gets the whole cell with its worn edges. Everything else gets a piece at the right size.
            if (part > 0.55f) return new Vector2(0f, 1f);
            float start = random * (1f - part);
            return new Vector2(start, start + part);
        }

        // ------------------------------------------------------------------
        //  Other meshes
        // ------------------------------------------------------------------
        private void AppendMesh(Matrix4x4 place, FinishSlot slot, int seed, Shape shape)
        {
            // Normals of stretched objects need the inverse transpose, as in the shader.
            Matrix4x4 turn = place.inverse.transpose;
            bool mirrored = place.determinant < 0f;
            int first = Points.Count;
            for (int i = 0; i < sourcePoints.Count; i++) Points.Add(place.MultiplyPoint3x4(sourcePoints[i]));

            // Metres for one unit of the original texture, for each island.
            int islands = shape.Low.Length;
            Vector2[] metres = new Vector2[islands];
            float[] areas = new float[islands];
            for (int i = 0; i < sourceTriangles.Count; i += 3)
            {
                int a = sourceTriangles[i], b = sourceTriangles[i + 1], c = sourceTriangles[i + 2];
                Vector3 ab = Points[first + b] - Points[first + a], ac = Points[first + c] - Points[first + a];
                Vector2 uvAb = Uv(b) - Uv(a), uvAc = Uv(c) - Uv(a);
                float turned = uvAb.x * uvAc.y - uvAc.x * uvAb.y;
                if (Mathf.Abs(turned) < 1e-10f) continue;
                float area = Vector3.Cross(ab, ac).magnitude;
                metres[shape.Island[a]] += new Vector2((ab * uvAc.y - ac * uvAb.y).magnitude, (ac * uvAb.x - ab * uvAc.x).magnitude) * (area / Mathf.Abs(turned));
                areas[shape.Island[a]] += area;
            }

            // Where each island goes.
            bool[] turnedIsland = new bool[islands];
            Vector2[] across = new Vector2[islands], along = new Vector2[islands];
            for (int i = 0; i < islands; i++)
            {
                if (areas[i] > 0f) metres[i] /= areas[i];
                Vector2 size = Vector2.Scale(shape.High[i] - shape.Low[i], metres[i]);
                float wide = size.x * 1.3f, high = size.y * 1.3f;
                turnedIsland[i] = !slot.Rail && !slot.Free && (slot.Strip ? size.x > high : size.y > wide);
                if (turnedIsland[i]) size = new Vector2(size.y, size.x);
                across[i] = Window(size.x, slot.Size.x, slot.Free, seed + i * 2);
                along[i] = Window(size.y, slot.Size.y, slot.Strip, seed + i * 2 + 1);
            }

            for (int i = 0; i < sourcePoints.Count; i++)
            {
                int island = shape.Island[i];
                Vector2 uv = Uv(i), size = shape.High[island] - shape.Low[island];
                Vector2 part = new Vector2(size.x > 0f ? (uv.x - shape.Low[island].x) / size.x : 0.5f, size.y > 0f ? (uv.y - shape.Low[island].y) / size.y : 0.5f);
                if (turnedIsland[island]) part = new Vector2(part.y, part.x);
                part = new Vector2(slot.Rail ? AcrossRail(uv.x) : Mathf.LerpUnclamped(across[island].x, across[island].y, part.x),
                                   Mathf.LerpUnclamped(along[island].x, along[island].y, part.y));
                Uvs.Add(new Vector2(slot.Area.x + slot.Area.width * part.x, slot.Area.y + slot.Area.height * part.y));

                Vector3 normal = sourceNormals.Count > 0 ? turn.MultiplyVector(sourceNormals[i]).normalized : Vector3.up;
                Vector4 old = sourceTangents.Count > 0 ? sourceTangents[i] : new Vector4(1f, 0f, 0f, 1f);
                Vector3 tangent = place.MultiplyVector(new Vector3(old.x, old.y, old.z)).normalized;
                float sign = mirrored ? -old.w : old.w;
                if (turnedIsland[island])
                {
                    // What ran up the texture now runs across it.
                    tangent = Vector3.Cross(normal, tangent) * sign;
                    sign = -sign;
                }
                Normals.Add(normal);
                Tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, sign));
            }
            for (int i = 0; i < sourceTriangles.Count; i += 3) AddTriangle(first + sourceTriangles[i], first + sourceTriangles[i + 1], first + sourceTriangles[i + 2], !mirrored);
        }

        private Vector2 Uv(int corner)
        {
            return sourceUvs.Count > 0 ? sourceUvs[corner] : Vector2.zero;
        }

        private static float AcrossRail(float metres)
        {
            if (metres < RailHeadFrom) return Mathf.Lerp(0f, MineFinish.RailHeadFrom, metres / RailHeadFrom);
            if (metres > RailHeadTo) return Mathf.Lerp(MineFinish.RailHeadTo, 1f, (metres - RailHeadTo) / (RailLength - RailHeadTo));
            return Mathf.Lerp(MineFinish.RailHeadFrom, MineFinish.RailHeadTo, (metres - RailHeadFrom) / (RailHeadTo - RailHeadFrom));
        }

        private Shape Study(Mesh mesh)
        {
            Bounds box = mesh.bounds;
            Shape shape = new Shape { Cube = sourcePoints.Count == 24 && sourceTriangles.Count == 36 && box.center.magnitude < 0.001f && (box.size - Vector3.one).magnitude < 0.001f };
            if (shape.Cube) return shape;

            int[] root = new int[sourcePoints.Count];
            for (int i = 0; i < root.Length; i++) root[i] = i;
            int Find(int i)
            {
                while (root[i] != i) i = root[i] = root[root[i]];
                return i;
            }
            for (int i = 0; i < sourceTriangles.Count; i += 3)
            {
                int a = Find(sourceTriangles[i]);
                root[Find(sourceTriangles[i + 1])] = a;
                root[Find(sourceTriangles[i + 2])] = a;
            }

            Dictionary<int, int> numbers = new Dictionary<int, int>();
            List<Vector2> low = new List<Vector2>(), high = new List<Vector2>();
            shape.Island = new int[root.Length];
            for (int i = 0; i < root.Length; i++)
            {
                int top = Find(i);
                if (!numbers.TryGetValue(top, out int island))
                {
                    numbers[top] = island = low.Count;
                    low.Add(Uv(i));
                    high.Add(Uv(i));
                }
                shape.Island[i] = island;
                low[island] = Vector2.Min(low[island], Uv(i));
                high[island] = Vector2.Max(high[island], Uv(i));
            }
            shape.Low = low.ToArray();
            shape.High = high.ToArray();
            return shape;
        }

        // ------------------------------------------------------------------
        //  Colour, dirt and dust
        // ------------------------------------------------------------------
        // The second, larger pattern over the texture. Height is measured from the floor of the parent.
        private static Color32 Shade(Color tint, Vector3 point, Vector3 normal)
        {
            float broad = CmvrCaveKit.Noise3(point.x * 0.45f, point.y * 0.45f, point.z * 0.45f, 263), near = CmvrCaveKit.Noise3(point.x * 1.7f, point.y * 1.7f, point.z * 1.7f, 269);
            Color colour = tint * (0.66f + 0.3f * broad + 0.16f * near);
            colour = Color.Lerp(colour, Dust, Mathf.Clamp01((normal.y - 0.5f) * 2.5f) * (0.12f + 0.4f * near));
            colour *= Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(point.y / 0.6f));
            colour.a = 1f;
            return colour;
        }
    }
}
