using System;
using System.Collections.Generic;
using Nanika.Character;

namespace Nanika.Services
{
    internal static class PlannerPersistence
    {
        public static bool TryAdd(List<PlannerItem> items, PlannerItem item, Func<bool> save)
        {
            items.Add(item);
            return Persist(save, () => items.Remove(item));
        }

        public static bool TryRemove(List<PlannerItem> items, PlannerItem item, Func<bool> save)
        {
            int index = items.IndexOf(item);
            if (index < 0) return false;
            items.RemoveAt(index);
            return Persist(save, () => items.Insert(Math.Min(index, items.Count), item));
        }

        public static bool TryComplete(PlannerItem item, Func<bool> save)
        {
            bool previous = item.IsCompleted;
            item.IsCompleted = true;
            return Persist(save, () => item.IsCompleted = previous);
        }

        public static bool TrySetDate(PlannerItem item, DateTime? date, Func<bool> save)
        {
            DateTime? previous = item.Date;
            item.Date = date;
            return Persist(save, () => item.Date = previous);
        }

        private static bool Persist(Func<bool> save, Action rollback)
        {
            bool saved = false;
            try
            {
                saved = save();
                return saved;
            }
            finally
            {
                if (!saved) rollback();
            }
        }
    }
}
