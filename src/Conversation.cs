using System;
using System.Collections.Generic;

namespace Vega
{
    // Owned by the overlay dispatcher; only completed pairs are retained.
    internal sealed class Conversation
    {
        private const int MaxTurns = 8;
        private const int MaxCharacters = 16000;
        // Each retained pair keeps its saved thread ID, even when appending is disabled.
        private readonly List<Tuple<string, string, Guid?>> turns = new List<Tuple<string, string, Guid?>>();
        private int characters;

        public Conversation Copy()
        {
            var copy = new Conversation();
            copy.turns.AddRange(turns);
            copy.characters = characters;
            return copy;
        }

        public Tuple<string, string>[] Snapshot()
        {
            var snapshot = new Tuple<string, string>[turns.Count];
            for (int i = 0; i < turns.Count; i++) snapshot[i] = Tuple.Create(turns[i].Item1, turns[i].Item2);
            return snapshot;
        }

        public bool ContainsThread(Guid id) { return turns.Exists(turn => turn.Item3 == id); }

        public void Add(string question, string answer, Guid? threadId)
        {
            long length = question.Length + (long)answer.Length;
            if (length > MaxCharacters)
            {
                Clear();
                return;
            }

            turns.Add(Tuple.Create(question, answer, threadId));
            characters += (int)length;
            while (turns.Count > MaxTurns || characters > MaxCharacters)
            {
                var oldest = turns[0];
                characters -= oldest.Item1.Length + oldest.Item2.Length;
                turns.RemoveAt(0);
            }
        }

        public void Clear()
        {
            turns.Clear();
            characters = 0;
        }
    }
}
