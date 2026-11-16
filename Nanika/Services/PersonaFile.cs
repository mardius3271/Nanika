using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Nanika.Character;

namespace Nanika.Services
{
    internal static class PersonaFile
    {
        private sealed class Package
        {
            public int Version { get; set; } = 1;
            public CustomPersona? Persona { get; set; }
        }
        public static void Export(string path, CustomPersona persona)
        {
            persona.Validate();
            if (Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
            {
                AtomicFileWriter.WriteAllText(path, PersonaMarkdown.Export(persona));
                return;
            }
            AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(new Package { Persona = persona },
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
        public static CustomPersona Import(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > 1024 * 1024) throw new InvalidDataException("성격 파일은 1MB 이하여야 합니다.");
            if (Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
            {
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return PersonaMarkdown.Import(reader.ReadToEnd());
            }
            try
            {
                var package = JsonSerializer.Deserialize<Package>(stream);
                if (package?.Version != 1 || package.Persona == null)
                    throw new InvalidDataException("지원하지 않는 성격 파일 형식입니다.");
                package.Persona.Validate();
                // Import always creates an independent identity, never overwrites a local persona.
                package.Persona.Id = "custom-" + Guid.NewGuid().ToString("N");
                return package.Persona;
            }
            catch (JsonException ex) { throw new InvalidDataException("성격 JSON 파일이 올바르지 않습니다.", ex); }
        }
    }
}
