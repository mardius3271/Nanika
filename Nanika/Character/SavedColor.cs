using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Nanika.Character
{
    public sealed class SavedColor
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string Group { get; set; } = "기본";
        public string Hex { get; set; } = "#000000";
        public static bool IsHex(string? value) => value != null && Regex.IsMatch(value, @"\A#[0-9a-fA-F]{6}\z");
        public static string FromColorRef(uint value) => $"#{value & 255:X2}{(value >> 8) & 255:X2}{(value >> 16) & 255:X2}";
        public static void ValidateAll(List<SavedColor> colors)
        {
            if (colors == null || colors.Count > 300) throw new InvalidDataException("색상은 최대 300개까지 저장할 수 있습니다.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var color in colors)
                if (color == null || !Guid.TryParse(color.Id, out _) || !ids.Add(color.Id) ||
                    string.IsNullOrWhiteSpace(color.Name) || color.Name.Length > 80 ||
                    string.IsNullOrWhiteSpace(color.Group) || color.Group.Length > 40 || !IsHex(color.Hex))
                    throw new InvalidDataException("이름은 1~80자, 분류는 1~40자, 색상은 #RRGGBB 형식으로 입력해 주세요.");
        }
    }
}
