using System;
using System.Text.RegularExpressions;

namespace Nanika.Services
{
    internal readonly record struct TimerConversationRequest(int Minutes, bool IsBreak)
    {
        // Zero minutes identifies a recognized command with an invalid duration.
        public static TimerConversationRequest? Parse(string text)
        {
            if (text.Length > 80) return null;
            var match = Regex.Match(text.Trim(), @"^(집중|휴식)\s*([+-]?[0-9.]+)\s*분(?:\s*(?:시작|시작해줘|시작해 줘))?[!！。]?$",
                RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (!match.Success) return null;
            FocusTimer.TryParseMinutes(match.Groups[2].Value, out int minutes);
            return new(minutes, match.Groups[1].Value == "휴식");
        }

        public bool CanStart(int expectedVersion, int currentVersion, FocusTimerState state, bool pendingNotice) =>
            Minutes is >= 1 and <= 1440 && expectedVersion == currentVersion && !pendingNotice &&
            state is FocusTimerState.Idle or FocusTimerState.Finished;
    }
}
