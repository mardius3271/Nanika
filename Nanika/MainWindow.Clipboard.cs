using Nanika.Character;
using Nanika.Events;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using Nanika.Conversation;
using Nanika.Services;
using System.Net.Http;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Media.Control;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Nanika
{
    public partial class MainWindow
    {
        private void ClipboardMonitorTimer_Tick(object? sender, EventArgs e)
        {
            // 기능이 꺼져 있거나 말풍선이 열려 있으면 클립보드를 읽지 않습니다.
            if (!memory.ClipboardMonitorEnabled || isDragging || SpeechBubblePopup.IsOpen)
            {
                return;
            }

            string copiedText = ReadClipboardText();
            if (string.IsNullOrWhiteSpace(copiedText) || copiedText == lastClipboardText)
            {
                return;
            }

            lastClipboardText = copiedText;
            // 너무 자주 반응하지 않도록 20초 간격을 둡니다.
            if (DateTime.Now - lastClipboardReactionTime < TimeSpan.FromSeconds(20))
            {
                return;
            }

            string text = copiedText.Trim();
            if (TryGetHttpUrl(text, out Uri? url) && url != null)
            {
                if (IsYouTubeUrl(url))
                {
                    ShowClipboardMessage(DialogueCatalog.Text("main.ClipboardMonitorTimer_Tick.001"), "유튜브 열기", () => OpenWebPage(url.AbsoluteUri));
                }
                else
                {
                    ShowClipboardMessage(DialogueCatalog.Text("main.ClipboardMonitorTimer_Tick.002"), "브라우저로 열기", () => OpenWebPage(url.AbsoluteUri));
                }

                return;
            }

            if (text.Length > 500)
            {
                ShowClipboardMessage(DialogueCatalog.Text("main.ClipboardMonitorTimer_Tick.003"));
                return;
            }

            if (LooksLikeEnglishOrJapanese(text))
            {
                ShowClipboardMessage(DialogueCatalog.Text("main.ClipboardMonitorTimer_Tick.004"), DialogueCatalog.Text("main.ClipboardMonitorTimer_Tick.005"), () =>
                {
                    string translateUrl = "https://translate.google.com/?sl=auto&tl=ko&text=" + Uri.EscapeDataString(text) + "&op=translate";
                    OpenWebPage(translateUrl);
                });
            }
        }

        private string ReadClipboardText()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    return Clipboard.GetText();
                }
            }
            catch
            {
                // 다른 프로그램이 클립보드를 사용 중이면 다음 확인 때 다시 시도합니다.
            }

            return "";
        }

        private bool TryGetHttpUrl(string text, out Uri? url)
        {
            url = null;
            string candidate = text.Trim().TrimEnd('.', ',', '!', '?', '。', '！', '？', ')', ']', '}');
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? parsed))
            {
                return false;
            }

            if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            url = parsed;
            return true;
        }

        private bool IsYouTubeUrl(Uri url)
        {
            return url.Host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) || url.Host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase);
        }

        private bool LooksLikeEnglishOrJapanese(string text)
        {
            int letterCount = 0;
            int latinLetterCount = 0;
            int koreanLetterCount = 0;
            int japaneseKanaCount = 0;
            foreach (char c in text)
            {
                if (!char.IsLetter(c))
                {
                    continue;
                }

                letterCount++;
                if (c <= '\u024F')
                {
                    latinLetterCount++;
                }

                if ((c >= '\uAC00' && c <= '\uD7A3') || (c >= '\u1100' && c <= '\u11FF'))
                {
                    koreanLetterCount++;
                }

                if ((c >= '\u3040' && c <= '\u30FF') || (c >= '\uFF66' && c <= '\uFF9D'))
                {
                    japaneseKanaCount++;
                }
            }

            // 히라가나나 가타카나가 두 글자 이상 있으면 일본어로 판단합니다.
            if (japaneseKanaCount >= 2)
            {
                return true;
            }

            // 한국어가 없고 영문자가 충분히 많으면 영어로 판단합니다.
            return letterCount >= 8 && koreanLetterCount == 0 && latinLetterCount >= 8 && (double)latinLetterCount / letterCount >= 0.8;
        }

        private void ShowClipboardMessage(string dialogue, string? buttonText = null, Action? action = null)
        {
            DateTime now = DateTime.Now;
            lastClipboardReactionTime = now;
            lastInteractionTime = now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "ClipboardReaction", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage("normal");
            if (buttonText != null && action != null)
            {
                ShowDialogueWithAction(dialogue, buttonText, action);
            }
            else
            {
                ShowDialogue(dialogue);
            }
        }

    }
}
