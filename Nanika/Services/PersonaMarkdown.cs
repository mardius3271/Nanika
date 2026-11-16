using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Nanika.Character;

namespace Nanika.Services
{
    internal static class PersonaMarkdown
    {
        private const string Header = "# Nanika Persona v1";
        public static string Export(CustomPersona persona)
        {
            persona.Validate();
            var output = new StringBuilder(Header + "\n\n각 항목의 코드 블록 안을 편집하세요. 제목의 영문 키와 구분 기호는 유지하세요.\n대사 번호는 1부터 연속으로 최대 5개입니다. 빈 대사는 원본을 따릅니다.\n설명만으로 오프라인 대사를 자동 생성하지는 않습니다.\n\n");
            void Block(string key, string label, string value)
            {
                value = value.Replace("\r\n", "\n");
                int longest = Regex.Matches(value, "`+").Cast<Match>().Select(m => m.Length).DefaultIfEmpty(0).Max();
                string fence = new('`', Math.Max(3, longest + 1));
                output.Append("## ").Append(key).Append(" — ").Append(label).Append('\n')
                    .Append(fence).Append('\n').Append(value).Append('\n').Append(fence).Append("\n\n");
            }
            Block("Name", "이름", persona.Name);
            Block("BaseStyle", "원본: neutral / tsundere / littleSister / roliBaba", persona.BaseStyle);
            Block("Role", "역할과 호칭", persona.Role);
            Block("Personality", "성격", persona.Personality);
            Block("Preferences", "취향", persona.Preferences);
            Block("SpeechStyle", "말투와 말버릇", persona.SpeechStyle);
            foreach (var (key, label) in CustomPersona.Scenarios)
            {
                var candidates = persona.Candidates(key);
                for (int i = 0; i < Math.Max(1, candidates.Count); i++)
                    Block($"Line/{key}/{i + 1}", label, candidates.Count == 0 ? "" : candidates[i]);
                if (!key.StartsWith("choice.", StringComparison.Ordinal))
                    Block("Expression/" + key, "표정: normal / happy / shy / sigh / surprised", persona.Expression(key));
            }
            for (int i = 0; i < persona.ChatRules.Count; i++)
            {
                Block($"Chat/{i + 1}/Trigger", "맞춤 응답 입력 문장", persona.ChatRules[i].Trigger);
                if (persona.ChatRules[i].Aliases.Count > 0)
                    Block($"Chat/{i + 1}/Aliases", "추가 표현: 한 줄에 하나, 최대 9개", string.Join("\n", persona.ChatRules[i].Aliases));
                Block($"Chat/{i + 1}/Reply", "맞춤 답변", persona.ChatRules[i].Reply);
                Block($"Chat/{i + 1}/Expression", "맞춤 답변 표정", persona.ChatRules[i].Expression);
                for (int answer = 0; answer < persona.ChatRules[i].AdditionalAnswers.Count; answer++)
                {
                    var option = persona.ChatRules[i].AdditionalAnswers[answer];
                    Block($"Chat/{i + 1}/Answer/{answer + 1}/Reply", "추가 답변 후보", option.Reply);
                    Block($"Chat/{i + 1}/Answer/{answer + 1}/Expression", "추가 후보 표정", option.Expression);
                }
            }
            return output.ToString();
        }

