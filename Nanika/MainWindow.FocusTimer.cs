using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nanika.Services;

namespace Nanika
{
    public partial class MainWindow
    {
        private readonly FocusTimer focusTimer = new();
        private bool pendingFocusTimerNotice;
        private bool timerPanelVisible;
        private int focusTimerVersion;

        private MenuItem CreateFocusTimerMenu()
        {
            var menu = new MenuItem { Header = "집중·휴식 타이머" };
            void Add(string text, Action action, bool enabled = true)
            {
                var item = new MenuItem { Header = text, IsEnabled = enabled };
                item.Click += (_, _) => action();
                menu.Items.Add(item);
            }
            Add("25분 집중 시작", () => StartFocusTimer(25, false));
            Add("50분 집중 시작", () => StartFocusTimer(50, false));
            Add("5분 휴식 시작", () => StartFocusTimer(5, true));
            Add("시간 직접 지정...", ShowCustomFocusTimer);
            menu.Items.Add(new Separator());
            Add(focusTimer.State == FocusTimerState.Paused ? "재개" : "일시정지", ToggleFocusTimer,
                focusTimer.State is FocusTimerState.Running or FocusTimerState.Paused);
            Add("타이머 종료", StopFocusTimer, focusTimer.State != FocusTimerState.Idle);
            return menu;
        }

        private void ShowCustomFocusTimer()
        {
            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock { Text = "시간 (1~1440분, 정수)", Margin = new Thickness(0, 0, 0, 6) });
            var minutesInput = new TextBox { Text = focusTimer.FocusMinutes.ToString(), MaxLength = 8, Padding = new Thickness(6) };
            panel.Children.Add(minutesInput);
            var breakOption = new CheckBox { Content = "휴식 타이머로 시작", Margin = new Thickness(0, 12, 0, 8) };
            string focusDraft = minutesInput.Text;
            string breakDraft = focusTimer.BreakMinutes.ToString();
            breakOption.Checked += (_, _) => { focusDraft = minutesInput.Text; minutesInput.Text = breakDraft; };
            breakOption.Unchecked += (_, _) => { breakDraft = minutesInput.Text; minutesInput.Text = focusDraft; };
            panel.Children.Add(breakOption);
            panel.Children.Add(new TextBlock
            {
                Text = "시작하면 기존 타이머를 대체합니다. 앱을 종료하면 타이머도 종료됩니다.",
                TextWrapping = TextWrapping.Wrap
            });
            var error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
            panel.Children.Add(error);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var start = new Button { Content = "시작", IsDefault = true, MinWidth = 72, Padding = new Thickness(8, 4, 8, 4) };
            var cancel = new Button { Content = "취소", IsCancel = true, MinWidth = 72, Margin = new Thickness(8, 0, 0, 0) };
            buttons.Children.Add(start);
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);
            var dialog = new Window
            {
                Title = "타이머 시간 지정", Owner = this, Width = 340,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                Content = panel
            };
            int selectedMinutes = 0;
            start.Click += (_, _) =>
            {
                if (!FocusTimer.TryParseMinutes(minutesInput.Text, out selectedMinutes))
                {
                    error.Text = "1~1440 사이의 정수를 입력해 주세요.";
                    minutesInput.Focus();
                    minutesInput.SelectAll();
                    return;
                }
                dialog.DialogResult = true;
            };
            dialog.Loaded += (_, _) => { minutesInput.Focus(); minutesInput.SelectAll(); };
            // 취소 또는 잘못된 입력은 실행 중인 타이머를 변경하지 않습니다.
            if (dialog.ShowDialog() == true) StartFocusTimer(selectedMinutes, breakOption.IsChecked == true);
        }

        private void StartFocusTimer(int minutes, bool isBreak)
        {
            focusTimer.StartMinutes(minutes, isBreak);
            focusTimerVersion++;
            pendingFocusTimerNotice = false;
            RefreshFocusTimerDisplay();
        }

        private void ToggleFocusTimer()
        {
            if (focusTimer.State is FocusTimerState.Running or FocusTimerState.Paused) focusTimerVersion++;
            if (focusTimer.State == FocusTimerState.Running) focusTimer.Pause();
            else if (focusTimer.State == FocusTimerState.Paused) focusTimer.Resume();
            RefreshFocusTimerDisplay();
        }

        private void StopFocusTimer()
        {
            focusTimer.Stop();
            focusTimerVersion++;
            pendingFocusTimerNotice = false;
            RefreshFocusTimerDisplay();
        }

        private void FocusTimerPause_Click(object sender, RoutedEventArgs e) => ToggleFocusTimer();
        private void FocusTimerStop_Click(object sender, RoutedEventArgs e) => StopFocusTimer();

        private void UpdateFocusTimer()
        {
            if (focusTimer.Tick()) pendingFocusTimerNotice = true;
            RefreshFocusTimerDisplay();
            if (!pendingFocusTimerNotice || SpeechBubblePopup.IsOpen || isProtectedDialogueActive || isDragging || isCheckingDueReminders)
                return;
            pendingFocusTimerNotice = false;
            bool wasBreak = focusTimer.IsBreak;
            int nextMinutes = wasBreak ? focusTimer.FocusMinutes : focusTimer.BreakMinutes;
            int version = focusTimerVersion;
            ShowDialogueWithAction(DialogueCatalog.Text(wasBreak ? "timer.breakFinished" : "timer.focusFinished"),
                $"{nextMinutes}분 {(wasBreak ? "집중" : "휴식")}", () =>
                {
                    if (version == focusTimerVersion) StartFocusTimer(nextMinutes, !wasBreak);
                });
        }

        private void RefreshFocusTimerDisplay()
        {
            bool visible = focusTimer.State != FocusTimerState.Idle;
            FocusTimerPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible != timerPanelVisible && isCompactView)
            {
                MinHeight = visible ? 134 : 96;
                Height = Math.Max(MinHeight, Height + (visible ? 38 : -38));
            }
            timerPanelVisible = visible;
            if (!visible) return;
            int seconds = (int)Math.Ceiling(focusTimer.Remaining.TotalSeconds);
            string label = focusTimer.IsBreak ? "휴식" : "집중";
            FocusTimerText.Text = focusTimer.State == FocusTimerState.Finished
                ? $"{label} 완료!" : $"{label} {seconds / 60:00}:{seconds % 60:00}" +
                    (focusTimer.State == FocusTimerState.Paused ? " · 정지" : "");
            FocusTimerText.Foreground = focusTimer.State == FocusTimerState.Finished ? Brushes.Gold : Brushes.LightSkyBlue;
            FocusTimerPauseButton.Content = focusTimer.State == FocusTimerState.Paused ? "재개" : "일시정지";
            FocusTimerPauseButton.IsEnabled = focusTimer.State is FocusTimerState.Running or FocusTimerState.Paused;
        }
    }
}
