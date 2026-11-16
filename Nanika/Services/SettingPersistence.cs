using System;

namespace Nanika.Services
{
    internal static class SettingPersistence
    {
        public static bool TrySet<T>(Func<T> read, Action<T> write, T value, Func<bool> save)
        {
            T previous = read();
            bool saved = false;
            try
            {
                write(value);
                saved = save();
                return saved;
            }
            finally
            {
                if (!saved) write(previous);
            }
        }
    }
}
