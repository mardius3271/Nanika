using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Nanika.Services;

namespace Nanika
{
    public partial class MainWindow
    {
        private MenuItem CreateTextToolsMenu()
        {
            var item = new MenuItem { Header = "글자 수 확인" };
            item.Click += (_, _) =>
            {
                var window = new Window { Owner = this, Title = "글자 수 확인", Width = 560, Height = 480,
                    MinWidth = 400, MinHeight = 320, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var panel = new DockPanel { Margin = new Thickness(16) };
                window.Content = panel;
                var help = new TextBlock { Text = "글을 직접 붙여넣으세요. 최대 100,000자 입력. 내용은 저장하거나 전송하지 않습니다.\n글자 수는 이모지·결합 문자를 한 글자로 계산합니다. 줄바꿈은 공백 포함에서 한 글자, 단어는 공백으로 나눈 덩어리입니다.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
                DockPanel.SetDock(help, Dock.Top); panel.Children.Add(help);
                var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
                DockPanel.SetDock(summary, Dock.Bottom); panel.Children.Add(summary);
                var input = new TextBox { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 100000 };
                panel.Children.Add(input);
                void Update()
                {
                    var count = TextStatistics.Count(input.Text);
                    summary.Text = $"공백 포함: {count.Characters:N0}자    공백 제외: {count.WithoutWhitespace:N0}자\n단어: {count.Words:N0}개    줄: {count.Lines:N0}줄";
                }
                var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                delay.Tick += (_, _) => { delay.Stop(); Update(); };
                input.TextChanged += (_, _) => { delay.Stop(); delay.Start(); };
                window.Closed += (_, _) => delay.Stop();
                window.Loaded += (_, _) => input.Focus();
                Update(); window.ShowDialog();
            };
            return item;
        }
    }
}
