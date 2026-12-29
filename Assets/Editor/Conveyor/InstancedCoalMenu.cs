using System.IO;
using UnityEditor;
using UnityEngine;

namespace CoalMineVR.Conveyor.Editor
{
    /// <summary>
    /// Creates the material that keeps the GPU instancing shaders in a phone build. The coal of the long belt gets
    /// its material from code, and Unity includes instancing shaders only for a material asset that uses them.
    /// Safe to run again: it replaces nothing and only repairs the setting.
    /// </summary>
    public static class InstancedCoalMenu
    {
        private const string Tag = "[InstancedCoal] ";
        internal const string AssetPath = "Assets/Resources/" + CoalBatches.BuildMaterial + ".mat";

        [MenuItem("CoalMineVR/VR/Create Instanced Coal Material")]
        public static void Run()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(AssetPath);
            bool exists = material != null;
            if (!exists)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    Debug.LogError(Tag + "Universal Render Pipeline/Lit was not found. Nothing was created.");
                    return;
                }
                string folder = Path.GetDirectoryName(AssetPath).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, AssetPath);
            }

            // The same shader features as the coal material of the mine.
            material.enableInstancing = true;
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            Debug.Log(Tag + (exists ? "Checked: " : "Created: ") + AssetPath);
        }
    }
}
