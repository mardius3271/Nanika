using System;
using System.Collections.Generic;
using System.IO;

namespace Nanika.Character
{
    public sealed class WorkNote
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Title { get; set; } = "";
        public string Progress { get; set; } = "";
        public string NextStep { get; set; } = "";
        public string ProgramPath { get; set; } = "";
        public bool Completed { get; set; }
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        public static void ValidateAll(List<WorkNote> notes)
        {
            if (notes == null || notes.Count > 100) throw new InvalidDataException("작업 메모는 최대 100개입니다.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var note in notes)
                if (note == null || !Guid.TryParse(note.Id, out _) || !ids.Add(note.Id) ||
                    string.IsNullOrWhiteSpace(note.Title) || note.Title.Length > 80 ||
                    note.Progress == null || note.Progress.Length > 2000 ||
                    note.NextStep == null || note.NextStep.Length > 2000 ||
                    note.ProgramPath == null || note.ProgramPath.Length > 32767)
                    throw new InvalidDataException("작업 이름은 1~80자, 진행 내용과 다음 할 일은 각각 2000자까지입니다. 작업 ID는 고유해야 합니다.");
        }
    }
}
