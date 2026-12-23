using System;
using System.Collections.Generic;

namespace Vega
{
    // Owned by the overlay dispatcher; only completed pairs are retained.
    internal sealed class Conversation
    {
        private const int MaxTurns = 8;
        private const int MaxCharacters = 16000;
        private readonly List<Tuple<string, string>> turns = new List<Tuple<string, string>>();
        private int characters;

        public Tuple<string, string>[] Snapshot() { return turns.ToArray(); }

        public void Add(string question, string answer)
        {
            long length = question.Length + (long)answer.Length;
            if (length > MaxCharacters)
            {
                Clear();
                return;
            }

            turns.Add(Tuple.Create(question, answer));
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
