using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Nanika.Conversation
{
    public class PreferenceMemory
    {
        public List<string> Likes { get; set; } = new();
        public List<string> Dislikes { get; set; } = new();

        private readonly string filePath;

        public PreferenceMemory()
        {
            string dataFolder = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Data");

            Directory.CreateDirectory(dataFolder);

            filePath = Path.Combine(
                dataFolder,
                "preferences.json");

            Load();
        }

        public void AddLike(string item)
        {
            item = item.Trim();

            if (string.IsNullOrWhiteSpace(item))
                return;

            // 싫어하는 목록에 있다면 제거합니다.
            Dislikes.RemoveAll(x =>
                string.Equals(
                    x, item,
                    StringComparison.OrdinalIgnoreCase));

            // 중복 저장은 하지 않습니다.
            if (!Likes.Any(x =>
                string.Equals(
                    x, item,
                    StringComparison.OrdinalIgnoreCase)))
            {
                Likes.Add(item);
            }

            Save();
        }

        public void AddDislike(string item)
        {
            item = item.Trim();

            if (string.IsNullOrWhiteSpace(item))
                return;

            // 좋아하는 목록에 있다면 제거합니다.
            Likes.RemoveAll(x =>
                string.Equals(
                    x, item,
                    StringComparison.OrdinalIgnoreCase));

            if (!Dislikes.Any(x =>
                string.Equals(
                    x, item,
                    StringComparison.OrdinalIgnoreCase)))
            {
                Dislikes.Add(item);
            }

            Save();
        }

        // 좋아하는 취향만 삭제합니다.
        public void ClearLikes()
        {
            Likes.Clear();
            Save();
        }

        // 싫어하는 취향만 삭제합니다.
        public void ClearDislikes()
        {
            Dislikes.Clear();
            Save();
        }

        // 좋아하는 취향과 싫어하는 취향을 모두 삭제합니다.
        public void ClearAll()
        {
            Likes.Clear();
            Dislikes.Clear();
            Save();
        }

        private void Load()
        {
            if (!File.Exists(filePath))
            {
                Save();
                return;
            }

            try
            {
                string json = File.ReadAllText(filePath);

                var loaded =
                    JsonSerializer.Deserialize<PreferenceMemoryData>(
                        json);

                if (loaded != null)
                {
                    Likes = loaded.Likes ?? new List<string>();
                    Dislikes = loaded.Dislikes ?? new List<string>();
                }
            }
            catch (JsonException)
            {
                // 파일 형식이 잘못되었다면 빈 목록으로 시작합니다.
                Likes = new List<string>();
                Dislikes = new List<string>();
            }
        }

        private void Save()
        {
            var data = new PreferenceMemoryData
            {
                Likes = Likes,
                Dislikes = Dislikes
            };

            string json = JsonSerializer.Serialize(
                data,
                new JsonSerializerOptions
                {
                    WriteIndented = true
                });

            File.WriteAllText(filePath, json);
        }

        private class PreferenceMemoryData
        {
            public List<string> Likes { get; set; } = new();
            public List<string> Dislikes { get; set; } = new();
        }
    }
}