using System;
using System.Text.RegularExpressions;

namespace Nanika.Services
{
    internal static class WeatherCommandParser
    {
        private static readonly Regex Pattern = new(
            @"^(?:(?<period>오늘|내일|주간|이번\s*주)\s*)?(?:(?<city>[^\s]+(?:\s+[^\s]+)*)\s+)?날씨(?:\s+(?<tail>.+))?$",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        public static string? Normalize(string input)
        {
            if (input.Length > 200) return null;
            string text = Regex.Replace(input.Trim().TrimEnd('.', '!', '?', '。', '！', '？'), @"\s+", " ");
            foreach (string ending in new[] { "알려 주세요", "알려주세요", "알려 줘요", "알려줘요", "알려 줘", "알려줘", "어때요", "어때" })
            {
                if (!text.EndsWith(ending, StringComparison.Ordinal)) continue;
                text = text[..^ending.Length].TrimEnd();
                break;
            }
            Match match = Pattern.Match(text);
            if (!match.Success) return null;
            string city = match.Groups["city"].Value;
            string tail = match.Groups["tail"].Value;
            if (city.Length > 0 && tail.Length > 0) return null;
            city = city.Length > 0 ? city : tail;
            string period = match.Groups["period"].Value.Replace(" ", "");
            foreach (string word in new[] { "오늘", "내일", "주간", "이번 주", "이번주" })
            {
                if (city == word || city.StartsWith(word + " ", StringComparison.Ordinal) || city.EndsWith(" " + word, StringComparison.Ordinal))
                {
                    if (period.Length > 0) return null;
                    period = word.Replace(" ", "");
                    city = city == word ? "" : city.StartsWith(word + " ", StringComparison.Ordinal)
                        ? city[(word.Length + 1)..] : city[..^(word.Length + 1)];
                    break;
                }
            }
            if (city.EndsWith("의", StringComparison.Ordinal)) city = city[..^1];
            // 문장 전체를 지역으로 보내지 않도록 명령의 지역 자리만 허용합니다.
            if (city.Length > 60 || (city.Length > 0 && !Regex.IsMatch(city, @"^[\p{L}\p{N} .'-]+$"))) return null;
            string command = period is "주간" or "이번주" ? "주간 날씨" : period == "내일" ? "날씨 내일" : "날씨";
            return city.Length == 0 ? command : command + " " + city;
        }
    }
}
