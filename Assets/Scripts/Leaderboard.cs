using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Skyline
{
    [Serializable]
    public class ScoreEntry
    {
        public string name;
        public int score;
        public int kills;
        public bool held;
        public string day;   // yyyy-MM-dd, local time
        public string time;  // HH:mm:ss
    }

    [Serializable]
    class ScoreFile
    {
        public List<ScoreEntry> entries = new List<ScoreEntry>();
    }

    /// Local, offline leaderboard stored as JSON. Several processes (game + display monitor)
    /// can share one file: the writer replaces it atomically, readers poll its timestamp.
    public class Leaderboard
    {
        public readonly string Path;
        List<ScoreEntry> _entries = new List<ScoreEntry>();
        DateTime _stamp;

        public Leaderboard(string path)
        {
            Path = path;
            Reload(force: true);
        }

        public static string Today => DateTime.Now.ToString("yyyy-MM-dd");

        public bool Reload(bool force = false)
        {
            try
            {
                if (!File.Exists(Path)) { _entries = new List<ScoreEntry>(); return true; }
                var stamp = File.GetLastWriteTimeUtc(Path);
                if (!force && stamp == _stamp) return false;
                _stamp = stamp;
                var f = JsonUtility.FromJson<ScoreFile>(File.ReadAllText(Path));
                _entries = f?.entries ?? new List<ScoreEntry>();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BOARD] read failed: " + e.Message);
                return false;
            }
        }

        /// Adds an entry and returns its 1-based rank among today's scores.
        public int Add(ScoreEntry e)
        {
            Reload();
            _entries.Add(e);
            Save();
            var today = Top(e.day, int.MaxValue);
            return today.IndexOf(e) + 1;
        }

        /// Rank the score would get today (1-based), without saving.
        public int RankFor(int score)
        {
            Reload();
            int rank = 1;
            foreach (var x in _entries)
                if (x.day == Today && x.score > score) rank++;
            return rank;
        }

        public List<ScoreEntry> Top(string day, int n)
        {
            var list = _entries.FindAll(x => day == null || x.day == day);
            list.Sort((a, b) => b.score != a.score ? b.score.CompareTo(a.score) : string.CompareOrdinal(a.time, b.time));
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
            return list;
        }

        public int CountToday() => _entries.FindAll(x => x.day == Today).Count;

        void Save()
        {
            try
            {
                var dir = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var tmp = Path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(new ScoreFile { entries = _entries }, true));
                if (File.Exists(Path)) File.Replace(tmp, Path, null);
                else File.Move(tmp, Path);
                _stamp = File.GetLastWriteTimeUtc(Path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BOARD] write failed: " + e.Message);
            }
        }
    }
}