        public static CustomPersona Import(string text)
        {
            string[] lines = text.Replace("\r\n", "\n").TrimStart('\uFEFF').Split('\n');
            if (lines.Length == 0 || lines[0] != Header) throw new InvalidDataException("나니카 성격 Markdown v1 파일이 아닙니다.");
            var blocks = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 1; i < lines.Length; i++)
            {
                if (!lines[i].StartsWith("## ", StringComparison.Ordinal))
                {
                    if (string.IsNullOrWhiteSpace(lines[i]) || lines[i] is
                        "각 항목의 코드 블록 안을 편집하세요. 제목의 영문 키와 구분 기호는 유지하세요." or
                        "대사 번호는 1부터 연속으로 최대 5개입니다. 빈 대사는 원본을 따릅니다." or
                        "설명만으로 오프라인 대사를 자동 생성하지는 않습니다.") continue;
                    throw new InvalidDataException($"{i + 1}행: 항목 제목 또는 코드 블록 형식을 확인해 주세요.");
                }
                string key = lines[i][3..].Split(" — ", 2, StringSplitOptions.None)[0].Trim();
                while (++i < lines.Length && string.IsNullOrWhiteSpace(lines[i])) { }
                if (i >= lines.Length || lines[i].Length < 3 || lines[i].Any(c => c != '`'))
                    throw new InvalidDataException($"{key}: 코드 블록 시작 구분 기호가 없습니다.");
                string fence = lines[i];
                var content = new List<string>();
                while (++i < lines.Length && lines[i] != fence) content.Add(lines[i]);
                if (i == lines.Length || !blocks.TryAdd(key, string.Join("\n", content)))
                    throw new InvalidDataException($"{key}: 닫히지 않은 코드 블록 또는 중복 항목입니다.");
            }
            string Take(string key)
            {
                if (!blocks.Remove(key, out string? value)) throw new InvalidDataException($"필수 항목 {key}가 없습니다.");
                return value;
            }
            var persona = new CustomPersona
            {
                Name = Take("Name"), BaseStyle = Take("BaseStyle"), Role = Take("Role"),
                Personality = Take("Personality"), Preferences = Take("Preferences"), SpeechStyle = Take("SpeechStyle")
            };
            foreach (var (key, _) in CustomPersona.Scenarios)
            {
                var candidates = new List<string>();
                bool gap = false;
                for (int number = 1; number <= 5; number++)
                {
                    if (!blocks.Remove($"Line/{key}/{number}", out string? value)) { gap = true; continue; }
                    if (gap) throw new InvalidDataException($"{key}: 대사 번호는 1부터 연속이어야 합니다.");
                    if (!string.IsNullOrWhiteSpace(value)) candidates.Add(value);
                }
                if (candidates.Count > 0)
                {
                    persona.Lines[key] = candidates[0];
                    if (candidates.Count > 1) persona.Alternatives[key] = candidates;
                }
                if (blocks.Remove("Expression/" + key, out string? expression)) persona.Expressions[key] = expression;
            }
            bool chatGap = false;
            for (int number = 1; number <= 20; number++)
            {
                if (!blocks.Remove($"Chat/{number}/Trigger", out string? trigger)) { chatGap = true; continue; }
                if (chatGap) throw new InvalidDataException("맞춤 응답 번호는 1부터 연속이어야 합니다.");
                var aliases = blocks.Remove($"Chat/{number}/Aliases", out string? aliasText)
                    ? CustomChatRule.ParseAliases(aliasText) : new List<string>();
                var rule = new CustomChatRule { Trigger = trigger, Aliases = aliases,
                    Reply = Take($"Chat/{number}/Reply"), Expression = Take($"Chat/{number}/Expression") };
                bool answerGap = false;
                for (int answer = 1; answer <= 4; answer++)
                {
                    if (!blocks.Remove($"Chat/{number}/Answer/{answer}/Reply", out string? reply)) { answerGap = true; continue; }
                    if (answerGap) throw new InvalidDataException("추가 답변 번호는 1부터 연속이어야 합니다.");
                    rule.AdditionalAnswers.Add(new CustomChatAnswer { Reply = reply, Expression = Take($"Chat/{number}/Answer/{answer}/Expression") });
                }
                persona.ChatRules.Add(rule);
            }
            if (blocks.Count > 0) throw new InvalidDataException("알 수 없는 항목 또는 지원 범위를 넘는 대사 번호: " + blocks.Keys.First());
            persona.Validate();
            return persona;
        }
    }
}
