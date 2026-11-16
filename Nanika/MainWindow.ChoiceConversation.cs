using System;
using System.Windows;
using System.Windows.Input;
using Nanika.Character;
using Nanika.Services;

namespace Nanika
{
    public partial class MainWindow
    {
        private readonly ChoiceConversationState choiceConversation = new();
        private readonly ChoiceQuestionRecall choiceQuestionRecall = new();
        private string choiceWeatherCity = "서울";
        private TimerChoiceContext timerChoiceContext;
        private TimerConversationRequest customTimerRequest;
        private int customTimerVersion;

        private bool TryHandleTimerConversation(string text)
        {
            var request = TimerConversationRequest.Parse(text);
            if (!request.HasValue) return false;
            lastInteractionTime = DateTime.Now;
            if (isProtectedDialogueActive || isDragging || !ChoiceConversationState.Supports(EffectiveDialogueStyle))
            {
                ShowDialogue(DialogueCatalog.Text("choice.busy"));
                return true;
            }
            if (request.Value.Minutes == 0)
            {
                ShowDialogue(DialogueCatalog.Text("choice.customTimer.invalid"));
                return true;
            }
            if (!request.Value.CanStart(focusTimerVersion, focusTimerVersion, focusTimer.State, pendingFocusTimerNotice))
            {
                ShowDialogue(DialogueCatalog.Text("choice.timerBusy"));
                return true;
            }
            customTimerRequest = request.Value;
            customTimerVersion = focusTimerVersion;
            ShowChoicePrompt("customTimer", DialogueCatalog.Text("choice.customTimer.prompt") +
                $"\n{(customTimerRequest.IsBreak ? "휴식" : "집중")} · {customTimerRequest.Minutes}분");
            return true;
        }

