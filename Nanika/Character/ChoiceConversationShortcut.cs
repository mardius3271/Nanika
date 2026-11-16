using System.Windows.Input;

namespace Nanika.Character
{
    internal static class ChoiceConversationShortcut
    {
        public static int? GetOption(Key key, Key systemKey, ModifierKeys modifiers)
        {
            if (modifiers != ModifierKeys.Alt) return null;
            Key actualKey = key == Key.System ? systemKey : key;
            return actualKey switch
            {
                Key.D1 or Key.NumPad1 => 0,
                Key.D2 or Key.NumPad2 => 1,
                _ => null
            };
        }
    }
}
