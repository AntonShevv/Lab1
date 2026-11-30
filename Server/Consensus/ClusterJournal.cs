using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.Consensus
{
    public static class ClusterJournal
    {
        private const int MaxEntries = 500;
        private static readonly List<string> _entries = new();
        private static readonly object _sync = new();

        public static void Write(string message)
        {
            string line = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";

            lock (_sync)
            {
                _entries.Add(line);
                if (_entries.Count > MaxEntries)
                    _entries.RemoveAt(0);
            }

            Console.WriteLine(line);
        }

        public static int Count
        {
            get { lock (_sync) return _entries.Count; }
        }

        public static IReadOnlyList<string> Tail(int count)
        {
            lock (_sync)
            {
                if (count >= _entries.Count)
                    return _entries.ToArray();

                return _entries.GetRange(_entries.Count - count, count).ToArray();
            }
        }

        public static IReadOnlyList<string> All()
        {
            lock (_sync) return _entries.ToArray();
        }

        public static bool Contains(string fragment)
        {
            if (string.IsNullOrEmpty(fragment))
                return false;

            lock (_sync)
                return _entries.Any(line => line.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }

        public static void Clear()
        {
            lock (_sync) _entries.Clear();
        }
    }

    public class ClusterException : Exception
    {
        public ClusterException(string message) : base(message) { }
    }
}
