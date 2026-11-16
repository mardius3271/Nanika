using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nanika.Services
{
    /// <summary>
    /// OpenAI 연결 설정. API 키는 설정 JSON에 평문으로 저장하지 않습니다.
    /// </summary>
    public sealed class OpenAiSettings
    {
        public bool Enabled { get; set; }
        public string Model { get; set; } = "gpt-6-luna";
        public string ApiKey { get; set; } = "";
    }

    public static class OpenAiSettingsStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private static string SettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesktopSupporter",
            "openai-settings.json");

        public static OpenAiSettings Load()
            => Load(SettingsPath);

        internal static OpenAiSettings Load(string path)
        {
            if (!File.Exists(path))
            {
                return new OpenAiSettings();
            }

            try
            {
                PersistedSettings saved =
                    JsonSerializer.Deserialize<PersistedSettings>(
                        File.ReadAllText(path), JsonOptions)
                    ?? new PersistedSettings();

                string apiKey = string.IsNullOrWhiteSpace(saved.ProtectedApiKey)
                    ? ""
                    : CurrentUserProtection.Unprotect(
                        Convert.FromBase64String(saved.ProtectedApiKey));

                return new OpenAiSettings
                {
                    Enabled = saved.Enabled && !string.IsNullOrWhiteSpace(apiKey),
                    Model = NormalizeModel(saved.Model),
                    ApiKey = apiKey
                };
            }
            catch
            {
                // 손상됐거나 다른 Windows 계정에서 만든 설정은 비활성 상태로 엽니다.
                return new OpenAiSettings();
            }
        }

        public static void Save(OpenAiSettings settings)
            => Save(settings, SettingsPath);

        internal static void Save(OpenAiSettings settings, string path)
        {
            ArgumentNullException.ThrowIfNull(settings);

            string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(folder);

            string protectedKey = string.IsNullOrWhiteSpace(settings.ApiKey)
                ? ""
                : Convert.ToBase64String(
                    CurrentUserProtection.Protect(settings.ApiKey.Trim()));

            var saved = new PersistedSettings
            {
                Enabled = settings.Enabled,
                Model = NormalizeModel(settings.Model),
                ProtectedApiKey = protectedKey
            };

            AtomicFileWriter.WriteAllText(
                path,
                JsonSerializer.Serialize(saved, JsonOptions));
        }

        private sealed class PersistedSettings
        {
            public bool Enabled { get; set; }
            public string Model { get; set; } = "gpt-6-luna";
            public string ProtectedApiKey { get; set; } = "";
        }

        private static string NormalizeModel(string? model)
        {
            if (string.IsNullOrWhiteSpace(model) ||
                string.Equals(model.Trim(), "gpt-5-mini", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(model.Trim(), "gpt-5-mini-2025-08-07", StringComparison.OrdinalIgnoreCase))
            {
                return "gpt-6-luna";
            }

            return model.Trim();
        }
    }

    /// <summary>
    /// Windows DPAPI로 현재 Windows 사용자 계정에 묶어 비밀 문자열을 보호합니다.
    /// 별도 NuGet 패키지를 추가하지 않고 CryptProtectData를 사용합니다.
    /// </summary>
    internal static class CurrentUserProtection
    {
        private const uint UiForbidden = 0x1;

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public int Length;
            public IntPtr Data;
        }

        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptProtectData(
            ref DataBlob input,
            string description,
            IntPtr optionalEntropy,
            IntPtr reserved,
            IntPtr prompt,
            uint flags,
            out DataBlob output);

        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptUnprotectData(
            ref DataBlob input,
            out IntPtr description,
            IntPtr optionalEntropy,
            IntPtr reserved,
            IntPtr prompt,
            uint flags,
            out DataBlob output);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr memory);

        public static byte[] Protect(string value)
        {
            byte[] plainBytes = Encoding.UTF8.GetBytes(value);
            IntPtr inputMemory = IntPtr.Zero;
            DataBlob output = default;

            try
            {
                inputMemory = Marshal.AllocHGlobal(plainBytes.Length);
                Marshal.Copy(plainBytes, 0, inputMemory, plainBytes.Length);

                var input = new DataBlob
                {
                    Length = plainBytes.Length,
                    Data = inputMemory
                };

                if (!CryptProtectData(
                    ref input,
                    "Desktop Supporter OpenAI API key",
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    UiForbidden,
                    out output))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                byte[] protectedBytes = new byte[output.Length];
                Marshal.Copy(output.Data, protectedBytes, 0, output.Length);
                return protectedBytes;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plainBytes);
                if (inputMemory != IntPtr.Zero)
                {
                    Marshal.Copy(new byte[plainBytes.Length], 0, inputMemory, plainBytes.Length);
                    Marshal.FreeHGlobal(inputMemory);
                }

                if (output.Data != IntPtr.Zero)
                {
                    LocalFree(output.Data);
                }
            }
        }

        public static string Unprotect(byte[] protectedBytes)
        {
            IntPtr inputMemory = IntPtr.Zero;
            IntPtr description = IntPtr.Zero;
            DataBlob output = default;

            try
            {
                inputMemory = Marshal.AllocHGlobal(protectedBytes.Length);
                Marshal.Copy(protectedBytes, 0, inputMemory, protectedBytes.Length);

                var input = new DataBlob
                {
                    Length = protectedBytes.Length,
                    Data = inputMemory
                };

                if (!CryptUnprotectData(
                    ref input,
                    out description,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    UiForbidden,
                    out output))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                byte[] plainBytes = new byte[output.Length];
                Marshal.Copy(output.Data, plainBytes, 0, output.Length);
                try
                {
                    return Encoding.UTF8.GetString(plainBytes);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plainBytes);
                }
            }
            finally
            {
                if (inputMemory != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(inputMemory);
                }

                if (output.Data != IntPtr.Zero)
                {
                    LocalFree(output.Data);
                }

                if (description != IntPtr.Zero)
                {
                    LocalFree(description);
                }
            }
        }
    }
}
