using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace CoalMineVR.ArInspection
{
    /// <summary>
    /// Handles local JSONL log rotation and atomic history persistence for AR inspection sessions.
    /// </summary>
    public static class InspectionStorage
    {
        public const string LogFileName = "ar_inspection_log.jsonl";
        public const string RotatedLogFileName = "ar_inspection_log.1.jsonl";
        public const string HistoryFileName = "ar_inspection_history.json";
        public const long MaxLogBytes = 2L * 1024L * 1024L;
        public const int MaxHistoryEntries = 200;

        public static void AppendItemLog(ItemResultRecord record)
        {
            if (record == null) return;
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
                        string rotatedPath = Path.Combine(dir, RotatedLogFileName);
                        if (File.Exists(rotatedPath)) File.Delete(rotatedPath);
                        File.Move(logPath, rotatedPath);
                    }
                }

                string line = JsonUtility.ToJson(record) + "\n";
                File.AppendAllText(logPath, line, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArInspection] Failed appending item log: " + ex.Message);
            }
        }

        public static void AppendHistorySummary(InspectionHistorySummary summary)
        {
            if (summary == null) return;
            try
            {
                string dir = Application.persistentDataPath;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string historyPath = Path.Combine(dir, HistoryFileName);
                InspectionHistoryFile history = LoadHistoryOrRecover(historyPath);

                history.sessions.Add(summary);
                if (history.sessions.Count > MaxHistoryEntries)
                {
                    int removeCount = history.sessions.Count - MaxHistoryEntries;
                    history.sessions.RemoveRange(0, removeCount);
                }

                string tempPath = historyPath + ".tmp";
                string json = JsonUtility.ToJson(history, true);
                File.WriteAllText(tempPath, json, Encoding.UTF8);

                if (File.Exists(historyPath))
                    File.Delete(historyPath);
                File.Move(tempPath, historyPath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArInspection] Failed saving inspection history: " + ex.Message);
            }
        }

        private static InspectionHistoryFile LoadHistoryOrRecover(string historyPath)
        {
            if (!File.Exists(historyPath))
                return new InspectionHistoryFile();

            try
            {
                string raw = File.ReadAllText(historyPath, Encoding.UTF8);
                if (!string.IsNullOrEmpty(raw))
                {
                    InspectionHistoryFile parsed = JsonUtility.FromJson<InspectionHistoryFile>(raw);
                    if (parsed != null && parsed.sessions != null)
                        return parsed;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArInspection] History file corrupt, backing up: " + ex.Message);
            }

            try
            {
                string corruptPath = historyPath + ".corrupt";
                if (File.Exists(corruptPath)) File.Delete(corruptPath);
                File.Move(historyPath, corruptPath);
            }
            catch (Exception moveEx)
            {
                Debug.LogWarning("[ArInspection] Failed renaming corrupt history file: " + moveEx.Message);
            }

            return new InspectionHistoryFile();
        }
    }
}
