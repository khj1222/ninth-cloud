using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NinthCloud
{
    [Serializable]
    public class ScoreEntry
    {
        public string name;
        public int score;
        public int floors;
        public int clouds;    // cloud layers passed (0..9)
        public bool summit;   // broke through the ninth cloud
        public string title;  // generated building name
        public string tower;  // encoded floors (TowerCode), used to rebuild the skyline
        public string day;    // yyyy-MM-dd, local time
        public string time;   // HH:mm:ss.fff
    }

    [Serializable]
    class ScoreFile
    {
        public List<ScoreEntry> entries = new List<ScoreEntry>();
    }

    /// Local, offline leaderboard stored as JSON. The writer replaces the file atomically.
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

        /// Adds an entry and returns its 1-based rank among that day's scores.
        public int Add(ScoreEntry e)
        {
            Reload();
            _entries.Add(e);
            Save();
            return Top(e.day, int.MaxValue).IndexOf(e) + 1;
        }

        /// Renames a saved entry (matched by day + time + score), e.g. "???" -> initials.
        public void Rename(ScoreEntry e, string name)
        {
            Reload();
            var hit = _entries.Find(x => x.day == e.day && x.time == e.time && x.score == e.score);
            e.name = name;
            if (hit == null) return;
            hit.name = name;
            Save();
        }

        public List<ScoreEntry> Top(string day, int n)
        {
            var list = _entries.FindAll(x => day == null || x.day == day);
            list.Sort((a, b) => b.score != a.score ? b.score.CompareTo(a.score) : string.CompareOrdinal(a.time, b.time));
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
            return list;
        }

        public int CountToday() => _entries.FindAll(x => x.day == Today).Count;
        public int SummitsToday() => _entries.FindAll(x => x.day == Today && x.summit).Count;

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
