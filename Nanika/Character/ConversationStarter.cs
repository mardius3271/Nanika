using System.Linq;

namespace Nanika.Character
{
    internal static class ConversationStarter
    {
        public static string? FindTopic(string text)
        {
            if (text.Length > 80) return null;
            string input = string.Concat(text.Trim().TrimEnd('.', '!', '?', '。', '！', '？').Where(c => !char.IsWhiteSpace(c)));
            return input switch
            {
                "잠깐수다" => "cycle",
                "아까질문" or "선택지다시" or "다시물어봐" => "recall",
                "수다떨자" or "이야기하자" or "대화하자" or "심심해" => "chat",
                "취향이야기" or "뭐좋아해" or "좋아하는게뭐야" => "taste",
                "같이쉬자" or "쉬자" or "휴식도와줘" => "restPlan",
                "집중하자" or "집중도와줘" or "집중타이머" => "focusPlan",
                "타이머도와줘" or "타이머관리" or "타이머상태" => "timerControl",
                "날씨도와줘" or "날씨선택" => "weatherMenu",
                "일정도와줘" or "일정관리" => "plannerMenu",
                _ => null
            };
        }
    }
}
