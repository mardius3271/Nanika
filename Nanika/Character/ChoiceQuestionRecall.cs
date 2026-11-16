using System;

namespace Nanika.Character
{
    // Session-only topic memory; never retains executable actions or user text.
    internal sealed class ChoiceQuestionRecall
    {
        private readonly TimeProvider clock;
        private string? topic;
        private string? style;
        private long recorded;

        public ChoiceQuestionRecall(TimeProvider? clock = null) => this.clock = clock ?? TimeProvider.System;
        public void Clear() { topic = null; style = null; }

        public void Remember(string questionTopic, string questionStyle)
        {
            topic = ChoiceConversationState.Supports(questionStyle) && questionTopic is
                ("rest" or "mood" or "chat" or "taste" or "pastime" or "restPlan" or "carePlan" or "chatPlan")
                ? questionTopic : null;
            style = questionStyle;
            recorded = clock.GetTimestamp();
        }

        public string? Find(string currentStyle)
        {
            if (style != currentStyle || clock.GetElapsedTime(recorded) >= TimeSpan.FromMinutes(10))
                topic = null;
            return topic;
        }
    }
}
