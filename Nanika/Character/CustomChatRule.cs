using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nanika.Character
{
    public sealed class CustomChatAnswer
    {
        public string Reply { get; set; } = "";
        public string Expression { get; set; } = "normal";
        public CustomChatAnswer Copy() => new() { Reply = Reply, Expression = Expression };
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Reply) || Reply.Length > 500 || !CustomPersona.ExpressionIds.Contains(Expression))
                throw new InvalidDataException("답변 후보는 1~500자와 지원하는 표정이 필요합니다.");
        }
    }
    public sealed class CustomChatRule
    {
        public string Trigger { get; set; } = "";
        public List<string> Aliases { get; set; } = new();
        public string Reply { get; set; } = "";
        public string Expression { get; set; } = "normal";
        public List<CustomChatAnswer> AdditionalAnswers { get; set; } = new();
        private string? lastReply;
        public IEnumerable<CustomChatAnswer> Answers() => new[] { new CustomChatAnswer { Reply = Reply, Expression = Expression } }.Concat(AdditionalAnswers);
        public CustomChatAnswer ChooseAnswer()
        {
            var answers = Answers().ToArray();
            var available = answers.Where(answer => answer.Reply != lastReply).ToArray();
            var selected = available.Length > 0 ? available[Random.Shared.Next(available.Length)] : answers[Random.Shared.Next(answers.Length)];
            lastReply = selected.Reply;
            return selected.Copy();
        }
        public static string Normalize(string text) => string.Concat(text.Trim().TrimEnd('.', '!', '?', '。', '！', '？')
            .Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        public void Validate()
        {
            if (AdditionalAnswers == null || AdditionalAnswers.Count > 4) throw new InvalidDataException("추가 답변 후보는 최대 4개입니다. 기본 답변을 포함하여 5개까지 가능합니다.");
            foreach (var answer in AdditionalAnswers)
            {
                if (answer == null) throw new InvalidDataException("비어 있는 답변 후보입니다.");
                answer.Validate();
            }
            if (Trigger == null || Trigger.Length > 100 || Normalize(Trigger).Length == 0 ||
                string.IsNullOrWhiteSpace(Reply) || Reply.Length > 500 || !CustomPersona.ExpressionIds.Contains(Expression))
                throw new InvalidDataException("맞춤 응답은 입력 문장 1~100자, 답변 1~500자와 지원하는 표정이 필요합니다.");
            if (Aliases == null || Aliases.Count > 9 || Aliases.Any(alias => alias == null || alias.Length > 100 ||
                alias.Contains('\n') || alias.Contains('\r') || Normalize(alias).Length == 0))
                throw new InvalidDataException("추가 표현은 최대 9개이며, 각 1~100자로 한 줄에 하나씩 입력해 주세요.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string input in Inputs())
                if (!seen.Add(Normalize(input))) throw new InvalidDataException($"같은 응답에 중복된 표현이 있습니다: {input}");
        }
        public IEnumerable<string> Inputs() => new[] { Trigger }.Concat(Aliases);
        public static List<string> ParseAliases(string text) => text.Replace("\r\n", "\n").Split('\n')
            .Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        public bool Matches(string text)
        {
            if (text.Length > 100) return false;
            string normalized = Normalize(text);
            return Inputs().Any(input => Normalize(input) == normalized);
        }
        public CustomChatRule Copy() => new() { Trigger = Trigger, Aliases = new List<string>(Aliases), Reply = Reply, Expression = Expression,
            AdditionalAnswers = AdditionalAnswers.Select(answer => answer.Copy()).ToList() };
    }
}
