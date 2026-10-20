using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nanika.Character;

namespace Nanika
{
    public partial class HistoryWindow : Window
    {
        private List<DialogueRecord> allHistory = new();

        public HistoryWindow(
            IEnumerable<DialogueRecord> history)
        {
            InitializeComponent();

            allHistory = history
                .OrderBy(record => record.Time)
                .ToList();

            ApplyFilter();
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
            if (HistoryGrid.SelectedItem is not DialogueRecord record)
            {
                return;
            }

            string copiedText =
                $"[{record.Time:yyyy-MM-dd HH:mm:ss}] {record.EventName}" +
                Environment.NewLine + record.Dialogue;

            try
            {
                Clipboard.SetText(copiedText);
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
