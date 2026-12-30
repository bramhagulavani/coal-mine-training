using System.IO;
using UnityEditor;
using UnityEngine;

namespace CoalMineVR.MineSim.Editor
{
    /// <summary>
    /// Creates the material that keeps the clear coat in a phone build. The painted parts of the curved mine get their
    /// material from code, and Unity includes Complex Lit only with the features of a material asset that uses it.
    /// Without this asset the paint uses URP Lit and has no clear coat. Safe to run again: it only repairs the settings.
    /// </summary>
    public static class MineFinishMenu
    {
        private const string Tag = "[MineFinish] ";
        internal const string AssetPath = "Assets/Resources/" + MineFinish.CoatMaterial + ".mat";

        [MenuItem("CoalMineVR/VR/Create Mine Finish Materials")]
        public static void Run()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(AssetPath);
            bool exists = material != null;
            if (!exists)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Complex Lit");
                if (shader == null)
                {
                    Debug.LogError(Tag + "Universal Render Pipeline/Complex Lit was not found. Nothing was created.");
                    return;
                }
                string folder = Path.GetDirectoryName(AssetPath).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, AssetPath);
            }

            // Exactly the shader features that MineFinish uses.
            foreach (string feature in new[] { "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_EMISSION", "_CLEARCOATMAP" }) material.EnableKeyword(feature);
            material.DisableKeyword("_CLEARCOAT");
            material.SetFloat("_ClearCoat", 1f);
            material.SetFloat("_ClearCoatMask", 1f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;   // or the inspector switches the glow off
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            Debug.Log(Tag + (exists ? "Checked: " : "Created: ") + AssetPath);
        }
    }
}
