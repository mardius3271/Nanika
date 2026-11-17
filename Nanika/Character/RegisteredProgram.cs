using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nanika.Character
{
    public sealed class RegisteredProgram
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public List<string> Commands { get; set; } = new();
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Name) || Name.Length > 60 || string.IsNullOrWhiteSpace(Path) ||
                !System.IO.Path.IsPathFullyQualified(Path) ||
                !(System.IO.Path.GetExtension(Path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                  System.IO.Path.GetExtension(Path).Equals(".lnk", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("이름과 실행 파일(.exe) 또는 바로가기(.lnk)의 전체 경로가 필요합니다.");
            if (Commands == null || Commands.Count is < 1 or > 10 || Commands.Any(c => string.IsNullOrWhiteSpace(c) || c.Length > 100 || CustomChatRule.Normalize(c).Length == 0))
                throw new InvalidDataException("실행 문장은 1~100자로 1~10개 등록해 주세요.");
        }
        public bool Matches(string text) => text.Length <= 100 && Commands.Any(c => CustomChatRule.Normalize(c) == CustomChatRule.Normalize(text));
        public static void ValidateAll(List<RegisteredProgram> programs)
        {
            if (programs == null || programs.Count > 30) throw new InvalidDataException("프로그램은 최대 30개입니다.");
            var commands = new HashSet<string>();
            foreach (var program in programs)
            {
                if (program == null) throw new InvalidDataException("빈 프로그램 항목입니다.");
                program.Validate();
                foreach (string command in program.Commands)
                    if (!commands.Add(CustomChatRule.Normalize(command))) throw new InvalidDataException("중복 실행 문장: " + command);
            }
        }
    }
}
