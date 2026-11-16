using Nanika.Character;

namespace Nanika.Services
{
    internal static class CustomPersonaFactory
    {
        public static CustomPersona Create(string baseStyle)
        {
            var result = new CustomPersona { BaseStyle = baseStyle };
            var events = DialogueCatalog.ReadSection("events");
            var messages = DialogueCatalog.ReadSection("messages");
            foreach (var (key, _) in CustomPersona.Scenarios)
            {
                if (key.StartsWith("choice.", StringComparison.Ordinal))
                    result.Lines[key] = messages.GetProperty(key).GetProperty(baseStyle).GetString() ?? "";
                else
                {
                    foreach (string candidate in new[] { key + "_Stranger_" + baseStyle, key + "_" + baseStyle, key + "_Stranger", key })
                        if (events.TryGetProperty(candidate, out var entries) && entries.GetArrayLength() > 0)
                        {
                            result.Lines[key] = entries[0].GetProperty("dialogue").GetString() ?? "";
                            break;
                        }
                }
            }
            return result;
        }

    }
}
