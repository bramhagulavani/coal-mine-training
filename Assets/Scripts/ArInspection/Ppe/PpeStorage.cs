using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    [Serializable]
    public class PpeCheckRecord
    {
        public string timestamp;
        public string traineeId;
        public string sessionId;
        public string profileId;
        public string verdict;
        public float durationSeconds;
        public string[] required;
        public string[] confirmed;
        public string[] missing;
        public string modelFile;
        public bool isBootstrap;
        public int inputSize;
        public int rotationUsed;
        public string backendType;
        public float avgInferenceMs;
    }

    [Serializable]
    public class PpeCheckHistoryFile
    {
        public List<PpeCheckRecord> sessions = new List<PpeCheckRecord>();
    }

    /// <summary>
    /// Stores PPE check verdicts locally without ever persisting frames or person images.
    /// Uses rotating JSONL log (2 MB max) and atomic history JSON (last 200 checks).
    /// </summary>
    public static class PpeStorage
    {
        public const string LogFileName = "ppe_check_log.jsonl";
        public const string RotatedLogFileName = "ppe_check_log.1.jsonl";
        public const string HistoryFileName = "ppe_check_history.json";
        public const long MaxLogBytes = 2L * 1024L * 1024L;
        public const int MaxHistoryEntries = 200;

        public static void SaveCheckResult(PpeCheckRecord record)
        {
            if (record == null) return;
            AppendLog(record);
            AppendHistory(record);
        }

        private static void AppendLog(PpeCheckRecord record)
        {
            try
            {
                string dir = Application.persistentDataPath;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string logPath = Path.Combine(dir, LogFileName);
                if (File.Exists(logPath))
                {
                    FileInfo info = new FileInfo(logPath);
                    if (info.Length >= MaxLogBytes)
                    {
                        string rotated = Path.Combine(dir, RotatedLogFileName);
                        if (File.Exists(rotated)) File.Delete(rotated);
                        File.Move(logPath, rotated);
                    }
                }

                File.AppendAllText(logPath, JsonUtility.ToJson(record) + "\n", Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PPE] Failed writing ppe_check_log.jsonl: " + ex.Message);
            }
        }

        private static void AppendHistory(PpeCheckRecord record)
        {
            try
            {
                string dir = Application.persistentDataPath;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string historyPath = Path.Combine(dir, HistoryFileName);
                PpeCheckHistoryFile history = LoadHistoryOrRecover(historyPath);
                history.sessions.Add(record);

                if (history.sessions.Count > MaxHistoryEntries)
                    history.sessions.RemoveRange(0, history.sessions.Count - MaxHistoryEntries);

                string tempPath = historyPath + ".tmp";
                File.WriteAllText(tempPath, JsonUtility.ToJson(history, true), Encoding.UTF8);

                if (File.Exists(historyPath))
                    File.Delete(historyPath);
                File.Move(tempPath, historyPath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PPE] Failed writing ppe_check_history.json: " + ex.Message);
            }
        }

        private static PpeCheckHistoryFile LoadHistoryOrRecover(string historyPath)
        {
            if (!File.Exists(historyPath))
                return new PpeCheckHistoryFile();

            try
            {
                string raw = File.ReadAllText(historyPath, Encoding.UTF8);
                if (!string.IsNullOrEmpty(raw))
                {
                    PpeCheckHistoryFile parsed = JsonUtility.FromJson<PpeCheckHistoryFile>(raw);
                    if (parsed != null && parsed.sessions != null)
                        return parsed;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PPE] History JSON corrupt, recovering: " + ex.Message);
            }

            try
            {
                string corrupt = historyPath + ".corrupt";
                if (File.Exists(corrupt)) File.Delete(corrupt);
                File.Move(historyPath, corrupt);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PPE] Could not rename corrupt history JSON: " + ex.Message);
            }

            return new PpeCheckHistoryFile();
        }
    }
}
