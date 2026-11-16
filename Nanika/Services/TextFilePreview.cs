using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Nanika.Services
{
    internal static class TextFilePreview
    {
        internal const int MaximumCharactersRead = 65536;
        private const int MaximumLines = 5;
        private const int MaximumLineLength = 180;

        public static string Read(TextReader reader)
        {
            var lines = new List<string>();
            int consumed = 0;
            while (lines.Count < MaximumLines && consumed < MaximumCharactersRead && reader.Peek() >= 0)
            {
                var line = new StringBuilder();
                bool truncated = false;
                bool ended = false;
                while (consumed < MaximumCharactersRead)
                {
                    int value = reader.Read();
                    if (value < 0) { ended = true; break; }
                    consumed++;
                    char character = (char)value;
                    if (character == '\r' || character == '\n')
                    {
                        if (character == '\r' && consumed < MaximumCharactersRead && reader.Peek() == '\n')
                        {
                            reader.Read();
                            consumed++;
                        }
                        ended = true;
                        break;
                    }
                    if (line.Length < MaximumLineLength)
                        line.Append(character);
                    else
                        truncated = true;
                }
                if (!ended) truncated = true;
                if (truncated)
                {
                    // UTF-16 서로게이트 쌍 중 앞부분만 표시하지 않습니다.
                    if (line.Length > 0 && char.IsHighSurrogate(line[line.Length - 1]))
                        line.Length--;
                    line.Append('…');
                }
                lines.Add(line.ToString());
            }
            return string.Join(Environment.NewLine, lines);
        }
    }
}
