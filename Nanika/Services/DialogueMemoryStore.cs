using System;
using System.IO;
using System.Text.Json;
using Nanika.Character;

namespace Nanika.Services
{
    internal static class DialogueMemoryStore
    {
        public static DialogueMemory Load(string path, string? legacyPath = null)
        {
            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (FileNotFoundException)
            {
                return legacyPath == null ? new DialogueMemory() : Load(legacyPath);
            }
            catch (DirectoryNotFoundException)
            {
                return legacyPath == null ? new DialogueMemory() : Load(legacyPath);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new IOException($"저장 데이터를 읽지 못했어요. 파일 사용 여부와 접근 권한을 확인해 주세요.\n{path}\n기존 파일은 덮어쓰지 않았어요.", ex);
            }

            try
            {
                DialogueMemory memory = JsonSerializer.Deserialize<DialogueMemory>(json)
                    ?? throw new JsonException("저장 데이터가 null입니다.");
                memory.History ??= new();
                memory.PlannerItems ??= new();
                memory.CharacterImagePaths ??= new();
                memory.Programs ??= new();
                memory.WorkNotes ??= new();
                memory.SavedColors ??= new();
                memory.RecentReferenceImages ??= new();
                if (memory.RecentReferenceImages.Count > 10 || memory.RecentReferenceImages.Exists(p => string.IsNullOrWhiteSpace(p)))
                    throw new JsonException("최근 참고 이미지 목록이 올바르지 않습니다.");
                try { SavedColor.ValidateAll(memory.SavedColors); }
                catch (InvalidDataException ex) { throw new JsonException(ex.Message, ex); }
                try { WorkNote.ValidateAll(memory.WorkNotes); }
                catch (InvalidDataException ex) { throw new JsonException(ex.Message, ex); }
                try { RegisteredProgram.ValidateAll(memory.Programs); }
                catch (ArgumentException ex) { throw new JsonException(ex.Message, ex); }
                catch (InvalidDataException ex) { throw new JsonException(ex.Message, ex); }
                memory.CustomPersonas ??= new();
                if (memory.CustomPersonas.Count > 20) throw new JsonException("사용자 성격은 최대 20개입니다.");
                var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                foreach (CustomPersona persona in memory.CustomPersonas)
                {
                    if (persona == null) throw new JsonException("사용자 성격이 비어 있습니다.");
                    try { persona.Validate(); }
                    catch (InvalidDataException ex) { throw new JsonException(ex.Message, ex); }
                    if (!ids.Add(persona.Id)) throw new JsonException("사용자 성격 ID가 중복되었습니다.");
                }
                if (memory.DialogueStyle?.StartsWith("custom-", StringComparison.Ordinal) == true && !ids.Contains(memory.DialogueStyle))
                    throw new JsonException("선택한 사용자 성격이 없습니다.");
                foreach (DialogueRecord record in memory.History)
                {
                    if (record == null || record.Dialogue == null)
                        throw new JsonException("대화 기록에 비어 있는 항목 또는 대사가 있습니다.");
                }
                foreach (PlannerItem item in memory.PlannerItems)
                {
                    if (item == null || item.Title == null)
                        throw new JsonException("일정에 비어 있는 항목 또는 제목이 있습니다.");
                }
                return memory;
            }
            catch (JsonException ex)
            {
                // 기본값으로 시작하면 생성자에서 원본을 즉시 덮어쓰므로 시작을 중단합니다.
                throw new InvalidDataException($"저장 데이터 형식이 올바르지 않아요. 파일을 백업한 뒤 내용을 확인해 주세요.\n{path}\n기존 파일은 덮어쓰지 않았어요.", ex);
            }
        }
    }
}
