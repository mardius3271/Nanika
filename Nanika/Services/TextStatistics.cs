using System.Globalization;

namespace Nanika.Services
{
    internal readonly record struct TextStatistics(int Characters, int WithoutWhitespace, int Words, int Lines)
    {
        public static TextStatistics Count(string text)
        {
            // Treat Windows and Unix line endings identically, and count visible grapheme clusters.
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            int characters = 0, compact = 0, words = 0, lines = text.Length == 0 ? 0 : 1;
            bool inWord = false;
            var elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                string element = elements.GetTextElement();
                bool whitespace = char.IsWhiteSpace(element, 0);
                characters++;
                if (!whitespace) compact++;
                if (!whitespace && !inWord) words++;
                inWord = !whitespace;
                if (element == "\n") lines++;
            }
            return new(characters, compact, words, lines);
        }
    }
}