        private void ChoiceConversation_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Handled || isProtectedDialogueActive ||
                !SpeechBubblePopup.IsOpen || ChoiceConversationPanel.Visibility != Visibility.Visible) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            int? option = ChoiceConversationShortcut.GetOption(e.Key, e.SystemKey, Keyboard.Modifiers);
            if (option.HasValue)
            {
                e.Handled = true;
                if (!e.IsRepeat) AnswerChoiceConversation(option.Value);
                return;
            }
            if (key != Key.Escape) return;
            CancelChoiceConversation();
            dialogueTimer.Stop();
            speechHideTimer.Stop();
            SpeechBubblePopup.IsOpen = false;
            e.Handled = true;
            ShowNextDeferredDialogue();
        }

        private void CancelChoiceConversation()
        {
            choiceConversation.Cancel();
            ChoiceConversationPanel.Visibility = Visibility.Collapsed;
        }

        private bool TryShowChoiceConversation(bool manual = false, string? requestedTopic = null)
        {
            if (isProtectedDialogueActive || isDragging || !ChoiceConversationState.Supports(EffectiveDialogueStyle)) return false;
            if (!manual && (SpeechBubblePopup.IsOpen || !choiceConversation.IsDue ||
                focusTimer.State is FocusTimerState.Running or FocusTimerState.Paused || pendingFocusTimerNotice)) return false;
            string topic = requestedTopic ?? choiceConversation.NextTopic;
            if (topic == "recall")
            {
                string? recalledTopic = choiceQuestionRecall.Find(EffectiveDialogueStyle);
                if (recalledTopic == null)
                {
                    ShowDialogue(DialogueCatalog.Text("choice.recall.empty"));
                    return true;
                }
                ShowChoicePrompt(recalledTopic, DialogueCatalog.Text("choice.recall.intro") + "\n\n" +
                    DialogueCatalog.Text($"choice.{recalledTopic}.prompt"));
                return true;
            }
            if (topic == "timerControl")
            {
                if (focusTimer.Tick()) pendingFocusTimerNotice = true;
                RefreshFocusTimerDisplay();
                if (pendingFocusTimerNotice)
                {
                    ShowDialogue(DialogueCatalog.Text("choice.timerBusy"));
                    return true;
                }
                topic = focusTimer.State switch
                {
                    FocusTimerState.Running => "timerRunning",
                    FocusTimerState.Paused => "timerPaused",
                    _ => "focusPlan"
                };
                timerChoiceContext = new TimerChoiceContext(focusTimerVersion, focusTimer.State);
            }
            string prompt = DialogueCatalog.Text($"choice.{topic}.prompt");
            if (topic is "timerRunning" or "timerPaused")
            {
                int seconds = (int)Math.Ceiling(focusTimer.Remaining.TotalSeconds);
                prompt += $"\n{(focusTimer.IsBreak ? "휴식" : "집중")} · 질문 시점 남은 시간 {seconds / 60:00}:{seconds % 60:00}";
            }
            if (topic == "weatherMenu")
            {
                choiceWeatherCity = string.IsNullOrWhiteSpace(memory.WeatherCity) ? "서울" : memory.WeatherCity.Trim();
                prompt += "\n조회 지역: " + choiceWeatherCity;
            }
            ShowChoicePrompt(topic, prompt);
            return true;
        }

        private void ShowChoicePrompt(string topic, string prompt)
        {
            SetCharacterImage("normal");
            ShowDialogue(prompt);
            choiceConversation.Begin(EffectiveDialogueStyle, topic);
            choiceQuestionRecall.Remember(topic, EffectiveDialogueStyle);
            ChoiceFirstButton.Content = topic switch { "rest" => "같이 쉬자", "mood" => "괜찮아", "chat" => "좋아, 얘기하자", _ => DialogueCatalog.Text($"choice.{topic}.left") };
            ChoiceSecondButton.Content = topic switch { "rest" => "조금만 더 할게", "mood" => "조금 지쳤어", "chat" => "지금은 바빠", _ => DialogueCatalog.Text($"choice.{topic}.right") };
            ChoiceConversationPanel.Visibility = Visibility.Visible;
            ChoiceFirstButton.IsEnabled = ChoiceSecondButton.IsEnabled = false;
            speechHideTimer.Interval = TimeSpan.FromSeconds(20);
        }

        private void ChoiceFirstButton_Click(object sender, RoutedEventArgs e) => AnswerChoiceConversation(0);
        private void ChoiceSecondButton_Click(object sender, RoutedEventArgs e) => AnswerChoiceConversation(1);

        private bool TryAnswerChoiceText(string text)
        {
            if (isProtectedDialogueActive || !SpeechBubblePopup.IsOpen ||
                ChoiceConversationPanel.Visibility != Visibility.Visible || !choiceConversation.HasPendingFor(EffectiveDialogueStyle)) return false;
            int? option = ChoiceConversationState.MatchText(text,
                ChoiceFirstButton.Content?.ToString() ?? "", ChoiceSecondButton.Content?.ToString() ?? "");
            if (option == null) return false;
            // Keep the draft until the question is ready, just as mouse/shortcut selection waits.
            if (!ChoiceFirstButton.IsEnabled) return true;
            UserInputBox.Clear();
            AnswerChoiceConversation(option.Value);
            return true;
        }

        private void AnswerChoiceConversation(int option)
        {
            bool valid = ChoiceConversationPanel.Visibility == Visibility.Visible && SpeechBubblePopup.IsOpen &&
                !isProtectedDialogueActive;
            if (valid && !ChoiceFirstButton.IsEnabled) return;
            string? replyKey = valid ? choiceConversation.Choose(option, EffectiveDialogueStyle) : null;
            CancelChoiceConversation();
            if (replyKey == null) return;
            bool needsCare = replyKey == "choice.mood.1" || replyKey.StartsWith("choice.carePlan.", StringComparison.Ordinal);
            lastInteractionTime = DateTime.Now;
            idleTriggered = false;
            interactionReactions.RecordConversation(EffectiveDialogueStyle,
                needsCare ? "피곤해" : null);
            if (replyKey.StartsWith("choice.customTimer.", StringComparison.Ordinal))
            {
                if (option == 0)
                {
                    if (!customTimerRequest.CanStart(customTimerVersion, focusTimerVersion, focusTimer.State, pendingFocusTimerNotice))
                    {
                        ShowDialogue(DialogueCatalog.Text("choice.timerChanged"));
                        return;
                    }
                    StartFocusTimer(customTimerRequest.Minutes, customTimerRequest.IsBreak);
                }
                ShowDialogue(DialogueCatalog.Text(replyKey));
                return;
            }
            if (replyKey.StartsWith("choice.timerRunning.", StringComparison.Ordinal) || replyKey.StartsWith("choice.timerPaused.", StringComparison.Ordinal))
            {
                if (focusTimer.Tick()) pendingFocusTimerNotice = true;
                if (!timerChoiceContext.Matches(focusTimerVersion, focusTimer.State, pendingFocusTimerNotice))
                {
                    RefreshFocusTimerDisplay();
                    ShowDialogue(DialogueCatalog.Text("choice.timerChanged"));
                    return;
                }
                if (option == 0) ToggleFocusTimer();
                else StopFocusTimer();
                ShowDialogue(DialogueCatalog.Text(replyKey));
                return;
            }
            if (replyKey.StartsWith("choice.weatherMenu.", StringComparison.Ordinal))
            {
                ShowDialogue(DialogueCatalog.Text(replyKey));
                if (option == 0) _ = ShowCurrentWeatherAsync(choiceWeatherCity);
                else _ = ShowTomorrowWeatherAsync(choiceWeatherCity);
                return;
            }
            if (replyKey.StartsWith("choice.plannerMenu.", StringComparison.Ordinal))
            {
                if (option == 0) ShowPlannerList();
                else ShowPlannerHelp();
                return;
            }
            SetCharacterImage(needsCare ? "normal" : "happy");
            string text = DialogueCatalog.Text(replyKey);
            if (replyKey is "choice.restPlan.0" or "choice.carePlan.0" or "choice.focusPlan.0" or "choice.focusPlan.1")
            {
                if (focusTimer.State is FocusTimerState.Running or FocusTimerState.Paused || pendingFocusTimerNotice)
                    text = DialogueCatalog.Text("choice.timerBusy");
                else
                    StartFocusTimer(replyKey.StartsWith("choice.focusPlan.", StringComparison.Ordinal) ? (option == 0 ? 25 : 50) : 5,
                        !replyKey.StartsWith("choice.focusPlan.", StringComparison.Ordinal));
            }
            string? nextTopic = ChoiceConversationState.FollowUpFor(replyKey);
            if (nextTopic != null)
                ShowChoicePrompt(nextTopic, text + "\n\n" + DialogueCatalog.Text($"choice.{nextTopic}.prompt"));
            else
                ShowDialogue(text);
            reactionMotion ??= new CharacterReactionMotion(CharacterReactionLayer);
            reactionMotion.Play($"reaction.{(needsCare ? "AfterCare" : "RespectPause")}.Warm.{EffectiveDialogueStyle}",
                SystemParameters.ClientAreaAnimation);
        }
    }
}
