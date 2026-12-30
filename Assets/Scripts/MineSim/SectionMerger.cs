using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// Joins small meshes that share a material and lie in the same section into one mesh, so that they need one
    /// draw call together. Nothing changes its place or its look. Works once, while the mine is built.
    /// Static batching does not do this: it saves state changes, but still draws every object on its own.
    /// With a MineFinish, materials that have a place in a shared texture are joined too, and every part is laid on
    /// its place. Those parts get a new mesh even when they are alone in their section.
    /// </summary>
    internal sealed class SectionMerger
    {
        private readonly struct Key : IEquatable<Key>
        {
            private readonly int cell, layer;
            public readonly Material Material;
            private readonly ShadowCastingMode shadows;
            private readonly bool shaded;

            /// <param name="material">What the joined mesh will have.</param>
            public Key(int cell, Material material, Renderer renderer)
            {
                this.cell = cell;
                Material = material;
                layer = renderer.gameObject.layer;
                shadows = renderer.shadowCastingMode;
                shaded = renderer.receiveShadows;
            }

            public bool Equals(Key other)
            {
                return cell == other.cell && ReferenceEquals(Material, other.Material) && layer == other.layer &&
                       shadows == other.shadows && shaded == other.shaded;
            }

            public override bool Equals(object other) { return other is Key key && Equals(key); }

            public override int GetHashCode()
            {
                return ((cell * 397) ^ Material.GetHashCode()) * 397 ^ layer;
            }
        }

        private readonly struct Part
        {
            public readonly MeshRenderer Renderer;
            public readonly Mesh Mesh;
            public readonly int Submesh;

            public Part(MeshRenderer renderer, Mesh mesh, int submesh)
            {
                Renderer = renderer;
                Mesh = mesh;
                Submesh = submesh;
            }
        }

        private readonly List<Object> assets;
        private readonly MineFinish finish;
        private readonly FinishMapper mapper;
        private readonly ShadowMeshes shadows;
        private readonly Dictionary<Material, Material> shared = new Dictionary<Material, Material>();
        private readonly HashSet<Renderer> gone = new HashSet<Renderer>();

        // One source mesh. The mesh that is being put together is in the mapper.
        private readonly List<Vector3> sourcePoints = new List<Vector3>(), sourceNormals = new List<Vector3>();
        private readonly List<Vector4> sourceTangents = new List<Vector4>();
        private readonly List<Vector2> sourceUvs = new List<Vector2>();
        private readonly List<int> sourceTriangles = new List<int>();

        /// <param name="assets">Receives the new meshes. The owner destroys them.</param>
        /// <param name="finish">The shared textures, or null to keep every material as it is.</param>
        /// <param name="shadows">Also makes a mesh for each section that throws its shadow. Null for no shadows.</param>
        public SectionMerger(List<Object> assets, MineFinish finish = null, ShadowMeshes shadows = null)
        {
            this.shadows = shadows;
            this.assets = assets;
            this.finish = finish;
            mapper = new FinishMapper();
        }

        /// <summary>True for a renderer whose mesh is now part of another one. Unity removes it at the end of the frame.</summary>
        public bool IsGone(Renderer renderer)
        {
            return gone.Contains(renderer);
        }

        /// <param name="parent">Parent of the new objects. They move with it.</param>
        /// <param name="cellOf">Section of a source. Only sources of the same section are joined.</param>
        /// <param name="shareEqual">Also join materials that are different objects with the same settings. Only for materials that never change.</param>
        /// <param name="made">Gets every new renderer with the corners of its mesh in the space of the parent.</param>
        /// <param name="shadowCellOf">Section of a source for its shadow, when it differs from cellOf.</param>
        public void Merge(Transform parent, List<MeshRenderer> sources, Func<MeshRenderer, int> cellOf, bool shareEqual, Action<MeshRenderer, List<Vector3>> made = null,
                          Func<MeshRenderer, int> shadowCellOf = null)
        {
            if (shadows != null) shadows.Build(parent, sources, shadowCellOf ?? cellOf, made);
            Dictionary<Key, List<Part>> groups = new Dictionary<Key, List<Part>>();
            List<List<Part>> order = new List<List<Part>>();
            List<(MeshRenderer renderer, List<Part>[] groups)> found = new List<(MeshRenderer, List<Part>[])>();
            foreach (MeshRenderer renderer in sources)
            {
                Mesh mesh = MeshOf(renderer);
                if (mesh == null) continue;
                int cell = cellOf(renderer);
                Material[] materials = renderer.sharedMaterials;
                List<Part>[] own = new List<Part>[materials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    Key key = new Key(cell, Target(materials[i], shareEqual), renderer);
                    if (!groups.TryGetValue(key, out own[i]))
                    {
                        groups[key] = own[i] = new List<Part>();
                        order.Add(own[i]);
                    }
                    own[i].Add(new Part(renderer, mesh, i));
                }
                found.Add((renderer, own));
            }

            // A renderer that shares nothing stays as it is, unless its material has a place in a shared texture.
            HashSet<Renderer> joined = new HashSet<Renderer>();
            foreach ((MeshRenderer renderer, List<Part>[] own) in found)
                for (int i = 0; i < own.Length; i++)
                    if (own[i].Count > 1 || SlotOf(renderer, i) != null) joined.Add(renderer);

            Matrix4x4 toParent = parent.worldToLocalMatrix;
            foreach (List<Part> group in order)
                if (joined.Contains(group[0].Renderer)) Build(parent, toParent, group, shareEqual, made);
            foreach (Renderer renderer in joined) Remove(renderer);
        }

        /// <summary>Null when a renderer cannot be joined, for example because its mesh is only on the graphics card.</summary>
        private static Mesh MeshOf(MeshRenderer renderer)
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter == null ? null : filter.sharedMesh;
            if (mesh == null || !mesh.isReadable || !renderer.enabled || !renderer.gameObject.activeInHierarchy) return null;
            Material[] materials = renderer.sharedMaterials;
            if (mesh.subMeshCount != materials.Length) return null;
            for (int i = 0; i < materials.Length; i++)
                // Transparent objects are sorted one by one, so they stay separate.
                if (materials[i] == null || materials[i].renderQueue >= (int)RenderQueue.Transparent || mesh.GetTopology(i) != MeshTopology.Triangles) return null;
            return mesh;
        }

        /// <summary>The first material with the same shader and the same settings.</summary>
        private Material Shared(Material material)
        {
            if (shared.TryGetValue(material, out Material same)) return same;
            same = material;
            int settings = material.ComputeCRC();
            foreach (Material other in shared.Values)
                if (other.shader == material.shader && other.ComputeCRC() == settings) { same = other; break; }
            shared[material] = same;
            return same;
        }

        private FinishSlot SlotOf(Renderer renderer, int submesh)
        {
            return finish == null ? null : finish.Of(renderer.sharedMaterials[submesh]);
        }

        /// <summary>The material that the joined mesh gets for this one.</summary>
        private Material Target(Material material, bool shareEqual)
        {
            FinishSlot slot = finish == null ? null : finish.Of(material);
            if (slot != null) return slot.Material;
            return shareEqual ? Shared(material) : material;
        }

        private void Build(Transform parent, Matrix4x4 toParent, List<Part> group, bool shareEqual, Action<MeshRenderer, List<Vector3>> made)
        {
            mapper.Clear();
            foreach (Part part in group) Append(part, toParent * part.Renderer.transform.localToWorldMatrix);

            Renderer first = group[0].Renderer;
            Material material = Target(first.sharedMaterials[group[0].Submesh], shareEqual);
            List<Vector3> points = mapper.Points;

            Mesh mesh = new Mesh { name = "Merged " + material.name };
            if (points.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(points);
            mesh.SetNormals(mapper.Normals);
            mesh.SetTangents(mapper.Tangents);
            mesh.SetUVs(0, mapper.Uvs);
            if (mapper.Colours.Count == points.Count) mesh.SetColors(mapper.Colours);
            mesh.SetTriangles(mapper.Triangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);      // the copy in main memory is not needed any more
            assets.Add(mesh);

            GameObject item = new GameObject(mesh.name) { layer = first.gameObject.layer };
            item.transform.SetParent(parent, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = first.shadowCastingMode;
            renderer.receiveShadows = first.receiveShadows;
            renderer.lightProbeUsage = LightProbeUsage.Off;     // the mine has no light probes
            made?.Invoke(renderer, points);
        }

        private void Append(Part part, Matrix4x4 place)
        {
            FinishSlot slot = SlotOf(part.Renderer, part.Submesh);
            if (slot != null)
            {
                mapper.Append(part.Mesh, part.Submesh, place, slot);
                return;
            }

            Mesh mesh = part.Mesh;
            List<Vector3> points = mapper.Points;
            mesh.GetVertices(sourcePoints);
            mesh.GetNormals(sourceNormals);
            mesh.GetTangents(sourceTangents);
            mesh.GetUVs(0, sourceUvs);
            mesh.GetTriangles(sourceTriangles, part.Submesh);

            // Only the corners that this submesh uses. Corners keep their order.
            bool all = mesh.subMeshCount == 1;
            int[] moved = new int[sourcePoints.Count];
            if (!all)
                foreach (int corner in sourceTriangles) moved[corner] = 1;

            // Normals of stretched objects need the inverse transpose, as in the shader.
            Matrix4x4 turn = place.inverse.transpose;
            bool mirrored = place.determinant < 0f;
            for (int i = 0; i < moved.Length; i++)
            {
                if (!all && moved[i] == 0) continue;
                moved[i] = points.Count;
                points.Add(place.MultiplyPoint3x4(sourcePoints[i]));
                mapper.Normals.Add(sourceNormals.Count > 0 ? turn.MultiplyVector(sourceNormals[i]).normalized : Vector3.up);
                mapper.Uvs.Add(sourceUvs.Count > 0 ? sourceUvs[i] : Vector2.zero);
                Vector4 tangent = sourceTangents.Count > 0 ? sourceTangents[i] : new Vector4(1f, 0f, 0f, 1f);
                Vector3 along = place.MultiplyVector(new Vector3(tangent.x, tangent.y, tangent.z)).normalized;
                mapper.Tangents.Add(new Vector4(along.x, along.y, along.z, mirrored ? -tangent.w : tangent.w));
            }

            for (int i = 0; i < sourceTriangles.Count; i += 3)
            {
                mapper.Triangles.Add(moved[sourceTriangles[i]]);
                mapper.Triangles.Add(moved[sourceTriangles[i + (mirrored ? 2 : 1)]]);
                mapper.Triangles.Add(moved[sourceTriangles[i + (mirrored ? 1 : 2)]]);
            }
        }

        /// <summary>Takes the mesh off a source. Its object stays, because it can carry a collider or children.</summary>
        private void Remove(Renderer renderer)
        {
            gone.Add(renderer);
            Discard(renderer.GetComponent<MeshFilter>());
            Discard(renderer);
        }

        private static void Discard(Object item)
        {
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
