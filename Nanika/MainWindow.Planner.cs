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

                if (!SavePlannerChange(save => PlannerPersistence.TryComplete(item, save)))
                    return true;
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

                if (!SavePlannerChange(save => PlannerPersistence.TryRemove(memory.PlannerItems, item!, save)))
                    return true;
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
            if (!SavePlannerChange(save => PlannerPersistence.TryAdd(memory.PlannerItems,
                new PlannerItem { Type = PlannerItemType.Reminder, Title = title, Date = reminderTime }, save)))
                return true;
            lastInteractionTime = DateTime.Now;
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

            if (!SavePlannerChange(save => PlannerPersistence.TryAdd(memory.PlannerItems,
                new PlannerItem { Type = PlannerItemType.Todo, Title = title, Date = dueDate }, save)))
                return true;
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

            if (!SavePlannerChange(save => PlannerPersistence.TryAdd(memory.PlannerItems,
                new PlannerItem { Type = PlannerItemType.Reminder, Title = parts[2].Trim(), Date = reminderTime }, save)))
                return true;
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

            if (!SavePlannerChange(save => PlannerPersistence.TryAdd(memory.PlannerItems,
                new PlannerItem { Type = PlannerItemType.ImportantDate, Title = parts[1].Trim(), Date = date, RepeatsAnnually = repeatsAnnually }, save)))
                return true;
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

            DateTime? requestedDate;
            if (parts[1] == "없음")
            {
                requestedDate = null;
            }
            else if (TryParsePlannerDate(parts[1], out DateTime newDate))
            {
                requestedDate = newDate;
            }
            else
            {
                ShowDialogue(DialogueCatalog.Text("main.ChangePlannerTaskDueDate.003"));
                return true;
            }

            if (!SavePlannerChange(save => PlannerPersistence.TrySetDate(item, requestedDate, save)))
                return true;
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

                if (!SavePlannerChange(save => PlannerPersistence.TryAdd(memory.PlannerItems,
                    new PlannerItem { Type = PlannerItemType.Reminder, Date = reminderTime, Title = title }, save)))
                {
                    statusText.Text = "저장하지 못했어요. 입력한 내용을 유지했으니 다시 시도해 주세요.";
                    return;
                }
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
                if (!SavePlannerChange(save => PlannerPersistence.TryRemove(memory.PlannerItems, selectedItem, save)))
                {
                    statusText.Text = "저장하지 못해 항목을 삭제하지 않았어요. 다시 시도해 주세요.";
                    return;
                }
                RefreshList();
                statusText.Text = "선택한 항목을 삭제했어요.";
            };
            RefreshList();
            plannerWindow.Content = panel;
            plannerWindow.ShowDialog();
        }

        private bool isCheckingDueReminders;

        private bool CheckDueReminders()
        {
            if (isCheckingDueReminders || isDragging || isProtectedDialogueActive || SpeechBubblePopup.IsOpen)
                return false;
            DateTime now = DateTime.Now;
            PlannerItem? dueReminder = DueReminderSelector.Find(memory.PlannerItems, now);
            if (dueReminder == null)
                return false;
            // 저장 오류 창의 중첩 메시지 루프에서도 다음 알림을 동시에 처리하지 않습니다.
            isCheckingDueReminders = true;
            try
            {
                string dialogue = DialogueCatalog.Text("main.CheckDueReminders.001", dueReminder.Title);
                dueReminder.IsCompleted = true;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "ScheduleReminder", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
                return true;
            }
            finally
            {
                isCheckingDueReminders = false;
            }
        }

    }
}
