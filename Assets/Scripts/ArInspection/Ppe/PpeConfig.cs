using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    [Serializable]
    public class PpeClassThreshold
    {
        public string className;
        public float value;
    }

    [Serializable]
    public class PpeTypeConfig
    {
        public string id;
        public string title;
        public string[] positiveClasses;
        public string[] negativeClasses;
        public float anchorMin;
        public float anchorMax;
        public float minConf;
    }

    [Serializable]
    public class PpeProfileConfig
    {
        public string id;
        public string title;
        public string[] required;
        public string[] advisory;
        public bool bootstrapOnly;
        public bool reviewed;
        public string note;
    }

    [Serializable]
    public class PpeConfigData
    {
        public int version;
        public string modelResourcePath;
        public string modelInfoResourcePath;
        public string disclaimer;
        public float minConf = 0.35f;
        public float nmsIou = 0.45f;
        public int maxDetections = 50;
        public float personMinConf = 0.40f;
        public float personExpandFraction = 0.10f;
        public int windowSize = 10;
        public int confirmCount = 7;
        public int dropCount = 3;
        public float holdSeconds = 1.5f;
        public float timeoutSeconds = 60f;
        public int maxInferenceFps = 10;
        public PpeClassThreshold[] thresholdOverrides;
        public PpeTypeConfig[] ppeTypes;
        public PpeProfileConfig[] profiles;
    }

    [Serializable]
    public class PpeModelInfoData
    {
        public string modelFile;
        public int inputSize;
        public string[] classes;
        public PpeClassThreshold[] thresholds;
        public bool isBootstrap;
        public int opset;
        public string ultralyticsVersion;
        public string exportedAtUtc;
        public string datasetReport;
        public string metricsSummary;
    }

    public sealed class PpeConfigLoadResult
    {
        public bool Loaded;
        public bool UsedOverride;
        public string ErrorMessage;
        public PpeConfigData Config;
        public readonly Dictionary<string, PpeTypeConfig> TypesById = new Dictionary<string, PpeTypeConfig>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, PpeProfileConfig> ProfilesById = new Dictionary<string, PpeProfileConfig>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class PpeModelInfoLoadResult
    {
        public bool Loaded;
        public string ErrorMessage;
        public PpeModelInfoData Info;
    }

    /// <summary>
    /// Loads and validates PpeConfig.json (persistentDataPath override or Resources) and ppe_model_info.json without throwing.
    /// </summary>
    public static class PpeConfigLoader
    {
        public const string DefaultConfigResource = "PpeConfig";
        public const string OverrideConfigFileName = "ppe_config.json";

        public static PpeConfigLoadResult LoadConfig()
        {
            PpeConfigLoadResult result = new PpeConfigLoadResult();
            string json = null;

            try
            {
                string overridePath = Path.Combine(Application.persistentDataPath, OverrideConfigFileName);
                if (File.Exists(overridePath))
                {
                    json = File.ReadAllText(overridePath, Encoding.UTF8);
                    result.UsedOverride = true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PPE] Failed reading config override: " + ex.Message);
            }

            if (string.IsNullOrEmpty(json))
            {
                try
                {
                    TextAsset asset = Resources.Load<TextAsset>(DefaultConfigResource);
                    if (asset != null) json = asset.text;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[PPE] Failed loading Resources/PpeConfig.json: " + ex.Message);
                }
            }

            if (string.IsNullOrEmpty(json))
            {
                result.ErrorMessage = "PpeConfig.json missing";
                return result;
            }

            return LoadConfigFromJson(json, result.UsedOverride);
        }

        public static PpeConfigLoadResult LoadConfigFromJson(string json, bool usedOverride = false)
        {
            PpeConfigLoadResult result = new PpeConfigLoadResult { UsedOverride = usedOverride };
            if (string.IsNullOrEmpty(json))
            {
                result.ErrorMessage = "PpeConfig JSON is empty.";
                return result;
            }

            PpeConfigData cfg;
            try
            {
                cfg = JsonUtility.FromJson<PpeConfigData>(json);
            }
            catch (Exception ex)
            {
                result.ErrorMessage = "Invalid PpeConfig JSON: " + ex.Message;
                return result;
            }

            string err;
            if (!ValidateConfig(cfg, result, out err))
            {
                result.ErrorMessage = err;
                return result;
            }

            result.Config = cfg;
            result.Loaded = true;
            return result;
        }

        public static PpeModelInfoLoadResult LoadModelInfo(string resourcePath)
        {
            PpeModelInfoLoadResult res = new PpeModelInfoLoadResult();
            string path = string.IsNullOrEmpty(resourcePath) ? "PpeModel/ppe_model_info" : resourcePath;

            try
            {
                TextAsset asset = Resources.Load<TextAsset>(path);
                if (asset == null || string.IsNullOrEmpty(asset.text))
                {
                    res.ErrorMessage = "ppe_model_info.json missing in Resources/" + path;
                    return res;
                }

                return LoadModelInfoFromJson(asset.text);
            }
            catch (Exception ex)
            {
                res.ErrorMessage = "Failed reading model info: " + ex.Message;
                return res;
            }
        }

        public static PpeModelInfoLoadResult LoadModelInfoFromJson(string json)
        {
            PpeModelInfoLoadResult res = new PpeModelInfoLoadResult();
            if (string.IsNullOrEmpty(json))
            {
                res.ErrorMessage = "Model info JSON is empty.";
                return res;
            }

            try
            {
                PpeModelInfoData info = JsonUtility.FromJson<PpeModelInfoData>(json);
                if (info == null || info.inputSize <= 0 || info.classes == null || info.classes.Length == 0)
                {
                    res.ErrorMessage = "Model info invalid (missing inputSize or classes).";
                    return res;
                }

                res.Info = info;
                res.Loaded = true;
                return res;
            }
            catch (Exception ex)
            {
                res.ErrorMessage = "Invalid model info JSON: " + ex.Message;
                return res;
            }
        }

        public static float[] BuildEffectiveClassThresholds(PpeConfigData config, PpeModelInfoData info)
        {
            if (info == null || info.classes == null) return Array.Empty<float>();
            int nc = info.classes.Length;
            float[] result = new float[nc];
            float minGlobal = config != null ? Mathf.Clamp01(config.minConf) : 0.35f;

            Dictionary<string, float> infoThresholds = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            if (info.thresholds != null)
            {
                for (int i = 0; i < info.thresholds.Length; i++)
                {
                    PpeClassThreshold entry = info.thresholds[i];
                    if (entry != null && !string.IsNullOrEmpty(entry.className))
                        infoThresholds[entry.className.Trim()] = Mathf.Clamp01(entry.value);
                }
            }

            Dictionary<string, float> cfgOverrides = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            if (config != null && config.thresholdOverrides != null)
            {
                for (int i = 0; i < config.thresholdOverrides.Length; i++)
                {
                    PpeClassThreshold ov = config.thresholdOverrides[i];
                    if (ov != null && !string.IsNullOrEmpty(ov.className))
                        cfgOverrides[ov.className.Trim()] = Mathf.Clamp01(ov.value);
                }
            }

            for (int i = 0; i < nc; i++)
            {
                string cname = info.classes[i] ?? string.Empty;
                float val = minGlobal;
                float modelT;
                if (infoThresholds.TryGetValue(cname, out modelT))
                    val = Mathf.Max(minGlobal, modelT);

                float ovT;
                if (cfgOverrides.TryGetValue(cname, out ovT))
                    val = ovT;

                result[i] = val;
            }

            return result;
        }

        public static List<PpeProfileConfig> GetVisibleProfiles(PpeConfigData cfg, bool isBootstrapModel)
        {
            List<PpeProfileConfig> list = new List<PpeProfileConfig>();
            if (cfg == null || cfg.profiles == null) return list;

            for (int i = 0; i < cfg.profiles.Length; i++)
            {
                PpeProfileConfig p = cfg.profiles[i];
                if (p == null) continue;
                if (p.bootstrapOnly && !isBootstrapModel) continue;
                list.Add(p);
            }
            return list;
        }

        private static bool ValidateConfig(PpeConfigData cfg, PpeConfigLoadResult result, out string error)
        {
            if (cfg == null)
            {
                error = "Config parsed to null.";
                return false;
            }

            if (cfg.minConf < 0f || cfg.minConf > 1f || cfg.nmsIou <= 0f || cfg.nmsIou > 1f ||
                cfg.personMinConf < 0f || cfg.personMinConf > 1f || cfg.personExpandFraction < 0f || cfg.personExpandFraction > 1f)
            {
                error = "Numeric confidence/IoU/expand thresholds out of [0,1].";
                return false;
            }

            if (cfg.windowSize < 1 || cfg.confirmCount < 1 || cfg.confirmCount > cfg.windowSize ||
                cfg.dropCount < 0 || cfg.dropCount >= cfg.confirmCount || cfg.timeoutSeconds <= 0f || cfg.maxInferenceFps < 1)
            {
                error = "Invalid sliding-window, timeout, or FPS parameters.";
                return false;
            }

            if (cfg.ppeTypes == null || cfg.ppeTypes.Length == 0)
            {
                error = "Config defines no ppeTypes.";
                return false;
            }

            result.TypesById.Clear();
            for (int i = 0; i < cfg.ppeTypes.Length; i++)
            {
                PpeTypeConfig t = cfg.ppeTypes[i];
                if (t == null || string.IsNullOrWhiteSpace(t.id))
                {
                    error = "Empty PPE type id at index " + i;
                    return false;
                }
                if (result.TypesById.ContainsKey(t.id))
                {
                    error = "Duplicate PPE type id: " + t.id;
                    return false;
                }
                if (t.anchorMin < 0f || t.anchorMax > 1f || t.anchorMin >= t.anchorMax)
                {
                    error = "Invalid anchorMin/anchorMax on PPE type: " + t.id;
                    return false;
                }
                result.TypesById[t.id] = t;
            }

            if (cfg.profiles == null || cfg.profiles.Length == 0)
            {
                error = "Config defines no profiles.";
                return false;
            }

            result.ProfilesById.Clear();
            for (int i = 0; i < cfg.profiles.Length; i++)
            {
                PpeProfileConfig p = cfg.profiles[i];
                if (p == null || string.IsNullOrWhiteSpace(p.id))
                {
                    error = "Empty profile id at index " + i;
                    return false;
                }
                if (result.ProfilesById.ContainsKey(p.id))
                {
                    error = "Duplicate profile id: " + p.id;
                    return false;
                }
                if (!ValidateProfileRefs(p.required, result.TypesById, p.id, out error)) return false;
                if (!ValidateProfileRefs(p.advisory, result.TypesById, p.id, out error)) return false;
                result.ProfilesById[p.id] = p;
            }

            error = null;
            return true;
        }

        private static bool ValidateProfileRefs(string[] refs, Dictionary<string, PpeTypeConfig> typesById, string profileId, out string error)
        {
            if (refs == null)
            {
                error = null;
                return true;
            }
            for (int i = 0; i < refs.Length; i++)
            {
                if (string.IsNullOrEmpty(refs[i]) || !typesById.ContainsKey(refs[i]))
                {
                    error = "Profile '" + profileId + "' references unknown ppeType '" + refs[i] + "'.";
                    return false;
                }
            }
            error = null;
            return true;
        }
    }
}
