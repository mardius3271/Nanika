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

public enum CharacterEmotion
{
    Neutral,
    Happy,
    Sad,
    Surprised,
    Shy
}

namespace Nanika
{
    public partial class MainWindow : Window
    {
        private readonly Nanika.Events.EventManager eventManager;
        private readonly DialogueManager dialogueManager;
        private readonly ConversationService conversationService;
        private OpenAiSettings openAiSettings = new();
        private readonly OpenAiApiClient openAiApiClient = new();
        private bool isAiReplyInProgress;
        private bool isCompactView;
        private bool isApplyingWindowLayout;
        private bool hasInitializedWindowLayout;
        private double expandedWindowWidth = 380;
        private double expandedWindowHeight = 620;
        private readonly System.Windows.Threading.DispatcherTimer windowSizeSaveTimer = new();
        private readonly PreferenceMemory preferenceMemory = new PreferenceMemory();
        private readonly Random random = new Random();
        private static readonly HttpClient weatherHttpClient = new HttpClient();
        private readonly System.Windows.Threading.DispatcherTimer eyeBlinkTimer = new();
        private readonly System.Windows.Threading.DispatcherTimer eyeBlinkRestoreTimer = new();
        private System.Windows.Media.Imaging.BitmapImage? eyeBlinkBitmap;
        private string currentCharacterExpression = "normal";
        private GlobalSystemMediaTransportControlsSessionManager? mediaSessionManager;
        private readonly System.Windows.Threading.DispatcherTimer musicSessionTimer = new();
        private bool isCheckingMusicSession = false;
        private string lastAnnouncedTrackKey = "";
        private bool characterImageOverlayIsActive = false;
        private int characterImageTransitionId = 0;
        // 마지막으로 호감도 보상을 받은 시간
        private DateTime lastAffinityRewardTime = DateTime.MinValue;
        // 머리 쓰다듬기에 공통으로 적용되는 쿨타임
        private static readonly TimeSpan AffinityRewardCooldown = TimeSpan.FromMinutes(2);
        // 몸통 콤보 보상 이후의 쿨타임
        private DateTime lastBodyComboRewardTime = DateTime.MinValue;
        private static readonly TimeSpan BodyComboRewardCooldown = TimeSpan.FromMinutes(2);
        // 대화가 이어지는 시간 간격: 5분
        private static readonly TimeSpan ConversationTimeout = TimeSpan.FromMinutes(5);
        // 마지막으로 메시지를 보낸 시간
        private DateTime lastUserMessageTime = DateTime.MinValue;
        // 이번 대화에서 호감도 보상을 받았는지 여부
        private bool hasReceivedConversationAffinity = false;
        // 마우스 드래그 관련
        private Point mouseDownScreenPosition;
        private double windowStartLeft;
        private double windowStartTop;
        private bool isDragging;
        private bool isWindowMouseGestureActive;
        private int activeResizeEdges;
        private Point resizeStartScreen;
        private Rect resizeStartBounds;
        private int GetResizeEdges(Point point)
        {
            const double border = 10;
            int edges = 0;
            if (point.X <= border)
                edges |= 1;
            else if (point.X >= ActualWidth - border)
                edges |= 2;
            if (point.Y <= border)
                edges |= 4;
            else if (point.Y >= ActualHeight - border)
                edges |= 8;
            return edges;
        }

        private void UpdateResizeCursor(int edges)
        {
            ForceCursor = edges != 0;
            Cursor = edges switch
            {
                5 or 10 => Cursors.SizeNWSE,
                6 or 9 => Cursors.SizeNESW,
                1 or 2 => Cursors.SizeWE,
                4 or 8 => Cursors.SizeNS,
                _ => Cursors.Arrow
            };
        }

        private void ResizeFromPointer(Point screenPosition)
        {
            Vector delta = screenPosition - resizeStartScreen;
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
                delta = source.CompositionTarget.TransformFromDevice.Transform(delta);
            double width = resizeStartBounds.Width;
            double height = resizeStartBounds.Height;
            if ((activeResizeEdges & 1) != 0)
                width -= delta.X;
            if ((activeResizeEdges & 2) != 0)
                width += delta.X;
            if ((activeResizeEdges & 4) != 0)
                height -= delta.Y;
            if ((activeResizeEdges & 8) != 0)
                height += delta.Y;
            width = Math.Clamp(width, MinWidth, MaxWidth);
            height = Math.Clamp(height, MinHeight, MaxHeight);
            Width = width;
            Height = height;
            if ((activeResizeEdges & 1) != 0)
                Left = resizeStartBounds.Right - width;
            if ((activeResizeEdges & 4) != 0)
                Top = resizeStartBounds.Bottom - height;
        }

