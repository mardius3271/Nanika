using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace Nanika.Services
{
    internal static class ReferenceImageLoader
    {
        public static BitmapImage Load(string path)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 100 * 1024 * 1024) throw new InvalidDataException("100MB 이하의 이미지를 선택해 주세요.");
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
            var frame = decoder.Frames[0];
            int width = frame.PixelWidth, height = frame.PixelHeight;
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            if (Math.Max(width, height) > 2048)
            {
                if (width >= height) image.DecodePixelWidth = 2048;
                else image.DecodePixelHeight = 2048;
            }
            image.EndInit(); image.Freeze();
            return image;
        }

        public static List<string> Remember(IEnumerable<string> recent, string path) =>
            new[] { Path.GetFullPath(path) }.Concat(recent)
                .Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();
    }
}
