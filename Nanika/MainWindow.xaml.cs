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
        private int conversationHistoryVersion;
        private bool isCompactView;
        private bool isApplyingWindowLayout;
        private bool hasInitializedWindowLayout;
        private double expandedWindowWidth = 380;
        private double expandedWindowHeight = 620;
        private readonly System.Windows.Threading.DispatcherTimer windowSizeSaveTimer = new();
        private readonly Random random = new Random();
        private readonly InteractionReactionState interactionReactions = new();
        private CharacterReactionMotion? reactionMotion;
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
            if (memory.PositionLocked) return 0;
            return WindowPointerPolicy.GetResizeEdges(point, ActualWidth, ActualHeight);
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
            string? weatherCommand = WeatherCommandParser.Normalize(userMessage);
            if (weatherCommand != null) return weatherCommand;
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

            if (TryAnswerChoiceText(userMessage)) return;
            UserInputBox.Clear();
            interactionReactions.RecordConversation(EffectiveDialogueStyle, userMessage);
            CancelChoiceConversation();
            if (TryHandleTimerConversation(userMessage)) return;
            if (TryHandleWorkNoteCommand(userMessage)) return;
            string? starterTopic = ConversationStarter.FindTopic(userMessage);
            if (starterTopic != null)
            {
                lastInteractionTime = DateTime.Now;
                if (!TryShowChoiceConversation(true, starterTopic == "cycle" ? null : starterTopic)) ShowDialogue(DialogueCatalog.Text("choice.busy"));
                return;
            }
            string originalUserMessage = userMessage;
            userMessage = NormalizeNaturalLanguageCommand(userMessage);
            if (TryHandleAppLaunchCommand(userMessage))
            {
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

                if (!SaveSetting(() => memory.WeatherCity, value => memory.WeatherCity = value, city))
                    return;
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

            if (TryLaunchRegisteredProgram(originalUserMessage)) return;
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
            int replyHistoryVersion = conversationHistoryVersion;
            string reply;
            var customReply = ActiveCustomPersona?.MatchChat(originalUserMessage);
            if (customReply != null)
            {
                var selectedAnswer = customReply.ChooseAnswer();
                reply = selectedAnswer.Reply;
                expression = selectedAnswer.Expression;
            }
            else if (openAiSettings.Enabled && !string.IsNullOrWhiteSpace(openAiSettings.ApiKey))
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
                    if (replyHistoryVersion != conversationHistoryVersion)
                    {
                        return;
                    }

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

            // 답변 대기 중 기록을 삭제했다면 이전 대화를 다시 저장하지 않습니다.
            if (replyHistoryVersion != conversationHistoryVersion)
            {
                return;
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
            string styleInstructions = ReadOpenAiCharacterInstructions();
            string commonInstructions =
                DialogueCatalog.Text("main.BuildOpenAiInstructions.008") +
                DialogueCatalog.Text("main.BuildOpenAiInstructions.009") +
                DialogueCatalog.Text("main.BuildOpenAiInstructions.010") +
                DialogueCatalog.Text("main.BuildOpenAiInstructions.011");
            // 선택한 역할만 전달하고, 변하지 않는 지시를 앞에 모읍니다.
            return string.Join(Environment.NewLine + Environment.NewLine,
                styleInstructions, commonInstructions,
                DialogueCatalog.Text("main.BuildOpenAiInstructions.012", memory.AffinityStage, memory.CurrentMood));
        }

        private string ReadOpenAiCharacterInstructions()
        {
            if (ActiveCustomPersona is { } persona)
                return $"캐릭터 이름: {persona.Name}\n역할과 호칭: {persona.Role}\n성격: {persona.Personality}\n취향: {persona.Preferences}\n말투: {persona.SpeechStyle}\n말투 예시:\n" +
                    string.Join("\n", persona.Lines.Values.Where(line => !string.IsNullOrWhiteSpace(line)));
            // 말투별 파일 이름을 고정해 설정값이 다른 파일 경로로 사용되지 않게 합니다.
            (string fileName, string fallbackKey) = memory.DialogueStyle?.Trim() switch
            {
                "neutral" => ("neutral.md", "main.BuildOpenAiInstructions.001"),
                "littleSister" => ("littleSister.md", "main.BuildOpenAiInstructions.002"),
                "roliBaba" => ("roliBaba.md", "main.BuildOpenAiInstructions.003"),
                _ => ("tsundere.md", "main.BuildOpenAiInstructions.004")
            };
            string filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "Data", "AiCharacters", fileName);

            try
            {
                // 요청마다 다시 읽으므로 실행 폴더의 MD 수정도 다음 대화에 반영됩니다.
                string instructions = File.ReadAllText(filePath).Trim();
                if (!string.IsNullOrWhiteSpace(instructions))
                {
                    return instructions;
                }

                Debug.WriteLine($"AI character file is empty: {filePath}");
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"AI character file could not be read: {filePath}. {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.WriteLine($"AI character file access was denied: {filePath}. {ex.Message}");
            }

            // MD가 없거나 읽을 수 없으면 기존 JSON의 짧은 말투 설정으로 연결을 유지합니다.
            return DialogueCatalog.Text(fallbackKey);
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

            if (!SaveSetting(() => memory.LeagueClientPath, value => memory.LeagueClientPath = value, dialog.FileName))
                return;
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

        private bool DeleteConversationHistory()
        {
            List<DialogueRecord> previousHistory = memory.History.ToList();
            string previousLastDialogue = memory.LastDialogue;
            memory.History.Clear();
            memory.LastDialogue = "";

            if (!SaveMemory())
            {
                // 저장에 실패하면 화면의 기록도 유지합니다.
                memory.History.AddRange(previousHistory);
                memory.LastDialogue = previousLastDialogue;
                return false;
            }

            conversationHistoryVersion++;
            conversationService.ResetConversationTopic();
            lastUserMessageTime = DateTime.MinValue;
            hasReceivedConversationAffinity = false;
            return true;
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
            DialogueCatalog.StyleProvider = () => EffectiveDialogueStyle;
            DialogueCatalog.CustomTextProvider = key => ActiveCustomPersona?.Line(key);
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
            conversationService = new ConversationService(new FreeConversationEngine(() => EffectiveDialogueStyle));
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
                string preview;
                using (var reader = new System.IO.StreamReader(filePath))
                {
                    preview = TextFilePreview.Read(reader);
                }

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

        private static string GetMemoryFilePath()
        {
#if DEBUG
            const string profileFolder = "Debug";
#else
            const string profileFolder = "UserData";
#endif
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DesktopSupporter", profileFolder, "memory.json");
        }

        private DialogueMemory LoadMemory()
        {
            string filePath = GetMemoryFilePath();
#if DEBUG
            // 기존 개발 기록은 디버그에서만 읽어 새 저장 위치로 이어갑니다.
            string legacyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "memory.json");
            return DialogueMemoryStore.Load(filePath, legacyPath);
#else
            return DialogueMemoryStore.Load(filePath);
#endif
        }

        private void UpdateAffinityDisplay()
        {
            AffinityStageText.Text = memory.AffinityStage;
            AffinityValueText.Text = $"{memory.Affinity} / 1000";
            AffinityProgressBar.Value = memory.Affinity;
        }

        private bool SaveMemory()
            => RunSaveOperation(SaveMemoryCore);

        private bool SavePlannerChange(Func<Func<bool>, bool> change)
            => RunSaveOperation(() => change(SaveMemoryCore));

        private bool SaveSetting<T>(Func<T> read, Action<T> write, T value)
            => RunSaveOperation(() => SettingPersistence.TrySet(read, write, value, SaveMemoryCore));

        private bool SaveMemoryCore()
        {
            string filePath = GetMemoryFilePath();
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            string json = JsonSerializer.Serialize(memory, new JsonSerializerOptions { WriteIndented = true });
            AtomicFileWriter.WriteAllText(filePath, json);
            return true;
        }

        private bool RunSaveOperation(Func<bool> operation)
        {
            string filePath = GetMemoryFilePath();
            try
            {
                return operation();
            }
            catch (Exception ex)
            {
                MessageBox.Show(DialogueCatalog.Text("main.SaveMemory.002", ex.Message, filePath));
                return false;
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

            bool automaticReaction = eventType is EventType.OnIdle or EventType.OnAutoTalk;
            if (automaticReaction && (SpeechBubblePopup.IsOpen || isDragging)) return;
            string customEventKey = eventType is EventType.OnFirstLaunch or EventType.OnReturnLaunch or EventType.OnLongAbsence
                ? "OnBoot" : eventType.ToString();
            string? customLine = ActiveCustomPersona?.Line(customEventKey);
            string? reactionKey = interactionReactions.Select(eventType.ToString(), EffectiveDialogueStyle, memory.Affinity);
            if (customLine == null && reactionKey == null && automaticReaction && (TryShowMoodAutoTalk() || TryShowDailyGoalAutoTalk()))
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
            string styleId = EffectiveDialogueStyle;
            string stageEventName = $"{eventName}_{GetAffinityKey()}";
            string styledStageEventName = $"{stageEventName}_{styleId}";
            string styledEventName = $"{eventName}_{styleId}";
            List<DialogueEntry> choices;
            bool usesReaction = false;
            // 말투와 친밀도 단계에 맞는 대사가 있으면 우선 사용합니다.
            if (customLine != null)
            {
                choices = new List<DialogueEntry> { new DialogueEntry { dialogue = customLine, expression = ActiveCustomPersona!.Expression(customEventKey) } };
                usesReaction = reactionKey != null;
            }
            else if (reactionKey != null && dialogueData.Events.TryGetValue(reactionKey, out var reactionChoices) && reactionChoices.Count > 0)
            {
                choices = reactionChoices;
                usesReaction = true;
            }
            else if (dialogueData.Events.TryGetValue(styledStageEventName, out var styledStageChoices) && styledStageChoices.Count > 0)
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
                ShowProtectedDialogue(selectedDialogue, selectedExpression, eventType != EventType.OnAffinityStageUp);
            }
            else
            {
                SetCharacterImage(selectedExpression);
                ShowDialogue(selectedDialogue);
            }
            if (usesReaction && !isDragging)
            {
                reactionMotion ??= new CharacterReactionMotion(CharacterReactionLayer);
                reactionMotion.Play(reactionKey, SystemParameters.ClientAreaAnimation);
            }
        }

        private void ShowProtectedDialogue(string dialogue, string expression, bool touchReaction = false)
        {
            if (isProtectedDialogueActive)
            {
                deferredProtectedDialogues.Enqueue(() => ShowProtectedDialogue(dialogue, expression, touchReaction));
                return;
            }

            SetCharacterImage(expression);
            ShowDialogue(dialogue);
            if (touchReaction)
                speechHideTimer.Interval = TimeSpan.FromSeconds(2);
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
                CancelChoiceConversation();
                dialogueTimer.Stop();
                speechHideTimer.Stop();
                pendingSpeechAction = null;
                SpeechActionButton.Visibility = Visibility.Collapsed;
                SpeechBubblePopup.IsOpen = false;
                return;
            }

            reactionMotion?.Stop();
            dialogueTimer.Stop();
            CancelChoiceConversation();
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
                if (ChoiceConversationPanel.Visibility == Visibility.Visible)
                    ChoiceFirstButton.IsEnabled = ChoiceSecondButton.IsEnabled = true;
                speechHideTimer.Start();
            }
        }

        private void SpeechHideTimer_Tick(object? sender, EventArgs e)
        {
            CancelChoiceConversation();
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
            // Leave button/text input untouched before resizing or capturing the mouse.
            if (WindowPointerPolicy.IsControlInput(e.OriginalSource as DependencyObject)) return;
            reactionMotion?.Stop();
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
            if (WindowPositionPolicy.CanDrag(memory.PositionLocked, dx, dy))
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
            TimeSpan delay = TimeSpan.FromSeconds(0.8) - (DateTime.Now - startedAt);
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
                if (memory.PositionLocked) { ResetAutoTalkTimer(); return; }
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
                if (mouseDownOnCharacterArea && !(memory.PositionLocked && mouseMoved))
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
        private void IdleTimer_Tick(object? sender, EventArgs e)
        {
            UpdateFocusTimer();
            // 사용자 클릭으로 재시작되는 자동 대사 타이머와 예약 알림을 분리합니다.
            if (isCheckingDueReminders || CheckDueReminders())
                return;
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
            if (!TryShowTimeGreeting() && !TryShowSeasonGreeting() && !TryShowChoiceConversation())
            {
                eventManager.Trigger(EventType.OnAutoTalk);
            }

            // 다음 자동 대사까지의 대기 시간 초기화
            ResetAutoTalkTimer();
        }

        private void AppWatchTimer_Tick(object? sender, EventArgs e)
        {
            // 조회 실패는 "모두 종료됨"이 아닙니다. 마지막 정상 상태와 대기 중인 반응을 유지합니다.
            if (!RunningAppSnapshot.TryRead(watchedAppReactions.Keys, out var currentlyRunning))
                return;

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
                HistoryWindow historyWindow = new HistoryWindow(memory.History, DeleteConversationHistory);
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
            AddCustomPersonaMenu(dialogueStyleMenu);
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
            MenuItem alwaysOnTopItem = new MenuItem
            {
                Header = "항상 위에 표시",
                IsCheckable = true,
                IsChecked = Topmost,
                ToolTip = "끄면 작업 표시줄에서 나니카를 다시 찾을 수 있습니다. 재실행하면 기본값으로 돌아갑니다."
            };
            alwaysOnTopItem.Click += (_, _) =>
            {
                // 다른 창 뒤에 가려져도 작업 표시줄로 복귀할 수 있도록 먼저 표시합니다.
                if (!alwaysOnTopItem.IsChecked) ShowInTaskbar = true;
                Topmost = alwaysOnTopItem.IsChecked;
                if (alwaysOnTopItem.IsChecked) ShowInTaskbar = false;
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
                if (!SaveSetting(() => memory.ClipboardMonitorEnabled,
                    value => memory.ClipboardMonitorEnabled = value, !memory.ClipboardMonitorEnabled))
                    return;
                // 켤 때 이미 클립보드에 있던 글에는 반응하지 않도록 기준값으로 저장합니다.
                lastClipboardText = memory.ClipboardMonitorEnabled ? ReadClipboardText() : "";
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
            menu.Items.Add(CreateFocusTimerMenu());
            menu.Items.Add(CreateRecommendationMenu());
            menu.Items.Add(CreateTextToolsMenu());
            menu.Items.Add(CreateProgramMenu());
            menu.Items.Add(CreateWorkNotesMenu());
            menu.Items.Add(CreateColorPaletteMenu());
            menu.Items.Add(CreateReferenceImageMenu());
            menu.Items.Add(newConversationItem);
            menu.Items.Add(changeCharacterImagesItem);
            menu.Items.Add(dialogueStyleMenu);
            menu.Items.Add(compactViewItem);
            menu.Items.Add(alwaysOnTopItem);
            menu.Items.Add(CreatePositionMenu());
            menu.Items.Add(compactPortraitItem);
            menu.Items.Add(chooseCompactPortraitItem);
            menu.Items.Add(clipboardMonitorItem);
            menu.Items.Add(openAiSettingsItem);
            menu.Items.Add(helpItem);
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
                if (!SaveSetting(() => memory.DialogueStyle, value => memory.DialogueStyle = value, styleId))
                {
                    styleItem.IsChecked = string.Equals(memory.DialogueStyle, styleId, StringComparison.OrdinalIgnoreCase);
                    return;
                }
                interactionReactions.Reset();
                CancelChoiceConversation();
                choiceQuestionRecall.Clear();
                foreach (MenuItem item in styleMenu.Items.OfType<MenuItem>())
                {
                    item.IsChecked = ReferenceEquals(item, styleItem);
                }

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
                    MinHeight = timerPanelVisible ? 134 : 96;
                    Width = memory.CompactPortraitEnabled ? 430 : 360;
                    Height = timerPanelVisible ? 150 : 112;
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
                string imageFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopSupporter");
                if (!CharacterImageImporter.TryImportPortrait(dialog.FileName, imageFolder, memory,
                    SaveMemoryCore, ValidateCharacterImage))
                    return false;
                LoadCompactPortraitImage();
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
            CompactPortraitImage.Source = CharacterBitmapLoader.LoadOrNull(memory.CompactPortraitImagePath);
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
            string helpText = string.Join("\n\n", new[] { "대화\n" + "평소처럼 말을 걸면 감정과 화제를 참고해 대답해요.", "AI 연결\n" + "우클릭 메뉴의 AI 연결에서 본인의 API 키와 모델을 설정하면 일반 대화를 AI가 답해요. " + "기본 모델은 gpt-6-luna이며, 답변이 도착하면 입력·출력 토큰과 요청 횟수 누적값을 입력창 아래에서 확인할 수 있어요. " + "API 키는 이 Windows 계정으로 보호해 저장하고, 입력·최근 대화 일부·선택한 MD 말투 설정·호감도·기분이 OpenAI로 전송됩니다. API 사용료는 별도로 발생할 수 있어요.", "창과 표시 방식\n" + "창 가장자리를 드래그하면 가로·세로 크기를 조절할 수 있어요. 우클릭 메뉴의 ‘입력창만 보기’는 캐릭터와 호감도를 접고 입력창만 남깁니다. " + "‘포트레이트 이미지 선택...’으로 작은 이미지를 고르면 입력창 옆에 표시돼요. 포트레이트를 드래그하면 간소화된 창을 옮길 수 있어요.", "말투와 대화 기록\n" + "우클릭 메뉴에서 쿨데레 메이드, 오빠 좋아 여동생, 존댓말 츤데레, 로리바바 말투를 고를 수 있어요. " + "대화 기록은 과거부터 최신 순서로 표시되고, 사용자 메시지는 회색, 서포터 메시지는 옅은 파란색이에요. 기록을 우클릭하면 대화 내용만 복사할 수 있어요. 대화 기록 창 하단의 ‘대화 기록 삭제’로 전체 기록을 지울 수 있어요.", "일정 관리\n" + BuildPlannerHelpText(), "날씨와 인터넷 정보\n" + "지역설정 서울\n" + "날씨 서울 / 날씨 내일 서울 / 주간 날씨 서울\n" + "미세먼지 서울\n" + "뉴스\n정보 제주도\n검색 제주도 여행 코스\n환율 100달러\n오늘 브리핑", "프로그램 실행과 반응\n" + "메모장 열어줘\n계산기 열어줘\n스팀 열어줘\n롤 경로 설정, 롤 켜줘\n" + "스팀, 롤, 문서·개발 프로그램을 새로 실행하면 상황에 맞춰 반응해요.", "표정 이미지 변경\n" + "우클릭 메뉴에서 이미지 변경을 누르고 기본, 행복, 한숨, 놀람, 부끄러움, 눈 감음 이미지를 차례로 선택하면 돼요. 눈 감음 이미지는 기본 이미지와 크기 및 캐릭터 위치를 맞춰 주세요.", "클립보드와 파일\n" + "우클릭 메뉴에서 클립보드 반응을 켜면 링크 열기, 유튜브 링크, 번역, 긴 글 복사에 반응해요.\n" + "캐릭터에게 .txt, .zip, .7z 파일을 끌어다 놓으면 내용을 미리 보거나 압축을 풀 수 있어요.", "음악과 컴퓨터 상태\n" + "음악 재생과 일시정지에 반응하고 곡 정보를 보여 줘요. 컴퓨터 사용량이 높아도 알려줘요.\n" + "오래 사용하면 물 마시기와 스트레칭도 알려줍니다. 시간대와 계절에 따른 인사도 해요." });
            helpText = "짧은 선택 대화\n‘잠깐 수다’는 주제를 순환합니다. ‘이야기하자’, ‘수다 떨자’, ‘심심해’, ‘뭐 좋아해’로도 시작할 수 있습니다. " +
                "‘같이 쉬자’, ‘집중하자’, ‘날씨 도와줘’, ‘일정 도와줘’는 기능 선택으로 이어집니다. 해당 선택 중에는 ‘5분’, ‘25분’, ‘50분’, ‘지금’, ‘내일’, ‘목록’으로 짧게 답할 수 있습니다. 날씨 지역은 저장된 기본 지역을 쓰며 미설정이면 서울을 표시합니다. " +
                "‘타이머 도와줘’는 현재 타이머의 일시정지·재개·종료를 선택합니다. 진행 중인 타이머가 없으면 집중 시간 선택을 보여 줍니다. " +
                "‘집중 40분’, ‘휴식 10분’처럼 1~1440분을 지정하면 시작·취소를 선택할 수 있습니다. " +
                "‘아까 질문’, ‘선택지 다시’, ‘다시 물어봐’로 최근 10분 이내의 수다·취향·쉬기 선택지를 다시 열 수 있습니다. 기능 명령 선택은 제외되며 재실행하면 기억이 초기화됩니다. " +
                "질문이 표시된 동안 버튼 문구나 ‘첫 번째’, ‘두 번째’를 입력해도 선택할 수 있습니다. 질문 출력 중에는 입력문이 유지되므로 출력 후 Enter를 눌러 주세요. " +
                "자동 질문은 시작 후 최소 5분, 이후 최소 15분 간격이며 집중 타이머 중에는 생략합니다. 함께 쉬기·지쳤다는 답변 뒤에는 ‘5분 휴식 시작’을 추가로 선택할 수 있습니다. 기존 진행 중인 타이머는 덮어쓰지 않습니다.\n\n" + helpText;
            helpText = "캐릭터와 상호작용\n머리를 쓰다듬거나 몸통을 톡 건드리면 현재 말투와 친밀도에 맞춰 반응합니다. " +
                "짧은 시간 안에 같은 행동을 반복하면 반응이 달라지고, 잠시 뒤 그 일을 한 번 떠올리기도 해요. " +
                "잠깐 쉬자는 반응 뒤에는 여운 대사를 보내지 않습니다. 말투를 바꾸거나 앱을 종료하면 이 짧은 기억은 초기화됩니다.\n\n" + helpText;
            helpText = "날씨 명령 예시\n날씨 서울 / 서울 날씨 알려줘 / 내일 서울 날씨 / 서울 내일 날씨 / 이번 주 부산 날씨\n" +
                "지역을 생략하면 설정한 지역을 사용합니다.\n\n" + helpText;
            helpText = "집중·휴식 타이머\n우클릭 → 집중·휴식 타이머에서 25분/50분 집중 또는 5분 휴식을 시작하세요. " +
                "‘시간 직접 지정...’에서는 1~1440분 중 원하는 시간과 집중·휴식을 선택할 수 있어요. 취소하면 기존 타이머를 유지합니다. " +
                "시작한 집중·휴식 시간을 각각 기억해 다음 입력과 완료 버튼에 사용합니다. 기억한 시간은 앱을 종료하면 초기화됩니다. " +
                "입력창 아래에서 남은 시간을 확인하고 일시정지·재개·종료할 수 있어요. 완료 말풍선의 버튼으로 다음 시간을 시작할 수 있습니다. " +
                "새 타이머를 시작하면 기존 타이머를 대체하며, 앱을 종료하면 타이머도 종료됩니다.\n\n" + helpText;
            helpText = "항상 위에 표시\n우클릭 메뉴에서 ‘항상 위에 표시’를 끄면 다른 프로그램을 나니카 위에 놓을 수 있습니다. " +
                "가려진 나니카는 작업 표시줄에서 다시 열고, 우클릭 메뉴로 항상 위 표시를 다시 켤 수 있어요. " +
                "이 선택은 현재 실행에만 적용되며 재실행하면 항상 위 표시가 켜집니다.\n\n" + helpText;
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
                if (!CharacterImageImporter.TryImport(selectedFiles, customImageFolder, memory,
                    SaveMemoryCore, ValidateCharacterImage))
                {
                    ShowDialogue(DialogueCatalog.Text("main.ChangeCharacterImages.006"));
                    return;
                }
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
            _ = CharacterBitmapLoader.Load(imagePath);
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

            var bitmap = CharacterBitmapLoader.LoadOrReuse(
                currentImage.Source as System.Windows.Media.Imaging.BitmapImage, imagePath);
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
            if (ReferenceEquals(currentImage.Source, bitmap))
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