        private System.Windows.Threading.DispatcherTimer dialogueTimer;
        private System.Windows.Threading.DispatcherTimer speechHideTimer;
        // 캐릭터의 자동 대사 타이머
        private System.Windows.Threading.DispatcherTimer autoTalkTimer = new System.Windows.Threading.DispatcherTimer();
        private readonly System.Windows.Threading.DispatcherTimer clipboardMonitorTimer = new();
        private string lastClipboardText = "";
        private DateTime lastClipboardReactionTime = DateTime.MinValue;
        private Action? pendingSpeechAction;
        private readonly DateTime supporterSessionStartedAt = DateTime.Now;
        private bool healthReminderShown;
        // 캐릭터 영역에서 마우스를 누른 위치를 저장합니다.
        private Point characterClickPosition;
        // 몸통 연속 클릭 감지
        private int bodyClickCount = 0;
        private DateTime firstBodyClickTime = DateTime.MinValue;
        private static readonly TimeSpan BodyClickWindow = TimeSpan.FromSeconds(2);
        private const int BodyClickComboCount = 5;
        private void UserInputBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                SendUserMessage();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                UserInputBox.Clear();
                e.Handled = true;
            }
        }

        private void Window_LocationChanged(object? sender, EventArgs e)
        {
            if (!SpeechBubblePopup.IsOpen)
            {
                return;
            }

            double currentOffset = SpeechBubblePopup.HorizontalOffset;
            SpeechBubblePopup.HorizontalOffset = currentOffset + 1;
            SpeechBubblePopup.HorizontalOffset = currentOffset;
        }

        private void PlaySpeakingPulse()
        {
            if (CharacterPulseLayer.RenderTransform is not ScaleTransform scale)
            {
                scale = new ScaleTransform(1, 1);
                CharacterPulseLayer.RenderTransform = scale;
            }

            var pulseX = new DoubleAnimation
            {
                From = 1.0,
                To = 1.015,
                Duration = TimeSpan.FromMilliseconds(180),
                AutoReverse = true,
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase
                {
                    EasingMode = EasingMode.EaseInOut
                }
            };
            var pulseY = new DoubleAnimation
            {
                From = 1.0,
                To = 1.015,
                Duration = TimeSpan.FromMilliseconds(180),
                AutoReverse = true,
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase
                {
                    EasingMode = EasingMode.EaseInOut
                }
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulseX);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulseY);
        }

        private void SendMessageButton_Click(object sender, RoutedEventArgs e)
        {
            SendUserMessage();
        }

        private string NormalizeNaturalLanguageCommand(string userMessage)
        {
            string compactMessage = new string(userMessage.Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)).ToArray());
            switch (compactMessage)
            {
                case "오늘할일보여줘":
                case "오늘할일목록보여줘":
                case "할일목록보여줘":
                case "할일좀보여줘":
                case "해야할일뭐야":
                case "일정목록보여줘":
                    return "일정 목록";
                case "오늘브리핑보여줘":
                case "오늘브리핑해줘":
                    return "오늘 브리핑";
                case "오늘날씨알려줘":
                case "날씨알려줘":
                case "오늘날씨어때":
                    return "날씨";
                case "오늘미세먼지알려줘":
                case "미세먼지알려줘":
                    return "미세먼지";
                case "환율알려줘":
                case "환율확인해줘":
                    return "환율";
            }

            string trimmedMessage = userMessage.Trim().TrimEnd('.', '!', '?', '。', '！', '？');
            string[] dueDatePrefixes =
            {
                "오늘 할 일 목록에 ",
                "내일 할 일 목록에 ",
                "모레 할 일 목록에 "
            };
            string[] dueDateEndings =
            {
                " 추가해 주세요",
                " 추가해줘요",
                " 추가해 줘",
                " 추가해줘",
                " 추가해요",
                " 추가해"
            };
            // “내일 보고서 작성 할 일에 추가해”처럼 말해도 할 일로 등록합니다.
            string[] naturalTodoEndings =
            {
                " 할 일에 추가해 주세요",
                " 할 일에 추가해줘요",
                " 할 일에 추가해 줘",
                " 할 일에 추가해줘",
                " 할 일에 추가해",
                " 할 일로 등록해줘",
                " 할 일로 등록해 주세요",
                " 할 일로 추가해"
            };
            foreach (string ending in naturalTodoEndings)
            {
                if (!trimmedMessage.EndsWith(ending, StringComparison.Ordinal))
                {
                    continue;
                }

                string titleAndDate = trimmedMessage.Substring(0, trimmedMessage.Length - ending.Length).Trim();
                string dueWord = "";
                foreach (string dateWord in new[]
                {
                    "오늘",
                    "내일",
                    "모레"
                }

                )
                {
                    string datePrefix = dateWord + " ";
                    if (titleAndDate.StartsWith(datePrefix, StringComparison.Ordinal))
                    {
                        dueWord = dateWord;
                        titleAndDate = titleAndDate.Substring(datePrefix.Length).Trim();
                        break;
                    }
                }

                if (!string.IsNullOrWhiteSpace(titleAndDate))
                {
                    string taskDetails = string.IsNullOrWhiteSpace(dueWord) ? titleAndDate : $"{dueWord} {titleAndDate}";
                    return $"일정 추가 할 일 {taskDetails}";
                }
            }

            foreach (string dueDatePrefix in dueDatePrefixes)
            {
                if (!trimmedMessage.StartsWith(dueDatePrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                string titleAndRequest = trimmedMessage.Substring(dueDatePrefix.Length).Trim();
                foreach (string ending in dueDateEndings)
                {
                    if (!titleAndRequest.EndsWith(ending, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string title = titleAndRequest.Substring(0, titleAndRequest.Length - ending.Length).Trim();
                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        string dueWord = dueDatePrefix.StartsWith("오늘", StringComparison.Ordinal) ? "오늘" : dueDatePrefix.StartsWith("내일", StringComparison.Ordinal) ? "내일" : "모레";
                        return $"일정 추가 할 일 {dueWord} {title}";
                    }
                }
            }

            const string todoPrefix = "할 일에 ";
            if (trimmedMessage.StartsWith(todoPrefix, StringComparison.Ordinal))
            {
                foreach (string ending in dueDateEndings)
                {
                    if (trimmedMessage.EndsWith(ending, StringComparison.Ordinal))
                    {
                        string title = trimmedMessage.Substring(todoPrefix.Length, trimmedMessage.Length - todoPrefix.Length - ending.Length).Trim();
                        if (!string.IsNullOrWhiteSpace(title))
                        {
                            return $"일정 추가 할 일 {title}";
                        }
                    }
                }
            }

            // “내일 14:30 수학 시험 알려줘”를 알림 등록으로 바꿉니다.
            string[] reminderEndings =
            {
                " 알려 주세요",
                " 알려주세요",
                " 알려 줘요",
                " 알려줘요",
                " 알려 줘",
                " 알려줘",
                " 알림해 주세요",
                " 알림해줘요",
                " 알림해 줘",
                " 알림해줘"
            };
            foreach (string ending in reminderEndings)
            {
                if (!trimmedMessage.EndsWith(ending, StringComparison.Ordinal))
                {
                    continue;
                }

                string request = trimmedMessage.Substring(0, trimmedMessage.Length - ending.Length).Trim();
                string[] parts = request.Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 3 || !TryParsePlannerDate(parts[0], out _))
                {
                    continue;
                }

                string timeText = parts[1].TrimEnd('에');
                bool validTime = DateTime.TryParseExact(timeText, new[] { "H:mm", "HH:mm" }, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _);
                if (validTime && !string.IsNullOrWhiteSpace(parts[2]))
                {
                    return $"일정 추가 알림 {parts[0]} {timeText} {parts[2]}";
                }
            }

            // “매년 05-20 내 생일 기억해줘”를 매년 기념일로 등록합니다.
            string[] memoryEndings =
            {
                " 기억해 주세요",
                " 기억해주세요",
                " 기억해 줘",
                " 기억해줘"
            };
            foreach (string ending in memoryEndings)
            {
                if (!trimmedMessage.EndsWith(ending, StringComparison.Ordinal))
                {
                    continue;
                }

                string request = trimmedMessage.Substring(0, trimmedMessage.Length - ending.Length).Trim();
                const string annualPrefix = "매년 ";
                if (request.StartsWith(annualPrefix, StringComparison.Ordinal))
                {
                    string details = request.Substring(annualPrefix.Length).Trim();
                    string[] parts = details.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2)
                    {
                        return $"일정 추가 매년기념일 {parts[0]} {parts[1]}";
                    }
                }

                const string anniversaryPhrase = " 기념일로";
                int anniversaryIndex = request.IndexOf(anniversaryPhrase, StringComparison.Ordinal);
                if (anniversaryIndex > 0)
                {
                    string details = request.Substring(0, anniversaryIndex).Trim();
                    string[] parts = details.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2)
                    {
                        return $"일정 추가 기념일 {parts[0]} {parts[1]}";
                    }
                }
            }

            // “1번 완료해줘”처럼 목록 번호로 할 일을 완료 처리합니다.
            string[] completionEndings =
            {
                "번완료해줘",
                "번완료해",
                "번완료했어",
                "번완료했어요",
                "번끝냈어",
                "번끝냈어요",
                "번다했어",
                "번다했어요",
                "번체크해줘"
            };
            foreach (string ending in completionEndings)
            {
                if (!compactMessage.EndsWith(ending, StringComparison.Ordinal))
                {
                    continue;
                }

                int numberEnd = compactMessage.IndexOf('번');
                if (numberEnd > 0 && int.TryParse(compactMessage.Substring(0, numberEnd), out int itemNumber))
                {
                    return $"일정 완료 {itemNumber}";
                }
            }

            // “2번 삭제해줘”와 “2번 취소해줘”도 통합 목록에서 삭제합니다.
            string[] deleteEndings =
            {
                "번삭제해줘",
                "번삭제해",
                "번지워줘",
                "번지워",
                "번취소해줘",
                "번취소해",
                "번취소해요"
            };
            foreach (string ending in deleteEndings)
            {
                const string deleteStart = "할일";
                if (compactMessage.StartsWith(deleteStart, StringComparison.Ordinal) && compactMessage.EndsWith(ending, StringComparison.Ordinal))
                {
                    string numberText = compactMessage.Substring(deleteStart.Length, compactMessage.Length - deleteStart.Length - ending.Length);
                    if (int.TryParse(numberText, out int itemNumber))
                    {
                        return $"일정 삭제 {itemNumber}";
                    }
                }

                int numberEnd = compactMessage.IndexOf('번');
                if (numberEnd > 0 && int.TryParse(compactMessage.Substring(0, numberEnd), out int number) && compactMessage.EndsWith(ending, StringComparison.Ordinal))
                {
                    return $"일정 삭제 {number}";
                }
            }

            return userMessage;
        }

        private bool TryHandleInformationFollowUp(string userMessage)
        {
            string compactMessage = new string(userMessage.Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)).ToArray());
            bool isInformationFollowUp = compactMessage == "그내용더알려줘" || compactMessage == "그내용더자세히알려줘" || compactMessage == "더자세히알려줘" || compactMessage == "검색결과다시보여줘" || compactMessage == "아까찾은정보다시보여줘";
            if (!isInformationFollowUp)
            {
                return false;
            }

            string dialogue;
            if (string.IsNullOrWhiteSpace(memory.LastInformationSearchTitle) || string.IsNullOrWhiteSpace(memory.LastInformationSearchExtract))
            {
                dialogue = DialogueCatalog.Text("main.TryHandleInformationFollowUp.001") + DialogueCatalog.Text("main.TryHandleInformationFollowUp.002");
            }
            else
            {
                string checkedAt = memory.LastInformationSearchAt?.ToString("yyyy-MM-dd HH:mm") ?? DialogueCatalog.Text("main.TryHandleInformationFollowUp.003");
                dialogue = DialogueCatalog.Text("main.TryHandleInformationFollowUp.004", memory.LastInformationSearchTitle) + $"{memory.LastInformationSearchExtract}\n\n" + DialogueCatalog.Text("main.TryHandleInformationFollowUp.005", checkedAt) + DialogueCatalog.Text("main.TryHandleInformationFollowUp.006");
            }

            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "InformationFollowUp", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
            lastInteractionTime = now;
            return true;
        }

        private async void SendUserMessage()
        {
            // API 답변을 기다리는 동안 중복 요청을 보내지 않습니다.
            if (isAiReplyInProgress)
            {
                return;
            }

            string userMessage = UserInputBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(userMessage))
            {
                return;
            }

            UserInputBox.Clear();
            string originalUserMessage = userMessage;
            userMessage = NormalizeNaturalLanguageCommand(userMessage);
            if (TryHandleAppLaunchCommand(userMessage))
            {
                return;
            }

            // 삭제 명령은 일반 대화보다 먼저 확인합니다.
            string command = userMessage.Replace(" ", "").Replace(".", "").Replace("!", "").Replace("?", "");
            string? deleteTarget = null;
            if (command.Contains("모든대화기록을삭제") || command.Contains("모든대화기록삭제") || command.Contains("대화기록을모두삭제") || command.Contains("대화기록전부삭제"))
            {
                deleteTarget = "History";
            }
            else if (command.Contains("싫어하는것을지워") || command.Contains("싫어하는것을삭제") || command.Contains("싫어하는것지워") || command.Contains("싫어하는기억을지워"))
            {
                deleteTarget = "Dislikes";
            }
            else if (command.Contains("좋아하는것을지워") || command.Contains("좋아하는것을삭제") || command.Contains("좋아하는것지워") || command.Contains("좋아하는기억을지워"))
            {
                deleteTarget = "Likes";
            }
            else if (command.Contains("서포터취향을지워") || command.Contains("서포터취향을삭제") || command.Contains("서포터취향지워") || command.Contains("서포터취향삭제"))
            {
                deleteTarget = "NanikaLikes";
            }
            else if (command.Contains("취향을전부잊어") || command.Contains("취향을모두삭제") || command.Contains("취향을전부삭제") || command.Contains("모든취향을지워"))
            {
                deleteTarget = "AllPreferences";
            }

            if (deleteTarget != null)
            {
                ConfirmAndDeleteMemory(deleteTarget);
                return;
            }

            // 할 일, 일정, 기념일 명령은 일반 대화보다 먼저 처리합니다.
            if (TryHandlePlannerCommand(userMessage))
            {
                return;
            }

            // "오늘 브리핑"이라고 입력하면 오늘 날씨와 등록된 일정을 함께 보여줍니다.
            if (userMessage.Equals("오늘 브리핑", StringComparison.Ordinal))
            {
                lastInteractionTime = DateTime.Now;
                _ = ShowDailyBriefingAsync();
                return;
            }

            // "지역설정 서울"이라고 입력하면 기본 지역을 기억합니다.
            if (userMessage.Equals("지역설정", StringComparison.Ordinal) || userMessage.StartsWith("지역설정 ", StringComparison.Ordinal))
            {
                string city = userMessage.Length > "지역설정".Length ? userMessage.Substring("지역설정".Length).Trim() : "";
                if (string.IsNullOrWhiteSpace(city))
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.001"));
                    return;
                }

                memory.WeatherCity = city;
                SaveMemory();
                ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.002", city));
                return;
            }

            // "날씨 내일" 또는 "날씨 내일 서울"이라고 입력하면 내일 예보를 확인합니다.
            if (userMessage.Equals("날씨 내일", StringComparison.Ordinal) || userMessage.StartsWith("날씨 내일 ", StringComparison.Ordinal))
            {
                string city = userMessage.Length > "날씨 내일".Length ? userMessage.Substring("날씨 내일".Length).Trim() : memory.WeatherCity?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(city))
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.003"));
                    return;
                }

                lastInteractionTime = DateTime.Now;
                _ = ShowTomorrowWeatherAsync(city);
                return;
            }

            // "날씨 서울"처럼 입력하면 현재 날씨를 확인합니다.
            if (userMessage.Equals("날씨", StringComparison.Ordinal) || userMessage.StartsWith("날씨 ", StringComparison.Ordinal))
            {
                string city = userMessage.Length > "날씨".Length ? userMessage.Substring("날씨".Length).Trim() : memory.WeatherCity?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(city))
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.004"));
                    return;
                }

                lastInteractionTime = DateTime.Now;
                _ = ShowCurrentWeatherAsync(city);
                return;
            }

            // "미세먼지 서울"처럼 입력하면 대기질을 확인합니다.
            if (userMessage.Equals("미세먼지", StringComparison.Ordinal) || userMessage.StartsWith("미세먼지 ", StringComparison.Ordinal))
            {
                string city = userMessage.Length > "미세먼지".Length ? userMessage.Substring("미세먼지".Length).Trim() : memory.WeatherCity?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(city))
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.005"));
                    return;
                }

                lastInteractionTime = DateTime.Now;
                _ = ShowCurrentAirQualityAsync(city);
                return;
            }

            // "주간 날씨 서울"처럼 입력하면 7일 예보를 확인합니다.
            if (userMessage.Equals("주간 날씨", StringComparison.Ordinal) || userMessage.StartsWith("주간 날씨 ", StringComparison.Ordinal))
            {
                string city = userMessage.Length > "주간 날씨".Length ? userMessage.Substring("주간 날씨".Length).Trim() : memory.WeatherCity?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(city))
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.006"));
                    return;
                }

                lastInteractionTime = DateTime.Now;
                _ = ShowWeeklyWeatherAsync(city);
                return;
            }

            // "뉴스"라고 입력하면 SBS 주요 뉴스 제목을 가져옵니다.
            if (userMessage.Equals("뉴스", StringComparison.Ordinal))
            {
                lastInteractionTime = DateTime.Now;
                _ = ShowLatestNewsAsync();
                return;
            }

            // "정보 제주도"처럼 입력하면 위키백과를 검색합니다.
            if (userMessage.Equals("정보", StringComparison.Ordinal) || userMessage.StartsWith("정보 ", StringComparison.Ordinal))
            {
                string searchTerm = userMessage.Length > "정보".Length ? userMessage.Substring("정보".Length).Trim() : "";
                if (string.IsNullOrWhiteSpace(searchTerm))
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.007"));
                    return;
                }

                lastInteractionTime = DateTime.Now;
                _ = SearchWikipediaAsync(searchTerm);
                return;
            } // 정보 검색 if는 여기서 닫습니다.

            // "환율 100달러"처럼 입력하면 원화로 계산합니다.
            if (userMessage.Equals("환율", StringComparison.Ordinal) || userMessage.StartsWith("환율 ", StringComparison.Ordinal))
            {
                string currencyRequest = userMessage.Length > "환율".Length ? userMessage.Substring("환율".Length).Trim() : "";
                if (string.IsNullOrWhiteSpace(currencyRequest))
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.008"));
                    return;
                }

                lastInteractionTime = DateTime.Now;
                _ = ConvertCurrencyAsync(currencyRequest);
                return;
            }

            // "검색 제주도 여행 코스"처럼 입력하면 기본 브라우저에서 검색합니다.
            if (userMessage.Equals("검색", StringComparison.Ordinal) || userMessage.StartsWith("검색 ", StringComparison.Ordinal))
            {
                string webSearchTerm = userMessage.Length > "검색".Length ? userMessage.Substring("검색".Length).Trim() : "";
                if (string.IsNullOrWhiteSpace(webSearchTerm))
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.009"));
                    return;
                }

                string encodedQuery = Uri.EscapeDataString(webSearchTerm);
                string searchUrl = $"https://www.google.com/search?q={encodedQuery}";
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = searchUrl, UseShellExecute = true });
                    lastInteractionTime = DateTime.Now;
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.010", webSearchTerm));
                }
                catch (Exception)
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.011"));
                }

                return;
            }

            // 이번 대화에서 아직 보상을 받지 않았다면 호감도 +3
            if (!hasReceivedConversationAffinity)
            {
                int oldAffinity = memory.Affinity;
                memory.Affinity = Math.Min(memory.Affinity + 3, 1000);
                hasReceivedConversationAffinity = true;
                // 호감도 단계가 바뀌었다면 기존 단계 상승 이벤트를 발생시킵니다.
                if (oldAffinity < 100 && memory.Affinity >= 100 || oldAffinity < 300 && memory.Affinity >= 300 || oldAffinity < 500 && memory.Affinity >= 500 || oldAffinity < 800 && memory.Affinity >= 800)
                {
                    eventManager.Trigger(EventType.OnAffinityStageUp);
                }
            }

            // 사용자가 좋아하거나 싫어하는 것을 말했는지 확인합니다.
            string normalizedMessage = userMessage.Replace(" ", "");
            if (normalizedMessage.Contains("좋아해") || normalizedMessage.Contains("좋아해요") || normalizedMessage.Contains("좋아한다") || normalizedMessage.Contains("좋아합니다"))
            {
                string item = ExtractPreferenceItem(userMessage, new[] { "좋아해요", "좋아합니다", "좋아해", "좋아한다" });
                if (!string.IsNullOrWhiteSpace(item))
                {
                    preferenceMemory.AddLike(item);
                }
            }
            else if (normalizedMessage.Contains("싫어해") || normalizedMessage.Contains("싫어한다") || normalizedMessage.Contains("싫어합니다"))
            {
                string item = ExtractPreferenceItem(userMessage, new[] { "싫어합니다", "싫어해요", "싫어한다", "싫어해" });
                if (!string.IsNullOrWhiteSpace(item))
                {
                    preferenceMemory.AddDislike(item);
                }
            }

            RecoverNanikaMood();
            if (TryHandleInformationFollowUp(userMessage))
            {
                return;
            }

            CharacterEmotion emotion = GetEmotionForMessage(userMessage);
            string expression = GetImageForEmotion(emotion);
            // // 기쁜 말은 점수를 올리고, 슬픈 말은 점수를 내립니다.
            if (emotion == CharacterEmotion.Happy)
            {
                memory.MoodScore = Math.Min(3, memory.MoodScore + 1);
            }
            else if (emotion == CharacterEmotion.Sad)
            {
                memory.MoodScore = Math.Max(-3, memory.MoodScore - 1);
            }

            // 감정에 따라 기분을 바꾼 시각을 기록합니다.
            if (emotion == CharacterEmotion.Happy || emotion == CharacterEmotion.Sad)
            {
                memory.MoodUpdatedAt = DateTime.Now;
            }

            // 기분 점수에 맞춰 나니카의 기분을 정합니다.
            if (emotion == CharacterEmotion.Happy || emotion == CharacterEmotion.Sad)
            {
                if (memory.MoodScore > 0)
                {
                    memory.CurrentMood = "happy";
                }
                else if (memory.MoodScore < 0)
                {
                    memory.CurrentMood = "sigh";
                }
                else
                {
                    memory.CurrentMood = "normal";
                }
            }

            // 기쁜 이야기와 슬픈 이야기를 기분 점수에 반영합니다.
            if (emotion == CharacterEmotion.Happy)
            {
                memory.MoodScore = Math.Min(3, memory.MoodScore + 1);
            }
            else if (emotion == CharacterEmotion.Sad)
            {
                memory.MoodScore = Math.Max(-3, memory.MoodScore - 1);
            }

            // 지금 입력에 감정이 있다면 그 감정에 맞춰 바로 반응합니다.
            if (emotion == CharacterEmotion.Happy || emotion == CharacterEmotion.Sad)
            {
                if (memory.MoodScore > 0)
                {
                    memory.CurrentMood = "happy";
                }
                else if (memory.MoodScore < 0)
                {
                    memory.CurrentMood = "sigh";
                }
                else
                {
                    memory.CurrentMood = "normal";
                }
            }
            else if (emotion != CharacterEmotion.Neutral)
            {
                // 놀람이나 부끄러움은 기존처럼 바로 기억합니다.
                memory.CurrentMood = expression;
            }
            else
            {
                // 감정 표현이 없는 말에는 기억해 둔 기분을 적용합니다.
                expression = memory.CurrentMood;
            }

            // 앱 명령은 위에서 먼저 처리하고, 일반 대화만 AI로 보냅니다.
            string reply;
            if (openAiSettings.Enabled && !string.IsNullOrWhiteSpace(openAiSettings.ApiKey))
            {
                isAiReplyInProgress = true;
                if (!isProtectedDialogueActive)
                {
                    ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.018"));
                }
                try
                {
                    OpenAiReply aiReply = await openAiApiClient.GenerateReplyAsync(openAiSettings.ApiKey, openAiSettings.Model, BuildOpenAiInstructions(), BuildOpenAiConversationInput(originalUserMessage, emotion.ToString()));
                    memory.OpenAiInputTokens += aiReply.InputTokens;
                    memory.OpenAiOutputTokens += aiReply.OutputTokens;
                    memory.OpenAiRequestCount++;
                    SaveMemory();
                    UpdateAiUsageDisplay();
                    reply = aiReply.Text;
                    if (string.IsNullOrWhiteSpace(reply))
                    {
                        throw new InvalidOperationException(DialogueCatalog.Text("main.SendUserMessage.019"));
                    }
                }
                catch (Exception ex)
                {
                    // 연결에 실패하면 기존 대화 엔진으로 답해 기능을 계속 사용할 수 있게 합니다.
                    string localReply = conversationService.ReplyTo(userMessage, emotion.ToString());
                    reply = DialogueCatalog.Text("main.SendUserMessage.020", ex.Message, localReply);
                }
                finally
                {
                    isAiReplyInProgress = false;
                }
            }
            else
            {
                reply = conversationService.ReplyTo(userMessage, emotion.ToString());
            }

            // 사용자 메시지 기록
            memory.History.Add(new DialogueRecord { Time = DateTime.Now, EventName = "UserMessage", Dialogue = originalUserMessage, Expression = "normal" });
            // 나니카 답변 기록
            memory.History.Add(new DialogueRecord { Time = DateTime.Now, EventName = "ConversationReply", Dialogue = reply, Expression = "expression" });
            // 호감도와 대화 기록을 저장합니다.
            SaveMemory();
            // 호감도 UI를 갱신합니다.
            UpdateAffinityDisplay();
            // 나니카 답변 기록에 실제 표정을 저장합니다.
            memory.History.Add(new DialogueRecord { Time = DateTime.Now, EventName = "ConversationExpression", Dialogue = DialogueCatalog.Text("main.SendUserMessage.021", originalUserMessage, expression), Expression = expression });
            // 선택한 표정을 적용하고 대화를 표시합니다.
            SetCharacterImage(expression);
            ShowDialogue(DialogueCatalog.Text("main.SendUserMessage.022", originalUserMessage, reply));
        }

        private string BuildOpenAiInstructions()
        {
            string styleInstructions = memory.DialogueStyle switch
            {
                "neutral" => DialogueCatalog.Text("main.BuildOpenAiInstructions.001"),
                "littleSister" => DialogueCatalog.Text("main.BuildOpenAiInstructions.002"),
                "roliBaba" => DialogueCatalog.Text("main.BuildOpenAiInstructions.003"),
                _ => DialogueCatalog.Text("main.BuildOpenAiInstructions.004")
            };
            List<string> rememberedSupporterLikes = memory.NanikaLikes ?? new List<string>();
            string supporterLikes = rememberedSupporterLikes.Count == 0 ? DialogueCatalog.Text("main.BuildOpenAiInstructions.005") : string.Join(", ", rememberedSupporterLikes.Take(8));
            string userLikes = preferenceMemory.Likes.Count == 0 ? DialogueCatalog.Text("main.BuildOpenAiInstructions.006") : string.Join(", ", preferenceMemory.Likes.Take(8));
            string userDislikes = preferenceMemory.Dislikes.Count == 0 ? DialogueCatalog.Text("main.BuildOpenAiInstructions.007") : string.Join(", ", preferenceMemory.Dislikes.Take(8));
            return DialogueCatalog.Text("main.BuildOpenAiInstructions.008") + DialogueCatalog.Text("main.BuildOpenAiInstructions.009") + DialogueCatalog.Text("main.BuildOpenAiInstructions.010") + DialogueCatalog.Text("main.BuildOpenAiInstructions.011") + styleInstructions + " " + DialogueCatalog.Text("main.BuildOpenAiInstructions.012", memory.AffinityStage, memory.CurrentMood) + DialogueCatalog.Text("main.BuildOpenAiInstructions.013", supporterLikes) + DialogueCatalog.Text("main.BuildOpenAiInstructions.014", userLikes) + DialogueCatalog.Text("main.BuildOpenAiInstructions.015", userDislikes) + DialogueCatalog.Text("main.BuildOpenAiInstructions.016");
        }

        private string BuildOpenAiConversationInput(string currentUserMessage, string emotion)
        {
            var conversationLines = memory.History.Where(record => record.EventName == "UserMessage" || record.EventName == "ConversationReply").TakeLast(8).Select(record => record.EventName == "UserMessage" ? DialogueCatalog.Text("main.BuildOpenAiConversationInput.001", record.Dialogue) : DialogueCatalog.Text("main.BuildOpenAiConversationInput.002", record.Dialogue)).ToList();
            conversationLines.Add(DialogueCatalog.Text("main.BuildOpenAiConversationInput.003", emotion));
            conversationLines.Add(DialogueCatalog.Text("main.BuildOpenAiConversationInput.004", currentUserMessage));
            string input = string.Join(Environment.NewLine, conversationLines);
            const int maxInputCharacters = 6000;
            if (input.Length > maxInputCharacters)
            {
                input = input[^maxInputCharacters..];
            }

            return input;
        }

        private bool TryHandleAppLaunchCommand(string userMessage)
        {
            string command = userMessage.Trim().TrimEnd('.', '!', '?', '。', '！', '？');
            // 먼저 한 번 실행 파일 위치를 지정합니다.
            if (command == "롤 경로 설정" || command == "리그 경로 설정")
            {
                SelectLeagueClientPath();
                return true;
            }

            bool isLeagueCommand = command == "롤 열어줘" || command == "롤 켜줘" || command == "롤 실행" || command == "롤 실행해" || command == "리그 오브 레전드 열어줘" || command == "리그 오브 레전드 켜줘";
            if (isLeagueCommand && string.IsNullOrWhiteSpace(memory.LeagueClientPath))
            {
                ShowDialogue(DialogueCatalog.Text("main.TryHandleAppLaunchCommand.001"));
                return true;
            }

            string? fileName = command switch
            {
                "메모장 열어줘" or "메모장 켜줘" or "메모장 실행" or "메모장 실행해" => "notepad.exe",
                "계산기 열어줘" or "계산기 켜줘" or "계산기 실행" or "계산기 실행해" => "calc.exe",
                "스팀 열어줘" or "스팀 켜줘" or "스팀 실행" or "스팀 실행해" => "steam://open/main",
                "롤 열어줘" or "롤 켜줘" or "롤 실행" or "롤 실행해" or "리그 오브 레전드 열어줘" or "리그 오브 레전드 켜줘" => memory.LeagueClientPath,
                _ => null
            };
            // 등록된 명령이 아니면 기존 대화 처리를 계속합니다.
            if (fileName == null)
            {
                return false;
            }

            lastInteractionTime = DateTime.Now;
            try
            {
                if (isLeagueCommand && !System.IO.File.Exists(fileName))
                {
                    ShowDialogue(DialogueCatalog.Text("main.TryHandleAppLaunchCommand.002"));
                    return true;
                }

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = fileName, UseShellExecute = true });
                string reply = isLeagueCommand ? DialogueCatalog.Text("main.TryHandleAppLaunchCommand.003") : fileName switch
                {
                    "notepad.exe" => DialogueCatalog.Text("main.TryHandleAppLaunchCommand.004"),
                    "calc.exe" => DialogueCatalog.Text("main.TryHandleAppLaunchCommand.005"),
                    "steam://open/main" => DialogueCatalog.Text("main.TryHandleAppLaunchCommand.006"),
                    _ => DialogueCatalog.Text("main.TryHandleAppLaunchCommand.007")
                };
                ShowDialogue(reply);
            }
            catch
            {
                ShowDialogue(DialogueCatalog.Text("main.TryHandleAppLaunchCommand.008"));
            }

            return true;
        }

        private void SelectLeagueClientPath()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "LeagueClient.exe를 선택해 주세요",
                Filter = "리그 오브 레전드 클라이언트 (LeagueClient.exe)|LeagueClient.exe",
                FileName = "LeagueClient.exe",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog() != true)
            {
                ShowDialogue(DialogueCatalog.Text("main.SelectLeagueClientPath.001"));
                return;
            }

            if (!string.Equals(System.IO.Path.GetFileName(dialog.FileName), "LeagueClient.exe", StringComparison.OrdinalIgnoreCase))
            {
                ShowDialogue(DialogueCatalog.Text("main.SelectLeagueClientPath.002"));
                return;
            }

            memory.LeagueClientPath = dialog.FileName;
            SaveMemory();
            ShowDialogue(DialogueCatalog.Text("main.SelectLeagueClientPath.003"));
        }

        private readonly System.Windows.Threading.DispatcherTimer appWatchTimer = new();
        private readonly Dictionary<string, string> watchedAppReactions = new(StringComparer.OrdinalIgnoreCase)
        {
            ["steam"] = "main.fields.001",
            ["LeagueClient"] = "main.fields.002",
            ["notepad"] = "main.fields.003",
            ["WINWORD"] = "main.fields.004",
            ["EXCEL"] = "main.fields.005",
            ["POWERPNT"] = "main.fields.006",
            ["devenv"] = "main.fields.007",
            ["Code"] = "main.fields.008"
        };
        private readonly HashSet<string> runningWatchedApps = new(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<string> pendingAppReactions = new();
        private bool hasInitializedAppWatch = false;
        private DateTime lastAppReactionTime = DateTime.MinValue;
        private readonly TimeSpan appReactionCooldown = TimeSpan.FromMinutes(2);
        private void CharacterArea_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateSpeechBubbleMaxHeight();
        }

        private void CharacterArea_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateSpeechBubbleMaxHeight();
        }

        private void UpdateSpeechBubbleMaxHeight()
        {
            double availableHeight = CharacterArea.ActualHeight - SpeechBubblePopup.VerticalOffset;
            if (availableHeight <= 40)
            {
                return;
            }

            System.Windows.Controls.Border? bubbleBorder = SpeechBubblePopup.Child as System.Windows.Controls.Border;
            if (bubbleBorder == null)
            {
                return;
            }

            bubbleBorder.MaxHeight = availableHeight;
            System.Windows.Controls.ScrollViewer? bubbleScrollViewer = bubbleBorder.Child as System.Windows.Controls.ScrollViewer;
            if (bubbleScrollViewer != null)
            {
                double insideHeight = availableHeight - bubbleBorder.Padding.Top - bubbleBorder.Padding.Bottom - bubbleBorder.BorderThickness.Top - bubbleBorder.BorderThickness.Bottom;
                bubbleScrollViewer.MaxHeight = Math.Max(0, insideHeight);
            }
        }

        private async Task ShowCurrentWeatherAsync(string city)
        {
            try
            {
                string encodedCity = Uri.EscapeDataString(city);
                string geocodingUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={encodedCity}&count=1&language=ko&format=json";
                string geocodingJson = await weatherHttpClient.GetStringAsync(geocodingUrl);
                double latitude;
                double longitude;
                string placeName;
                using (JsonDocument document = JsonDocument.Parse(geocodingJson))
                {
                    JsonElement root = document.RootElement;
                    if (!root.TryGetProperty("results", out JsonElement results) || results.GetArrayLength() == 0)
                    {
                        ShowDialogue(DialogueCatalog.Text("main.ShowCurrentWeatherAsync.001", city));
                        return;
                    }

                    JsonElement place = results[0];
                    latitude = place.GetProperty("latitude").GetDouble();
                    longitude = place.GetProperty("longitude").GetDouble();
                    placeName = place.GetProperty("name").GetString() ?? city;
                }

                string latitudeText = latitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string longitudeText = longitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string weatherUrl = "https://api.open-meteo.com/v1/forecast" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&current=temperature_2m,apparent_temperature,weather_code" + "&timezone=auto";
                string weatherJson = await weatherHttpClient.GetStringAsync(weatherUrl);
                double temperature;
                double apparentTemperature;
                int weatherCode;
                using (JsonDocument document = JsonDocument.Parse(weatherJson))
                {
                    JsonElement current = document.RootElement.GetProperty("current");
                    temperature = current.GetProperty("temperature_2m").GetDouble();
                    apparentTemperature = current.GetProperty("apparent_temperature").GetDouble();
                    weatherCode = current.GetProperty("weather_code").GetInt32();
                }

                string description = DescribeWeatherCode(weatherCode);
                // 날씨 정보를 가져온 뒤, 같은 지역의 대기질도 확인합니다.
                string airQualitySummary = DialogueCatalog.Text("main.ShowCurrentWeatherAsync.002");
                try
                {
                    string airQualityUrl = "https://air-quality-api.open-meteo.com/v1/air-quality" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&current=pm10,pm2_5&timezone=auto";
                    string airQualityJson = await weatherHttpClient.GetStringAsync(airQualityUrl);
                    double pm10;
                    double pm25;
                    using (JsonDocument document = JsonDocument.Parse(airQualityJson))
                    {
                        JsonElement current = document.RootElement.GetProperty("current");
                        pm10 = current.GetProperty("pm10").GetDouble();
                        pm25 = current.GetProperty("pm2_5").GetDouble();
                    }

                    string pm10Grade = pm10 <= 30 ? "좋음" : pm10 <= 80 ? "보통" : pm10 <= 150 ? "나쁨" : "매우 나쁨";
                    string pm25Grade = pm25 <= 15 ? "좋음" : pm25 <= 35 ? "보통" : pm25 <= 75 ? "나쁨" : "매우 나쁨";
                    airQualitySummary = DialogueCatalog.Text("main.ShowCurrentWeatherAsync.003", pm10, pm10Grade) + DialogueCatalog.Text("main.ShowCurrentWeatherAsync.004", pm25, pm25Grade);
                }
                catch (Exception)
                {
                    // 대기질 조회에 실패해도 날씨 정보는 아래에서 표시합니다.
                }

                string dialogue = DialogueCatalog.Text("main.ShowCurrentWeatherAsync.005", placeName, description) + DialogueCatalog.Text("main.ShowCurrentWeatherAsync.006", temperature, apparentTemperature) + airQualitySummary;
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeatherCheck", Dialogue = DialogueCatalog.Text("main.ShowCurrentWeatherAsync.007", city), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeatherReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowCurrentWeatherAsync.008"));
            }
        }

        private async Task ShowTomorrowWeatherAsync(string city)
        {
            try
            {
                string encodedCity = Uri.EscapeDataString(city);
                string geocodingUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={encodedCity}&count=1&language=ko&format=json";
                string geocodingJson = await weatherHttpClient.GetStringAsync(geocodingUrl);
                double latitude;
                double longitude;
                string placeName;
                using (JsonDocument document = JsonDocument.Parse(geocodingJson))
                {
                    JsonElement root = document.RootElement;
                    if (!root.TryGetProperty("results", out JsonElement results) || results.GetArrayLength() == 0)
                    {
                        ShowDialogue(DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.001", city));
                        return;
                    }

                    JsonElement place = results[0];
                    latitude = place.GetProperty("latitude").GetDouble();
                    longitude = place.GetProperty("longitude").GetDouble();
                    placeName = place.GetProperty("name").GetString() ?? city;
                }

                string latitudeText = latitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string longitudeText = longitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string weatherUrl = "https://api.open-meteo.com/v1/forecast" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" + "&forecast_days=2&timezone=auto";
                string weatherJson = await weatherHttpClient.GetStringAsync(weatherUrl);
                DateTime forecastDate;
                double minimumTemperature;
                double maximumTemperature;
                int weatherCode;
                int? precipitationProbability;
                using (JsonDocument document = JsonDocument.Parse(weatherJson))
                {
                    JsonElement daily = document.RootElement.GetProperty("daily");
                    JsonElement dates = daily.GetProperty("time");
                    if (dates.GetArrayLength() < 2)
                    {
                        ShowDialogue(DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.002"));
                        return;
                    }

                    string dateText = dates[1].GetString() ?? "";
                    forecastDate = DateTime.ParseExact(dateText, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                    minimumTemperature = daily.GetProperty("temperature_2m_min")[1].GetDouble();
                    maximumTemperature = daily.GetProperty("temperature_2m_max")[1].GetDouble();
                    weatherCode = daily.GetProperty("weather_code")[1].GetInt32();
                    JsonElement probability = daily.GetProperty("precipitation_probability_max")[1];
                    precipitationProbability = probability.ValueKind == JsonValueKind.Number ? probability.GetInt32() : null;
                }

                string description = DescribeWeatherCode(weatherCode);
                string precipitationText = precipitationProbability.HasValue ? DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.003", precipitationProbability.Value) : DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.004");
                string dialogue = DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.005", placeName, forecastDate.Month, forecastDate.Day, description) + DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.006", minimumTemperature, maximumTemperature) + precipitationText;
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeatherForecastCheck", Dialogue = DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.007", city), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeatherForecastReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.008"));
            }
        }

        private async Task ShowLatestNewsAsync()
        {
            try
            {
                const string newsUrl = "https://news.sbs.co.kr/news/headlineRssFeed.do?plink=RSSREADER";
                string newsXml = await weatherHttpClient.GetStringAsync(newsUrl);
                XDocument newsDocument = XDocument.Parse(newsXml);
                List<string> titles = newsDocument.Descendants("item").Select(item => item.Element("title")?.Value.Trim() ?? "").Where(title => title.Length > 0).Take(3).ToList();
                if (titles.Count == 0)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ShowLatestNewsAsync.001"));
                    return;
                }

                string dialogue = DialogueCatalog.Text("main.ShowLatestNewsAsync.002") + string.Join("\n", titles.Select((title, index) => $"{index + 1}. {title}"));
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "NewsCheck", Dialogue = "뉴스", Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "NewsReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowLatestNewsAsync.003"));
            }
        }

        private async Task ShowDailyBriefingAsync()
        {
            DateTime today = DateTime.Today;
            string city = memory.WeatherCity?.Trim() ?? "";
            string weatherSummary;
            if (string.IsNullOrWhiteSpace(city))
            {
                weatherSummary = DialogueCatalog.Text("main.ShowDailyBriefingAsync.001");
            }
            else
            {
                try
                {
                    weatherSummary = await GetTodayWeatherSummaryAsync(city);
                }
                catch (Exception)
                {
                    weatherSummary = DialogueCatalog.Text("main.ShowDailyBriefingAsync.002");
                }
            }

            List<PlannerItem> todayReminders = memory.PlannerItems.Where(item => item.Type == PlannerItemType.Reminder && !item.IsCompleted && item.Date.HasValue && item.Date.Value.Date == today).OrderBy(item => item.Date).ToList();
            string scheduleSummary = todayReminders.Count == 0 ? DialogueCatalog.Text("main.ShowDailyBriefingAsync.003") : DialogueCatalog.Text("main.ShowDailyBriefingAsync.004") + string.Join("\n", todayReminders.Select(item => $"• {item.Date?.ToString("HH:mm") ?? "시간 미정"}  {item.Title}"));
            List<PlannerItem> pendingTodos = memory.PlannerItems.Where(item => item.Type == PlannerItemType.Todo && !item.IsCompleted).ToList();
            string todoSummary = pendingTodos.Count == 0 ? DialogueCatalog.Text("main.ShowDailyBriefingAsync.005") : DialogueCatalog.Text("main.ShowDailyBriefingAsync.006") + string.Join("\n", pendingTodos.Select((item, index) => $"{index + 1}. {item.Title}" + (item.Date.HasValue ? DialogueCatalog.Text("main.ShowDailyBriefingAsync.007", item.Date.Value) : "")));
            List<PlannerItem> todaysImportantDates = memory.PlannerItems.Where(item => item.Type == PlannerItemType.ImportantDate && item.Date.HasValue && (item.RepeatsAnnually ? item.Date.Value.Month == today.Month && item.Date.Value.Day == today.Day : item.Date.Value.Date == today)).ToList();
            string importantDateSummary = todaysImportantDates.Count == 0 ? DialogueCatalog.Text("main.ShowDailyBriefingAsync.008") : DialogueCatalog.Text("main.ShowDailyBriefingAsync.009") + string.Join("\n", todaysImportantDates.Select(item => $"• {item.Title}"));
            string dialogue = DialogueCatalog.Text("main.ShowDailyBriefingAsync.010", today.Month, today.Day) + $"{weatherSummary}\n\n{scheduleSummary}\n\n" + $"{todoSummary}\n\n{importantDateSummary}";
            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "DailyBriefing", Dialogue = "오늘 브리핑", Expression = "normal" });
            memory.History.Add(new DialogueRecord { Time = now, EventName = "DailyBriefingReply", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
        }

        private async Task<string> GetTodayWeatherSummaryAsync(string city)
        {
            string encodedCity = Uri.EscapeDataString(city);
            string geocodingUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={encodedCity}&count=1&language=ko&format=json";
            string geocodingJson = await weatherHttpClient.GetStringAsync(geocodingUrl);
            double latitude;
            double longitude;
            string placeName;
            using (JsonDocument document = JsonDocument.Parse(geocodingJson))
            {
                JsonElement root = document.RootElement;
                if (!root.TryGetProperty("results", out JsonElement results) || results.GetArrayLength() == 0)
                {
                    return DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.001", city);
                }

                JsonElement place = results[0];
                latitude = place.GetProperty("latitude").GetDouble();
                longitude = place.GetProperty("longitude").GetDouble();
                placeName = place.GetProperty("name").GetString() ?? city;
            }

            string latitudeText = latitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string longitudeText = longitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string weatherUrl = "https://api.open-meteo.com/v1/forecast" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" + "&forecast_days=1&timezone=auto";
            string weatherJson = await weatherHttpClient.GetStringAsync(weatherUrl);
            double minimumTemperature;
            double maximumTemperature;
            int weatherCode;
            double? precipitationProbability;
            using (JsonDocument document = JsonDocument.Parse(weatherJson))
            {
                JsonElement daily = document.RootElement.GetProperty("daily");
                if (daily.GetProperty("time").GetArrayLength() == 0)
                {
                    return DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.002");
                }

                minimumTemperature = daily.GetProperty("temperature_2m_min")[0].GetDouble();
                maximumTemperature = daily.GetProperty("temperature_2m_max")[0].GetDouble();
                weatherCode = daily.GetProperty("weather_code")[0].GetInt32();
                JsonElement probability = daily.GetProperty("precipitation_probability_max")[0];
                precipitationProbability = probability.ValueKind == JsonValueKind.Number ? probability.GetDouble() : null;
            }

            string description = DescribeWeatherCode(weatherCode);
            string precipitationText = precipitationProbability.HasValue ? DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.003", precipitationProbability.Value) : DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.004");
            return DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.005", placeName, description) + DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.006", minimumTemperature, maximumTemperature) + precipitationText;
        }

        private async Task ShowCurrentAirQualityAsync(string city)
        {
            try
            {
                string encodedCity = Uri.EscapeDataString(city);
                string geocodingUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={encodedCity}&count=1&language=ko&format=json";
                string geocodingJson = await weatherHttpClient.GetStringAsync(geocodingUrl);
                double latitude;
                double longitude;
                string placeName;
                using (JsonDocument document = JsonDocument.Parse(geocodingJson))
                {
                    JsonElement root = document.RootElement;
                    if (!root.TryGetProperty("results", out JsonElement results) || results.GetArrayLength() == 0)
                    {
                        ShowDialogue(DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.001", city));
                        return;
                    }

                    JsonElement place = results[0];
                    latitude = place.GetProperty("latitude").GetDouble();
                    longitude = place.GetProperty("longitude").GetDouble();
                    placeName = place.GetProperty("name").GetString() ?? city;
                }

                string latitudeText = latitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string longitudeText = longitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string airQualityUrl = "https://air-quality-api.open-meteo.com/v1/air-quality" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&current=pm10,pm2_5&timezone=auto";
                string airQualityJson = await weatherHttpClient.GetStringAsync(airQualityUrl);
                double pm10;
                double pm25;
                using (JsonDocument document = JsonDocument.Parse(airQualityJson))
                {
                    JsonElement current = document.RootElement.GetProperty("current");
                    pm10 = current.GetProperty("pm10").GetDouble();
                    pm25 = current.GetProperty("pm2_5").GetDouble();
                }

                string pm10Grade = pm10 <= 30 ? "좋음" : pm10 <= 80 ? "보통" : pm10 <= 150 ? "나쁨" : "매우 나쁨";
                string pm25Grade = pm25 <= 15 ? "좋음" : pm25 <= 35 ? "보통" : pm25 <= 75 ? "나쁨" : "매우 나쁨";
                string dialogue = DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.002", placeName) + DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.003", pm10, pm10Grade) + DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.004", pm25, pm25Grade) + DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.005");
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "AirQualityCheck", Dialogue = DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.006", city), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "AirQualityReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.007"));
            }
        }

        private async Task ShowWeeklyWeatherAsync(string city)
        {
            try
            {
                string encodedCity = Uri.EscapeDataString(city);
                string geocodingUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={encodedCity}&count=1&language=ko&format=json";
                string geocodingJson = await weatherHttpClient.GetStringAsync(geocodingUrl);
                double latitude;
                double longitude;
                string placeName;
                using (JsonDocument document = JsonDocument.Parse(geocodingJson))
                {
                    JsonElement root = document.RootElement;
                    if (!root.TryGetProperty("results", out JsonElement results) || results.GetArrayLength() == 0)
                    {
                        ShowDialogue(DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.001", city));
                        return;
                    }

                    JsonElement place = results[0];
                    latitude = place.GetProperty("latitude").GetDouble();
                    longitude = place.GetProperty("longitude").GetDouble();
                    placeName = place.GetProperty("name").GetString() ?? city;
                }

                string latitudeText = latitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string longitudeText = longitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string forecastUrl = "https://api.open-meteo.com/v1/forecast" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&daily=weather_code,temperature_2m_max,temperature_2m_min" + "&forecast_days=7&timezone=auto";
                string forecastJson = await weatherHttpClient.GetStringAsync(forecastUrl);
                List<string> forecastLines = new List<string>();
                using (JsonDocument document = JsonDocument.Parse(forecastJson))
                {
                    JsonElement daily = document.RootElement.GetProperty("daily");
                    JsonElement dates = daily.GetProperty("time");
                    JsonElement weatherCodes = daily.GetProperty("weather_code");
                    JsonElement maxTemperatures = daily.GetProperty("temperature_2m_max");
                    JsonElement minTemperatures = daily.GetProperty("temperature_2m_min");
                    for (int i = 0; i < dates.GetArrayLength(); i++)
                    {
                        string dateText = dates[i].GetString() ?? "";
                        DateTime date = DateTime.ParseExact(dateText, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                        int weatherCode = weatherCodes[i].GetInt32();
                        double maxTemperature = maxTemperatures[i].GetDouble();
                        double minTemperature = minTemperatures[i].GetDouble();
                        forecastLines.Add($"{date:MM/dd}: {DescribeWeatherCode(weatherCode)}, " + DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.002", minTemperature, maxTemperature));
                    }
                }

                string dialogue = DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.003", placeName) + string.Join("\n", forecastLines) + DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.004");
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeeklyWeatherCheck", Dialogue = DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.005", city), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeeklyWeatherReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.006"));
            }
        }

        private string DescribeWeatherCode(int code)
        {
            if (code == 0)
                return DialogueCatalog.Text("main.DescribeWeatherCode.001");
            if (code >= 1 && code <= 3)
                return DialogueCatalog.Text("main.DescribeWeatherCode.002");
            if (code == 45 || code == 48)
                return DialogueCatalog.Text("main.DescribeWeatherCode.003");
            if ((code >= 51 && code <= 67) || (code >= 80 && code <= 82))
                return DialogueCatalog.Text("main.DescribeWeatherCode.004");
            if ((code >= 71 && code <= 77) || code == 85 || code == 86)
                return DialogueCatalog.Text("main.DescribeWeatherCode.005");
            if (code >= 95 && code <= 99)
                return DialogueCatalog.Text("main.DescribeWeatherCode.006");
            return DialogueCatalog.Text("main.DescribeWeatherCode.007");
        }

        private async Task ConvertCurrencyAsync(string requestText)
        {
            try
            {
                string compactText = requestText.Replace(" ", "").Replace(",", "");
                var match = System.Text.RegularExpressions.Regex.Match(compactText, DialogueCatalog.Text("main.ConvertCurrencyAsync.001"), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (!match.Success)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ConvertCurrencyAsync.002"));
                    return;
                }

                decimal amount;
                bool hasValidAmount = decimal.TryParse(match.Groups["amount"].Value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out amount);
                if (!hasValidAmount || amount <= 0)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ConvertCurrencyAsync.003"));
                    return;
                }

                string currencyInput = match.Groups["currency"].Value.ToUpperInvariant();
                string currencyCode;
                string currencyName;
                if (currencyInput == "USD" || currencyInput == "달러")
                {
                    currencyCode = "USD";
                    currencyName = "미국 달러";
                }
                else if (currencyInput == "JPY" || currencyInput == "엔" || currencyInput == "엔화")
                {
                    currencyCode = "JPY";
                    currencyName = "일본 엔";
                }
                else
                {
                    currencyCode = "EUR";
                    currencyName = "유로";
                }

                string url = $"https://api.frankfurter.dev/v2/rate/{currencyCode.ToLowerInvariant()}/krw";
                string json = await weatherHttpClient.GetStringAsync(url);
                decimal rate;
                string rateDate;
                using (JsonDocument document = JsonDocument.Parse(json))
                {
                    JsonElement root = document.RootElement;
                    rate = root.GetProperty("rate").GetDecimal();
                    rateDate = root.GetProperty("date").GetString() ?? "";
                }

                decimal convertedAmount = amount * rate;
                string dialogue = DialogueCatalog.Text("main.ConvertCurrencyAsync.004", rateDate, amount, currencyName) + DialogueCatalog.Text("main.ConvertCurrencyAsync.005", convertedAmount);
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "CurrencyConversion", Dialogue = DialogueCatalog.Text("main.ConvertCurrencyAsync.006", requestText), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "CurrencyReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ConvertCurrencyAsync.007"));
            }
        }

        private async Task SearchWikipediaAsync(string searchTerm)
        {
            try
            {
                string encodedTerm = Uri.EscapeDataString(searchTerm);
                string searchUrl = $"https://ko.wikipedia.org/w/rest.php/v1/search/page?q={encodedTerm}&limit=1";
                string searchJson = await GetWikipediaJsonAsync(searchUrl);
                string title;
                string pageKey;
                using (JsonDocument document = JsonDocument.Parse(searchJson))
                {
                    JsonElement pages = document.RootElement.GetProperty("pages");
                    if (pages.GetArrayLength() == 0)
                    {
                        ShowDialogue(DialogueCatalog.Text("main.SearchWikipediaAsync.001", searchTerm));
                        return;
                    }

                    JsonElement page = pages[0];
                    title = page.GetProperty("title").GetString() ?? searchTerm;
                    pageKey = page.GetProperty("key").GetString() ?? title;
                }

                string encodedPageKey = Uri.EscapeDataString(pageKey);
                string summaryUrl = $"https://ko.wikipedia.org/api/rest_v1/page/summary/{encodedPageKey}";
                string summaryJson = await GetWikipediaJsonAsync(summaryUrl);
                string extract;
                using (JsonDocument document = JsonDocument.Parse(summaryJson))
                {
                    JsonElement root = document.RootElement;
                    if (root.TryGetProperty("title", out JsonElement titleElement))
                    {
                        title = titleElement.GetString() ?? title;
                    }

                    extract = root.TryGetProperty("extract", out JsonElement extractElement) ? extractElement.GetString() ?? "" : "";
                }

                extract = System.Net.WebUtility.HtmlDecode(extract).Trim();
                if (string.IsNullOrWhiteSpace(extract))
                {
                    extract = DialogueCatalog.Text("main.SearchWikipediaAsync.002");
                }

                DateTime searchCheckedAt = DateTime.Now;
                memory.LastInformationSearchTerm = searchTerm;
                memory.LastInformationSearchTitle = title;
                memory.LastInformationSearchExtract = extract;
                memory.LastInformationSearchAt = searchCheckedAt;
                string dialogue = DialogueCatalog.Text("main.SearchWikipediaAsync.003", title, extract) + DialogueCatalog.Text("main.SearchWikipediaAsync.004", searchCheckedAt) + DialogueCatalog.Text("main.SearchWikipediaAsync.005");
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "EncyclopediaSearch", Dialogue = DialogueCatalog.Text("main.SearchWikipediaAsync.006", searchTerm), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "EncyclopediaReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.SearchWikipediaAsync.007"));
            }
        }

        private async Task<string> GetWikipediaJsonAsync(string url)
        {
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.UserAgent.ParseAdd("NanikaWpf/1.0");
                using (HttpResponseMessage response = await weatherHttpClient.SendAsync(request))
                {
                    response.EnsureSuccessStatusCode();
                    return await response.Content.ReadAsStringAsync();
                }
            }
        }

        private string GetExpressionForMessage(string userMessage)
        {
            string message = userMessage.Replace(" ", "");
            // 슬프거나 지치고 힘든 감정
            if (message.Contains("우울") || message.Contains("슬퍼") || message.Contains("슬픈") || message.Contains("속상") || message.Contains("힘들") || message.Contains("힘든") || message.Contains("지쳤") || message.Contains("피곤") || message.Contains("스트레스"))
            {
                return "sigh";
            }

            // 기쁘거나 즐거운 감정
            if (message.Contains("행복") || message.Contains("기뻐") || message.Contains("신나") || message.Contains("즐거워") || message.Contains("좋은하루") || message.Contains("기분좋"))
            {
                return "happy";
            }

            // 놀라거나 당황한 감정
            if (message.Contains("깜짝") || message.Contains("놀랐") || message.Contains("헐") || message.Contains("말도안돼"))
            {
                return "surprised";
            }

            // 부끄럽거나 쑥스러운 감정
            if (message.Contains("부끄") || message.Contains("쑥스") || message.Contains("설레"))
            {
                return "shy";
            }

            // 특별한 감정 표현이 없으면 기본 표정
            return "normal";
        }

        private CharacterEmotion GetEmotionForMessage(string userMessage)
        {
            string message = userMessage.Replace(" ", "").Replace("\t", "");
            // 1. 부정 표현이 있는지 먼저 확인합니다.
            // "기쁘지 않은 건 아니야"처럼 부정이 다시 부정되는 표현은
            // 기쁨을 부정하는 말로 처리하지 않습니다.
            bool hasDoubleNegation = message.Contains("기쁘지않은건아니") || message.Contains("기쁘지않은건아냐") || message.Contains("기쁘지않은게아니") || message.Contains("행복하지않은건아니") || message.Contains("행복하지않은건아냐") || message.Contains("행복하지않은게아니");
            if (!hasDoubleNegation && ((message.Contains("행복") && HasNegatedEmotion(message, "행복")) || (message.Contains("기쁘") && HasNegatedEmotion(message, "기쁘")) || (message.Contains("기뻐") && HasNegatedEmotion(message, "기뻐"))))
            {
                return CharacterEmotion.Sad;
            }

            // 2. 기쁨과 불안이 함께 있으면 우선 불안을 반영합니다.
            if ((message.Contains("기쁘") || message.Contains("기뻐") || message.Contains("기쁜") || message.Contains("행복") || message.Contains("기대")) && (message.Contains("불안") || message.Contains("걱정") || message.Contains("두려")))
            {
                return CharacterEmotion.Sad;
            }

            // 3. 일반적인 슬픔·피로 표현
            if (message.Contains("우울") || message.Contains("슬퍼") || message.Contains("슬픈") || message.Contains("속상") || message.Contains("힘들") || message.Contains("힘든") || message.Contains("지쳤") || message.Contains("피곤") || message.Contains("스트레스") || message.Contains("불안") || message.Contains("무서워") || message.Contains("걱정돼") || message.Contains("어렵") || message.Contains("어려워") || message.Contains("어려웠") || message.Contains("막막"))
            {
                return CharacterEmotion.Sad;
            }

            // 4. 기쁨
            if (message.Contains("행복") || message.Contains("기뻐") || message.Contains("기쁘") || message.Contains("기쁜") || message.Contains("신나") || message.Contains("즐거워") || message.Contains("기분좋") || message.Contains("좋은일이있") || message.Contains("기대"))
            {
                return CharacterEmotion.Happy;
            }

            // 5. 놀람
            if (message.Contains("깜짝") || message.Contains("놀랐") || message.Contains("헐") || message.Contains("말도안돼") || message.Contains("대박") || message.Contains("믿기지않"))
            {
                return CharacterEmotion.Surprised;
            }

            // 6. 부끄러움이나 설렘
            if (message.Contains("부끄") || message.Contains("쑥스") || message.Contains("설레"))
            {
                return CharacterEmotion.Shy;
            }

            return CharacterEmotion.Neutral;
        }

        private bool HasNegatedEmotion(string message, string emotionWord)
        {
            int index = message.IndexOf(emotionWord, StringComparison.Ordinal);
            if (index < 0)
            {
                return false;
            }

            // 감정 표현 뒤에 이어지는 부분을 확인합니다.
            int start = index + emotionWord.Length;
            int length = Math.Min(10, message.Length - start);
            if (length <= 0)
            {
                return false;
            }

            string after = message.Substring(start, length);
            // "행복하지 않아", "기쁘지 않아", "기쁘진 않아" 등을 인식합니다.
            return after.StartsWith("하지않") || after.StartsWith("하지는않") || after.StartsWith("지않") || after.StartsWith("진않") || after.StartsWith("지는않") || after.StartsWith("지않아") || after.StartsWith("지않았") || after.StartsWith("지않습니다") || after.StartsWith("지않아요") || after.StartsWith("지는않아") || after.StartsWith("지는않았") || after.StartsWith("진않아") || after.StartsWith("진않았") || after.StartsWith("않아") || after.StartsWith("않은") || after.StartsWith("않고") || after.StartsWith("않다") || after.StartsWith("않아요") || after.StartsWith("않습니다");
        }

        private string GetImageForEmotion(CharacterEmotion emotion)
        {
            switch (emotion)
            {
                case CharacterEmotion.Happy:
                    return "happy";
                case CharacterEmotion.Sad:
                    return "sigh";
                case CharacterEmotion.Surprised:
                    return "surprised";
                case CharacterEmotion.Shy:
                    return "shy";
                default:
                    return "normal";
            }
        }

        private void ConfirmAndDeleteMemory(string target)
        {
            string title;
            string message;
            switch (target)
            {
                case "History":
                    title = "대화 기록 삭제";
                    message = DialogueCatalog.Text("main.ConfirmAndDeleteMemory.001") + DialogueCatalog.Text("main.ConfirmAndDeleteMemory.002");
                    break;
                case "Likes":
                    title = DialogueCatalog.Text("main.ConfirmAndDeleteMemory.003");
                    message = DialogueCatalog.Text("main.ConfirmAndDeleteMemory.004") + DialogueCatalog.Text("main.ConfirmAndDeleteMemory.005");
                    break;
                case "Dislikes":
                    title = DialogueCatalog.Text("main.ConfirmAndDeleteMemory.006");
                    message = DialogueCatalog.Text("main.ConfirmAndDeleteMemory.007") + DialogueCatalog.Text("main.ConfirmAndDeleteMemory.008");
                    break;
                case "AllPreferences":
                    title = "취향 전체 삭제";
                    message = DialogueCatalog.Text("main.ConfirmAndDeleteMemory.009") + DialogueCatalog.Text("main.ConfirmAndDeleteMemory.010") + DialogueCatalog.Text("main.ConfirmAndDeleteMemory.011");
                    break;
                case "NanikaLikes":
                    title = DialogueCatalog.Text("main.ConfirmAndDeleteMemory.012");
                    message = DialogueCatalog.Text("main.ConfirmAndDeleteMemory.013") + DialogueCatalog.Text("main.ConfirmAndDeleteMemory.014");
                    break;
                default:
                    return;
            }

            MessageBoxResult result = MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (result != MessageBoxResult.Yes)
            {
                ShowDialogue(DialogueCatalog.Text("main.ConfirmAndDeleteMemory.015"));
                return;
            }

            switch (target)
            {
                case "History":
                    memory.History.Clear();
                    memory.LastDialogue = "";
                    SaveMemory();
                    ShowDialogue(DialogueCatalog.Text("main.ConfirmAndDeleteMemory.016"));
                    break;
                case "Likes":
                    preferenceMemory.ClearLikes();
                    ShowDialogue(DialogueCatalog.Text("main.ConfirmAndDeleteMemory.017"));
                    break;
                case "Dislikes":
                    preferenceMemory.ClearDislikes();
                    ShowDialogue(DialogueCatalog.Text("main.ConfirmAndDeleteMemory.018"));
                    break;
                case "AllPreferences":
                    preferenceMemory.ClearAll();
                    ShowDialogue(DialogueCatalog.Text("main.ConfirmAndDeleteMemory.019"));
                    break;
                case "NanikaLikes":
                    memory.NanikaLikes.Clear();
                    SaveMemory();
                    ShowDialogue(DialogueCatalog.Text("main.ConfirmAndDeleteMemory.020"));
                    break;
            }
        }

        // 대사 출력 관련
        private string currentDialogue = "";
        private int dialogueIndex = 0;
        // 드문 상호작용 대사는 타자 출력과 읽기 시간이 끝날 때까지 보호합니다.
        private bool isProtectedDialogueActive;
        private string? deferredDialogueExpression;
        private readonly Queue<Action> deferredProtectedDialogues = new();
        private readonly Queue<Action> deferredDialogues = new();
        // 타이머
        private System.Windows.Threading.DispatcherTimer idleTimer = new System.Windows.Threading.DispatcherTimer();
        // 대화 데이터
        private DialogueData dialogueData = new DialogueData();
        // 캐릭터의 기억 데이터
        private DialogueMemory memory = new DialogueMemory();
        private string ExtractPreferenceItem(string message, string[] markers)
        {
            foreach (string marker in markers)
            {
                int index = message.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    continue;
                // 좋아해/싫어해 표현 앞부분만 가져옵니다.
                string item = message.Substring(0, index).Trim();
                // 앞에 붙은 인사말이나 자기소개 표현을 정리합니다.
                string[] prefixes =
                {
                    "안녕하세요",
                    "안녕!",
                    "안녕",
                    "저는",
                    "제가",
                    "나는",
                    "난",
                    "내가",
                    "저"
                };
                foreach (string prefix in prefixes)
                {
                    item = item.TrimStart();
                    if (item.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        item = item.Substring(prefix.Length).Trim();
                    }
                }

                // 문장 끝의 조사와 문장부호를 정리합니다.
                item = item.Trim(' ', '.', '!', '?', ',', '，');
                string[] particles =
                {
                    "으로",
                    "에서",
                    "에게",
                    "까지",
                    "은",
                    "는",
                    "이",
                    "가",
                    "을",
                    "를",
                    "도"
                };
                foreach (string particle in particles)
                {
                    if (item.EndsWith(particle, StringComparison.Ordinal) && item.Length > particle.Length)
                    {
                        item = item.Substring(0, item.Length - particle.Length).Trim();
                        break;
                    }
                }

                return item;
            }

            return string.Empty;
        }

        public MainWindow()
        {
            dialogueTimer = new System.Windows.Threading.DispatcherTimer();
            speechHideTimer = new System.Windows.Threading.DispatcherTimer();
            windowSizeSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
            windowSizeSaveTimer.Tick += (_, _) =>
            {
                windowSizeSaveTimer.Stop();
                if (hasInitializedWindowLayout && !isCompactView)
                {
                    memory.WindowWidth = expandedWindowWidth;
                    memory.WindowHeight = expandedWindowHeight;
                    SaveMemory();
                }
            };
            InitializeComponent();
            dialogueData = LoadDialogues();
            memory = LoadMemory();
            DialogueCatalog.StyleProvider = () => memory.DialogueStyle;
            openAiSettings = OpenAiSettingsStore.Load();
            EnsureDailyGoal();
            if (memory.WindowWidth is > 0 and < 10000)
            {
                expandedWindowWidth = memory.WindowWidth.Value;
                Width = expandedWindowWidth;
            }

            if (memory.WindowHeight is > 0 and < 10000)
            {
                expandedWindowHeight = memory.WindowHeight.Value;
                Height = expandedWindowHeight;
            }

            // 이전에 저장한 창 위치 복원
            if (memory.WindowLeft.HasValue && memory.WindowTop.HasValue)
            {
                double workLeft = SystemParameters.WorkArea.Left;
                double workTop = SystemParameters.WorkArea.Top;
                double workRight = SystemParameters.WorkArea.Right;
                double workBottom = SystemParameters.WorkArea.Bottom;
                Left = Math.Max(workLeft, Math.Min(memory.WindowLeft.Value, workRight - Width));
                Top = Math.Max(workTop, Math.Min(memory.WindowTop.Value, workBottom - Height));
            }

            LoadCompactPortraitImage();
            ApplyCompactView(memory.CompactViewEnabled, persist: false);
            UpdateAiUsageDisplay();
            UpdateAffinityDisplay();
            SetCharacterImage("normal");
            InitializeEyeBlinkAnimation();
            eventManager = new Nanika.Events.EventManager();
            dialogueManager = new DialogueManager();
            conversationService = new ConversationService(new FreeConversationEngine(preferenceMemory, memory.NanikaLikes, () => memory.DialogueStyle));
            eventManager.EventTriggered += OnEventTriggered;
            // 이전 실행 이후 얼마나 시간이 지났는지 계산
            TimeSpan timeSinceLastLaunch = memory.LastLaunchTime.HasValue ? DateTime.Now - memory.LastLaunchTime.Value : TimeSpan.Zero;
            // 실행 횟수가 1이면 첫 실행 대사
            bool isFirstLaunch = memory.LaunchCount == 0;
            // 이번 실행을 기록
            memory.LaunchCount++;
            // 현재 실행 시간을 기억
            memory.LastLaunchTime = DateTime.Now;
            SaveMemory();
            if (TryShowImportantDateGreeting())
            {
                // 오늘의 기념일 대사를 표시했습니다.
            }
            else if (isFirstLaunch)
            {
                eventManager.Trigger(EventType.OnFirstLaunch);
            }
            else if (timeSinceLastLaunch.TotalHours >= 24)
            {
                eventManager.Trigger(EventType.OnLongAbsence);
            }
            else if (TryShowTimeGreeting())
            {
                // 시간대 인사를 표시했습니다.
            }
            else
            {
                eventManager.Trigger(EventType.OnReturnLaunch);
            }

            // Idle 타이머
            idleTimer = new System.Windows.Threading.DispatcherTimer();
            idleTimer.Interval = TimeSpan.FromSeconds(1);
            idleTimer.Tick += IdleTimer_Tick;
            // 대사 타자 효과 타이머
            dialogueTimer.Interval = TimeSpan.FromMilliseconds(12);
            dialogueTimer.Tick += DialogueTimer_Tick;
            // 말풍선 숨김 타이머
            speechHideTimer.Interval = TimeSpan.FromSeconds(5);
            speechHideTimer.Tick += SpeechHideTimer_Tick;
            // Idle 타이머 시작
            idleTimer.Start();
            // 자동 대사 타이머 설정
            autoTalkTimer.Interval = TimeSpan.FromSeconds(60);
            autoTalkTimer.Tick += AutoTalkTimer_Tick;
            autoTalkTimer.Start();
            appWatchTimer.Interval = TimeSpan.FromSeconds(2);
            appWatchTimer.Tick += AppWatchTimer_Tick;
            appWatchTimer.Start();
            resourceMonitorTimer.Interval = TimeSpan.FromSeconds(10);
            resourceMonitorTimer.Tick += ResourceMonitorTimer_Tick;
            resourceMonitorTimer.Start();
            if (memory.ClipboardMonitorEnabled)
            {
                lastClipboardText = ReadClipboardText();
            }

            clipboardMonitorTimer.Interval = TimeSpan.FromSeconds(1);
            clipboardMonitorTimer.Tick += ClipboardMonitorTimer_Tick;
            clipboardMonitorTimer.Start();
            musicSessionTimer.Interval = TimeSpan.FromSeconds(10);
            musicSessionTimer.Tick += MusicSessionTimer_Tick;
            musicSessionTimer.Start();
            hasInitializedWindowLayout = true;
            if (!memory.WindowWidth.HasValue || !memory.WindowHeight.HasValue)
            {
                memory.WindowWidth = expandedWindowWidth;
                memory.WindowHeight = expandedWindowHeight;
                SaveMemory();
            }
        }

        private bool TryShowImportantDateGreeting()
        {
            DateTime today = DateTime.Today;
            PlannerItem? todayDate = memory.PlannerItems.FirstOrDefault(item => item.Type == PlannerItemType.ImportantDate && item.Date.HasValue && (item.RepeatsAnnually ? item.Date.Value.Month == today.Month && item.Date.Value.Day == today.Day : item.Date.Value.Date == today) && item.LastNotifiedDate?.Date != today);
            if (todayDate == null)
            {
                return false;
            }

            todayDate.LastNotifiedDate = today;
            string dialogue = todayDate.RepeatsAnnually ? DialogueCatalog.Text("main.TryShowImportantDateGreeting.001", todayDate.Title) : DialogueCatalog.Text("main.TryShowImportantDateGreeting.002", todayDate.Title);
            string expression = todayDate.RepeatsAnnually ? "happy" : "normal";
            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "ImportantDateGreeting", Dialogue = dialogue, Expression = expression });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            lastInteractionTime = now;
            SaveMemory();
            SetCharacterImage(expression);
            ShowDialogue(dialogue);
            return true;
        }

        private void TextFile_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void TextFile_Drop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
            {
                return;
            }

            string filePath = files[0];
            string extension = System.IO.Path.GetExtension(filePath);
            if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                ExtractZipAfterConfirm(filePath);
                return;
            }

            if (extension.Equals(".7z", StringComparison.OrdinalIgnoreCase))
            {
                ExtractSevenZipAfterConfirm(filePath);
                return;
            }

            try
            {
                var lines = new List<string>();
                using (var reader = new System.IO.StreamReader(filePath))
                {
                    for (int i = 0; i < 5 && !reader.EndOfStream; i++)
                    {
                        string? line = reader.ReadLine();
                        if (line == null)
                        {
                            break;
                        }

                        if (line.Length > 180)
                        {
                            line = line.Substring(0, 180) + "…";
                        }

                        lines.Add(line);
                    }
                }

                string preview = string.Join(Environment.NewLine, lines);
                string dialogue = string.IsNullOrWhiteSpace(preview) ? DialogueCatalog.Text("main.TextFile_Drop.001") : DialogueCatalog.Text("main.TextFile_Drop.002", preview);
                ShowDialogue(dialogue);
            }
            catch
            {
                ShowDialogue(DialogueCatalog.Text("main.TextFile_Drop.003"));
            }
        }

        private void ExtractZipAfterConfirm(string zipPath)
        {
            void ShowStyled(string text)
            {
                ShowDialogue(text);
            }

            string? parentFolder = System.IO.Path.GetDirectoryName(zipPath);
            if (string.IsNullOrWhiteSpace(parentFolder))
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractZipAfterConfirm.001"));
                return;
            }

            string folderName = System.IO.Path.GetFileNameWithoutExtension(zipPath) + "_압축해제";
            string destinationFolder = System.IO.Path.Combine(parentFolder, folderName);
            if (System.IO.Directory.Exists(destinationFolder))
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractZipAfterConfirm.002", folderName));
                return;
            }

            var answer = System.Windows.MessageBox.Show(this, DialogueCatalog.Text("main.ExtractZipAfterConfirm.003", System.IO.Path.GetFileName(zipPath), folderName), "압축 파일", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
            if (answer != System.Windows.MessageBoxResult.Yes)
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractZipAfterConfirm.004"));
                return;
            }

            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, destinationFolder);
                ShowStyled(DialogueCatalog.Text("main.ExtractZipAfterConfirm.005", folderName));
            }
            catch (Exception)
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractZipAfterConfirm.006"));
            }
        }

        private string? FindSevenZipExecutable()
        {
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string[] possiblePaths =
            {
                System.IO.Path.Combine(programFiles, "7-Zip", "7z.exe"),
                System.IO.Path.Combine(programFilesX86, "7-Zip", "7z.exe")
            };
            foreach (string path in possiblePaths)
            {
                if (System.IO.File.Exists(path))
                {
                    return path;
                }
            }

            return null;
        }

        private async void ExtractSevenZipAfterConfirm(string archivePath)
        {
            void ShowStyled(string text)
            {
                ShowDialogue(text);
            }

            string? sevenZipPath = FindSevenZipExecutable();
            if (sevenZipPath == null)
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.001"));
                return;
            }

            string? parentFolder = System.IO.Path.GetDirectoryName(archivePath);
            if (string.IsNullOrWhiteSpace(parentFolder))
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.002"));
                return;
            }

            string folderName = System.IO.Path.GetFileNameWithoutExtension(archivePath) + "_압축해제";
            string destinationFolder = System.IO.Path.Combine(parentFolder, folderName);
            if (System.IO.Directory.Exists(destinationFolder))
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.003", folderName));
                return;
            }

            var answer = System.Windows.MessageBox.Show(this, DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.004", System.IO.Path.GetFileName(archivePath), folderName), "압축 파일", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
            if (answer != System.Windows.MessageBoxResult.Yes)
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.005"));
                return;
            }

            try
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.006"));
                var startInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = sevenZipPath,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                startInfo.ArgumentList.Add("x");
                startInfo.ArgumentList.Add(archivePath);
                startInfo.ArgumentList.Add("-o" + destinationFolder);
                startInfo.ArgumentList.Add("-y");
                using System.Diagnostics.Process? process = System.Diagnostics.Process.Start(startInfo);
                if (process == null)
                {
                    ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.007"));
                    return;
                }

                await process.WaitForExitAsync();
                if (process.ExitCode == 0)
                {
                    ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.008", folderName));
                }
                else
                {
                    ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.009"));
                }
            }
            catch (Exception)
            {
                ShowStyled(DialogueCatalog.Text("main.ExtractSevenZipAfterConfirm.010"));
            }
        }

        private async void MusicSessionTimer_Tick(object? sender, EventArgs e)
        {
            if (isCheckingMusicSession || SpeechBubblePopup.IsOpen)
            {
                return;
            }

            isCheckingMusicSession = true;
            try
            {
                mediaSessionManager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                var session = mediaSessionManager.GetCurrentSession();
                if (session == null)
                {
                    wasMusicPlaying = false;
                    return;
                }

                var playbackStatus = session.GetPlaybackInfo().PlaybackStatus;
                // 재생 중이던 음악이 일시정지되면 한 번 반응합니다.
                if (playbackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                {
                    if (wasMusicPlaying)
                    {
                        wasMusicPlaying = false;
                        ShowMusicReaction(DialogueCatalog.Text("main.MusicSessionTimer_Tick.001"));
                    }

                    return;
                }

                if (playbackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    wasMusicPlaying = false;
                    return;
                }

                wasMusicPlaying = true;
                var properties = await session.TryGetMediaPropertiesAsync();
                if (SpeechBubblePopup.IsOpen || session.GetPlaybackInfo().PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    return;
                }

                string title = properties.Title?.Trim() ?? "";
                string artist = properties.Artist?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(title))
                {
                    return;
                }

                string trackKey = $"{session.SourceAppUserModelId}|{title}|{artist}";
                if (trackKey == lastAnnouncedTrackKey)
                {
                    return;
                }

                lastAnnouncedTrackKey = trackKey;
                string dialogue = string.IsNullOrWhiteSpace(artist) ? DialogueCatalog.Text("main.MusicSessionTimer_Tick.002", title) : DialogueCatalog.Text("main.MusicSessionTimer_Tick.003", title, artist);
                ShowMusicReaction(dialogue);
            }
            catch (Exception)
            {
                musicSessionTimer.Stop();
                ShowDialogue(DialogueCatalog.Text("main.MusicSessionTimer_Tick.004"));
            }
            finally
            {
                isCheckingMusicSession = false;
            }
        }

        private void ShowMusicReaction(string dialogue)
        {
            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "MusicReaction", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            lastInteractionTime = now;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
        }

        private void ResourceMonitorTimer_Tick(object? sender, EventArgs e)
        {
            if (!TryGetSystemUsage(out double cpuPercent, out uint memoryPercent))
            {
                return;
            }

            bool isHighUsage = cpuPercent >= 85 || memoryPercent >= 90;
            if (isHighUsage)
            {
                highResourceSamples++;
                lowResourceSamples = 0;
                // 높은 사용량이 30초 이어졌을 때 한 번만 반응합니다.
                if (highResourceSamples >= 3 && !resourceWarningActive)
                {
                    resourceWarningActive = true;
                    {
                        if (cpuPercent >= 85 && memoryPercent >= 90)
                        {
                            pendingResourceDialogue = DialogueCatalog.Text("main.ResourceMonitorTimer_Tick.001");
                        }
                        else if (cpuPercent >= 85)
                        {
                            pendingResourceDialogue = DialogueCatalog.Text("main.ResourceMonitorTimer_Tick.002");
                        }
                        else
                        {
                            pendingResourceDialogue = DialogueCatalog.Text("main.ResourceMonitorTimer_Tick.003");
                        }
                    }
                }
            }
            else if (cpuPercent < 65 && memoryPercent < 80)
            {
                highResourceSamples = 0;
                lowResourceSamples++;
                // 사용량이 충분히 내려오면 다음 알림을 준비합니다.
                if (lowResourceSamples >= 3)
                {
                    resourceWarningActive = false;
                    lowResourceSamples = 0;
                }
            }
            else
            {
                highResourceSamples = 0;
                lowResourceSamples = 0;
            }

            // 말풍선이 닫힌 뒤 대사를 보여줍니다.
            if (pendingResourceDialogue != null && !isDragging && !SpeechBubblePopup.IsOpen)
            {
                string dialogue = pendingResourceDialogue;
                pendingResourceDialogue = null;
                ShowResourceReaction(dialogue);
            }
        }

        private bool TryGetSystemUsage(out double cpuPercent, out uint memoryPercent)
        {
            cpuPercent = 0;
            memoryPercent = 0;
            if (!GetSystemTimes(out NativeFileTime idleTime, out NativeFileTime kernelTime, out NativeFileTime userTime))
            {
                return false;
            }

            var memoryStatus = new SystemMemoryStatus
            {
                Length = (uint)Marshal.SizeOf<SystemMemoryStatus>()
            };
            if (!GlobalMemoryStatusEx(ref memoryStatus))
            {
                return false;
            }

            memoryPercent = memoryStatus.MemoryLoad;
            ulong idle = idleTime.ToUInt64();
            ulong kernel = kernelTime.ToUInt64();
            ulong user = userTime.ToUInt64();
            // 첫 확인에서는 다음 측정과 비교할 기준값만 저장합니다.
            if (!hasPreviousSystemTimes)
            {
                SaveCpuSample(idle, kernel, user);
                return false;
            }

            ulong idleDelta = idle - previousIdleTime;
            ulong totalDelta = (kernel - previousKernelTime) + (user - previousUserTime);
            SaveCpuSample(idle, kernel, user);
            if (totalDelta == 0)
            {
                return false;
            }

            cpuPercent = (1.0 - (double)idleDelta / totalDelta) * 100.0;
            cpuPercent = Math.Clamp(cpuPercent, 0.0, 100.0);
            return true;
        }

        private void SaveCpuSample(ulong idle, ulong kernel, ulong user)
        {
            previousIdleTime = idle;
            previousKernelTime = kernel;
            previousUserTime = user;
            hasPreviousSystemTimes = true;
        }

        private void ShowResourceReaction(string dialogue)
        {
            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "SystemResourceReaction", Dialogue = dialogue, Expression = "sigh" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            lastDialogueTime = now;
            lastInteractionTime = now;
            SaveMemory();
            SetCharacterImage("sigh");
            ShowDialogue(dialogue);
        }

        private DialogueData LoadDialogues()
        {
            return new DialogueData
            {
                Events = JsonSerializer.Deserialize<Dictionary<string, List<DialogueEntry>>>(DialogueCatalog.ReadSection("events").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new()
            };
        }

        private DialogueMemory LoadMemory()
        {
            string filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "memory.json");
            if (!File.Exists(filePath))
            {
                return new DialogueMemory();
            }

            try
            {
                string json = File.ReadAllText(filePath);
                DialogueMemory loadedMemory = JsonSerializer.Deserialize<DialogueMemory>(json) ?? new DialogueMemory();
                loadedMemory.PlannerItems ??= new List<PlannerItem>();
                return loadedMemory;
            }
            catch (JsonException)
            {
                MessageBox.Show(DialogueCatalog.Text("main.LoadMemory.001"));
                return new DialogueMemory();
            }
        }

        private void UpdateAffinityDisplay()
        {
            AffinityStageText.Text = memory.AffinityStage;
            AffinityValueText.Text = $"{memory.Affinity} / 1000";
            AffinityProgressBar.Value = memory.Affinity;
        }

        private void SaveMemory()
        {
            string dataFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            string filePath = Path.Combine(dataFolder, "memory.json");
            try
            {
                Directory.CreateDirectory(dataFolder);
                string json = JsonSerializer.Serialize(memory, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(filePath, json);
                // 실제 파일이 생성되었는지 확인
                if (!File.Exists(filePath))
                {
                    MessageBox.Show(DialogueCatalog.Text("main.SaveMemory.001", filePath));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(DialogueCatalog.Text("main.SaveMemory.002", ex.Message, filePath));
            }
        }

        private bool UpdateAffinity(EventType eventType)
        {
            // 일반 클릭은 호감도를 변경하지 않습니다.
            if (eventType != EventType.OnHeadPat && eventType != EventType.OnBodyClick && eventType != EventType.OnBodyClickCombo)
            {
                return false;
            }

            DateTime now = DateTime.Now;
            // 콤보 성공 후 2분 동안 몸통 클릭과 콤보의
            // 호감도 보상을 차단합니다.
            if ((eventType == EventType.OnBodyClick || eventType == EventType.OnBodyClickCombo) && now - lastBodyComboRewardTime < BodyComboRewardCooldown)
            {
                return false;
            }

            // 머리 쓰다듬기는 기존 2분 쿨타임을 유지합니다.
            if (eventType == EventType.OnHeadPat && now - lastAffinityRewardTime < AffinityRewardCooldown)
            {
                return false;
            }

            string previousStage = GetAffinityKey();
            int reward;
            if (eventType == EventType.OnHeadPat)
            {
                // 기존 머리 쓰다듬기 보상
                if (memory.Affinity < 100)
                {
                    reward = -2;
                }
                else if (memory.Affinity < 300)
                {
                    reward = 3;
                }
                else if (memory.Affinity < 500)
                {
                    reward = 5;
                }
                else if (memory.Affinity < 800)
                {
                    reward = 8;
                }
                else
                {
                    reward = 12;
                }

                lastAffinityRewardTime = now;
            }
            else if (eventType == EventType.OnBodyClickCombo)
            {
                // 콤보 성공 보상
                reward = 5;
                // 콤보 보상을 지급한 시점부터 2분 쿨타임 시작
                lastBodyComboRewardTime = now;
            }
            else
            {
                // 일반 몸통 클릭 보상
                if (memory.Affinity < 100)
                {
                    reward = 1;
                }
                else if (memory.Affinity < 300)
                {
                    reward = 2;
                }
                else if (memory.Affinity < 500)
                {
                    reward = 4;
                }
                else if (memory.Affinity < 800)
                {
                    reward = 6;
                }
                else
                {
                    reward = 10;
                }
            }

            // 호감도를 0~1000 범위로 제한
            memory.Affinity = Math.Max(0, Math.Min(1000, memory.Affinity + reward));
            string currentStage = GetAffinityKey();
            SaveMemory();
            UpdateAffinityDisplay();
            return previousStage != currentStage;
        }

        private string GetAffinityKey()
        {
            if (memory.Affinity < 100)
                return "Stranger";
            if (memory.Affinity < 300)
                return "Acquaintance";
            if (memory.Affinity < 500)
                return "Friendly";
            if (memory.Affinity < 800)
                return "Close";
            return "Special";
        }

        private void OnEventTriggered(EventType eventType)
        {
            // 연속 클릭으로 보호 중인 대사를 다시 시작하거나 보상을 중복 처리하지 않습니다.
            // 다른 경로에서 발생한 단계 상승 대사는 선택한 뒤 대기열에 보관합니다.
            if (isProtectedDialogueActive && eventType != EventType.OnAffinityStageUp)
            {
                return;
            }

            if ((eventType == EventType.OnIdle || eventType == EventType.OnAutoTalk) && (TryShowMoodAutoTalk() || TryShowInterestAutoTalk() || TryShowDailyGoalAutoTalk()))
            {
                return;
            }

            // 머리를 쓰다듬으면 나니카가 쑥스러워합니다.
            if (eventType == EventType.OnHeadPat || isPettingGesture)
            {
                memory.MoodScore = Math.Min(3, memory.MoodScore + 1);
                memory.MoodUpdatedAt = DateTime.Now;
                memory.CurrentMood = "shy";
                SaveMemory();
            }

            // 친밀도 단계 상승 이벤트는 친밀도를 다시 올리지 않음
            if (eventType != EventType.OnAffinityStageUp)
            {
                bool stageChanged = UpdateAffinity(eventType);
                // 단계가 상승했다면 특별 대사를 먼저 처리
                if (stageChanged)
                {
                    eventManager.Trigger(EventType.OnAffinityStageUp);
                    // 일반 클릭 대사는 출력하지 않음
                    return;
                }
            }

            string eventName = eventType.ToString();
            string styleId = string.IsNullOrWhiteSpace(memory.DialogueStyle) ? "tsundere" : memory.DialogueStyle.Trim();
            string stageEventName = $"{eventName}_{GetAffinityKey()}";
            string styledStageEventName = $"{stageEventName}_{styleId}";
            string styledEventName = $"{eventName}_{styleId}";
            List<DialogueEntry> choices;
            // 말투와 친밀도 단계에 맞는 대사가 있으면 우선 사용합니다.
            if (dialogueData.Events.TryGetValue(styledStageEventName, out var styledStageChoices) && styledStageChoices.Count > 0)
            {
                choices = styledStageChoices;
            }
            else if (dialogueData.Events.TryGetValue(styledEventName, out var styledChoices) && styledChoices.Count > 0)
            {
                choices = styledChoices;
            }
            else if (dialogueData.Events.TryGetValue(stageEventName, out var stageChoices) && stageChoices.Count > 0)
            {
                choices = stageChoices;
            }
            else if (eventType != EventType.OnAffinityStageUp && dialogueData.Events.TryGetValue(eventName, out var normalChoices) && normalChoices.Count > 0)
            {
                choices = normalChoices;
            }
            else
            {
                return;
            }

            // JSON 문장을 자동 변환하지 않고 그대로 표시합니다.
            string GetDisplayedDialogue(DialogueEntry entry)
            {
                return entry.dialogue;
            }

            // 최근 5개의 대사를 가져와 반복 방지 목록을 만듭니다.
            var recentDialogues = memory.History.TakeLast(5).Select(record => record.Dialogue).ToHashSet();
            var availableChoices = choices.FindAll(entry => !recentDialogues.Contains(GetDisplayedDialogue(entry)));
            if (availableChoices.Count == 0)
            {
                availableChoices = choices.FindAll(entry => GetDisplayedDialogue(entry) != memory.LastDialogue);
            }

            if (availableChoices.Count == 0)
            {
                availableChoices = choices;
            }

            var selected = availableChoices[random.Next(availableChoices.Count)];
            string selectedDialogue = GetDisplayedDialogue(selected);
            // 선택된 JSON 대사에 지정된 표정을 그대로 사용합니다.
            string selectedExpression = selected.expression;
            memory.History.Add(new DialogueRecord { Time = DateTime.Now, EventName = eventName, Dialogue = selectedDialogue, Expression = selectedExpression });
            memory.LastDialogue = selectedDialogue;
            memory.InteractionCount++;
            SaveMemory();
            if (eventType == EventType.OnHeadPat ||
                eventType == EventType.OnBodyClickCombo ||
                eventType == EventType.OnAffinityStageUp ||
                isPettingGesture)
            {
                ShowProtectedDialogue(selectedDialogue, selectedExpression);
            }
            else
            {
                SetCharacterImage(selectedExpression);
                ShowDialogue(selectedDialogue);
            }
        }

        private void ShowProtectedDialogue(string dialogue, string expression)
        {
            if (isProtectedDialogueActive)
            {
                deferredProtectedDialogues.Enqueue(() => ShowProtectedDialogue(dialogue, expression));
                return;
            }

            SetCharacterImage(expression);
            ShowDialogue(dialogue);
            isProtectedDialogueActive = SpeechBubblePopup.IsOpen;
        }

        private void DeferDialogue(string dialogue, string? buttonText = null, Action? action = null)
        {
            string? expression = deferredDialogueExpression;
            deferredDialogueExpression = null;
            deferredDialogues.Enqueue(() =>
            {
                if (expression != null)
                {
                    SetCharacterImage(expression);
                }

                if (buttonText != null && action != null)
                {
                    ShowDialogueWithAction(dialogue, buttonText, action);
                }
                else
                {
                    ShowDialogue(dialogue);
                }
            });
        }

        private void ShowNextDeferredDialogue()
        {
            // 단계 상승 등 중요한 대사를 먼저 표시하고, 입력 명령의 응답을 이어서 보여줍니다.
            while (!isProtectedDialogueActive && !SpeechBubblePopup.IsOpen)
            {
                Action? next = deferredProtectedDialogues.Count > 0
                    ? deferredProtectedDialogues.Dequeue()
                    : deferredDialogues.Count > 0 ? deferredDialogues.Dequeue() : null;
                if (next == null)
                {
                    return;
                }

                next();
            }
        }

        private void ShowDialogue(string dialogue)
        {
            if (isProtectedDialogueActive)
            {
                if (!string.IsNullOrWhiteSpace(dialogue))
                {
                    DeferDialogue(dialogue);
                }
                return;
            }

            if (string.IsNullOrWhiteSpace(dialogue))
            {
                dialogueTimer.Stop();
                speechHideTimer.Stop();
                pendingSpeechAction = null;
                SpeechActionButton.Visibility = Visibility.Collapsed;
                SpeechBubblePopup.IsOpen = false;
                return;
            }

            dialogueTimer.Stop();
            speechHideTimer.Stop();
            speechHideTimer.Interval = TimeSpan.FromSeconds(5);
            pendingSpeechAction = null;
            SpeechActionButton.Visibility = Visibility.Collapsed;
            lastDialogueTime = DateTime.Now;
            currentDialogue = dialogue;
            dialogueIndex = 0;
            SpeechText.Text = "";
            SpeechBubblePopup.IsOpen = true;
            PlaySpeakingPulse();
            dialogueTimer.Start();
        }

        private void DialogueTimer_Tick(object? sender, EventArgs e)
        {
            if (dialogueIndex < currentDialogue.Length)
            {
                SpeechText.Text += currentDialogue[dialogueIndex];
                dialogueIndex++;
            }
            else
            {
                dialogueTimer.Stop();
                speechHideTimer.Start();
            }
        }

        private void SpeechHideTimer_Tick(object? sender, EventArgs e)
        {
            speechHideTimer.Stop();
            SpeechBubblePopup.IsOpen = false;
            isProtectedDialogueActive = false;
            deferredDialogueExpression = null;
            ShowNextDeferredDialogue();
        }

        // ==========================================
        // 왼쪽 마우스 버튼을 누름
        // ==========================================
        private void Window_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Point pointerPosition = e.GetPosition(this);
            activeResizeEdges = GetResizeEdges(pointerPosition);
            if (activeResizeEdges != 0)
            {
                isWindowMouseGestureActive = false;
                isDragging = false;
                pettingGestureId++;
                resizeStartScreen = PointToScreen(pointerPosition);
                resizeStartBounds = new Rect(Left, Top, ActualWidth, ActualHeight);
                UpdateResizeCursor(activeResizeEdges);
                Mouse.Capture(this);
                e.Handled = true;
                return;
            }

            // 이전 클릭이나 쓰다듬기 상태를 초기화합니다.
            isWindowMouseGestureActive = false;
            mouseDownOnCharacterArea = false;
            pettingCandidate = false;
            pettingDetected = false;
            pettingHead = false;
            pettingTravel = 0;
            pettingDirection = 0;
            pettingDirectionChanges = 0;
            pettingReactionShown = false;
            pettingGestureId++;
            isDragging = false;
            // 입력창이나 버튼을 누른 동작은 창 이동으로 처리하지 않습니다.
            if (e.OriginalSource is DependencyObject source && (source is TextBox || source is Button || FindVisualParent<TextBox>(source) != null || FindVisualParent<Button>(source) != null))
            {
                return;
            }

            // 이번 동작은 창 이동이나 캐릭터 클릭에서 시작했습니다.
            isWindowMouseGestureActive = true;
            mouseDownOnCharacterArea = false;
            if (e.OriginalSource is DependencyObject clickedSource)
            {
                mouseDownOnCharacterArea = clickedSource == CharacterArea || FindVisualParent<Border>(clickedSource) == CharacterArea;
            }

            if (mouseDownOnCharacterArea)
            {
                characterClickPosition = e.GetPosition(CharacterArea);
                pettingHead = IsHeadClick(characterClickPosition);
                pettingCandidate = pettingHead || IsBodyClick(characterClickPosition);
                lastPettingX = characterClickPosition.X;
                if (pettingCandidate)
                {
                    pettingStartedAt = DateTime.Now;
                }
            }

            lastInteractionTime = DateTime.Now;
            idleTriggered = false;
            ResetAutoTalkTimer();
            mouseDownScreenPosition = PointToScreen(e.GetPosition(this));
            windowStartLeft = Left;
            windowStartTop = Top;
            Mouse.Capture(this);
        }

        private void CharacterArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            lastInteractionTime = DateTime.Now;
            idleTriggered = false;
            ResetAutoTalkTimer();
        }

        private T? FindVisualParent<T>(DependencyObject child)
            where T : DependencyObject
        {
            DependencyObject? parent = System.Windows.Media.VisualTreeHelper.GetParent(child);
            while (parent != null)
            {
                if (parent is T result)
                {
                    return result;
                }

                parent = System.Windows.Media.VisualTreeHelper.GetParent(parent);
            }

            return null;
        }

        private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (activeResizeEdges != 0)
            {
                if (e.LeftButton == MouseButtonState.Pressed && Mouse.Captured == this)
                    ResizeFromPointer(PointToScreen(e.GetPosition(this)));
                else
                {
                    activeResizeEdges = 0;
                    if (Mouse.Captured == this)
                        Mouse.Capture(null);
                    UpdateResizeCursor(GetResizeEdges(e.GetPosition(this)));
                }

                e.Handled = true;
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
                UpdateResizeCursor(GetResizeEdges(e.GetPosition(this)));
            if (!isWindowMouseGestureActive)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
                return;
            if (Mouse.Captured != this)
                return;
            // 쓰다듬기가 감지되면 마우스를 놓을 때까지 창을 움직이지 않습니다.
            if (pettingDetected)
                return;
            Point currentScreenPosition = PointToScreen(e.GetPosition(this));
            double dx = currentScreenPosition.X - mouseDownScreenPosition.X;
            double dy = currentScreenPosition.Y - mouseDownScreenPosition.Y;
            if (pettingCandidate)
            {
                Point currentPosition = e.GetPosition(CharacterArea);
                bool stillInPettingArea = IsWithinPettingArea(currentPosition);
                double verticalMovement = Math.Abs(currentPosition.Y - characterClickPosition.Y);
                // 쓰다듬기 영역에서 위아래로 조금 움직이는 것은 허용합니다.
                if (stillInPettingArea && verticalMovement <= CharacterArea.ActualHeight * 0.18)
                {
                    double stepX = currentPosition.X - lastPettingX;
                    // 작은 마우스 이동도 누적합니다.
                    if (Math.Abs(stepX) >= 1)
                    {
                        int direction = stepX > 0 ? 1 : -1;
                        if (pettingDirection != 0 && direction != pettingDirection)
                        {
                            pettingDirectionChanges++;
                        }

                        pettingDirection = direction;
                        pettingTravel += Math.Abs(stepX);
                    }

                    lastPettingX = currentPosition.X;
                    // 좌우 이동량이 영역 너비의 10% 이상이고
                    // 방향이 두 번 바뀌면 쓰다듬기로 판정합니다.
                    if (CharacterArea.ActualWidth > 0 && pettingTravel >= CharacterArea.ActualWidth * 0.10 && pettingDirectionChanges >= 2)
                    {
                        pettingDetected = true;
                        _ = ShowPettingReactionAfterDelayAsync(pettingGestureId, pettingStartedAt);
                    }

                    return;
                }

                // 쓰다듬기 영역을 크게 벗어나면 일반 창 드래그로 전환합니다.
                pettingCandidate = false;
            }

            // 기존 창 드래그 처리
            if (Math.Abs(dx) > 5 || Math.Abs(dy) > 5)
            {
                isDragging = true;
                double newLeft = windowStartLeft + dx;
                double newTop = windowStartTop + dy;
                Rect workArea = SystemParameters.WorkArea;
                Left = Math.Max(workArea.Left, Math.Min(newLeft, workArea.Right - ActualWidth));
                Top = Math.Max(workArea.Top, Math.Min(newTop, workArea.Bottom - ActualHeight));
            }
        }

        private async System.Threading.Tasks.Task ShowPettingReactionAfterDelayAsync(int gestureId, DateTime startedAt)
        {
            TimeSpan delay = TimeSpan.FromSeconds(1.5) - (DateTime.Now - startedAt);
            if (delay > TimeSpan.Zero)
            {
                await System.Threading.Tasks.Task.Delay(delay);
            }

            // 기다리는 동안 마우스를 놓았거나 새 동작을 시작했다면 취소합니다.
            if (gestureId != pettingGestureId || !pettingDetected || !mouseDownOnCharacterArea || Mouse.LeftButton != MouseButtonState.Pressed || isDragging || pettingReactionShown)
            {
                return;
            }

            TriggerPettingEvent(pettingHead);
        }

        private void TriggerPettingEvent(bool isHead)
        {
            if (pettingReactionShown)
                return;
            pettingReactionShown = true;
            isPettingGesture = true;
            try
            {
                if (isHead)
                {
                    eventManager.Trigger(EventType.OnHeadPat);
                }
                else
                {
                    eventManager.Trigger(EventType.OnBodyClick);
                }
            }
            finally
            {
                isPettingGesture = false;
            }
        }

        // ==========================================
        // 왼쪽 마우스 버튼을 뗌
        // ==========================================
        private void Window_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (activeResizeEdges != 0)
            {
                ResizeFromPointer(PointToScreen(e.GetPosition(this)));
                activeResizeEdges = 0;
                if (Mouse.Captured == this)
                    Mouse.Capture(null);
                UpdateResizeCursor(GetResizeEdges(e.GetPosition(this)));
                memory.WindowLeft = Left;
                memory.WindowTop = Top;
                if (!isCompactView)
                {
                    memory.WindowWidth = expandedWindowWidth = ActualWidth;
                    memory.WindowHeight = expandedWindowHeight = ActualHeight;
                }

                SaveMemory();
                e.Handled = true;
                return;
            }

            if (!isWindowMouseGestureActive)
            {
                return;
            }

            isWindowMouseGestureActive = false;
            Point releaseScreenPosition = PointToScreen(e.GetPosition(this));
            double dx = releaseScreenPosition.X - mouseDownScreenPosition.X;
            double dy = releaseScreenPosition.Y - mouseDownScreenPosition.Y;
            bool wasDragging = isDragging;
            bool wasPetting = pettingDetected;
            bool wasPettingCandidate = pettingCandidate;
            bool wasPettingHead = pettingHead;
            bool mouseMoved = Math.Abs(dx) > 5 || Math.Abs(dy) > 5;
            if (Mouse.Captured == this)
                Mouse.Capture(null);
            isDragging = false;
            pettingCandidate = false;
            pettingDetected = false;
            // 쓰다듬기로 판정됐으면 해당 부위의 기존 이벤트를 실행합니다.
            if (wasPetting && !pettingReactionShown)
            {
                TriggerPettingEvent(wasPettingHead);
            }
            // 일반 창 드래그였거나, 머리·몸통 안에서
            // 한 방향으로만 움직였다면 창을 이동합니다.
            else if (wasDragging || (wasPettingCandidate && mouseMoved))
            {
                if (!wasDragging)
                {
                    double newLeft = windowStartLeft + dx;
                    double newTop = windowStartTop + dy;
                    Rect workArea = SystemParameters.WorkArea;
                    Left = Math.Max(workArea.Left, Math.Min(newLeft, workArea.Right - ActualWidth));
                    Top = Math.Max(workArea.Top, Math.Min(newTop, workArea.Bottom - ActualHeight));
                }

                memory.WindowLeft = Left;
                memory.WindowTop = Top;
                SaveMemory();
            }
            else
            {
                if (e.OriginalSource is DependencyObject source && (FindVisualParent<TextBox>(source) != null || FindVisualParent<Button>(source) != null))
                {
                    ResetAutoTalkTimer();
                    return;
                }

                // 짧게 누른 동작은 기존 클릭으로 처리합니다.
                if (mouseDownOnCharacterArea)
                {
                    if (IsHeadClick(characterClickPosition))
                    {
                        eventManager.Trigger(EventType.OnHeadPat);
                    }
                    else if (IsBodyClick(characterClickPosition))
                    {
                        HandleBodyClick();
                    }
                    else
                    {
                        eventManager.Trigger(EventType.OnClick);
                    }
                }
            }

            ResetAutoTalkTimer();
        }

        // 캐릭터 클릭 위치가 머리 영역인지 판별합니다.
        private bool IsHeadClick(Point clickPosition)
        {
            double x = clickPosition.X / CharacterArea.ActualWidth;
            double y = clickPosition.Y / CharacterArea.ActualHeight;
            // 캐릭터 영역의 위쪽 중앙 부분을 머리 영역으로 판단합니다.
            return x >= 0.2 && x <= 0.8 && y >= 0.0 && y <= 0.35;
        }

        private bool IsBodyClick(Point clickPosition)
        {
            double x = clickPosition.X / CharacterArea.ActualWidth;
            double y = clickPosition.Y / CharacterArea.ActualHeight;
            // 머리 아래쪽 중앙을 몸통 영역으로 판단합니다.
            return x >= 0.25 && x <= 0.75 && y > 0.35 && y <= 0.85;
        }

        private bool IsWithinPettingArea(Point position)
        {
            if (CharacterArea.ActualWidth <= 0 || CharacterArea.ActualHeight <= 0)
            {
                return false;
            }

            double x = position.X / CharacterArea.ActualWidth;
            double y = position.Y / CharacterArea.ActualHeight;
            if (pettingHead)
            {
                // 머리 쓰다듬기 영역을 클릭 판정보다 조금 넓게 잡습니다.
                return x >= 0.10 && x <= 0.90 && y >= 0.00 && y <= 0.48;
            }

            // 몸통 쓰다듬기 영역
            return x >= 0.15 && x <= 0.85 && y >= 0.22 && y <= 0.98;
        }

        private void HandleBodyClick()
        {
            if (isProtectedDialogueActive)
            {
                bodyClickCount = 0;
                firstBodyClickTime = DateTime.MinValue;
                return;
            }

            DateTime now = DateTime.Now;
            // 첫 클릭 이후 2초가 지났다면 새로 시작합니다.
            if (bodyClickCount == 0 || now - firstBodyClickTime > BodyClickWindow)
            {
                bodyClickCount = 1;
                firstBodyClickTime = now;
            }
            else
            {
                bodyClickCount++;
            }

            if (bodyClickCount >= BodyClickComboCount)
            {
                bodyClickCount = 0;
                firstBodyClickTime = DateTime.MinValue;
                eventManager.Trigger(EventType.OnBodyClickCombo);
                return;
            }

            eventManager.Trigger(EventType.OnBodyClick);
        }

        private bool wasMusicPlaying = false;
        private DateTime lastInteractionTime = DateTime.Now;
        private bool idleTriggered = false;
        private bool hasShownOneHourHealthReminder = false;
        private bool hasShownLongRunningRightClickReminder = false;
        // 마지막으로 대사를 표시한 시각
        private DateTime lastDialogueTime = DateTime.MinValue;
        // 대사 사이에 확보할 최소 간격
        private readonly TimeSpan dialogueCooldown = TimeSpan.FromSeconds(10);
        private bool TryHandlePlannerCommand(string userMessage)
        {
            string input = userMessage.Trim().TrimEnd('.', '!', '?', '。', '！', '？');
            if (TryRegisterRelativeReminder(input))
            {
                return true;
            }

            // 예전에 쓰던 할 일 명령도 통합 목록으로 연결합니다.
            if (input == "할 일 목록" || input == "기념일 목록" || input == "관리 목록" || input == "일정 목록")
            {
                ShowPlannerList();
                return true;
            }

            if (input.StartsWith("할 일 추가 ", StringComparison.Ordinal))
            {
                return AddPlannerTask(input.Substring("할 일 추가 ".Length));
            }

            if (input.StartsWith("할 일 완료 ", StringComparison.Ordinal))
            {
                input = "일정 완료 " + input.Substring("할 일 완료 ".Length);
            }
            else if (input.StartsWith("할 일 삭제 ", StringComparison.Ordinal))
            {
                input = "일정 삭제 " + input.Substring("할 일 삭제 ".Length);
            }
            else if (input.StartsWith("할 일 마감 변경 ", StringComparison.Ordinal))
            {
                input = DialogueCatalog.Text("main.TryHandlePlannerCommand.001") + input.Substring(DialogueCatalog.Text("main.TryHandlePlannerCommand.002").Length);
            }

            if (input.StartsWith("기념일 삭제 ", StringComparison.Ordinal))
            {
                input = "일정 삭제 " + input.Substring("기념일 삭제 ".Length);
            }
            else if (input.StartsWith("매년 기념일 등록 ", StringComparison.Ordinal))
            {
                return AddPlannerImportantDate(input.Substring(DialogueCatalog.Text("main.TryHandlePlannerCommand.003").Length), true);
            }
            else if (input.StartsWith("기념일 등록 ", StringComparison.Ordinal))
            {
                return AddPlannerImportantDate(input.Substring("기념일 등록 ".Length), false);
            }

            if (input == "일정")
            {
                ShowPlannerHelp();
                return true;
            }

            if (!input.StartsWith("일정 ", StringComparison.Ordinal))
            {
                return false;
            }

            string command = input.Substring("일정 ".Length).Trim();
            if (command == "목록")
            {
                ShowPlannerList();
                return true;
            }

            if (command == "추가" || command == "추가 알림" || command == "추가 할 일" || command == "추가 기념일" || command == "추가 매년기념일")
            {
                ShowPlannerHelp();
                return true;
            }

            const string taskPrefix = "추가 할 일 ";
            if (command.StartsWith(taskPrefix, StringComparison.Ordinal))
            {
                return AddPlannerTask(command.Substring(taskPrefix.Length));
            }

            const string annualDatePrefix = "추가 매년기념일 ";
            if (command.StartsWith(annualDatePrefix, StringComparison.Ordinal))
            {
                return AddPlannerImportantDate(command.Substring(annualDatePrefix.Length), true);
            }

            const string importantDatePrefix = "추가 기념일 ";
            if (command.StartsWith(importantDatePrefix, StringComparison.Ordinal))
            {
                return AddPlannerImportantDate(command.Substring(importantDatePrefix.Length), false);
            }

            const string reminderPrefix = "추가 알림 ";
            if (command.StartsWith(reminderPrefix, StringComparison.Ordinal))
            {
                return AddPlannerReminder(command.Substring(reminderPrefix.Length));
            }

            if (LooksLikeReminderDate(command))
            {
                return AddPlannerReminder(command);
            }

            if (command.StartsWith("추가 ", StringComparison.Ordinal))
            {
                return AddPlannerReminder(command.Substring("추가 ".Length));
            }

            const string completePrefix = "완료 ";
            if (command.StartsWith(completePrefix, StringComparison.Ordinal))
            {
                if (!TryGetPlannerItem(command.Substring(completePrefix.Length).Trim(), out PlannerItem? item))
                {
                    return true;
                }

                if (item!.Type == PlannerItemType.ImportantDate)
                {
                    ShowDialogue(DialogueCatalog.Text("main.TryHandlePlannerCommand.004"));
                    return true;
                }

                item.IsCompleted = true;
                SaveMemory();
                ShowDialogue(DialogueCatalog.Text("main.TryHandlePlannerCommand.005", item.Title));
                return true;
            }

            const string deletePrefix = "삭제 ";
            if (command.StartsWith(deletePrefix, StringComparison.Ordinal))
            {
                if (!TryGetPlannerItem(command.Substring(deletePrefix.Length).Trim(), out PlannerItem? item))
                {
                    return true;
                }

                memory.PlannerItems.Remove(item!);
                SaveMemory();
                ShowDialogue(DialogueCatalog.Text("main.TryHandlePlannerCommand.006", item!.Title));
                return true;
            }

            const string dueChangePrefix = "마감 변경 ";
            if (command.StartsWith(dueChangePrefix, StringComparison.Ordinal))
            {
                return ChangePlannerTaskDueDate(command.Substring(dueChangePrefix.Length));
            }

            ShowPlannerHelp();
            return true;
        }

        private bool TryRegisterRelativeReminder(string input)
        {
            const string marker = "분 뒤에";
            int markerIndex = input.IndexOf(marker, StringComparison.Ordinal);
            if (markerIndex <= 0)
            {
                return false;
            }

            string requestText = input.Substring(markerIndex + marker.Length).Trim();
            string[] endings =
            {
                "알려 주세요",
                "알려주세요",
                "알려 줘요",
                "알려줘요",
                "알려 줘",
                "알려줘",
                "알림해 주세요",
                "알림해줘요",
                "알림해 줘",
                "알림해줘"
            };
            string? matchedEnding = endings.FirstOrDefault(ending => requestText.EndsWith(ending, StringComparison.Ordinal));
            if (matchedEnding == null)
            {
                return false;
            }

            string minuteText = input.Substring(0, markerIndex).Trim();
            if (!int.TryParse(minuteText, out int minutes) || minutes < 1 || minutes > 1440)
            {
                ShowDialogue(DialogueCatalog.Text("main.TryRegisterRelativeReminder.007"));
                return true;
            }

            string title = requestText.Substring(0, requestText.Length - matchedEnding.Length).Trim().TrimEnd('.', '!', '?', '。', '！', '？');
            if (title.EndsWith("라고", StringComparison.Ordinal))
            {
                title = title.Substring(0, title.Length - "라고".Length).Trim();
                title = title == "쉬" ? "휴식" : title + "기";
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                ShowDialogue(DialogueCatalog.Text("main.TryRegisterRelativeReminder.008"));
                return true;
            }

            DateTime reminderTime = DateTime.Now.AddMinutes(minutes);
            memory.PlannerItems.Add(new PlannerItem { Type = PlannerItemType.Reminder, Title = title, Date = reminderTime });
            lastInteractionTime = DateTime.Now;
            SaveMemory();
            ShowDialogue(DialogueCatalog.Text("main.TryRegisterRelativeReminder.009", minutes, title));
            return true;
        }

        private bool AddPlannerTask(string details)
        {
            string title = details.Trim();
            DateTime? dueDate = null;
            if (title.StartsWith("오늘 ", StringComparison.Ordinal))
            {
                dueDate = DateTime.Today;
                title = title.Substring("오늘 ".Length).Trim();
            }
            else if (title.StartsWith("내일 ", StringComparison.Ordinal))
            {
                dueDate = DateTime.Today.AddDays(1);
                title = title.Substring("내일 ".Length).Trim();
            }
            else if (title.StartsWith("모레 ", StringComparison.Ordinal))
            {
                dueDate = DateTime.Today.AddDays(2);
                title = title.Substring("모레 ".Length).Trim();
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                ShowDialogue(DialogueCatalog.Text("main.AddPlannerTask.001"));
                return true;
            }

            memory.PlannerItems.Add(new PlannerItem { Type = PlannerItemType.Todo, Title = title, Date = dueDate });
            SaveMemory();
            ShowDialogue(dueDate.HasValue ? DialogueCatalog.Text("main.AddPlannerTask.002", title, dueDate.Value) : DialogueCatalog.Text("main.AddPlannerTask.003", title));
            return true;
        }

        private bool AddPlannerReminder(string details)
        {
            string[] parts = details.Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !TryParsePlannerDate(parts[0], out DateTime reminderDate))
            {
                ShowDialogue(DialogueCatalog.Text("main.AddPlannerReminder.001"));
                return true;
            }

            bool validTime = DateTime.TryParseExact(parts[1], new[] { "H:mm", "HH:mm" }, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime parsedTime);
            if (!validTime)
            {
                ShowDialogue(DialogueCatalog.Text("main.AddPlannerReminder.002"));
                return true;
            }

            DateTime reminderTime = reminderDate.Date.Add(parsedTime.TimeOfDay);
            if (reminderTime <= DateTime.Now)
            {
                ShowDialogue(DialogueCatalog.Text("main.AddPlannerReminder.003"));
                return true;
            }

            memory.PlannerItems.Add(new PlannerItem { Type = PlannerItemType.Reminder, Title = parts[2].Trim(), Date = reminderTime });
            SaveMemory();
            ShowDialogue(DialogueCatalog.Text("main.AddPlannerReminder.004", reminderTime, parts[2]));
            return true;
        }

        private bool AddPlannerImportantDate(string details, bool repeatsAnnually)
        {
            string[] parts = details.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[1]))
            {
                ShowPlannerHelp();
                return true;
            }

            DateTime date;
            if (repeatsAnnually)
            {
                string[] dateParts = parts[0].Split('-');
                if (dateParts.Length != 2 || !int.TryParse(dateParts[0], out int month) || !int.TryParse(dateParts[1], out int day))
                {
                    ShowDialogue(DialogueCatalog.Text("main.AddPlannerImportantDate.001"));
                    return true;
                }

                try
                {
                    date = new DateTime(2000, month, day);
                }
                catch
                {
                    ShowDialogue(DialogueCatalog.Text("main.AddPlannerImportantDate.002"));
                    return true;
                }
            }
            else if (!DateTime.TryParseExact(parts[0], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date))
            {
                ShowDialogue(DialogueCatalog.Text("main.AddPlannerImportantDate.003"));
                return true;
            }
            else if (date.Date < DateTime.Today)
            {
                ShowDialogue(DialogueCatalog.Text("main.AddPlannerImportantDate.004"));
                return true;
            }

            memory.PlannerItems.Add(new PlannerItem { Type = PlannerItemType.ImportantDate, Title = parts[1].Trim(), Date = date, RepeatsAnnually = repeatsAnnually });
            SaveMemory();
            ShowDialogue(repeatsAnnually ? DialogueCatalog.Text("main.AddPlannerImportantDate.005", date, parts[1]) : DialogueCatalog.Text("main.AddPlannerImportantDate.006", date, parts[1]));
            return true;
        }

        private bool TryParsePlannerDate(string text, out DateTime date)
        {
            if (text == "오늘")
            {
                date = DateTime.Today;
                return true;
            }

            if (text == "내일")
            {
                date = DateTime.Today.AddDays(1);
                return true;
            }

            if (text == "모레")
            {
                date = DateTime.Today.AddDays(2);
                return true;
            }

            return DateTime.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date);
        }

        private bool LooksLikeReminderDate(string command)
        {
            string[] parts = command.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return false;
            string firstPart = parts[0];
            return firstPart == "오늘" || firstPart == "내일" || firstPart == "모레" || DateTime.TryParseExact(firstPart, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _);
        }

        private List<PlannerItem> GetActivePlannerItems()
        {
            memory.PlannerItems ??= new List<PlannerItem>();
            return memory.PlannerItems.Where(item => !item.IsCompleted).ToList();
        }

        private bool TryGetPlannerItem(string numberText, out PlannerItem? item)
        {
            List<PlannerItem> items = GetActivePlannerItems();
            if (!int.TryParse(numberText, out int number) || number < 1 || number > items.Count)
            {
                ShowDialogue(DialogueCatalog.Text("main.TryGetPlannerItem.001"));
                item = null;
                return false;
            }

            item = items[number - 1];
            return true;
        }

        private bool ChangePlannerTaskDueDate(string details)
        {
            string[] parts = details.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !TryGetPlannerItem(parts[0], out PlannerItem? item))
            {
                ShowDialogue(DialogueCatalog.Text("main.ChangePlannerTaskDueDate.001"));
                return true;
            }

            if (item!.Type != PlannerItemType.Todo)
            {
                ShowDialogue(DialogueCatalog.Text("main.ChangePlannerTaskDueDate.002"));
                return true;
            }

            if (parts[1] == "없음")
            {
                item.Date = null;
            }
            else if (TryParsePlannerDate(parts[1], out DateTime newDate))
            {
                item.Date = newDate;
            }
            else
            {
                ShowDialogue(DialogueCatalog.Text("main.ChangePlannerTaskDueDate.003"));
                return true;
            }

            SaveMemory();
            ShowDialogue(DialogueCatalog.Text("main.ChangePlannerTaskDueDate.004", item.Title));
            return true;
        }

        private void ShowPlannerList()
        {
            List<PlannerItem> items = GetActivePlannerItems();
            if (items.Count == 0)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowPlannerList.001"));
                return;
            }

            string listText = string.Join(Environment.NewLine, items.Select((item, index) => $"{index + 1}. {FormatPlannerItem(item)}"));
            ShowDialogue(DialogueCatalog.Text("main.ShowPlannerList.002", listText));
        }

        private string FormatPlannerItem(PlannerItem item)
        {
            if (item.Type == PlannerItemType.Todo)
            {
                return item.Date.HasValue ? DialogueCatalog.Text("main.FormatPlannerItem.001", item.Title, item.Date.Value) : DialogueCatalog.Text("main.FormatPlannerItem.002", item.Title);
            }

            if (item.Type == PlannerItemType.Reminder)
            {
                return item.Date.HasValue ? DialogueCatalog.Text("main.FormatPlannerItem.003", item.Date.Value, item.Title) : DialogueCatalog.Text("main.FormatPlannerItem.004", item.Title);
            }

            if (!item.Date.HasValue)
                return DialogueCatalog.Text("main.FormatPlannerItem.005", item.Title);
            return item.RepeatsAnnually ? DialogueCatalog.Text("main.FormatPlannerItem.006", item.Date.Value, item.Title) : DialogueCatalog.Text("main.FormatPlannerItem.007", item.Date.Value, item.Title);
        }

        private string BuildPlannerHelpText()
        {
            return string.Join(Environment.NewLine, new[] { DialogueCatalog.Text("main.BuildPlannerHelpText.001"), DialogueCatalog.Text("main.BuildPlannerHelpText.002"), DialogueCatalog.Text("main.BuildPlannerHelpText.003"), DialogueCatalog.Text("main.BuildPlannerHelpText.004"), DialogueCatalog.Text("main.BuildPlannerHelpText.005"), DialogueCatalog.Text("main.BuildPlannerHelpText.006"), DialogueCatalog.Text("main.BuildPlannerHelpText.007"), DialogueCatalog.Text("main.BuildPlannerHelpText.008"), DialogueCatalog.Text("main.BuildPlannerHelpText.009"), DialogueCatalog.Text("main.BuildPlannerHelpText.010") });
        }

        private void ShowPlannerHelp()
        {
            ShowDialogue(BuildPlannerHelpText());
        }

        private void ShowReminderManager()
        {
            DateTime defaultReminderTime = DateTime.Now.AddHours(1);
            Window plannerWindow = new Window
            {
                Title = "일정 관리",
                Width = 420,
                Height = 600,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            StackPanel panel = new StackPanel
            {
                Margin = new Thickness(12)
            };
            panel.Children.Add(new TextBlock { Text = "새 알림 등록", FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
            panel.Children.Add(new TextBlock { Text = "날짜" });
            DatePicker datePicker = new DatePicker
            {
                SelectedDate = defaultReminderTime.Date,
                Margin = new Thickness(0, 2, 0, 8)
            };
            panel.Children.Add(datePicker);
            panel.Children.Add(new TextBlock { Text = "시간 (예: 14:30)" });
            TextBox timeBox = new TextBox
            {
                Text = defaultReminderTime.ToString("HH:mm"),
                Margin = new Thickness(0, 2, 0, 8)
            };
            panel.Children.Add(timeBox);
            panel.Children.Add(new TextBlock { Text = "일정 이름" });
            TextBox titleBox = new TextBox
            {
                Margin = new Thickness(0, 2, 0, 8)
            };
            panel.Children.Add(titleBox);
            Button addButton = new Button
            {
                Content = "알림 추가",
                Height = 32,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(addButton);
            TextBlock statusText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(statusText);
            panel.Children.Add(new Separator { Margin = new Thickness(0, 4, 0, 8) });
            panel.Children.Add(new TextBlock { Text = "통합 목록 (할 일 · 알림 · 기념일)", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
            ListBox itemList = new ListBox
            {
                Height = 220,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(itemList);
            Button deleteButton = new Button
            {
                Content = "선택한 항목 삭제",
                Height = 32
            };
            panel.Children.Add(deleteButton);
            List<PlannerItem> activeItems = new List<PlannerItem>();
            void RefreshList()
            {
                activeItems = GetActivePlannerItems().OrderBy(item => item.Date ?? DateTime.MaxValue).ToList();
                itemList.Items.Clear();
                if (activeItems.Count == 0)
                {
                    itemList.Items.Add(DialogueCatalog.Text("main.ShowReminderManager.001"));
                    deleteButton.IsEnabled = false;
                    return;
                }

                foreach (PlannerItem item in activeItems)
                {
                    itemList.Items.Add(FormatPlannerItem(item));
                }

                deleteButton.IsEnabled = true;
            }

            addButton.Click += (sender, args) =>
            {
                if (!datePicker.SelectedDate.HasValue)
                {
                    statusText.Text = "날짜를 선택해 주세요.";
                    return;
                }

                bool validTime = DateTime.TryParseExact(timeBox.Text.Trim(), new[] { "H:mm", "HH:mm" }, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime parsedTime);
                if (!validTime)
                {
                    statusText.Text = "시간은 14:30 형식으로 입력해 주세요.";
                    return;
                }

                string title = titleBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(title))
                {
                    statusText.Text = "일정 이름을 입력해 주세요.";
                    return;
                }

                DateTime reminderTime = datePicker.SelectedDate.Value.Date.Add(parsedTime.TimeOfDay);
                if (reminderTime <= DateTime.Now)
                {
                    statusText.Text = "현재 시각보다 나중인 날짜와 시간을 선택해 주세요.";
                    return;
                }

                memory.PlannerItems.Add(new PlannerItem { Type = PlannerItemType.Reminder, Date = reminderTime, Title = title });
                SaveMemory();
                RefreshList();
                titleBox.Clear();
                statusText.Text = $"{reminderTime:MM월 dd일 HH:mm}에 알림을 등록했어요.";
            };
            deleteButton.Click += (sender, args) =>
            {
                int selectedIndex = itemList.SelectedIndex;
                if (selectedIndex < 0 || selectedIndex >= activeItems.Count)
                {
                    statusText.Text = "삭제할 항목을 먼저 선택해 주세요.";
                    return;
                }

                PlannerItem selectedItem = activeItems[selectedIndex];
                MessageBoxResult result = MessageBox.Show(plannerWindow, DialogueCatalog.Text("main.ShowReminderManager.002", selectedItem.Title), "항목 삭제", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                if (result != MessageBoxResult.Yes)
                    return;
                memory.PlannerItems.Remove(selectedItem);
                SaveMemory();
                RefreshList();
                statusText.Text = "선택한 항목을 삭제했어요.";
            };
            RefreshList();
            plannerWindow.Content = panel;
            plannerWindow.ShowDialog();
        }

        private void CheckDueReminders()
        {
            if (SpeechBubblePopup.IsOpen)
                return;
            DateTime now = DateTime.Now;
            PlannerItem? dueReminder = memory.PlannerItems.Where(item => item.Type == PlannerItemType.Reminder && !item.IsCompleted && item.Date.HasValue && item.Date.Value <= now).OrderBy(item => item.Date).FirstOrDefault();
            if (dueReminder == null)
                return;
            dueReminder.IsCompleted = true;
            string dialogue = DialogueCatalog.Text("main.CheckDueReminders.001", dueReminder.Title);
            memory.History.Add(new DialogueRecord { Time = now, EventName = "ScheduleReminder", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
        }

        private void IdleTimer_Tick(object? sender, EventArgs e)
        {
            RecoverNanikaMood();
            TimeSpan idleTime = DateTime.Now - lastInteractionTime;
            TimeSpan timeSinceDialogue = DateTime.Now - lastDialogueTime;
            // 상호작용이 30초 이상 없고,
            // 다른 대사가 표시 중이지 않으며,
            // 직전 대사 이후 최소 간격이 지났을 때 실행
            if (TryShowOneHourHealthReminder())
            {
                return;
            }

            if (idleTime.TotalSeconds >= 30 && !idleTriggered && !SpeechBubblePopup.IsOpen && timeSinceDialogue >= dialogueCooldown)
            {
                idleTriggered = true;
                eventManager.Trigger(EventType.OnIdle);
            }
        }

        private bool HasBeenRunningForOneHour()
        {
            return memory.LastLaunchTime.HasValue && DateTime.Now - memory.LastLaunchTime.Value >= TimeSpan.FromHours(1);
        }

        private bool TryShowOneHourHealthReminder()
        {
            if (hasShownOneHourHealthReminder || !HasBeenRunningForOneHour() || isDragging || SpeechBubblePopup.IsOpen)
            {
                return false;
            }

            hasShownOneHourHealthReminder = true;
            ShowWellnessDialogue(DialogueCatalog.Text("main.TryShowOneHourHealthReminder.001"));
            return true;
        }

        private void ShowWellnessDialogue(string dialogue)
        {
            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "WellnessReminder", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            lastInteractionTime = now;
            idleTriggered = true;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
        }

        private void ResetAutoTalkTimer()
        {
            autoTalkTimer.Stop();
            autoTalkTimer.Start();
        }

        private void RecoverNanikaMood()
        {
            DateTime now = DateTime.Now;
            if (!memory.MoodUpdatedAt.HasValue)
            {
                memory.MoodUpdatedAt = now;
                SaveMemory();
                return;
            }

            int recoverySteps = (int)((now - memory.MoodUpdatedAt.Value).TotalHours / 6);
            if (recoverySteps <= 0)
            {
                return;
            }

            if (memory.MoodScore > 0)
            {
                memory.MoodScore = Math.Max(0, memory.MoodScore - recoverySteps);
            }
            else if (memory.MoodScore < 0)
            {
                memory.MoodScore = Math.Min(0, memory.MoodScore + recoverySteps);
            }

            if (memory.MoodScore > 0)
            {
                memory.CurrentMood = "happy";
            }
            else if (memory.MoodScore < 0)
            {
                memory.CurrentMood = "sigh";
            }
            else
            {
                memory.CurrentMood = "normal";
            }

            memory.MoodUpdatedAt = now;
            SaveMemory();
        }

        private void EnsureDailyGoal()
        {
            string todayKey = DateTime.Today.ToString("yyyy-MM-dd");
            // 오늘 목표를 이미 정했다면 그대로 둡니다.
            if (memory.DailyGoalDate == todayKey && !string.IsNullOrWhiteSpace(memory.DailyGoal))
            {
                return;
            }

            string[] goals =
            {
                DialogueCatalog.Text("main.EnsureDailyGoal.001"),
                DialogueCatalog.Text("main.EnsureDailyGoal.002"),
                DialogueCatalog.Text("main.EnsureDailyGoal.003")
            };
            memory.DailyGoal = goals[random.Next(goals.Length)];
            memory.DailyGoalDate = todayKey;
            SaveMemory();
        }

        private bool TryShowTimeGreeting()
        {
            DateTime now = DateTime.Now;
            string period;
            string[] greetings;
            if (now.Hour >= 5 && now.Hour < 11)
            {
                period = "morning";
                greetings = new[]
                {
                    DialogueCatalog.Text("main.TryShowTimeGreeting.001"),
                    DialogueCatalog.Text("main.TryShowTimeGreeting.002")
                };
            }
            else if (now.Hour >= 18 && now.Hour < 22)
            {
                period = "evening";
                greetings = new[]
                {
                    DialogueCatalog.Text("main.TryShowTimeGreeting.003"),
                    DialogueCatalog.Text("main.TryShowTimeGreeting.004")
                };
            }
            else if (now.Hour >= 22 || now.Hour < 5)
            {
                period = "lateNight";
                greetings = new[]
                {
                    DialogueCatalog.Text("main.TryShowTimeGreeting.005"),
                    DialogueCatalog.Text("main.TryShowTimeGreeting.006")
                };
            }
            else
            {
                // 낮 시간에는 기존 자동 대사를 사용합니다.
                return false;
            }

            string greetingKey = $"{now:yyyyMMdd}_{period}";
            // 같은 날짜와 시간대에는 특별 인사를 반복하지 않습니다.
            if (memory.LastTimeGreetingKey == greetingKey)
            {
                return false;
            }

            memory.LastTimeGreetingKey = greetingKey;
            string dialogue = greetings[random.Next(greetings.Length)];
            memory.History.Add(new DialogueRecord { Time = now, EventName = "TimeGreeting", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
            return true;
        }

        private bool TryShowSeasonGreeting()
        {
            DateTime now = DateTime.Now;
            // 오늘 이미 계절 인사를 했다면 다시 하지 않습니다.
            bool alreadyShownToday = memory.History.Any(record => record.EventName == "SeasonGreeting" && record.Time.Date == now.Date);
            if (alreadyShownToday)
            {
                return false;
            }

            string[] greetings;
            if (now.Month >= 3 && now.Month <= 5)
            {
                greetings = new[]
                {
                    DialogueCatalog.Text("main.TryShowSeasonGreeting.001"),
                    DialogueCatalog.Text("main.TryShowSeasonGreeting.002")
                };
            }
            else if (now.Month >= 6 && now.Month <= 8)
            {
                greetings = new[]
                {
                    DialogueCatalog.Text("main.TryShowSeasonGreeting.003"),
                    DialogueCatalog.Text("main.TryShowSeasonGreeting.004")
                };
            }
            else if (now.Month >= 9 && now.Month <= 11)
            {
                greetings = new[]
                {
                    DialogueCatalog.Text("main.TryShowSeasonGreeting.005"),
                    DialogueCatalog.Text("main.TryShowSeasonGreeting.006")
                };
            }
            else
            {
                greetings = new[]
                {
                    DialogueCatalog.Text("main.TryShowSeasonGreeting.007"),
                    DialogueCatalog.Text("main.TryShowSeasonGreeting.008")
                };
            }

            string dialogue = greetings[random.Next(greetings.Length)];
            memory.History.Add(new DialogueRecord { Time = now, EventName = "SeasonGreeting", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
            return true;
        }

        private bool TryShowMoodAutoTalk()
        {
            string[] replies;
            switch (memory.CurrentMood)
            {
                case "happy":
                    replies = new[]
                    {
                        DialogueCatalog.Text("main.TryShowMoodAutoTalk.001"),
                        DialogueCatalog.Text("main.TryShowMoodAutoTalk.002")
                    };
                    break;
                case "sigh":
                    replies = new[]
                    {
                        DialogueCatalog.Text("main.TryShowMoodAutoTalk.003"),
                        DialogueCatalog.Text("main.TryShowMoodAutoTalk.004")
                    };
                    break;
                case "shy":
                    replies = new[]
                    {
                        DialogueCatalog.Text("main.TryShowMoodAutoTalk.005"),
                        DialogueCatalog.Text("main.TryShowMoodAutoTalk.006")
                    };
                    break;
                default:
                    // 다른 기분에는 기존 자동 대사를 사용합니다.
                    return false;
            }

            string[] availableReplies = replies.Where(reply => reply != memory.LastDialogue).ToArray();
            if (availableReplies.Length == 0)
            {
                availableReplies = replies;
            }

            string dialogue = availableReplies[random.Next(availableReplies.Length)];
            string expression = memory.CurrentMood;
            memory.History.Add(new DialogueRecord { Time = DateTime.Now, EventName = "MoodAutoTalk", Dialogue = dialogue, Expression = expression });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage(expression);
            ShowDialogue(dialogue);
            return true;
        }

        private bool TryShowInterestAutoTalk()
        {
            // 평상시 기분이고, 저장된 취향이 있을 때 사용합니다.
            if (memory.CurrentMood != "normal" || memory.NanikaLikes == null || memory.NanikaLikes.Count == 0)
            {
                return false;
            }

            // 기존 자동 대사도 계속 나오도록 절반 확률로 실행합니다.
            if (random.Next(2) != 0)
            {
                return false;
            }

            string interest = memory.NanikaLikes[random.Next(memory.NanikaLikes.Count)];
            string dialogue = DialogueCatalog.Text("main.TryShowInterestAutoTalk.001", interest);
            // 바로 직전 대사와 같으면 기존 대사를 사용합니다.
            if (dialogue == memory.LastDialogue)
            {
                return false;
            }

            string expression = memory.CurrentMood;
            memory.History.Add(new DialogueRecord { Time = DateTime.Now, EventName = "InterestAutoTalk", Dialogue = dialogue, Expression = expression });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage(expression);
            ShowDialogue(dialogue);
            return true;
        }

        private bool TryShowDailyGoalAutoTalk()
        {
            if (string.IsNullOrWhiteSpace(memory.DailyGoal))
            {
                return false;
            }

            // 오늘 이미 목표를 말했는지 확인합니다.
            bool alreadySharedToday = memory.History.Any(record => record.EventName == "DailyGoalAutoTalk" && record.Time.Date == DateTime.Today);
            if (alreadySharedToday)
            {
                return false;
            }

            // 매번 목표만 말하지 않도록 가끔만 선택합니다.
            if (random.Next(3) != 0)
            {
                return false;
            }

            string dialogue = DialogueCatalog.Text("main.TryShowDailyGoalAutoTalk.001", memory.DailyGoal);
            memory.History.Add(new DialogueRecord { Time = DateTime.Now, EventName = "DailyGoalAutoTalk", Dialogue = dialogue, Expression = memory.CurrentMood });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage(memory.CurrentMood);
            ShowDialogue(dialogue);
            return true;
        }

        private void AutoTalkTimer_Tick(object? sender, EventArgs e)
        {
            // 드래그 중에는 대화하지 않음
            if (isDragging)
            {
                return;
            }

            CheckDueReminders();
            // 말풍선이 표시 중이면 대기
            if (SpeechBubblePopup.IsOpen)
            {
                ResetAutoTalkTimer();
                return;
            }

            if (TryShowHealthReminder())
            {
                ResetAutoTalkTimer();
                return;
            }

            // 최근 상호작용 이후 60초가 지나지 않았다면 대기
            TimeSpan elapsed = DateTime.Now - lastInteractionTime;
            if (elapsed.TotalSeconds < 60)
            {
                ResetAutoTalkTimer();
                return;
            }

            // 직전 대사 이후 최소 간격이 지나지 않았다면 대기
            TimeSpan timeSinceDialogue = DateTime.Now - lastDialogueTime;
            if (timeSinceDialogue < dialogueCooldown)
            {
                ResetAutoTalkTimer();
                return;
            }

            // 시간대 인사를 할 때는 인사를 표시하고,
            // 해당하지 않으면 기존 자동 대사를 실행합니다.
            if (!TryShowTimeGreeting() && !TryShowSeasonGreeting())
            {
                eventManager.Trigger(EventType.OnAutoTalk);
            }

            // 다음 자동 대사까지의 대기 시간 초기화
            ResetAutoTalkTimer();
        }

        private void AppWatchTimer_Tick(object? sender, EventArgs e)
        {
            var currentlyRunning = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var app in watchedAppReactions)
            {
                var processes = System.Diagnostics.Process.GetProcessesByName(app.Key);
                if (processes.Length > 0)
                {
                    currentlyRunning.Add(app.Key);
                }

                foreach (var process in processes)
                {
                    process.Dispose();
                }
            }

            // 서포터가 켜질 때 이미 실행 중인 프로그램에는 반응하지 않습니다.
            if (!hasInitializedAppWatch)
            {
                foreach (string processName in currentlyRunning)
                {
                    runningWatchedApps.Add(processName);
                }

                hasInitializedAppWatch = true;
                return;
            }

            // 새로 켜진 프로그램을 찾습니다.
            foreach (string processName in currentlyRunning)
            {
                bool justStarted = !runningWatchedApps.Contains(processName);
                bool cooldownPassed = DateTime.Now - lastAppReactionTime >= appReactionCooldown;
                if (justStarted && cooldownPassed && pendingAppReactions.Count == 0)
                {
                    pendingAppReactions.Enqueue(DialogueCatalog.Text(watchedAppReactions[processName]));
                }
            }

            runningWatchedApps.Clear();
            foreach (string processName in currentlyRunning)
            {
                runningWatchedApps.Add(processName);
            }

            // 말풍선이 닫힌 뒤에 반응합니다.
            if (isDragging || SpeechBubblePopup.IsOpen || pendingAppReactions.Count == 0)
            {
                return;
            }

            string dialogue = pendingAppReactions.Dequeue();
            ShowAppLaunchReaction(dialogue);
        }

        private bool TryShowHealthReminder()
        {
            if (healthReminderShown || DateTime.Now - supporterSessionStartedAt < TimeSpan.FromHours(1) || isDragging || SpeechBubblePopup.IsOpen)
            {
                return false;
            }

            healthReminderShown = true;
            string dialogue = DialogueCatalog.Text("main.TryShowHealthReminder.001");
            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "HealthReminder", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
            return true;
        }

        private readonly System.Windows.Threading.DispatcherTimer resourceMonitorTimer = new();
        private ulong previousIdleTime;
        private ulong previousKernelTime;
        private ulong previousUserTime;
        private bool hasPreviousSystemTimes;
        private int highResourceSamples;
        private int lowResourceSamples;
        private bool resourceWarningActive;
        private string? pendingResourceDialogue;
        private void ShowAppLaunchReaction(string dialogue)
        {
            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "AppLaunchReaction", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            lastAppReactionTime = now;
            lastDialogueTime = now;
            lastInteractionTime = now;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
        }

        // ==========================================
        // 오른쪽 클릭
        // ==========================================
        private void Window_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            lastInteractionTime = DateTime.Now;
            idleTriggered = false;
            ResetAutoTalkTimer();
            if (HasBeenRunningForOneHour() && !hasShownLongRunningRightClickReminder)
            {
                hasShownLongRunningRightClickReminder = true;
                ShowWellnessDialogue(DialogueCatalog.Text("main.Window_PreviewMouseRightButtonDown.001"));
            }
            else
            {
                eventManager.Trigger(EventType.OnRightClick);
            }

            ContextMenu menu = new ContextMenu();
            // 대화 기록 보기
            MenuItem historyItem = new MenuItem
            {
                Header = "대화 기록 보기"
            };
            historyItem.Click += (s, args) =>
            {
                HistoryWindow historyWindow = new HistoryWindow(memory.History);
                historyWindow.Owner = this;
                historyWindow.ShowDialog();
            };
            // 새 대화 시작
            MenuItem newConversationItem = new MenuItem
            {
                Header = "새 대화 시작"
            };
            newConversationItem.Click += (s, args) =>
            {
                conversationService.ResetConversationTopic();
                hasReceivedConversationAffinity = false;
                lastUserMessageTime = DateTime.Now;
                ShowDialogue(DialogueCatalog.Text("main.Window_PreviewMouseRightButtonDown.002"));
            };
            MenuItem reminderManagerItem = new MenuItem
            {
                Header = "일정 관리"
            };
            reminderManagerItem.Click += (s, args) =>
            {
                ShowReminderManager();
            };
            MenuItem changeCharacterImagesItem = new MenuItem
            {
                Header = "이미지 변경"
            };
            changeCharacterImagesItem.Click += (s, args) =>
            {
                ChangeCharacterImages();
            };
            MenuItem dialogueStyleMenu = new MenuItem
            {
                Header = "말투 선택"
            };
            AddDialogueStyleOption(dialogueStyleMenu, "쿨데레 메이드", "neutral");
            AddDialogueStyleOption(dialogueStyleMenu, DialogueCatalog.Text("main.Window_PreviewMouseRightButtonDown.003"), "littleSister");
            AddDialogueStyleOption(dialogueStyleMenu, "존댓말 츤데레 ", "tsundere");
            AddDialogueStyleOption(dialogueStyleMenu, "로리바바", "roliBaba");
            MenuItem compactViewItem = new MenuItem
            {
                Header = memory.CompactViewEnabled ? "전체 화면으로 복귀" : "입력창만 보기",
                IsCheckable = true,
                IsChecked = memory.CompactViewEnabled
            };
            compactViewItem.Click += (_, _) =>
            {
                ApplyCompactView(compactViewItem.IsChecked);
            };
            MenuItem compactPortraitItem = new MenuItem
            {
                Header = "소형 포트레이트 모드",
                IsCheckable = true,
                IsChecked = memory.CompactPortraitEnabled
            };
            compactPortraitItem.Click += (_, _) =>
            {
                if (compactPortraitItem.IsChecked && (CompactPortraitImage.Source == null || string.IsNullOrWhiteSpace(memory.CompactPortraitImagePath)))
                {
                    if (!SelectCompactPortraitImage())
                    {
                        compactPortraitItem.IsChecked = false;
                        return;
                    }
                }

                memory.CompactPortraitEnabled = compactPortraitItem.IsChecked;
                if (memory.CompactPortraitEnabled)
                {
                    ApplyCompactView(true);
                }
                else
                {
                    UpdateCompactPortraitVisibility();
                }

                UpdateCompactPortraitVisibility();
                SaveMemory();
            };
            MenuItem chooseCompactPortraitItem = new MenuItem
            {
                Header = "포트레이트 이미지 선택..."
            };
            chooseCompactPortraitItem.Click += (_, _) =>
            {
                if (SelectCompactPortraitImage())
                {
                    memory.CompactPortraitEnabled = true;
                    compactPortraitItem.IsChecked = true;
                    ApplyCompactView(true);
                    UpdateCompactPortraitVisibility();
                    SaveMemory();
                }
            };
            MenuItem clipboardMonitorItem = new MenuItem
            {
                Header = memory.ClipboardMonitorEnabled ? "클립보드 반응 끄기" : "클립보드 반응 켜기"
            };
            clipboardMonitorItem.Click += (s, args) =>
            {
                memory.ClipboardMonitorEnabled = !memory.ClipboardMonitorEnabled;
                // 켤 때 이미 클립보드에 있던 글에는 반응하지 않도록 기준값으로 저장합니다.
                lastClipboardText = memory.ClipboardMonitorEnabled ? ReadClipboardText() : "";
                SaveMemory();
                ShowDialogue(memory.ClipboardMonitorEnabled ? DialogueCatalog.Text("main.Window_PreviewMouseRightButtonDown.004") : DialogueCatalog.Text("main.Window_PreviewMouseRightButtonDown.005"));
            };
            MenuItem openAiSettingsItem = new MenuItem
            {
                Header = openAiSettings.Enabled ? "AI 연결 (켜짐)" : "AI 연결"
            };
            openAiSettingsItem.Click += (s, args) =>
            {
                ShowOpenAiSettings();
            };
            ;
            MenuItem helpItem = new MenuItem
            {
                Header = "도움말"
            };
            helpItem.Click += (s, args) =>
            {
                ShowHelpWindow();
            };
            // 기록 삭제 서브메뉴
            MenuItem deleteMenu = new MenuItem
            {
                Header = "기록 삭제"
            };
            MenuItem deleteHistoryItem = new MenuItem
            {
                Header = "대화 기록 삭제"
            };
            deleteHistoryItem.Click += (s, args) =>
            {
                ConfirmAndDeleteMemory("History");
            };
            MenuItem deleteLikesItem = new MenuItem
            {
                Header = "좋아하는 취향 삭제"
            };
            deleteLikesItem.Click += (s, args) =>
            {
                ConfirmAndDeleteMemory("Likes");
            };
            MenuItem deleteDislikesItem = new MenuItem
            {
                Header = "싫어하는 취향 삭제"
            };
            deleteDislikesItem.Click += (s, args) =>
            {
                ConfirmAndDeleteMemory("Dislikes");
            };
            MenuItem deleteNanikaLikesItem = new MenuItem
            {
                Header = "서포터 취향 삭제"
            };
            deleteNanikaLikesItem.Click += (s, args) =>
            {
                ConfirmAndDeleteMemory("NanikaLikes");
            };
            // 삭제 항목을 서브메뉴에 추가
            deleteMenu.Items.Add(deleteHistoryItem);
            deleteMenu.Items.Add(deleteLikesItem);
            deleteMenu.Items.Add(deleteDislikesItem);
            deleteMenu.Items.Add(deleteNanikaLikesItem);
            // 종료
            MenuItem exitItem = new MenuItem
            {
                Header = "종료"
            };
            exitItem.Click += (s, args) =>
            {
                eventManager.Trigger(EventType.OnShutdown);
                Application.Current.Shutdown();
            };
            // 최종 메뉴 구성
            menu.Items.Add(historyItem);
            menu.Items.Add(reminderManagerItem);
            menu.Items.Add(newConversationItem);
            menu.Items.Add(changeCharacterImagesItem);
            menu.Items.Add(dialogueStyleMenu);
            menu.Items.Add(compactViewItem);
            menu.Items.Add(compactPortraitItem);
            menu.Items.Add(chooseCompactPortraitItem);
            menu.Items.Add(clipboardMonitorItem);
            menu.Items.Add(openAiSettingsItem);
            menu.Items.Add(helpItem);
            menu.Items.Add(deleteMenu);
            menu.Items.Add(new Separator());
            menu.Items.Add(exitItem);
            menu.IsOpen = true;
        }

        private void AddDialogueStyleOption(MenuItem styleMenu, string menuText, string styleId)
        {
            MenuItem styleItem = new MenuItem
            {
                Header = menuText,
                IsCheckable = true,
                IsChecked = string.Equals(memory.DialogueStyle, styleId, StringComparison.OrdinalIgnoreCase)
            };
            styleItem.Click += (sender, e) =>
            {
                memory.DialogueStyle = styleId;
                foreach (MenuItem item in styleMenu.Items.OfType<MenuItem>())
                {
                    item.IsChecked = ReferenceEquals(item, styleItem);
                }

                SaveMemory();
                ShowDialogue(DialogueCatalog.Text("main.AddDialogueStyleOption.001", menuText));
            };
            styleMenu.Items.Add(styleItem);
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!hasInitializedWindowLayout || isApplyingWindowLayout || isCompactView)
            {
                return;
            }

            expandedWindowWidth = ActualWidth;
            expandedWindowHeight = ActualHeight;
            windowSizeSaveTimer.Stop();
            windowSizeSaveTimer.Start();
        }

        private void ApplyCompactView(bool enabled, bool persist = true)
        {
            if (enabled == isCompactView)
            {
                UpdateCompactPortraitVisibility();
                return;
            }

            isApplyingWindowLayout = true;
            try
            {
                if (enabled)
                {
                    expandedWindowWidth = Width;
                    expandedWindowHeight = Height;
                    isCompactView = true;
                    CharacterArea.Visibility = Visibility.Collapsed;
                    AffinityPanel.Visibility = Visibility.Collapsed;
                    CharacterRow.Height = new GridLength(0);
                    InputPanel.Margin = new Thickness(0);
                    MinWidth = 320;
                    MinHeight = 96;
                    Width = memory.CompactPortraitEnabled ? 430 : 360;
                    Height = 112;
                }
                else
                {
                    isCompactView = false;
                    CharacterArea.Visibility = Visibility.Visible;
                    AffinityPanel.Visibility = Visibility.Visible;
                    CharacterRow.Height = new GridLength(1, GridUnitType.Star);
                    InputPanel.Margin = new Thickness(0, 8, 0, 0);
                    MinWidth = 320;
                    MinHeight = 500;
                    Width = Math.Max(MinWidth, expandedWindowWidth);
                    Height = Math.Max(MinHeight, expandedWindowHeight);
                }

                UpdateCompactPortraitVisibility();
            }
            finally
            {
                isApplyingWindowLayout = false;
            }

            if (persist)
            {
                memory.CompactViewEnabled = enabled;
                memory.WindowWidth = expandedWindowWidth;
                memory.WindowHeight = expandedWindowHeight;
                SaveMemory();
            }
        }

        private void UpdateCompactPortraitVisibility()
        {
            if (CompactPortraitImage == null)
            {
                return;
            }

            if (isCompactView && Width != (memory.CompactPortraitEnabled ? 430 : 360))
            {
                isApplyingWindowLayout = true;
                try
                {
                    Width = memory.CompactPortraitEnabled ? 430 : 360;
                }
                finally
                {
                    isApplyingWindowLayout = false;
                }
            }

            CompactPortraitImage.Visibility = isCompactView && memory.CompactPortraitEnabled && CompactPortraitImage.Source != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private bool SelectCompactPortraitImage()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "소형 포트레이트 이미지 선택",
                Filter = "이미지 파일|*.png;*.jpg;*.jpeg;*.bmp|모든 파일|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true)
            {
                return false;
            }

            try
            {
                ValidateCharacterImage(dialog.FileName);
                string extension = Path.GetExtension(dialog.FileName).ToLowerInvariant();
                string imageFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopSupporter");
                Directory.CreateDirectory(imageFolder);
                string destination = Path.Combine(imageFolder, "compact-portrait" + extension);
                if (!string.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(dialog.FileName, destination, overwrite: true);
                }

                memory.CompactPortraitImagePath = destination;
                LoadCompactPortraitImage();
                SaveMemory();
                return CompactPortraitImage.Source != null;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, DialogueCatalog.Text("main.SelectCompactPortraitImage.001", ex.Message), DialogueCatalog.Text("main.SelectCompactPortraitImage.002"), MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }
        }

        private void LoadCompactPortraitImage()
        {
            string path = memory.CompactPortraitImagePath ?? "";
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                CompactPortraitImage.Source = null;
                UpdateCompactPortraitVisibility();
                return;
            }

            var bitmap = new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            CompactPortraitImage.Source = bitmap;
            UpdateCompactPortraitVisibility();
        }

        private void UpdateAiUsageDisplay()
        {
            if (AiUsageText == null)
            {
                return;
            }

            AiUsageText.Text = $"AI 누적 사용량: {memory.OpenAiInputTokens:N0} 입력 + " + $"{memory.OpenAiOutputTokens:N0} 출력 토큰 · " + $"{memory.OpenAiRequestCount:N0}회";
        }

        private void ShowOpenAiSettings()
        {
            var settingsWindow = new OpenAiSettingsWindow(openAiSettings)
            {
                Owner = this
            };
            bool? dialogResult = settingsWindow.ShowDialog();
            OpenAiSettings? savedSettings = settingsWindow.SavedSettings;
            if (dialogResult != true || savedSettings == null)
            {
                return;
            }

            try
            {
                OpenAiSettingsStore.Save(savedSettings);
                openAiSettings = savedSettings;
                ShowDialogue(openAiSettings.Enabled ? DialogueCatalog.Text("main.ShowOpenAiSettings.001") : DialogueCatalog.Text("main.ShowOpenAiSettings.002"));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, DialogueCatalog.Text("main.ShowOpenAiSettings.003", ex.Message), DialogueCatalog.Text("main.ShowOpenAiSettings.004"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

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

        private void ShowDialogueWithAction(string dialogue, string buttonText, Action action)
        {
            if (isProtectedDialogueActive)
            {
                DeferDialogue(dialogue, buttonText, action);
                return;
            }

            ShowDialogue(dialogue);
            pendingSpeechAction = action;
            SpeechActionButton.Content = buttonText;
            SpeechActionButton.Visibility = Visibility.Visible;
            // 버튼을 누를 시간을 주기 위해 일반 대사보다 오래 표시합니다.
            speechHideTimer.Interval = TimeSpan.FromSeconds(20);
        }

        private void SpeechActionButton_Click(object sender, RoutedEventArgs e)
        {
            if (isProtectedDialogueActive)
            {
                return;
            }

            Action? action = pendingSpeechAction;
            pendingSpeechAction = null;
            SpeechActionButton.Visibility = Visibility.Collapsed;
            speechHideTimer.Stop();
            speechHideTimer.Interval = TimeSpan.FromSeconds(5);
            SpeechBubblePopup.IsOpen = false;
            try
            {
                action?.Invoke();
            }
            catch
            {
                ShowDialogue(DialogueCatalog.Text("main.SpeechActionButton_Click.001"));
            }

            ShowNextDeferredDialogue();
        }

        private void OpenWebPage(string url)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true });
        }

        private void ShowHelpWindow()
        {
            string helpText = string.Join("\n\n", new[] { "대화와 취향\n" + "평소처럼 말을 걸면 감정과 화제를 기억해 대답해요. 좋아하거나 싫어하는 것을 말하면 취향으로 기억합니다.", "AI 연결\n" + "우클릭 메뉴의 AI 연결에서 본인의 API 키와 모델을 설정하면 일반 대화를 AI가 답해요. " + "기본 모델은 gpt-6-luna이며, 답변이 도착하면 입력·출력 토큰과 요청 횟수 누적값을 입력창 아래에서 확인할 수 있어요. " + "API 키는 이 Windows 계정으로 보호해 저장하고, 입력·최근 대화 일부·말투·취향·호감도·기분이 OpenAI로 전송됩니다. API 사용료는 별도로 발생할 수 있어요.", "창과 표시 방식\n" + "창 가장자리를 드래그하면 가로·세로 크기를 조절할 수 있어요. 우클릭 메뉴의 ‘입력창만 보기’는 캐릭터와 호감도를 접고 입력창만 남깁니다. " + "‘포트레이트 이미지 선택...’으로 작은 이미지를 고르면 입력창 옆에 표시돼요. 포트레이트를 드래그하면 간소화된 창을 옮길 수 있어요.", "말투와 대화 기록\n" + "우클릭 메뉴에서 쿨데레 메이드, 오빠 좋아 여동생, 존댓말 츤데레, 로리바바 말투를 고를 수 있어요. " + "대화 기록은 과거부터 최신 순서로 표시되고, 사용자 메시지는 회색, 서포터 메시지는 옅은 파란색이에요. 기록을 우클릭하면 복사할 수 있어요.", "일정 관리\n" + BuildPlannerHelpText(), "날씨와 인터넷 정보\n" + "지역설정 서울\n" + "날씨 서울 / 날씨 내일 서울 / 주간 날씨 서울\n" + "미세먼지 서울\n" + "뉴스\n정보 제주도\n검색 제주도 여행 코스\n환율 100달러\n오늘 브리핑", "프로그램 실행과 반응\n" + "메모장 열어줘\n계산기 열어줘\n스팀 열어줘\n롤 경로 설정, 롤 켜줘\n" + "스팀, 롤, 문서·개발 프로그램을 새로 실행하면 상황에 맞춰 반응해요.", "표정 이미지 변경\n" + "우클릭 메뉴에서 이미지 변경을 누르고 기본, 행복, 한숨, 놀람, 부끄러움, 눈 감음 이미지를 차례로 선택하면 돼요. 눈 감음 이미지는 기본 이미지와 크기 및 캐릭터 위치를 맞춰 주세요.", "클립보드와 파일\n" + "우클릭 메뉴에서 클립보드 반응을 켜면 링크 열기, 유튜브 링크, 번역, 긴 글 복사에 반응해요.\n" + "캐릭터에게 .txt, .zip, .7z 파일을 끌어다 놓으면 내용을 미리 보거나 압축을 풀 수 있어요.", "음악과 컴퓨터 상태\n" + "음악 재생과 일시정지에 반응하고 곡 정보를 보여 줘요. 컴퓨터 사용량이 높아도 알려줘요.\n" + "오래 사용하면 물 마시기와 스트레칭도 알려줍니다. 시간대와 계절에 따른 인사도 해요." });
            Window helpWindow = new Window
            {
                Title = "데스크톱 서포터 도움말",
                Width = 460,
                Height = 620,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new ScrollViewer
                {
                    Margin = new Thickness(18),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new TextBlock
                    {
                        Text = helpText,
                        FontSize = 15,
                        LineHeight = 24,
                        TextWrapping = TextWrapping.Wrap
                    }
                }
            };
            helpWindow.ShowDialog();
        }

        private bool mouseDownOnCharacterArea;
        private bool pettingCandidate;
        private bool pettingDetected;
        private bool pettingHead;
        private bool isPettingGesture;
        private DateTime pettingStartedAt;
        private bool pettingReactionShown;
        private int pettingGestureId;
        private double lastPettingX;
        private double pettingTravel;
        private int pettingDirection;
        private int pettingDirectionChanges;
        private void ChangeCharacterImages()
        {
            (string Expression, string Label)[] imageChoices =
            {
                ("normal", "기본"),
                ("happy", "행복"),
                ("sigh", "한숨(안타까움)"),
                ("surprised", "놀람"),
                ("shy", "부끄러움"),
                ("blink", DialogueCatalog.Text("main.ChangeCharacterImages.001"))
            };
            MessageBox.Show(this, DialogueCatalog.Text("main.ChangeCharacterImages.002"), "이미지 변경", MessageBoxButton.OK, MessageBoxImage.Information);
            Dictionary<string, string> selectedFiles = new();
            // 모든 이미지를 고른 뒤 한 번에 적용합니다.
            foreach (var choice in imageChoices)
            {
                Microsoft.Win32.OpenFileDialog dialog = new()
                {
                    Title = $"{choice.Label}에 어울리는 이미지를 선택해 주세요",
                    Filter = "이미지 파일|*.png;*.jpg;*.jpeg;*.bmp;*.gif|모든 파일|*.*",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (dialog.ShowDialog(this) != true)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ChangeCharacterImages.003"));
                    return;
                }

                try
                {
                    ValidateCharacterImage(dialog.FileName);
                    selectedFiles[choice.Expression] = dialog.FileName;
                }
                catch (Exception)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ChangeCharacterImages.004", choice.Label));
                    return;
                }
            }

            string customImageFolder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopSupporter", "CharacterImages");
            try
            {
                System.IO.Directory.CreateDirectory(customImageFolder);
                Dictionary<string, string> savedPaths = new();
                foreach (var choice in imageChoices)
                {
                    string sourcePath = selectedFiles[choice.Expression];
                    string extension = System.IO.Path.GetExtension(sourcePath);
                    string destinationPath = System.IO.Path.Combine(customImageFolder, choice.Expression + extension);
                    if (!string.Equals(System.IO.Path.GetFullPath(sourcePath), System.IO.Path.GetFullPath(destinationPath), StringComparison.OrdinalIgnoreCase))
                    {
                        System.IO.File.Copy(sourcePath, destinationPath, true);
                    }

                    savedPaths[choice.Expression] = destinationPath;
                }

                memory.CharacterImagePaths ??= new Dictionary<string, string>();
                foreach (KeyValuePair<string, string> savedImage in savedPaths)
                {
                    memory.CharacterImagePaths[savedImage.Key] = savedImage.Value;
                }

                SaveMemory();
                InitializeEyeBlinkAnimation();
                SetCharacterImage("normal");
                ShowDialogue(DialogueCatalog.Text("main.ChangeCharacterImages.005"));
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ChangeCharacterImages.006"));
            }
        }

        private static void ValidateCharacterImage(string imagePath)
        {
            System.Windows.Media.Imaging.BitmapImage bitmap = new();
            bitmap.BeginInit();
            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(System.IO.Path.GetFullPath(imagePath), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
        }

        // 캐릭터 이미지 설정
        private void SetCharacterImage(string expression)
        {
            if (isProtectedDialogueActive)
            {
                deferredDialogueExpression = expression;
                return;
            }

            currentCharacterExpression = expression;
            eyeBlinkRestoreTimer.Stop();
            CharacterBlinkImage.Visibility = Visibility.Collapsed;
            string? customImagePath = null;
            if (memory.CharacterImagePaths != null && memory.CharacterImagePaths.TryGetValue(expression, out string? selectedImagePath) && !string.IsNullOrWhiteSpace(selectedImagePath) && File.Exists(selectedImagePath))
            {
                customImagePath = selectedImagePath;
            }

            string imagePath = customImagePath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", expression + ".png");
            // 요청한 표정 그림이 없으면 기본 그림을 사용합니다.
            if (!File.Exists(imagePath))
            {
                imagePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", "normal.png");
            }

            // 이전에 진행 중이던 전환을 무효화합니다.
            int transitionId = ++characterImageTransitionId;
            Image currentImage = characterImageOverlayIsActive ? CharacterImageOverlay : CharacterImage;
            Image nextImage = characterImageOverlayIsActive ? CharacterImage : CharacterImageOverlay;
            currentImage.BeginAnimation(UIElement.OpacityProperty, null);
            nextImage.BeginAnimation(UIElement.OpacityProperty, null);
            // 기본 이미지도 없다면 임시 캐릭터를 표시합니다.
            if (!File.Exists(imagePath))
            {
                CharacterImage.Source = null;
                CharacterImageOverlay.Source = null;
                CharacterImage.Visibility = Visibility.Collapsed;
                CharacterImageOverlay.Visibility = Visibility.Collapsed;
                characterImageOverlayIsActive = false;
                PlaceholderCharacter.Visibility = Visibility.Visible;
                return;
            }

            var bitmap = new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(Path.GetFullPath(imagePath), UriKind.Absolute);
            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            PlaceholderCharacter.Visibility = Visibility.Collapsed;
            // 첫 이미지라면 바로 표시합니다.
            if (currentImage.Source == null)
            {
                currentImage.Source = bitmap;
                currentImage.Opacity = 1;
                currentImage.Visibility = Visibility.Visible;
                nextImage.Source = null;
                nextImage.Opacity = 0;
                nextImage.Visibility = Visibility.Collapsed;
                StartBreathingAnimation();
                return;
            }

            // 이미 같은 표정이면 불필요한 전환을 하지 않습니다.
            if (IsSameCharacterImage(currentImage, imagePath))
            {
                currentImage.Opacity = 1;
                currentImage.Visibility = Visibility.Visible;
                nextImage.Source = null;
                nextImage.Opacity = 0;
                nextImage.Visibility = Visibility.Collapsed;
                StartBreathingAnimation();
                return;
            }

            // 새 이미지를 위쪽 레이어에 올리고 투명도 전환을 시작합니다.
            nextImage.Source = bitmap;
            nextImage.Opacity = 0;
            nextImage.Visibility = Visibility.Visible;
            currentImage.Opacity = 1;
            currentImage.Visibility = Visibility.Visible;
            characterImageOverlayIsActive = nextImage == CharacterImageOverlay;
            var fadeOut = new DoubleAnimation
            {
                From = 1,
                To = 0,
                Duration = new Duration(TimeSpan.FromMilliseconds(180))
            };
            var fadeIn = new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = new Duration(TimeSpan.FromMilliseconds(180))
            };
            fadeIn.Completed += (_, _) =>
            {
                // 전환 중 더 새로운 표정 요청이 있었다면 이전 마무리는 건너뜁니다.
                if (transitionId != characterImageTransitionId)
                {
                    return;
                }

                currentImage.BeginAnimation(UIElement.OpacityProperty, null);
                nextImage.BeginAnimation(UIElement.OpacityProperty, null);
                currentImage.Opacity = 0;
                currentImage.Visibility = Visibility.Collapsed;
                currentImage.Source = null;
                nextImage.Opacity = 1;
                nextImage.Visibility = Visibility.Visible;
            };
            currentImage.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            nextImage.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            StartBreathingAnimation();
        }

        private void InitializeEyeBlinkAnimation()
        {
            eyeBlinkTimer.Stop();
            eyeBlinkRestoreTimer.Stop();
            eyeBlinkBitmap = null;
            CharacterBlinkImage.Source = null;
            CharacterBlinkImage.Visibility = Visibility.Collapsed;
            eyeBlinkTimer.Tick -= EyeBlinkTimer_Tick;
            eyeBlinkRestoreTimer.Tick -= EyeBlinkRestoreTimer_Tick;
            eyeBlinkTimer.Tick += EyeBlinkTimer_Tick;
            eyeBlinkRestoreTimer.Tick += EyeBlinkRestoreTimer_Tick;
            string blinkPath;
            if (memory.CharacterImagePaths != null && memory.CharacterImagePaths.TryGetValue("normal", out string? customNormal) && !string.IsNullOrWhiteSpace(customNormal))
            {
                // 사용자 캐릭터에는 해당 캐릭터의 깜빡임 이미지만 사용합니다.
                if (!memory.CharacterImagePaths.TryGetValue("blink", out string? customBlink) || string.IsNullOrWhiteSpace(customBlink) || !File.Exists(customBlink))
                    return;
                blinkPath = customBlink;
            }
            else
            {
                blinkPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", "blink.png");
            }

            if (!System.IO.File.Exists(blinkPath))
            {
                return;
            }

            try
            {
                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(Path.GetFullPath(blinkPath), UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                eyeBlinkBitmap = bitmap;
            }
            catch (Exception)
            {
                return;
            }

            ScheduleNextEyeBlink();
        }

        private void ScheduleNextEyeBlink()
        {
            eyeBlinkTimer.Stop();
            // 3~5초 사이의 간격으로 다음 깜빡임을 예약합니다.
            eyeBlinkTimer.Interval = TimeSpan.FromSeconds(random.Next(3, 6));
            eyeBlinkTimer.Start();
        }

        private void EyeBlinkTimer_Tick(object? sender, EventArgs e)
        {
            eyeBlinkTimer.Stop();
            // 눈을 감은 이미지가 준비되지 않았으면 다음 깜빡임만 예약합니다.
            if (eyeBlinkBitmap == null)
            {
                ScheduleNextEyeBlink();
                return;
            }

            // normal, happy 표정일 때 깜빡입니다.
            // 표정 전환 중이거나 창을 드래그 중일 때도 잠시 기다립니다.
            if ((currentCharacterExpression != "normal" && currentCharacterExpression != "happy") || isDragging || isCompactView || (CharacterImage.Source == null && CharacterImageOverlay.Source == null) || (CharacterImage.Visibility == Visibility.Visible && CharacterImageOverlay.Visibility == Visibility.Visible))
            {
                ScheduleNextEyeBlink();
                return;
            }

            CharacterBlinkImage.Source = eyeBlinkBitmap;
            CharacterBlinkImage.Visibility = Visibility.Visible;
            eyeBlinkRestoreTimer.Stop();
            eyeBlinkRestoreTimer.Interval = TimeSpan.FromMilliseconds(140);
            eyeBlinkRestoreTimer.Start();
            ScheduleNextEyeBlink();
        }

        private void EyeBlinkRestoreTimer_Tick(object? sender, EventArgs e)
        {
            eyeBlinkRestoreTimer.Stop();
            CharacterBlinkImage.Visibility = Visibility.Collapsed;
        }

        private static bool IsSameCharacterImage(Image image, string imagePath)
        {
            if (image.Source is not System.Windows.Media.Imaging.BitmapImage bitmap || bitmap.UriSource == null || !bitmap.UriSource.IsFile)
            {
                return false;
            }

            return string.Equals(Path.GetFullPath(bitmap.UriSource.LocalPath), Path.GetFullPath(imagePath), StringComparison.OrdinalIgnoreCase);
        }

        private void StartBreathingAnimation()
        {
            if (CharacterImageLayer.RenderTransform is not TranslateTransform transform)
            {
                transform = new TranslateTransform();
                CharacterImageLayer.RenderTransform = transform;
            }

            // 이미 숨쉬기 애니메이션이 실행 중이면 다시 시작하지 않습니다.
            if (transform.HasAnimatedProperties)
            {
                return;
            }

            var animation = new DoubleAnimation
            {
                From = 0,
                To = -3,
                Duration = TimeSpan.FromSeconds(2.4),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase
                {
                    EasingMode = EasingMode.EaseInOut
                }
            };
            transform.BeginAnimation(TranslateTransform.YProperty, animation);
            var swayAnimation = new DoubleAnimation
            {
                From = -0.8,
                To = 0.8,
                Duration = TimeSpan.FromSeconds(4),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase
                {
                    EasingMode = EasingMode.EaseInOut
                }
            };
            transform.BeginAnimation(TranslateTransform.XProperty, swayAnimation);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeFileTime
        {
            public uint Low;
            public uint High;
            public ulong ToUInt64()
            {
                return ((ulong)High << 32) | Low;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemMemoryStatus
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhysical;
            public ulong AvailablePhysical;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out NativeFileTime idleTime, out NativeFileTime kernelTime, out NativeFileTime userTime);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref SystemMemoryStatus buffer);
    }
}
