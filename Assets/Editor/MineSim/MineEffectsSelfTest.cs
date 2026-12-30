using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoalMineVR.MineSim.Editor
{
    /// <summary>The part of the curved tunnel self-test for shadows and running water.</summary>
    public static partial class CurvedTunnelSelfTest
    {
        private static List<(string, bool, string)> Effects()
        {
            List<(string, bool, string)> results = new List<(string, bool, string)>();
            List<Object> assets = new List<Object>();
            GameObject root = new GameObject("MineEffectsSelfTest") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                results.Add(ShadowsOfSections(root.transform, assets));
                results.Add(WaterRuns(root.transform, assets));
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (Object asset in assets) Object.DestroyImmediate(asset);
            }
            results.Add(PipelineComesBack());
            results.Add(ShadowSettings());
            return results;
        }

        /// <summary>One shadow mesh for each section with every corner of its solid parts, and none of a wire mesh.</summary>
        private static (string, bool, string) ShadowsOfSections(Transform root, List<Object> assets)
        {
            CmvrCaveKit.Library library = CmvrCaveKit.BuildLibrary(assets);
            Material[] materials = { library.steelM, library.timberM, library.galvMesh, library.concreteM };
            List<MeshRenderer> sources = new List<MeshRenderer>();
            int[] expected = new int[3];
            for (int i = 0; i < 24; i++)
            {
                GameObject part = GameObject.CreatePrimitive(i % 2 == 0 ? PrimitiveType.Cube : PrimitiveType.Cylinder);
                part.transform.SetParent(root, false);
                part.transform.localPosition = new Vector3(i * 0.2f, 1f, i / 8 * 6f);
                part.transform.localScale = new Vector3(0.1f, i % 3 == 0 ? -0.3f : 0.3f, 0.2f);
                MeshRenderer renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = materials[i % materials.Length];
                sources.Add(renderer);
                if (renderer.sharedMaterial != library.galvMesh) expected[i / 8] += part.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            }

            List<int> found = new List<int>();
            int pictures = 0;
            SectionMerger merger = new SectionMerger(assets, null, new ShadowMeshes(assets));
            merger.Merge(root, sources, mr => Mathf.RoundToInt(mr.transform.localPosition.z / 6f), true, (made, corners) =>
            {
                if (made.shadowCastingMode == ShadowCastingMode.ShadowsOnly) found.Add(corners.Count);
                else pictures++;
            });
            bool ok = found.Count == 3 && found[0] == expected[0] && found[1] == expected[1] && found[2] == expected[2] && pictures == 12;
            return ("Each section throws its shadow with one mesh, without wire mesh", ok, found.Count + " shadow meshes for 3 sections, " + pictures + " visible meshes for 12 materials");
        }

        private static (string, bool, string) WaterRuns(Transform root, List<Object> assets)
        {
            Material material = CmvrCaveKit.Pbr(assets, "WaterTest", null, Color.white, 1f, 1f, 0f, true);
            FlowingWater water = new FlowingWater(material);
            water.AddDrain(-2.2f, -1.9f, -0.03f, 32f, 72f);
            water.Spawn(root, assets);
            Transform item = root.Find(FlowingWater.ObjectName);
            Bounds box = item.GetComponent<MeshFilter>().sharedMesh.bounds;
            float before = material.GetTextureOffset("_BaseMap").y, highest = 0f;
            for (int i = 0; i < 2000; i++)
            {
                water.Update(0.05f, 40f);
                highest = Mathf.Max(highest, material.GetTextureOffset("_BaseMap").y);
            }
            bool ok = Mathf.Abs(box.min.z - 32f) < 0.01f && Mathf.Abs(box.max.z - 72f) < 0.01f && highest > 0.9f && highest <= 1f && before == 0f;
            return ("Water covers the drain and keeps running", ok, "z " + box.min.z.ToString("0.0") + " to " + box.max.z.ToString("0.0") + ", texture moves between 0 and " + highest.ToString("0.00"));
        }

        /// <summary>Three visits must leave the project with the URP asset that it had.</summary>
        private static (string, bool, string) PipelineComesBack()
        {
            const string name = "URP asset is given back after three visits";
            if (EditorApplication.isPlaying) return (name, true, "skipped in Play mode, because Scenario 1 may be using it");
            RenderPipelineAsset before = QualitySettings.renderPipeline;
            bool ok = true, switched = false;
            try
            {
                for (int visit = 0; visit < 3; visit++)
                {
                    switched = ShadowPipeline.TryStart();
                    ShadowPipeline.TryStart();      // a second call must not take our asset for the original
                    ok &= switched == ShadowPipeline.Active && (!switched || QualitySettings.renderPipeline != before);
                    ShadowPipeline.Stop();
                    ShadowPipeline.Stop();
                    ok &= !ShadowPipeline.Active && QualitySettings.renderPipeline == before;
                }
            }
            finally
            {
                ShadowPipeline.Stop();
            }
            return (name, ok, switched ? "switched and restored" : "asset not created, nothing was switched");
        }

        /// <summary>Missing is allowed: the scenario then runs without shadows. Half of it is not.</summary>
        private static (string, bool, string) ShadowSettings()
        {
            const string name = "Shadow asset and quality level belong together";
            RenderPipelineAsset asset = Resources.Load<RenderPipelineAsset>(ShadowPipeline.AssetName), level = MineShadowMenu.LevelAsset();
            const string fix = "run CoalMineVR > VR > Create Mine Shadow Settings";
            if (asset == null && level == null) return (name, true, "not created yet, no shadows; " + fix);
            if (asset == null || level != asset) return (name, false, "only one of them is there; " + fix);
            SerializedObject settings = new SerializedObject(asset);
            bool ok = settings.FindProperty("m_AdditionalLightShadowsSupported").boolValue && !settings.FindProperty("m_MainLightShadowsSupported").boolValue &&
                      settings.FindProperty("m_AdditionalLightsShadowmapResolution").intValue <= MineShadowMenu.MapSize &&
                      settings.FindProperty("m_ShadowDistance").floatValue <= MineShadowMenu.Distance;
            return (name, ok, ok ? "one lamp, map of " + MineShadowMenu.MapSize + ", " + MineShadowMenu.Distance + " m" : fix);
        }
    }
}
