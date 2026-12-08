using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Core
{
    /// <summary>
    /// Undo / redo by JSON snapshots of a whole state (Kit, from Glade 2026-12-08): fine for states of a few kilobytes
    /// (a <see cref="JsonUtility"/>-serialisable class). A one-shot change goes through <see cref="Commit"/>; a gesture
    /// (a stroke, a handle drag) through <see cref="Begin"/>, any number of <see cref="Live"/>, then <see cref="End"/>:
    /// one undo step. A change that leaves the state identical makes no step.
    /// </summary>
    public class SnapshotHistory<T> where T : class, new()
    {
        readonly List<string> m_Undo = new();
        readonly List<string> m_Redo = new();
        readonly int m_Limit;
        string m_Pending;

        /// <param name="limit">Undo steps kept (the oldest go first).</param>
        public SnapshotHistory(int limit = 100) => m_Limit = Mathf.Max(1, limit);

        public T State { get; private set; } = new();

        public bool InGesture => m_Pending != null;
        public bool CanUndo => m_Undo.Count > 0 && !InGesture;
        public bool CanRedo => m_Redo.Count > 0 && !InGesture;

        /// <summary>Raised after every change of <see cref="State"/>, live ones included.</summary>
        public event Action Changed;

        static string Save(T state) => JsonUtility.ToJson(state);

        static T Load(string json) => JsonUtility.FromJson<T>(json) ?? new T();

        public void Commit(Action<T> change)
        {
            if (InGesture)
                End();
            var before = Save(State);
            change(State);
            if (Save(State) == before)
                return;
            Push(m_Undo, before);
            m_Redo.Clear();
            Changed?.Invoke();
        }

        public void Begin()
        {
            if (InGesture)
                End();
            m_Pending = Save(State);
        }

        public void Live(Action<T> change)
        {
            if (!InGesture)
                Begin();
            change(State);
            Changed?.Invoke();
        }

        /// <summary>Closes the gesture: one undo step, or none when nothing changed.</summary>
        public void End()
        {
            if (!InGesture)
                return;
            var before = m_Pending;
            m_Pending = null;
            if (Save(State) == before)
                return;
            Push(m_Undo, before);
            m_Redo.Clear();
        }

        /// <summary>Drops the gesture and puts the state back as it was before it.</summary>
        public void Cancel()
        {
            if (!InGesture)
                return;
            State = Load(m_Pending);
            m_Pending = null;
            Changed?.Invoke();
        }

        public bool Undo() => Step(m_Undo, m_Redo);

        public bool Redo() => Step(m_Redo, m_Undo);

        bool Step(List<string> from, List<string> to)
        {
            if (from.Count == 0 || InGesture)
                return false;
            Push(to, Save(State));
            State = Load(from[^1]);
            from.RemoveAt(from.Count - 1);
            Changed?.Invoke();
            return true;
        }

        void Push(List<string> stack, string snapshot)
        {
            stack.Add(snapshot);
            if (stack.Count > m_Limit)
                stack.RemoveAt(0);
        }
    }
}
