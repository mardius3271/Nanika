using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

namespace Nanika.Services
{
    internal static class RunningAppSnapshot
    {
        public static bool TryRead(IEnumerable<string> names, out HashSet<string> running,
            Func<string, bool>? isRunning = null)
        {
            running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var snapshot = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            isRunning ??= HasRunningProcess;
            try
            {
                foreach (string name in names)
                {
                    if (isRunning(name)) snapshot.Add(name);
                }
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException || ex is NotSupportedException)
            {
                // 일부만 조회한 결과를 사용하면 기존 앱을 종료/재실행한 것으로 오인할 수 있습니다.
                Debug.WriteLine($"Application process scan skipped: {ex.Message}");
                return false;
            }
            running = snapshot;
            return true;
        }

        private static bool HasRunningProcess(string name)
        {
            Process[] processes = Process.GetProcessesByName(name);
            try
            {
                return processes.Length > 0;
            }
            finally
            {
                foreach (Process process in processes) process.Dispose();
            }
        }
    }
}
