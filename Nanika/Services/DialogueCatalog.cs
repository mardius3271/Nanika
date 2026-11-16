using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Nanika.Services
{
    /// <summary>All authored character text comes from Data/dialogue.json.</summary>
    public static class DialogueCatalog
    {
        private static JsonDocument? document;
        private static readonly object SyncRoot = new();
        public static Func<string> StyleProvider { get; set; } = () => "tsundere";
        public static Func<string, string?>? CustomTextProvider { get; set; }
        public static string FilePath { get; private set; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "dialogue.json");

        public static void Initialize(string? filePath = null)
        {
            lock (SyncRoot)
            {
                if (document != null && filePath == null)
                    return;
                string path = filePath ?? FilePath;
                JsonDocument loaded;
                try
                {
                    loaded = JsonDocument.Parse(File.ReadAllText(path));
                }
                catch (JsonException ex)
                {
                    throw new InvalidDataException($"dialogue.json: invalid JSON at line {(ex.LineNumber ?? 0) + 1}, column {(ex.BytePositionInLine ?? 0) + 1}.\n{path}", ex);
                }

                foreach (string section in new[]
                {
                    "events",
                    "messages",
                    "conversationStyles",
                    "conversation"
                }

                )
                {
                    if (!loaded.RootElement.TryGetProperty(section, out _))
                    {
                        loaded.Dispose();
                        throw new InvalidDataException($"dialogue.json: missing section '{section}'.\n{path}");
                    }
                }

                try
                {
                    ValidateTemplates(loaded.RootElement.GetProperty("messages"));
                }
                catch
                {
                    loaded.Dispose();
                    throw;
                }

                document?.Dispose();
                document = loaded;
                FilePath = path;
            }
        }

        private static void ValidateTemplates(JsonElement messages)
        {
            foreach (var message in messages.EnumerateObject())
            {
                int parameterCount = message.Value.TryGetProperty("parameters", out var parameters) ? parameters.GetArrayLength() : 0;
                foreach (string style in new[]
                {
                    "tsundere",
                    "neutral",
                    "littleSister",
                    "roliBaba"
                }

                )
                {
                    if (!message.Value.TryGetProperty(style, out var text) || text.ValueKind != JsonValueKind.String)
                        throw new InvalidDataException($"dialogue.json: missing text '{message.Name}/{style}'.");
                    if (parameterCount == 0)
                        continue;
                    try
                    {
                        if (CompositeFormat.Parse(text.GetString()!).MinimumArgumentCount > parameterCount)
                            throw new FormatException();
                    }
                    catch (FormatException ex)
                    {
                        throw new InvalidDataException($"dialogue.json: check placeholders in '{message.Name}/{style}'.", ex);
                    }
                }
            }
        }

        public static JsonElement ReadSection(string section)
        {
            Initialize();
            return document!.RootElement.GetProperty(section);
        }

        public static string Text(string key, params object? [] values)
        {
            // Custom authored lines are literal text, never format templates.
            if (values.Length == 0 && CustomTextProvider?.Invoke(key) is string custom) return custom;
            JsonElement messages = ReadSection("messages");
            if (!messages.TryGetProperty(key, out JsonElement entry))
                throw new InvalidDataException($"dialogue.json: missing message '{key}'.");
            string style = StyleProvider()?.Trim() ?? "tsundere";
            if (string.IsNullOrWhiteSpace(style))
                style = "tsundere";
            if (!entry.TryGetProperty(style, out JsonElement text))
                text = entry.GetProperty("tsundere");
            string template = text.GetString() ?? "";
            if (values.Length == 0)
                return template;
            try
            {
                return string.Format(CultureInfo.CurrentCulture, template, values);
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException($"dialogue.json: check placeholders in '{key}' ({style}).", ex);
            }
        }

        public static Dictionary<string, Dictionary<string, List<string>>> GetConversationStyles()
        {
            return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, List<string>>>>(ReadSection("conversationStyles").GetRawText()) ?? new();
        }
    }
}
