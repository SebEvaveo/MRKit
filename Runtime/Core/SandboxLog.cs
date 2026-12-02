using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Evaveo.MRKit.Core
{
    /// <summary>
    /// Tiny in-memory log the sandbox panel renders on screen.
    /// <para>
    /// Everything also goes through <see cref="Debug.Log"/> so the same flow is readable over
    /// <c>adb logcat -s Unity</c> while the headset is on someone's head and the panel is not.
    /// </para>
    /// </summary>
    public static class SandboxLog
    {
        public const int k_MaxLines = 200;

        static readonly List<string> s_Lines = new List<string>(k_MaxLines);
        static readonly StringBuilder s_Builder = new StringBuilder();

        /// <summary>Raised whenever a line is added or the log is cleared, so the UI can refresh.</summary>
        public static event Action Changed;

        public static void Info(string message) => Append("INFO", message, false);

        public static void Ok(string message) => Append("OK", message, false);

        public static void Warn(string message) => Append("WARN", message, false);

        public static void Error(string message) => Append("FAIL", message, true);

        static void Append(string level, string message, bool isError)
        {
            var line = $"[{DateTime.Now:HH:mm:ss}] {level,-4} {message}";

            lock (s_Lines)
            {
                if (s_Lines.Count >= k_MaxLines)
                    s_Lines.RemoveAt(0);
                s_Lines.Add(line);
            }

            if (isError)
                Debug.LogError($"[SANDBOX] {line}");
            else
                Debug.Log($"[SANDBOX] {line}");

            Changed?.Invoke();
        }

        public static void Clear()
        {
            lock (s_Lines)
                s_Lines.Clear();

            Debug.Log("[SANDBOX] log cleared");
            Changed?.Invoke();
        }

        /// <summary>The whole log as one string, newest last.</summary>
        public static string GetText()
        {
            lock (s_Lines)
            {
                s_Builder.Clear();
                for (var i = 0; i < s_Lines.Count; i++)
                    s_Builder.AppendLine(s_Lines[i]);
                return s_Builder.ToString();
            }
        }

        /// <summary>The last <paramref name="count"/> lines, for a panel that cannot show them all.</summary>
        public static string GetTail(int count)
        {
            lock (s_Lines)
            {
                s_Builder.Clear();
                var start = Mathf.Max(0, s_Lines.Count - count);
                for (var i = start; i < s_Lines.Count; i++)
                    s_Builder.AppendLine(s_Lines[i]);
                return s_Builder.ToString();
            }
        }
    }
}
