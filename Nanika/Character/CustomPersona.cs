using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nanika.Character
{
    public sealed class CustomPersona
    {
        public string Id { get; set; } = "custom-" + Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "새 성격";
        public string BaseStyle { get; set; } = "neutral";
        public string Role { get; set; } = "";
        public string Personality { get; set; } = "";
        public string Preferences { get; set; } = "";
        public string SpeechStyle { get; set; } = "";
        public Dictionary<string, string> Lines { get; set; } = new();
        public Dictionary<string, List<string>> Alternatives { get; set; } = new();
        public Dictionary<string, string> Expressions { get; set; } = new();
        public List<CustomChatRule> ChatRules { get; set; } = new();
        private readonly Dictionary<string, int> lastChoices = new();
        public static readonly string[] ExpressionIds = { "normal", "happy", "shy", "sigh", "surprised" };

        public static readonly (string Key, string Label)[] Scenarios =
        {
            ("OnBoot", "시작 인사"), ("OnHeadPat", "머리 쓰다듬기"),
            ("OnBodyClick", "몸 클릭"), ("OnBodyClickCombo", "연속 클릭"),
            ("OnIdle", "잠시 조용할 때"), ("OnAutoTalk", "혼잣말"),
            ("choice.taste.prompt", "취향 질문"), ("choice.taste.0", "취향 첫 번째 답변"),
            ("choice.taste.1", "취향 두 번째 답변"),
            ("choice.chat.prompt", "수다 질문"), ("choice.chat.0", "수다 수락"), ("choice.chat.1", "수다 다음에"),
            ("choice.mood.prompt", "기분 질문"), ("choice.mood.0", "괜찮다는 답에 반응"), ("choice.mood.1", "지쳤다는 답에 반응"),
            ("choice.rest.prompt", "쉬기 질문"), ("choice.rest.0", "같이 쉬기 반응"), ("choice.rest.1", "더 일하기 반응"),
            ("choice.pastime.prompt", "소일거리 질문"), ("choice.pastime.0", "소일거리 첫 번째 답변"), ("choice.pastime.1", "소일거리 두 번째 답변")
        };

        public CustomPersona Copy() => new()
        {
            Id = Id, Name = Name, BaseStyle = BaseStyle, Role = Role,
            Personality = Personality, Preferences = Preferences, SpeechStyle = SpeechStyle,
            Lines = new Dictionary<string, string>(Lines),
            Alternatives = Alternatives.ToDictionary(p => p.Key, p => new List<string>(p.Value)),
            Expressions = new Dictionary<string, string>(Expressions),
            ChatRules = ChatRules.Select(rule => rule.Copy()).ToList()
        };

        public void Validate()
        {
            if (ChatRules == null || ChatRules.Count > 20) throw new InvalidDataException("맞춤 응답은 최대 20개입니다.");
            var triggers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in ChatRules)
            {
                if (rule == null) throw new InvalidDataException("비어 있는 맞춤 응답 항목입니다.");
                rule.Validate();
                foreach (string input in rule.Inputs())
                    if (!triggers.Add(CustomChatRule.Normalize(input))) throw new InvalidDataException($"다른 맞춤 응답에도 등록된 표현입니다: {input}");
            }
            if (Id == null || !Id.StartsWith("custom-", StringComparison.Ordinal) ||
                !Guid.TryParseExact(Id[7..], "N", out _) || !ChoiceConversationState.Supports(BaseStyle))
                throw new InvalidDataException("성격 ID 또는 복제 원본이 올바르지 않습니다.");
            if (string.IsNullOrWhiteSpace(Name) || Name.Length > 40)
                throw new InvalidDataException("성격 이름은 1~40자로 입력해 주세요.");
            if (new[] { Role, Personality, Preferences, SpeechStyle }.Any(s => s == null || s.Length > 1000))
                throw new InvalidDataException("설명 항목은 각각 1000자 이내로 입력해 주세요.");
            if (Lines == null || Lines.Count > Scenarios.Length || Lines.Any(p =>
                !Scenarios.Any(s => s.Key == p.Key) || p.Value == null || p.Value.Length > 500))
                throw new InvalidDataException("상황별 대사는 각각 500자 이내여야 합니다.");
            if (Alternatives == null || Alternatives.Count > Scenarios.Length || Alternatives.Any(p =>
                !Scenarios.Any(s => s.Key == p.Key) || p.Value == null || p.Value.Count is < 1 or > 5 ||
                p.Value.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 500)))
                throw new InvalidDataException("대사 후보는 상황마다 최대 5개, 각 1~500자로 입력해 주세요.");
            if (Expressions == null || Expressions.Count > Scenarios.Length || Expressions.Any(p =>
                !Scenarios.Any(s => s.Key == p.Key && !s.Key.StartsWith("choice.", StringComparison.Ordinal)) || !ExpressionIds.Contains(p.Value)))
                throw new InvalidDataException("지원하지 않는 상황 또는 표정입니다.");
        }

        public IReadOnlyList<string> Candidates(string key) => Alternatives.TryGetValue(key, out var values) ? values :
            Lines.TryGetValue(key, out var line) && !string.IsNullOrWhiteSpace(line) ? new[] { line } : Array.Empty<string>();

        public string? Line(string key)
        {
            var candidates = Candidates(key);
            if (candidates.Count == 0) return null;
            var available = Enumerable.Range(0, candidates.Count).Where(i =>
                !lastChoices.TryGetValue(key, out int last) || last >= candidates.Count || candidates[i] != candidates[last]).ToArray();
            int selected = available.Length == 0 ? 0 : available[Random.Shared.Next(available.Length)];
            lastChoices[key] = selected;
            return candidates[selected];
        }

        public string Expression(string key) => Expressions.TryGetValue(key, out var value) ? value : "normal";
        public CustomChatRule? MatchChat(string text) => ChatRules.FirstOrDefault(rule => rule.Matches(text));

        public string EditorText(string key) => string.Join("\n---\n", Candidates(key).Select(value =>
            string.Join("\n", value.Replace("\r\n", "\n").Split('\n').Select(line =>
                line == "---" || line.StartsWith("\\", StringComparison.Ordinal) ? "\\" + line : line))));

        public void SetEditorText(string key, string text)
        {
            var values = text.Replace("\r\n", "\n").Split("\n---\n", StringSplitOptions.None)
                .Select(s => string.Join("\n", s.Split('\n').Select(line =>
                    line == "\\---" || line.StartsWith("\\\\", StringComparison.Ordinal) ? line[1..] : line)).Trim())
                .Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).ToList();
            if (values.Count > 5 || values.Any(s => s.Length > 500))
                throw new InvalidDataException("대사 후보는 최대 5개이며 각 500자 이내여야 합니다.");
            Lines[key] = values.FirstOrDefault() ?? "";
            if (values.Count > 1) Alternatives[key] = values;
            else Alternatives.Remove(key);
            lastChoices.Remove(key);
        }
    }
}
