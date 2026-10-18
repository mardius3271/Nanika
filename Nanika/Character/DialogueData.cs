using System.Collections.Generic;

namespace Nanika.Character
{
    public class DialogueData
    {
        public Dictionary<string, List<DialogueEntry>> Events
        {
            get;
            set;
        } = new Dictionary<string, List<DialogueEntry>>();
    }
}   