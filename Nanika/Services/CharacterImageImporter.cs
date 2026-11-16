using System;
using System.Collections.Generic;
using System.IO;
using Nanika.Character;

namespace Nanika.Services
{
    internal static class CharacterImageImporter
    {
        public static bool TryImport(IReadOnlyDictionary<string, string> sources, string folder,
            DialogueMemory memory, Func<bool> save, Action<string>? validate = null)
        {
            var previousPaths = memory.CharacterImagePaths;
            bool saved = false;
            try
            {
                saved = TryCopyAndSave(sources, folder, paths =>
                {
                    var updatedPaths = new Dictionary<string, string>(previousPaths ?? new());
                    foreach (var path in paths) updatedPaths[path.Key] = path.Value;
                    memory.CharacterImagePaths = updatedPaths;
                    return save();
                }, validate);
                return saved;
            }
            finally
            {
                if (!saved) memory.CharacterImagePaths = previousPaths!;
            }
        }

        public static bool TryImportPortrait(string source, string folder, DialogueMemory memory,
            Func<bool> save, Action<string>? validate = null)
        {
            string previousPath = memory.CompactPortraitImagePath;
            bool saved = false;
            try
            {
                saved = TryCopyAndSave(new Dictionary<string, string> { ["portrait"] = source }, folder, paths =>
                {
                    memory.CompactPortraitImagePath = paths["portrait"];
                    return save();
                }, validate);
                return saved;
            }
            finally
            {
                if (!saved) memory.CompactPortraitImagePath = previousPath;
            }
        }

        private static bool TryCopyAndSave(IReadOnlyDictionary<string, string> sources, string folder,
            Func<Dictionary<string, string>, bool> commit, Action<string>? validate)
        {
            if (sources.Count == 0) return false;
            Directory.CreateDirectory(folder);
            var updatedPaths = new Dictionary<string, string>();
            var createdFiles = new List<string>();
            bool saved = false;
            try
            {
                foreach (var source in sources)
                {
                    // 기존 이미지에 덮어쓰지 않아 중간 복사 실패에도 이전 표정이 유지됩니다.
                    string destination = Path.Combine(folder, Guid.NewGuid().ToString("N") + Path.GetExtension(source.Value));
                    using (var input = new FileStream(source.Value, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        createdFiles.Add(destination);
                        input.CopyTo(output);
                        output.Flush(flushToDisk: true);
                    }
                    validate?.Invoke(destination);
                    updatedPaths[source.Key] = destination;
                }
                saved = commit(updatedPaths);
                return saved;
            }
            finally
            {
                if (!saved)
                {
                    // 이 호출이 직접 생성한 파일만 정리합니다. 사용자 원본은 건드리지 않습니다.
                    foreach (string file in createdFiles)
                    {
                        try { File.Delete(file); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
        }
    }
}
