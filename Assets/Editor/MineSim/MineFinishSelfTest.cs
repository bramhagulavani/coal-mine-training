using System.Collections.Generic;
using UnityEngine;

namespace CoalMineVR.MineSim.Editor
{
    /// <summary>
    /// The part of the curved tunnel self-test for the shared textures. A part must keep its shape when it is laid on
    /// a shared texture, and it must never reach into the place of another material.
    /// </summary>
    public static partial class CurvedTunnelSelfTest
    {
        private static List<(string, bool, string)> Finish()
        {
            List<(string, bool, string)> results = new List<(string, bool, string)>();
            List<Object> assets = new List<Object>();
            GameObject root = new GameObject("MineFinishSelfTest") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                CmvrCaveKit.Library library = CmvrCaveKit.BuildLibrary(assets);
                MineFinish finish = new MineFinish(library, assets, false);
                Material sign = new Material(library.concreteM);
                assets.Add(sign);
                finish.Paint(sign, Color.green, true, true, 0.2f);
                results.Add(OnItsPlace(root.transform, library, finish, sign));
                results.Add(Together(root.transform, library, finish, sign, assets));

                finish.CreateTextures();
                results.Add(("Clear coat material is there for the phone build", finish.HasCoat && finish.Painted.IsKeywordEnabled("_CLEARCOATMAP") && finish.Painted.IsKeywordEnabled("_EMISSION"),
                             finish.HasCoat ? "material " + MineFinish.CoatMaterial : "run CoalMineVR/VR/Create Mine Finish Materials"));

                MineFinish low = new MineFinish(library, assets, true);
                low.CreateTextures();
                int high = finish.Worn.GetTexture("_BaseMap").width, small = low.Worn.GetTexture("_BaseMap").width;
                results.Add(("Low quality has smaller textures and no clear coat", !low.HasCoat && !low.Painted.IsKeywordEnabled("_CLEARCOATMAP") && high == 1024 && small == 512,
                             "textures of " + small + " instead of " + high + " pixels"));
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (Object asset in assets) Object.DestroyImmediate(asset);
            }
            return results;
        }

        /// <summary>Boxes and cylinders of many sizes on every kind of place.</summary>
        private static (string, bool, string) OnItsPlace(Transform root, CmvrCaveKit.Library library, MineFinish finish, Material sign)
        {
            FinishMapper mapper = new FinishMapper();
            int corners = 0, outside = 0, inwards = 0, uncoloured = 0;
            float moved = 0f;
            Material[] materials = { library.steelM, library.boltM, library.timberM, library.sleeperM, library.darkM, library.cableM, library.redPaintM, sign };
            Vector3[] sizes = { new Vector3(0.1f, 0.1f, 0.1f), new Vector3(0.02f, 3f, 0.15f), new Vector3(2.4f, 0.3f, 1.7f), new Vector3(-0.4f, 0.2f, 5f) };
            foreach (PrimitiveType type in new[] { PrimitiveType.Cube, PrimitiveType.Cylinder })
                foreach (Material material in materials)
                    foreach (Vector3 size in sizes)
                    {
                        FinishSlot slot = finish.Of(material);
                        GameObject part = GameObject.CreatePrimitive(type);
                        part.transform.SetParent(root, false);
                        part.transform.localPosition = new Vector3(corners * 0.01f, 1f, 2f);
                        part.transform.localRotation = Quaternion.Euler(20f, corners, 40f);
                        part.transform.localScale = size;
                        mapper.Clear();
                        mapper.Append(part.GetComponent<MeshFilter>().sharedMesh, 0, part.transform.localToWorldMatrix, slot);
                        for (int i = 0; i < mapper.Points.Count; i++)
                        {
                            Vector3 at = part.transform.InverseTransformPoint(mapper.Points[i]);
                            float side = type == PrimitiveType.Cube
                                ? Mathf.Max(Mathf.Abs(at.x), Mathf.Max(Mathf.Abs(at.y), Mathf.Abs(at.z))) - 0.5f
                                : Mathf.Max(Mathf.Sqrt(at.x * at.x + at.z * at.z) - 0.5f, Mathf.Abs(at.y) - 1f);
                            // The middle of the caps of a cylinder lies inside its outline, but still at its end.
                            moved = Mathf.Max(moved, Mathf.Abs(side));
                            Vector2 uv = mapper.Uvs[i];
                            if (uv.x < slot.Area.xMin - 0.0001f || uv.x > slot.Area.xMax + 0.0001f || !slot.Strip && (uv.y < slot.Area.yMin - 0.0001f || uv.y > slot.Area.yMax + 0.0001f)) outside++;
                        }
                        for (int i = 0; i < mapper.Triangles.Count; i += 3)
                        {
                            int a = mapper.Triangles[i], b = mapper.Triangles[i + 1], c = mapper.Triangles[i + 2];
                            if (Vector3.Dot(Vector3.Cross(mapper.Points[b] - mapper.Points[a], mapper.Points[c] - mapper.Points[a]), mapper.Normals[a]) < 0f) inwards++;
                        }
                        if (mapper.Colours.Count != (slot.Tinted ? mapper.Points.Count : 0) || mapper.Tangents.Count != mapper.Points.Count) uncoloured++;
                        corners += mapper.Points.Count;
                    }
            return ("Parts keep their shape and stay on their place of the texture", moved < 0.001f && outside == 0 && inwards == 0 && uncoloured == 0,
                    corners + " corners, " + outside + " outside their place, " + inwards + " triangles turned over, " + uncoloured + " parts without colour");
        }

        /// <summary>Steel, bolt, timber and sleeper are one mesh. Paint is a second one. A material without a place is left alone.</summary>
        private static (string, bool, string) Together(Transform root, CmvrCaveKit.Library library, MineFinish finish, Material sign, List<Object> assets)
        {
            Material[] materials = { library.steelM, library.boltM, library.timberM, library.sleeperM, sign, library.coalM };
            List<MeshRenderer> parts = new List<MeshRenderer>();
            foreach (Material material in materials)
            {
                MeshRenderer part = Cube(root, new Vector3(parts.Count, 1f, 0f), Quaternion.identity, Vector3.one * 0.3f);
                part.sharedMaterial = material;
                parts.Add(part);
            }
            SectionMerger merger = new SectionMerger(assets, finish);
            int worn = 0, painted = 0, other = 0;
            merger.Merge(root, parts, _ => 0, true, (renderer, _) =>
            {
                if (renderer.sharedMaterial == finish.Worn) worn++;
                else if (renderer.sharedMaterial == finish.Painted) painted++;
                else other++;
            });
            bool kept = !merger.IsGone(parts[5]) && parts.FindAll(merger.IsGone).Count == 5;
            return ("Steel, bolts, timber and sleepers are drawn together", worn == 1 && painted == 1 && other == 0 && kept,
                    "4 materials in " + worn + " mesh, 1 painted part in " + painted + " mesh, coal " + (kept ? "left alone" : "changed"));
        }
    }
}
