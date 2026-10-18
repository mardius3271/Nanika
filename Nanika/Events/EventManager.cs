using System;

namespace Nanika.Events
{
    public class EventManager
    {
        public event Action<EventType>? EventTriggered;

        public void Trigger(EventType eventType)
        {
            EventTriggered?.Invoke(eventType);
        }
    }
}