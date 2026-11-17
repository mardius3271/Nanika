using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Nanika
{
    public partial class MainWindow
    {
        private string? lastRecommendation;
        private MenuItem CreateRecommendationMenu()
        {
            var item = new MenuItem { Header = "취향 추천 상자" };
            item.Click += (_, _) => OpenRecommendationBox();
            return item;
        }

        private void OpenRecommendationBox()
        {
            var window = new Window { Owner = this, Title = "취향 추천 상자", Width = 480, Height = 560,
                MinWidth = 380, MinHeight = 450, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new DockPanel { Margin = new Thickness(16) };
            window.Content = panel;
            var header = new TextBlock { Text = "한 줄에 ‘분류 | 항목’을 적으세요.\n예: 음식 | 김치볶음밥\n게임 | 퍼즐 게임\n할 거리 | 산책\n분류 없이 적으면 ‘기타’로 추천합니다.", TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(header, Dock.Top); panel.Children.Add(header);
            var bottom = new StackPanel(); DockPanel.SetDock(bottom, Dock.Bottom); panel.Children.Add(bottom);
            var category = new ComboBox { Margin = new Thickness(0, 8, 0, 8) };
            bottom.Children.Add(category);
            var result = new TextBlock { Text = "목록을 저장하고 추천받아 보세요.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
            bottom.Children.Add(result);
            var save = new Button { Content = "목록 저장", Margin = new Thickness(0, 4, 0, 4) };
            var pick = new Button { Content = "추천 / 다른 것 추천", Margin = new Thickness(0, 4, 0, 4) };
            bottom.Children.Add(save); bottom.Children.Add(pick);
            var editor = new TextBox { Text = memory.RecommendationItems ?? "", AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 20000, Margin = new Thickness(0, 10, 0, 0) };
            panel.Children.Add(editor);
            void RefreshCategories()
            {
                category.ItemsSource = new[] { "전체" }.Concat(ParseRecommendations(memory.RecommendationItems).Select(p => p.Category).Distinct()).ToArray();
                category.SelectedIndex = 0;
            }
            RefreshCategories();
            save.Click += (_, _) =>
            {
                if (ParseRecommendations(editor.Text).Length > 200) { result.Text = "항목은 최대 200개까지 저장할 수 있어요."; return; }
                if (!SaveSetting(() => memory.RecommendationItems, value => memory.RecommendationItems = value ?? "", editor.Text)) return;
                RefreshCategories(); result.Text = "저장했습니다. 원하는 분류를 골라 추천받으세요.";
            };
            pick.Click += (_, _) =>
            {
                if (editor.Text != (memory.RecommendationItems ?? "")) { result.Text = "수정한 목록을 먼저 저장해 주세요."; return; }
                string selected = category.SelectedItem as string ?? "전체";
                var items = ParseRecommendations(memory.RecommendationItems).Where(p => selected == "전체" || p.Category == selected).ToArray();
                if (items.Length == 0) { result.Text = "이 분류에 추천할 항목이 없어요."; return; }
                var candidates = items.Where(p => p.Name != lastRecommendation).ToArray();
                if (candidates.Length == 0) candidates = items;
                var chosen = candidates[Random.Shared.Next(candidates.Length)];
                lastRecommendation = chosen.Name;
                result.Text = $"오늘은 ‘{chosen.Name}’ 어때요?\n분류: {chosen.Category}" + (items.Length == 1 ? "\n항목이 하나라 같은 항목을 추천합니다." : "");
            };
            window.ShowDialog();
        }

        private static (string Category, string Name)[] ParseRecommendations(string? text) =>
            (text ?? "").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)
                .Select(line => { int split = line.IndexOf('|'); return split < 0 ? (Category: "기타", Name: line) :
                    (Category: string.IsNullOrWhiteSpace(line[..split]) ? "기타" : line[..split].Trim(), Name: line[(split + 1)..].Trim()); })
                .Where(item => item.Name.Length > 0).Distinct().ToArray();
    }
}
