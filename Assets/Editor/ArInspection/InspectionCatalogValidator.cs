using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace CoalMineVR.ArInspection.Editor
{
    /// <summary>
    /// Validates Assets/Resources/InspectionCatalog.json against schema rules and project XRReferenceImageLibrary assets.
    /// </summary>
    public static class InspectionCatalogValidator
    {
        public const string CatalogAssetPath = "Assets/Resources/InspectionCatalog.json";
        private static readonly Regex ValidIdRegex = new Regex("^[a-z0-9_]+$", RegexOptions.Compiled);
        private static readonly HashSet<string> KnownCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PPE", "Signage", "Emergency", "Equipment", "Hazard"
        };

        [MenuItem("CoalMineVR/AR/Validate Inspection Catalog")]
        public static void ValidateMenu()
        {
            ValidateCatalog(true);
        }

        public static void ValidateCatalog(bool showDialog)
        {
            List<string> errors = new List<string>();
            List<string> warnings = new List<string>();

            if (!File.Exists(CatalogAssetPath))
            {
                string msg = "[ArInspection][Validator] Catalog file missing: " + CatalogAssetPath;
                Debug.LogError(msg);
                if (showDialog)
                    EditorUtility.DisplayDialog("Inspection Catalog Validator", msg, "OK");
                return;
            }

            string json;
            try
            {
                json = File.ReadAllText(CatalogAssetPath, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                string msg = "[ArInspection][Validator] Could not read catalog: " + ex.Message;
                Debug.LogError(msg);
                if (showDialog)
                    EditorUtility.DisplayDialog("Inspection Catalog Validator", msg, "OK");
                return;
            }

            InspectionCatalogData data = null;
            try
            {
                data = JsonUtility.FromJson<InspectionCatalogData>(json);
            }
            catch (Exception ex)
            {
                errors.Add("JSON parse failed: " + ex.Message);
            }

            // Collect XRReferenceImageLibrary assets (read-only)
            string[] libGuids = AssetDatabase.FindAssets("t:XRReferenceImageLibrary");
            Dictionary<string, string> exactImageToLibrary = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, List<string>> normalizedImageToEntries = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            List<string> libraryPaths = new List<string>();

            for (int i = 0; i < libGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(libGuids[i]);
                XRReferenceImageLibrary lib = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(path);
                if (lib == null) continue;
                libraryPaths.Add(path + " (" + lib.count + " entries)");

                for (int j = 0; j < lib.count; j++)
                {
                    XRReferenceImage entry = lib[j];
                    if (string.IsNullOrEmpty(entry.name)) continue;

                    if (!exactImageToLibrary.ContainsKey(entry.name))
                        exactImageToLibrary[entry.name] = path;

                    string norm = InspectionCatalogLoader.NormalizeImageName(entry.name);
                    List<string> list;
                    if (!normalizedImageToEntries.TryGetValue(norm, out list))
                    {
                        list = new List<string>();
                        normalizedImageToEntries[norm] = list;
                    }
                    list.Add(path + "::" + entry.name);
                }
            }

            if (libraryPaths.Count == 0)
                warnings.Add("No XRReferenceImageLibrary assets found in project.");

            int totalItems = 0;
            int imageItems = 0;
            int qrOnlyItems = 0;
            int unreviewedItems = 0;

            if (data == null)
            {
                errors.Add("Parsed catalog object is null.");
            }
            else
            {
                if (data.version <= 0)
                    warnings.Add("Catalog version should be >= 1.");

                if (data.settings == null)
                {
                    errors.Add("Missing 'settings' block.");
                }
                else
                {
                    InspectionSettings s = data.settings;
                    if (s.defectRate < 0f || s.defectRate > 1f)
                        errors.Add("settings.defectRate out of range [0, 1]: " + s.defectRate);
                    if (s.passPercent < 1 || s.passPercent > 100)
                        errors.Add("settings.passPercent out of range [1, 100]: " + s.passPercent);
                    if (s.minItemsForPass < 1)
                        errors.Add("settings.minItemsForPass must be >= 1.");
                    if (s.inspectionPoints <= 0 || s.questionPoints <= 0)
                        errors.Add("settings.inspectionPoints and questionPoints must be > 0.");
                    if (string.IsNullOrWhiteSpace(s.qrPrefix) || string.IsNullOrWhiteSpace(s.qrKind))
                        errors.Add("settings.qrPrefix and qrKind must be non-empty.");
                }

                if (data.items == null || data.items.Length == 0)
                {
                    errors.Add("Catalog contains no items.");
                }
                else
                {
                    HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, string> seenNormalizedImages = new Dictionary<string, string>(StringComparer.Ordinal);
                    totalItems = data.items.Length;

                    for (int i = 0; i < data.items.Length; i++)
                    {
                        InspectionItem item = data.items[i];
                        if (item == null)
                        {
                            errors.Add("Item #" + i + " is null.");
                            continue;
                        }

                        string label = !string.IsNullOrEmpty(item.id) ? item.id : ("index_" + i);
                        if (string.IsNullOrEmpty(item.id) || !ValidIdRegex.IsMatch(item.id))
                            errors.Add("Item '" + label + "' has invalid id (expected [a-z0-9_]+).");
                        else if (!seenIds.Add(item.id))
                            errors.Add("Duplicate item id: '" + item.id + "'.");

                        if (string.IsNullOrWhiteSpace(item.title))
                            errors.Add("Item '" + label + "' has empty title.");
                        if (string.IsNullOrWhiteSpace(item.description))
                            warnings.Add("Item '" + label + "' has empty description.");

                        if (string.IsNullOrEmpty(item.category) || !KnownCategories.Contains(item.category))
                            warnings.Add("Item '" + label + "' has unexpected category '" + item.category + "'.");

                        bool hasImg = !string.IsNullOrEmpty(item.imageName);
                        if (!hasImg && !item.qrEnabled)
                            errors.Add("Item '" + label + "' has neither imageName nor qrEnabled.");

                        if (hasImg)
                        {
                            imageItems++;
                            string normImg = InspectionCatalogLoader.NormalizeImageName(item.imageName);
                            if (string.IsNullOrEmpty(normImg))
                            {
                                errors.Add("Item '" + label + "' imageName '" + item.imageName + "' normalizes to empty.");
                            }
                            else
                            {
                                string existingId;
                                if (seenNormalizedImages.TryGetValue(normImg, out existingId))
                                    errors.Add("Normalized imageName collision '" + normImg + "' between '" + existingId + "' and '" + label + "'.");
                                else
                                    seenNormalizedImages[normImg] = label;

                                string exactLib;
                                if (exactImageToLibrary.TryGetValue(item.imageName, out exactLib))
                                {
                                    // Exact match found in library
                                }
                                else if (normalizedImageToEntries.ContainsKey(normImg))
                                {
                                    warnings.Add("Item '" + label + "' imageName '" + item.imageName +
                                                 "' differs in exact spelling from library entry: " +
                                                 string.Join(", ", normalizedImageToEntries[normImg]));
                                }
                                else
                                {
                                    errors.Add("Item '" + label + "' imageName '" + item.imageName +
                                               "' was NOT found in any XRReferenceImageLibrary.");
                                }
                            }
                        }
                        else
                        {
                            qrOnlyItems++;
                        }

                        if (!item.reviewed)
                            unreviewedItems++;

                        if (item.checks == null || item.checks.Length < 2 || item.checks.Length > 4)
                        {
                            errors.Add("Item '" + label + "' must have 2-4 checks (found " +
                                       (item.checks == null ? 0 : item.checks.Length) + ").");
                        }
                        else
                        {
                            for (int c = 0; c < item.checks.Length; c++)
                            {
                                InspectionCheck chk = item.checks[c];
                                if (chk == null || string.IsNullOrWhiteSpace(chk.label) ||
                                    string.IsNullOrWhiteSpace(chk.okText) || string.IsNullOrWhiteSpace(chk.defectText))
                                    errors.Add("Item '" + label + "' check #" + c + " has empty fields.");
                            }
                        }

                        if (item.questions == null || item.questions.Length < 2)
                        {
                            errors.Add("Item '" + label + "' must have at least 2 question variants (found " +
                                       (item.questions == null ? 0 : item.questions.Length) + ").");
                        }
                        else
                        {
                            for (int q = 0; q < item.questions.Length; q++)
                            {
                                InspectionQuestion iq = item.questions[q];
                                if (iq == null || string.IsNullOrWhiteSpace(iq.prompt))
                                {
                                    errors.Add("Item '" + label + "' question #" + q + " has empty prompt.");
                                    continue;
                                }
                                if (iq.options == null || iq.options.Length < 2 || iq.options.Length > 4)
                                {
                                    errors.Add("Item '" + label + "' question #" + q + " must have 2-4 options.");
                                }
                                else
                                {
                                    for (int o = 0; o < iq.options.Length; o++)
                                    {
                                        if (string.IsNullOrWhiteSpace(iq.options[o]))
                                            errors.Add("Item '" + label + "' question #" + q + " option #" + o + " is empty.");
                                    }
                                    if (iq.correctIndex < 0 || iq.correctIndex >= iq.options.Length)
                                        errors.Add("Item '" + label + "' question #" + q + " correctIndex out of range.");
                                }
                                if (string.IsNullOrWhiteSpace(iq.explanation))
                                    warnings.Add("Item '" + label + "' question #" + q + " has empty explanation.");
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < errors.Count; i++)
                Debug.LogError("[ArInspection][Validator] " + errors[i]);
            for (int i = 0; i < warnings.Count; i++)
                Debug.LogWarning("[ArInspection][Validator] " + warnings[i]);

            StringBuilder summary = new StringBuilder();
            summary.AppendLine("[ArInspection][Validator] Catalog Validation Summary:");
            summary.AppendLine("  Total items: " + totalItems + "  (Image: " + imageItems + ", QR-only: " + qrOnlyItems + ", Unreviewed: " + unreviewedItems + ")");
            summary.AppendLine("  Libraries scanned (" + libraryPaths.Count + "): " + (libraryPaths.Count > 0 ? string.Join("; ", libraryPaths) : "none"));
            summary.AppendLine("  Errors: " + errors.Count + "   |   Warnings: " + warnings.Count);
            Debug.Log(summary.ToString());

            if (showDialog)
            {
                EditorUtility.DisplayDialog("Inspection Catalog Validator",
                    summary.ToString(), "OK");
            }
        }
    }
}
