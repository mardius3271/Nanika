using Nanika.Events;
using Nanika.Services;

namespace Nanika.Character
{
    public class DialogueManager
    {
        public string GetDialogue(EventType eventType)
        {
            return eventType switch
            {
                EventType.OnBoot => DialogueCatalog.Text("legacy.GetDialogue.001"),
                EventType.OnClick => DialogueCatalog.Text("legacy.GetDialogue.002"),
                EventType.OnRightClick => DialogueCatalog.Text("legacy.GetDialogue.003"),
                EventType.OnIdle => DialogueCatalog.Text("legacy.GetDialogue.004"),
                EventType.OnMinute => DialogueCatalog.Text("legacy.GetDialogue.005"),
                EventType.OnShutdown => DialogueCatalog.Text("legacy.GetDialogue.006"),
                _ => DialogueCatalog.Text("legacy.GetDialogue.007")};
        }
    }
}