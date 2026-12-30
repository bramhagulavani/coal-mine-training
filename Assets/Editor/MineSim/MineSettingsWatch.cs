using System.Collections.Generic;
using CoalMineVR.Scenarios;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CoalMineVR.MineSim.Editor
{
    /// <summary>
    /// Compares the picture settings each time the main menu opens during Play, and once more when Play ends.
    /// It belongs to "Watch for Leaks in Play", which counts the objects, and is switched on with it. It only reads.
    /// </summary>
    [InitializeOnLoad]
    public static class MineSettingsWatch
    {
        private const string Tag = "[Settings Watch] ";
        private const string WatchKey = "CMVR_WatchLeaks";      // the same as in VrPerformanceTools
        private const string BeforePlayKey = "CMVR_SettingsBeforePlay";
        private const string MainMenuScene = "MainMenu";
        private const double SettleSeconds = 2.0;

        private static Dictionary<string, string> first;
        private static double checkAt = double.MaxValue;

        static MineSettingsWatch()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += OnUpdate;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            bool check = Application.isPlaying && scene.name == MainMenuScene && SessionState.GetBool(WatchKey, false);
            checkAt = check ? EditorApplication.timeSinceStartup + SettleSeconds : double.MaxValue;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (!SessionState.GetBool(WatchKey, false)) return;
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                first = null;
                checkAt = double.MaxValue;
                SessionState.SetString(BeforePlayKey, PipelineName());
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                string before = SessionState.GetString(BeforePlayKey, PipelineName());
                if (before == PipelineName()) Debug.Log(Tag + "Play ended. URP asset as before: " + before + ".");
                else Debug.LogWarning(Tag + "Play ended with another URP asset: " + PipelineName() + " instead of " + before + ".");
            }
        }

        private static void OnUpdate()
        {
            if (EditorApplication.timeSinceStartup < checkAt) return;
            checkAt = double.MaxValue;
            if (!Application.isPlaying) return;

            Dictionary<string, string> now = Read();
            if (first == null)
            {
                first = now;
                Debug.Log(Tag + "Main menu, first visit: " + string.Join(", ", Lines(now)) + ".");
                return;
            }
            List<string> changed = new List<string>();
            foreach (KeyValuePair<string, string> item in now)
                if (first[item.Key] != item.Value) changed.Add(item.Key + " " + first[item.Key] + " -> " + item.Value);
            if (changed.Count == 0) Debug.Log(Tag + "Main menu: all settings as on the first visit.");
            else Debug.LogWarning(Tag + "Main menu: CHANGED since the first visit: " + string.Join(", ", changed));
        }

        private static Dictionary<string, string> Read()
        {
            return new Dictionary<string, string>
            {
                { "URP asset", PipelineName() },
                { "quality level", QualitySettings.names[QualitySettings.GetQualityLevel()] },
                { "scenario quality", ScenarioQuality.Level.ToString() },
                { "live reflection probes", QualitySettings.realtimeReflectionProbes.ToString() },
                { "fog", RenderSettings.fog + " " + RenderSettings.fogDensity.ToString("0.000") },
                { "ambient light", RenderSettings.ambientMode + " " + RenderSettings.ambientSkyColor },
                { "reflections", RenderSettings.defaultReflectionMode + " " + RenderSettings.reflectionIntensity.ToString("0.00") }
            };
        }

        private static IEnumerable<string> Lines(Dictionary<string, string> settings)
        {
            foreach (KeyValuePair<string, string> item in settings) yield return item.Key + " " + item.Value;
        }

        private static string PipelineName()
        {
            RenderPipelineAsset asset = QualitySettings.renderPipeline;
            return asset == null ? "default" : asset.name;
        }
    }
}
