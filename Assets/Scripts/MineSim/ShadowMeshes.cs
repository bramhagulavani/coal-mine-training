using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// One invisible mesh for each section that only throws shadows. The shader of the worn steel and timber cannot
    /// throw any, and one mesh for all materials needs one draw call in the shadow map instead of one for each.
    /// The rock is left out: it is behind everything else, and its own relief is already in its colours.
    /// </summary>
    internal sealed class ShadowMeshes
    {
        private const float SmallestPart = 0.2f;    // bolts and wedges: their shadows would be a few points wide

        private readonly List<Object> assets;
        private readonly Material material;
        private readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>(), allPoints = new List<Vector3>(), allNormals = new List<Vector3>();
        private readonly List<int> triangles = new List<int>(), allTriangles = new List<int>();

        /// <param name="assets">Receives the meshes and the material. The owner destroys them.</param>
        public ShadowMeshes(List<Object> assets)
        {
            this.assets = assets;
            material = CmvrCaveKit.Pbr(assets, "MineShadow", null, Color.white, 1f, 0f, 0f, false);
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", (float)CullMode.Off);    // sheets are open on one side
        }

        /// <summary>Joins the shapes of all sources of a section. Call it before the sources lose their meshes.</summary>
        /// <param name="made">Gets every new renderer with the corners of its mesh in the space of the parent.</param>
        public void Build(Transform parent, List<MeshRenderer> sources, Func<MeshRenderer, int> cellOf, Action<MeshRenderer, List<Vector3>> made)
        {
            SortedDictionary<int, List<MeshRenderer>> cells = new SortedDictionary<int, List<MeshRenderer>>();
            foreach (MeshRenderer source in sources)
            {
                if (!source.enabled || !source.gameObject.activeInHierarchy) continue;
                Mesh mesh = source.GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                if (Vector3.Scale(mesh.bounds.size, source.transform.lossyScale).magnitude < SmallestPart) continue;
                int cell = cellOf(source);
                if (!cells.TryGetValue(cell, out List<MeshRenderer> group)) cells[cell] = group = new List<MeshRenderer>();
                group.Add(source);
            }
            foreach (List<MeshRenderer> group in cells.Values) Join(parent, group, made);
        }

        private void Join(Transform parent, List<MeshRenderer> group, Action<MeshRenderer, List<Vector3>> made)
        {
            allPoints.Clear();
            allNormals.Clear();
            allTriangles.Clear();
            Matrix4x4 toParent = parent.worldToLocalMatrix;
            foreach (MeshRenderer source in group) Append(source.GetComponent<MeshFilter>().sharedMesh, source.sharedMaterials, toParent * source.transform.localToWorldMatrix);
            if (allTriangles.Count == 0) return;

            Mesh mesh = new Mesh { name = "Shadow" };
            if (allPoints.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(allPoints);
            mesh.SetNormals(allNormals);
            mesh.SetTriangles(allTriangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            assets.Add(mesh);

            GameObject item = CmvrCaveKit.Spawn("Shadow", parent, mesh, material, Vector3.zero, Quaternion.identity);
            MeshRenderer renderer = item.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            made?.Invoke(renderer, allPoints);
        }

        private void Append(Mesh mesh, Material[] materials, Matrix4x4 place)
        {
            bool solid = false;
            for (int part = 0; part < mesh.subMeshCount; part++) solid |= IsSolid(materials, part);
            if (!solid) return;

            mesh.GetVertices(points);
            mesh.GetNormals(normals);
            int first = allPoints.Count;
            Matrix4x4 turn = place.inverse.transpose;
            for (int i = 0; i < points.Count; i++)
            {
                allPoints.Add(place.MultiplyPoint3x4(points[i]));
                allNormals.Add(normals.Count > 0 ? turn.MultiplyVector(normals[i]).normalized : Vector3.up);
            }
            for (int part = 0; part < mesh.subMeshCount; part++)
            {
                if (!IsSolid(materials, part)) continue;
                mesh.GetTriangles(triangles, part);
                foreach (int corner in triangles) allTriangles.Add(first + corner);
            }
        }

        // Glass and wire mesh would throw the shadow of a closed sheet.
        private static bool IsSolid(Material[] materials, int part)
        {
            Material material = part < materials.Length ? materials[part] : null;
            return material != null && material.renderQueue < (int)RenderQueue.AlphaTest;
        }
    }
}
