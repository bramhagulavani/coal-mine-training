using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace CoalMineVR.ArInspection
{
    [Serializable]
    public class InspectionCatalogData
    {
        public int version;
        public InspectionSettings settings;
        public InspectionItem[] items;
    }

    [Serializable]
    public class InspectionSettings
    {
        public float defectRate = 0.30f;
        public int passPercent = 70;
        public int minItemsForPass = 6;
        public int inspectionPoints = 40;
        public int questionPoints = 60;
        public string qrPrefix = "CMVR1";
        public string qrKind = "EQ";
    }

    [Serializable]
    public class InspectionItem
    {
        public string id;
        public string title;
        public string category;
        public string description;
        public string imageName;
        public bool qrEnabled;
        public bool reviewed;
        public InspectionCheck[] checks;
        public InspectionQuestion[] questions;
    }

    [Serializable]
    public class InspectionCheck
    {
        public string label;
        public string okText;
        public string defectText;
    }

    [Serializable]
    public class InspectionQuestion
    {
        public string prompt;
        public string[] options;
        public int correctIndex;
        public string explanation;
    }

    public sealed class CatalogLoadResult
    {
        public InspectionCatalogData Catalog;
        public bool Loaded;
        public bool UsedOverride;
        public string ErrorMessage;
        public readonly Dictionary<string, InspectionItem> ById = new Dictionary<string, InspectionItem>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, InspectionItem> ByNormalizedImageName = new Dictionary<string, InspectionItem>(StringComparer.Ordinal);
        public readonly List<InspectionItem> ImageItems = new List<InspectionItem>();
        public readonly List<InspectionItem> QrItems = new List<InspectionItem>();

        public InspectionItem FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            InspectionItem item;
            return ById.TryGetValue(id.Trim(), out item) ? item : null;
        }

        public InspectionItem FindByImageName(string rawImageName)
        {
            string norm = InspectionCatalogLoader.NormalizeImageName(rawImageName);
            if (string.IsNullOrEmpty(norm)) return null;
            InspectionItem item;
            return ByNormalizedImageName.TryGetValue(norm, out item) ? item : null;
        }
    }

    /// <summary>
    /// Loads and validates InspectionCatalog.json from persistent override or Resources without throwing.
    /// </summary>
    public static class InspectionCatalogLoader
    {
        public const string ResourcesCatalogName = "InspectionCatalog";
        public const string OverrideFileName = "inspection_catalog.json";
        private static readonly Regex ValidIdPattern = new Regex("^[a-z0-9_]+$", RegexOptions.Compiled);

        private static readonly HashSet<string> ClassicItemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "helmet",
            "mask",
            "danger_sign",
            "roof_sign",
            "escape_route",
            "gas_detector"
        };

        public static bool IsClassicItemId(string id)
        {
            return !string.IsNullOrEmpty(id) && ClassicItemIds.Contains(id.Trim());
        }

        public static string NormalizeImageName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string s = raw.Trim().ToLowerInvariant();

            // Strip any file extension before normalizing characters.
            int slash = Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\'));
            string filePart = slash >= 0 ? s.Substring(slash + 1) : s;
            int dot = filePart.LastIndexOf('.');
            if (dot > 0) filePart = filePart.Substring(0, dot);

            StringBuilder sb = new StringBuilder(filePart.Length);
            for (int i = 0; i < filePart.Length; i++)
            {
                char c = filePart[i];
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                    sb.Append(c);
            }

            string clean = sb.ToString();
            if (clean.EndsWith("image", StringComparison.Ordinal) && clean.Length > 5)
                clean = clean.Substring(0, clean.Length - 5);

            return clean;
        }

        public static CatalogLoadResult Load()
        {
            CatalogLoadResult result = new CatalogLoadResult();
            string json = null;

            try
            {
                string overridePath = Path.Combine(Application.persistentDataPath, OverrideFileName);
                if (File.Exists(overridePath))
                {
                    json = File.ReadAllText(overridePath, Encoding.UTF8);
                    result.UsedOverride = true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArInspection] Failed reading catalog override: " + ex.Message);
            }

            if (string.IsNullOrEmpty(json))
            {
                try
                {
                    TextAsset asset = Resources.Load<TextAsset>(ResourcesCatalogName);
                    if (asset != null) json = asset.text;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ArInspection] Failed reading Resources catalog: " + ex.Message);
                }
            }

            if (string.IsNullOrEmpty(json))
            {
                result.ErrorMessage = "InspectionCatalog.json not found in Resources or persistentDataPath.";
                Debug.LogWarning("[ArInspection] " + result.ErrorMessage);
                return result;
            }

            return LoadFromJson(json, result.UsedOverride);
        }

        public static CatalogLoadResult LoadFromJson(string json, bool usedOverride = false)
        {
            CatalogLoadResult result = new CatalogLoadResult { UsedOverride = usedOverride };
            if (string.IsNullOrEmpty(json))
            {
                result.ErrorMessage = "Catalog JSON is empty.";
                return result;
            }

            InspectionCatalogData data;
            try
            {
                data = JsonUtility.FromJson<InspectionCatalogData>(json);
            }
            catch (Exception ex)
            {
                result.ErrorMessage = "Invalid catalog JSON: " + ex.Message;
                Debug.LogWarning("[ArInspection] " + result.ErrorMessage);
                return result;
            }

            string err;
            if (!ValidateAndIndex(data, result, out err))
            {
                result.ErrorMessage = err;
                Debug.LogWarning("[ArInspection] Catalog validation failed: " + err);
                return result;
            }

            result.Catalog = data;
            result.Loaded = true;
            return result;
        }

        private static bool ValidateAndIndex(InspectionCatalogData data, CatalogLoadResult result, out string error)
        {
            if (data == null)
            {
                error = "Catalog parsed to null.";
                return false;
            }
            if (data.version < 1)
            {
                error = "Catalog version must be >= 1.";
                return false;
            }
            if (data.settings == null)
                data.settings = new InspectionSettings();

            data.settings.defectRate = Mathf.Clamp01(data.settings.defectRate);
            data.settings.passPercent = Mathf.Clamp(data.settings.passPercent, 1, 100);
            data.settings.minItemsForPass = Mathf.Max(1, data.settings.minItemsForPass);
            data.settings.inspectionPoints = Mathf.Max(0, data.settings.inspectionPoints);
            data.settings.questionPoints = Mathf.Max(0, data.settings.questionPoints);
            if (string.IsNullOrEmpty(data.settings.qrPrefix)) data.settings.qrPrefix = "CMVR1";
            if (string.IsNullOrEmpty(data.settings.qrKind)) data.settings.qrKind = "EQ";

            if (data.items == null || data.items.Length == 0)
            {
                error = "Catalog contains no items.";
                return false;
            }

            for (int i = 0; i < data.items.Length; i++)
            {
                InspectionItem item = data.items[i];
                if (item == null || string.IsNullOrEmpty(item.id) || !ValidIdPattern.IsMatch(item.id))
                {
                    error = "Invalid or missing item id at index " + i + ".";
                    return false;
                }
                if (result.ById.ContainsKey(item.id))
                {
                    error = "Duplicate item id: " + item.id;
                    return false;
                }
                if (string.IsNullOrEmpty(item.title))
                {
                    error = "Missing title on item: " + item.id;
                    return false;
                }

                bool hasImage = !string.IsNullOrEmpty(item.imageName);
                if (!hasImage && !item.qrEnabled)
                {
                    error = "Item has neither imageName nor qrEnabled: " + item.id;
                    return false;
                }

                if (item.checks == null || item.checks.Length < 1)
                {
                    error = "Item must have at least 1 check: " + item.id;
                    return false;
                }
                for (int c = 0; c < item.checks.Length; c++)
                {
                    InspectionCheck chk = item.checks[c];
                    if (chk == null || string.IsNullOrEmpty(chk.label) ||
                        string.IsNullOrEmpty(chk.okText) || string.IsNullOrEmpty(chk.defectText))
                    {
                        error = "Invalid check at " + item.id + "[" + c + "].";
                        return false;
                    }
                }

                if (item.questions == null || item.questions.Length < 1)
                {
                    error = "Item must have at least 1 question: " + item.id;
                    return false;
                }
                for (int q = 0; q < item.questions.Length; q++)
                {
                    InspectionQuestion qq = item.questions[q];
                    if (qq == null || string.IsNullOrEmpty(qq.prompt) ||
                        qq.options == null || qq.options.Length < 2 || qq.options.Length > 4 ||
                        qq.correctIndex < 0 || qq.correctIndex >= qq.options.Length)
                    {
                        error = "Invalid question at " + item.id + "[" + q + "].";
                        return false;
                    }
                    for (int o = 0; o < qq.options.Length; o++)
                    {
                        if (string.IsNullOrEmpty(qq.options[o]))
                        {
                            error = "Empty option text at " + item.id + "[" + q + "][" + o + "].";
                            return false;
                        }
                    }
                }

                result.ById[item.id] = item;
                if (hasImage)
                {
                    string norm = NormalizeImageName(item.imageName);
                    if (string.IsNullOrEmpty(norm))
                    {
                        error = "Image name normalizes to empty on item: " + item.id;
                        return false;
                    }
                    if (result.ByNormalizedImageName.ContainsKey(norm))
                    {
                        error = "Normalized image name collision '" + norm + "' on item: " + item.id;
                        return false;
                    }
                    result.ByNormalizedImageName[norm] = item;
                    result.ImageItems.Add(item);
                }
                if (item.qrEnabled)
                    result.QrItems.Add(item);
            }

            error = null;
            return true;
        }
    }
}
