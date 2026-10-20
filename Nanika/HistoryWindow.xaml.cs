using System.Collections.Generic;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Nanika.Character;
using Nanika.Services;

namespace Nanika
{
    public partial class HistoryWindow : Window
    {
        private List<DialogueRecord> allHistory = new();
        private readonly Func<bool> deleteHistory;

        public HistoryWindow(
            IEnumerable<DialogueRecord> history,
            Func<bool> deleteHistory)
        {
            this.deleteHistory = deleteHistory;
            InitializeComponent();

            allHistory = history
                .OrderBy(record => record.Time)
                .ToList();

            ApplyFilter();

            // 창을 그린 뒤 이동해야 긴 대사도 올바르게 배치됩니다.
            ContentRendered += HistoryWindow_ContentRendered;
        }

        private void HistoryWindow_ContentRendered(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                if (!IsVisible || HistoryGrid.Items.Count == 0)
                {
                    return;
                }

                object latestRecord = HistoryGrid.Items[HistoryGrid.Items.Count - 1];
                HistoryGrid.SelectedItem = latestRecord;
                HistoryGrid.ScrollIntoView(latestRecord);
            }));
        }

        private void SearchBox_TextChanged(
            object sender,
            TextChangedEventArgs e)
        {
            ApplyFilter();
        }

        private void EventFilter_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (HistoryGrid == null ||
                SearchBox == null ||
                EventFilter == null)
            {
                return;
            }

            string keyword = SearchBox.Text.Trim();

            string selectedEvent =
                (EventFilter.SelectedItem as ComboBoxItem)
                ?.Content?.ToString() ?? "모든 이벤트";

            var filtered = allHistory.Where(record =>
                (string.IsNullOrEmpty(keyword) ||
                 record.Dialogue.Contains(
                     keyword,
                     System.StringComparison.OrdinalIgnoreCase))
                &&
                (selectedEvent == "모든 이벤트" ||
                 record.EventName == selectedEvent));

            var filteredList = filtered.ToList();

            HistoryGrid.ItemsSource = filteredList;

            EmptyMessage.Visibility = filteredList.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            EmptyMessage.Text = allHistory.Count == 0
                ? "아직 대화 기록이 없습니다."
                : "검색 결과가 없습니다.";
            DeleteHistoryButton.IsEnabled = allHistory.Count > 0;
        }

        private void DeleteHistoryButton_Click(object sender, RoutedEventArgs e)
        {
            if (allHistory.Count == 0)
            {
                return;
            }

            MessageBoxResult result = MessageBox.Show(
                this,
                DialogueCatalog.Text("history.DeleteHistory.Confirm"),
                "대화 기록 삭제",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (result != MessageBoxResult.Yes || !deleteHistory())
            {
                return;
            }

            allHistory.Clear();
            ApplyFilter();
        }

        private void HistoryGrid_PreviewMouseRightButtonDown(
            object sender,
            System.Windows.Input.MouseButtonEventArgs e)
        {
            DependencyObject? source = e.OriginalSource as DependencyObject;
            while (source != null && source is not DataGridRow)
            {
                source = VisualTreeHelper.GetParent(source);
            }

            if (source is DataGridRow row)
            {
                HistoryGrid.SelectedItem = row.Item;
                row.IsSelected = true;
            }
        }

        private void CopySelectedRecord_Click(object sender, RoutedEventArgs e)
        {
            if (HistoryGrid.SelectedItem is not DialogueRecord record ||
                string.IsNullOrEmpty(record.Dialogue))
            {
                return;
            }

            try
            {
                // 시각과 이벤트 이름을 제외하고 대화 원문만 복사합니다.
                Clipboard.SetText(record.Dialogue);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show(
                    this,
                    "클립보드를 사용할 수 없어요. 잠시 후 다시 시도해 주세요.",
                    "기록 복사",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
    }
}
