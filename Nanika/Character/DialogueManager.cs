using Nanika.Events;

namespace Nanika.Character
{
    public class DialogueManager
    {
        public string GetDialogue(EventType eventType)
        {
            return eventType switch
            {
                EventType.OnBoot =>
                    "오늘도 잘 부탁드려요.",

                EventType.OnClick =>
                    "부르셨나요?",

                EventType.OnRightClick =>
                    "읏, 그건?",

                EventType.OnIdle =>
                    "휴식 시간인가요?",

                EventType.OnMinute =>
                    "......많이 바쁘신가요?",

                EventType.OnShutdown =>
                    "벌써 가시는 건가요?",

                _ =>
                    "......"
            };
        }
    }
}