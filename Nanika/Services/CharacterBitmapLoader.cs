using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;

namespace Nanika.Services
{
    internal static class CharacterBitmapLoader
    {
        public static BitmapImage LoadOrReuse(BitmapImage? current, string path)
        {
            string fullPath = Path.GetFullPath(path);
            if (current?.UriSource is { IsFile: true } uri &&
                string.Equals(Path.GetFullPath(uri.LocalPath), fullPath, StringComparison.OrdinalIgnoreCase))
                return current;
            return Load(fullPath);
        }

        public static BitmapImage Load(string path)
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        public static BitmapImage? LoadOrNull(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                return Load(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is NotSupportedException ||
                ex is InvalidOperationException || ex is FormatException)
            {
                // 선택한 이미지가 없어지거나 손상되어도 앱 시작과 다른 기능은 유지합니다.
                Debug.WriteLine($"Optional character image could not be loaded: {path}. {ex.Message}");
                return null;
            }
        }
    }
}
