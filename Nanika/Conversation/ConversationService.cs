namespace Nanika.Conversation
{
    public class ConversationService
    {
        private readonly IConversationEngine conversationEngine;

        public ConversationService(IConversationEngine conversationEngine)
        {
            this.conversationEngine = conversationEngine;
        }

        public string ReplyTo(string userMessage)
        {
            return conversationEngine.GenerateReply(userMessage);
        }

        public string ReplyTo(string userMessage, string emotion)
        {
            return conversationEngine.GenerateReply(userMessage, emotion);
        }
        public void ResetConversationTopic()
        {
            conversationEngine.ResetConversationTopic();
        }
    }
}