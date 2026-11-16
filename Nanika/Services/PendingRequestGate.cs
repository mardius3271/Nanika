using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nanika.Services
{
    internal sealed class PendingRequestGate
    {
        private readonly HashSet<string> pending = new(StringComparer.OrdinalIgnoreCase);
        private readonly object sync = new();
        public int Count { get { lock (sync) return pending.Count; } }

        public async Task<bool> TryRunAsync(string key, Func<Task> operation)
        {
            lock (sync)
            {
                if (!pending.Add(key)) return false;
            }
            try
            {
                await operation();
                return true;
            }
            finally
            {
                lock (sync) pending.Remove(key);
            }
        }
    }
}
