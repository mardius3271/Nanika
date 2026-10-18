namespace Nanika.Conversation
{
    public interface IConversationEngine
    {
        string GenerateReply(string userMessage);

        string GenerateReply(string userMessage, string emotion);
        void ResetConversationTopic();

    }
}