using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoalMineVR.MineSim.Editor
{
    /// <summary>
    /// Creates what the shadows of the cap lamp need: a copy of the URP asset for phones with shadows of extra lamps,
    /// and a quality level that uses it. The level is never chosen by the game. Unity keeps the shader code for these
    /// shadows in a phone build only when a quality level uses an asset that has them. Without both, Scenario 1 runs
    /// as before and has no shadows. Safe to run again: it only repairs the settings.
    /// </summary>
    public static class MineShadowMenu
    {
        private const string Tag = "[MineShadow] ";
        private const string PhoneAsset = "Assets/Settings/Mobile_RPAsset.asset";
        private const string PhoneLevel = "Mobile";
        private const string QualityFile = "ProjectSettings/QualitySettings.asset";
        internal const string LevelName = "Mine High (Scenario 1 only)";
        internal const string AssetPath = "Assets/Resources/" + ShadowPipeline.AssetName + ".asset";
        internal const float Distance = 12f;
        internal const int MapSize = 1024;

        [MenuItem("CoalMineVR/VR/Create Mine Shadow Settings")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError(Tag + "Stop Play mode first. Nothing was changed.");
                return;
            }
            RenderPipelineAsset asset = CreateAsset();
            if (asset == null || !AddLevel(asset)) return;
            AssetDatabase.SaveAssets();
            Debug.Log(Tag + "Ready: " + AssetPath + " and the quality level \"" + LevelName + "\". Scenario 1 throws cap lamp shadows at high quality.");
        }

        private static RenderPipelineAsset CreateAsset()
        {
            RenderPipelineAsset asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(AssetPath);
            if (asset == null)
            {
                string folder = Path.GetDirectoryName(AssetPath).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                if (AssetDatabase.CopyAsset(PhoneAsset, AssetPath)) asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(AssetPath);
                if (asset == null)
                {
                    Debug.LogError(Tag + PhoneAsset + " could not be copied. Nothing was changed.");
                    return null;
                }
            }

            SerializedObject settings = new SerializedObject(asset);
            bool complete = true;
            void Set(string property, float value)
            {
                SerializedProperty field = settings.FindProperty(property);
                if (field == null) { complete = false; return; }
                if (field.propertyType == SerializedPropertyType.Boolean) field.boolValue = value > 0f;
                else if (field.propertyType == SerializedPropertyType.Float) field.floatValue = value;
                else field.intValue = (int)value;
            }
            // One lamp with one map. The sun of the scene must not throw shadows of the mine that lies around it.
            Set("m_MainLightShadowsSupported", 0f);
            Set("m_AdditionalLightShadowsSupported", 1f);
            Set("m_AnyShadowsSupported", 1f);
            Set("m_SoftShadowsSupported", 0f);
            Set("m_AdditionalLightsShadowmapResolution", MapSize);
            Set("m_AdditionalLightsShadowResolutionTierLow", MapSize / 4f);
            Set("m_AdditionalLightsShadowResolutionTierMedium", MapSize / 2f);
            Set("m_AdditionalLightsShadowResolutionTierHigh", MapSize);
            Set("m_ShadowDistance", Distance);
            Set("m_ShadowDepthBias", 1f);
            Set("m_ShadowNormalBias", 1f);
            if (!complete)
            {
                Debug.LogError(Tag + "This version of URP names its shadow settings differently. The asset has no shadows.");
                return null;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        // A copy of the phone level at the end of the list, so that the numbers of the other levels stay the same.
        private static bool AddLevel(RenderPipelineAsset asset)
        {
            Object[] file = AssetDatabase.LoadAllAssetsAtPath(QualityFile);
            SerializedObject quality = file.Length == 0 ? null : new SerializedObject(file[0]);
            SerializedProperty levels = quality == null ? null : quality.FindProperty("m_QualitySettings");
            if (levels == null || !levels.isArray)
            {
                Debug.LogError(Tag + QualityFile + " could not be read. No quality level was added.");
                return false;
            }

            int own = Find(levels, LevelName);
            if (own < 0)
            {
                int phone = Find(levels, PhoneLevel), count = levels.arraySize;
                if (phone < 0)
                {
                    Debug.LogError(Tag + "There is no quality level \"" + PhoneLevel + "\" to copy.");
                    return false;
                }
                string[] before = new string[count];
                for (int i = 0; i < count; i++) before[i] = NameOf(levels, i);

                levels.InsertArrayElementAtIndex(phone);
                levels.MoveArrayElement(phone + 1, count);
                own = count;
                bool same = levels.arraySize == count + 1;
                for (int i = 0; i < count && same; i++) same = NameOf(levels, i) == before[i];
                if (!same || NameOf(levels, own) != PhoneLevel)
                {
                    Debug.LogError(Tag + "The quality levels could not be copied in order. " + QualityFile + " was not changed.");
                    return false;
                }
                levels.GetArrayElementAtIndex(own).FindPropertyRelative("name").stringValue = LevelName;
            }
            levels.GetArrayElementAtIndex(own).FindPropertyRelative("customRenderPipeline").objectReferenceValue = asset;
            quality.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(file[0]);
            return true;
        }

        private static int Find(SerializedProperty levels, string name)
        {
            for (int i = 0; i < levels.arraySize; i++)
                if (NameOf(levels, i) == name) return i;
            return -1;
        }

        private static string NameOf(SerializedProperty levels, int index)
        {
            return levels.GetArrayElementAtIndex(index).FindPropertyRelative("name").stringValue;
        }

        /// <summary>The asset of the quality level, or null when the menu was not used yet.</summary>
        internal static RenderPipelineAsset LevelAsset()
        {
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
                if (names[i] == LevelName) return QualitySettings.GetRenderPipelineAssetAt(i);
            return null;
        }
    }
}
