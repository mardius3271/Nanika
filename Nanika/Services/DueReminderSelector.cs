using System;
using System.Collections.Generic;
using Nanika.Character;

namespace Nanika.Services
{
    internal static class DueReminderSelector
    {
        // 같은 시각이면 기존 목록에서 먼저 등장한 항목을 우선합니다.
        public static PlannerItem? Find(List<PlannerItem> items, DateTime now)
        {
            PlannerItem? earliest = null;
            foreach (PlannerItem item in items)
            {
                if (item.Type != PlannerItemType.Reminder || item.IsCompleted ||
                    !item.Date.HasValue || item.Date.Value > now)
                    continue;
                if (earliest == null || item.Date.Value < earliest.Date!.Value)
                    earliest = item;
            }
            return earliest;
        }
    }
}
