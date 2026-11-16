using System;
using System.Linq;

namespace Nanika.Character
{
    internal sealed class ChoiceConversationState
    {
        private readonly TimeProvider clock;
        private long lastOffered;
        private long opened;
        private bool offered;
        private int nextTopic;
        private static readonly string[] Topics = { "rest", "mood", "chat", "taste", "pastime" };
        private string? pendingTopic;
        private string? pendingStyle;
        private readonly long started;
        public ChoiceConversationState(TimeProvider? clock = null)
        {
            this.clock = clock ?? TimeProvider.System;
            started = this.clock.GetTimestamp();
        }
        public bool IsDue => clock.GetElapsedTime(offered ? lastOffered : started) >=
            TimeSpan.FromMinutes(offered ? 15 : 5);
        public static bool Supports(string style) => style is "tsundere" or "neutral" or "littleSister" or "roliBaba";
        public string NextTopic => Topics[nextTopic];
        public bool HasPendingFor(string style) => pendingTopic != null && pendingStyle == style &&
            clock.GetElapsedTime(opened) < TimeSpan.FromSeconds(30);

        public static int? MatchText(string text, string first, string second)
        {
            if (text.Length > 80) return null;
            static string Normalize(string value) => string.Concat(value.Trim().TrimEnd('.', '!', '。', '！')
                .Where(c => !char.IsWhiteSpace(c)));
            string input = Normalize(text);
            if (input.Length == 0) return null;
            bool Matches(string label)
            {
                string normalized = Normalize(label);
                return input == normalized || (normalized switch
                {
                    "25분집중시작" => input == "25분",
                    "50분집중시작" => input == "50분",
                    "5분휴식시작" => input == "5분",
                    "현재날씨" => input is "현재" or "지금",
                    "내일날씨" => input == "내일",
                    "일정목록" => input == "목록",
                    _ => false
                });
            }
            if (Matches(first) || input is "첫번째" or "첫번째답변") return 0;
            if (Matches(second) || input is "두번째" or "두번째답변") return 1;
            return null;
        }
        public static string? FollowUpFor(string replyKey) => replyKey switch
        {
            "choice.rest.0" => "restPlan",
            "choice.mood.1" => "carePlan",
            "choice.chat.0" => "chatPlan",
            "choice.chatPlan.0" => "taste",
            "choice.chatPlan.1" => "pastime",
            _ => null
        };
        public string Begin(string style, string? topic = null)
        {
            if (!Supports(style)) throw new ArgumentException("Unknown persona", nameof(style));
            int index = topic == null ? nextTopic : Array.IndexOf(Topics, topic);
            if (index < 0 && topic is not ("restPlan" or "carePlan" or "chatPlan" or "focusPlan" or "weatherMenu" or "plannerMenu" or "timerRunning" or "timerPaused" or "customTimer"))
                throw new ArgumentException("Unknown topic", nameof(topic));
            pendingTopic = index < 0 ? topic! : Topics[index];
            if (index >= 0) nextTopic = (index + 1) % Topics.Length;
            pendingStyle = style;
            lastOffered = opened = clock.GetTimestamp();
            offered = true;
            return pendingTopic;
        }
        public string? Choose(int option, string style)
        {
            string? topic = pendingTopic;
            bool valid = option is 0 or 1 && pendingStyle == style &&
                clock.GetElapsedTime(opened) < TimeSpan.FromSeconds(30);
            Cancel();
            return valid && topic != null ? $"choice.{topic}.{option}" : null;
        }
        public void Cancel() { pendingTopic = null; pendingStyle = null; }
    }
}
