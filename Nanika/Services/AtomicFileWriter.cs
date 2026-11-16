using System;
using System.IO;
using System.Text;

namespace Nanika.Services
{
    internal static class AtomicFileWriter
    {
        // 같은 볼륨에서 완성된 파일만 교체하여 실패 시 기존 저장 내용을 보존합니다.
        public static void WriteAllText(string path, string contents)
        {
            string destination = Path.GetFullPath(path);
            string temporaryPath = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true))
                    {
                        writer.Write(contents);
                    }
                    stream.Flush(flushToDisk: true);
                }

                if (File.Exists(destination))
                    File.Replace(temporaryPath, destination, null);
                else
                    File.Move(temporaryPath, destination);
            }
            finally
            {
                // 정리 실패가 원래 저장 오류를 가리지 않도록 합니다.
                try { File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
