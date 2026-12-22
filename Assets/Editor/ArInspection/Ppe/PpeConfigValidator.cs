using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe.Editor
{
    /// <summary>
    /// Editor menu "CoalMineVR/AR/PPE/Validate Config And Model" verifying PpeConfig.json,
    /// ppe_model_info.json, ModelAsset loading/shapes via Inference Engine, and PPE class mappings.
    /// </summary>
    public static class PpeConfigValidator
    {
        public const string ConfigPath = "Assets/Resources/PpeConfig.json";
        public const string ModelInfoPath = "Assets/Resources/PpeModel/ppe_model_info.json";

        [MenuItem("CoalMineVR/AR/PPE/Validate Config And Model")]
        public static void ValidateMenu()
        {
            List<string> errors = new List<string>();
            List<string> warnings = new List<string>();
            StringBuilder summary = new StringBuilder();

            if (!File.Exists(ConfigPath))
            {
                errors.Add("Missing config file at " + ConfigPath);
            }
            else
            {
                string cfgJson = File.ReadAllText(ConfigPath, Encoding.UTF8);
                PpeConfigLoadResult cfgRes = PpeConfigLoader.LoadConfigFromJson(cfgJson, false);
                if (!cfgRes.Loaded)
                {
                    errors.Add("PpeConfig validation failed: " + cfgRes.ErrorMessage);
                }
                else
                {
                    summary.AppendLine("Config: OK (" + cfgRes.Config.ppeTypes.Length + " PPE types, " + cfgRes.Config.profiles.Length + " profiles)");

                    if (!File.Exists(ModelInfoPath))
                    {
                        warnings.Add("ppe_model_info.json not found at " + ModelInfoPath + " (run 06_install_to_unity.py to install a model).");
                    }
                    else
                    {
                        string infoJson = File.ReadAllText(ModelInfoPath, Encoding.UTF8);
                        PpeModelInfoLoadResult infoRes = PpeConfigLoader.LoadModelInfoFromJson(infoJson);
                        if (!infoRes.Loaded)
                        {
                            errors.Add("ppe_model_info.json invalid: " + infoRes.ErrorMessage);
                        }
                        else
                        {
                            PpeModelInfoData info = infoRes.Info;
                            summary.AppendLine("Model Info: " + info.modelFile + " | inputSize=" + info.inputSize +
                                               " | classes=" + info.classes.Length +
                                               " | opset=" + info.opset +
                                               " | isBootstrap=" + info.isBootstrap);

                            if (info.isBootstrap)
                                warnings.Add("Installed model is a BOOTSTRAP/DEMO model (COCO). Only demo_person_only is expected to run.");

                            string probeLine;
                            int outChannels;
                            string probeErr;
                            if (!PpeInferenceRunner.ProbeModelAsset(cfgRes.Config.modelResourcePath, out probeLine, out outChannels, out probeErr))
                            {
                                errors.Add("ModelAsset probe failed: " + probeErr);
                            }
                            else
                            {
                                summary.AppendLine("ONNX Model Probe: " + probeLine);
                                if (outChannels != 4 + info.classes.Length)
                                {
                                    errors.Add("Channel count mismatch: ONNX output channels=" + outChannels +
                                               ", expected 4 + classes(" + info.classes.Length + ")=" + (4 + info.classes.Length));
                                }
                            }

                            HashSet<string> modelClassSet = new HashSet<string>(info.classes, StringComparer.OrdinalIgnoreCase);
                            List<string> missingNegativeClasses = new List<string>();
                            for (int i = 0; i < cfgRes.Config.ppeTypes.Length; i++)
                            {
                                PpeTypeConfig pt = cfgRes.Config.ppeTypes[i];
                                if (pt.positiveClasses != null)
                                {
                                    for (int p = 0; p < pt.positiveClasses.Length; p++)
                                    {
                                        if (!modelClassSet.Contains(pt.positiveClasses[p]))
                                            warnings.Add("PPE type '" + pt.id + "' positive class '" + pt.positiveClasses[p] + "' not in model classes.");
                                    }
                                }
                                if (pt.negativeClasses != null)
                                {
                                    for (int n = 0; n < pt.negativeClasses.Length; n++)
                                    {
                                        if (!modelClassSet.Contains(pt.negativeClasses[n]))
                                            missingNegativeClasses.Add(pt.negativeClasses[n]);
                                    }
                                }
                            }
                            if (missingNegativeClasses.Count > 0)
                            {
                                summary.AppendLine("Negative classes configured but not in the model: not used (" +
                                                   string.Join(", ", missingNegativeClasses) + ")");
                            }
                        }
                    }
                }
            }

            foreach (string e in errors) Debug.LogError("[PPE][Validator] " + e);
            foreach (string w in warnings) Debug.LogWarning("[PPE][Validator] " + w);

            summary.AppendLine("Errors: " + errors.Count + " | Warnings: " + warnings.Count);
            Debug.Log("[PPE][Validator] " + summary);
            EditorUtility.DisplayDialog("PPE Config & Model Validator", summary.ToString(), "OK");
        }
    }
}
