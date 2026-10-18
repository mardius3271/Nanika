using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
                .OrderByDescending(record => record.Time)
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
    }
}