using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Nanika.Character;
using Nanika.Services;

namespace Nanika
{
    public partial class MainWindow
    {
        private MenuItem CreateColorPaletteMenu()
        {
            var menu = new MenuItem { Header = "색상 채집함" };
            menu.Click += (_, _) => OpenColorPalette();
            return menu;
        }

        private void OpenColorPalette()
        {
            var window = new Window { Owner = this, Title = "색상 채집함", Width = 480, Height = 650,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new StackPanel { Margin = new Thickness(16) };
            window.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            panel.Children.Add(new TextBlock { Text = "채집 버튼을 누른 뒤 원하는 화면 지점에 마우스를 올려두세요.\n3초 후 포인터 아래 색을 읽습니다. 화면 이미지는 저장하지 않습니다.", TextWrapping = TextWrapping.Wrap });
            var list = new ListBox { Height = 145, DisplayMemberPath = "Label" };
            panel.Children.Add(list);
            TextBox Field(string label, int max)
            {
                panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 3) });
                var box = new TextBox { MaxLength = max }; panel.Children.Add(box); return box;
            }
            var name = Field("이름", 80); var group = Field("분류 (예: 피부, 머리카락)", 40);
            var hex = Field("HEX (#RRGGBB)", 7);
            var swatch = new Border { Height = 45, Margin = new Thickness(0, 8, 0, 4), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
            panel.Children.Add(swatch);
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap }; panel.Children.Add(status);
            SavedColor? selected = null;
            bool loading = false, dirty = false;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            void StopPick() { timer.Stop(); }
            bool Discard()
            {
                StopPick();
                return !dirty || MessageBox.Show(window, "저장하지 않은 변경을 버릴까요?", "색상 채집함", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
            }
            void Load(SavedColor? color)
            {
                StopPick(); loading = true; selected = color;
                name.Text = color?.Name ?? ""; group.Text = color?.Group ?? "기본"; hex.Text = color?.Hex ?? "#000000";
                loading = false; dirty = false; status.Text = "";
            }
            void Refresh(SavedColor? color)
            {
                loading = true;
                var items = memory.SavedColors.OrderBy(c => c.Group).ThenBy(c => c.Name)
                    .Select(c => new { Color = c, Label = $"[{c.Group}] {c.Name}  {c.Hex}" }).ToArray();
                list.ItemsSource = items; list.SelectedItem = items.FirstOrDefault(i => i.Color == color);
                loading = false; Load(color);
            }
            // SelectedValuePath keeps the UI projection separate from saved objects.
            list.SelectedValuePath = "Color";
            list.SelectionChanged += (_, _) =>
            {
                if (loading) return;
                if (!Discard()) { loading = true; list.SelectedValue = selected; loading = false; return; }
                Load(list.SelectedValue as SavedColor);
            };
            hex.TextChanged += (_, _) =>
            {
                swatch.Background = SavedColor.IsHex(hex.Text) ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex.Text)) : Brushes.Transparent;
                if (!loading) dirty = true;
            };
            name.TextChanged += (_, _) => { if (!loading) dirty = true; };
            group.TextChanged += (_, _) => { if (!loading) dirty = true; };
            void Button(string label, Action action)
            {
                var button = new Button { Content = label, Margin = new Thickness(0, 5, 0, 0) };
                button.Click += (_, _) => action(); panel.Children.Add(button);
            }
            timer.Tick += (_, _) =>
            {
                StopPick();
                try { hex.Text = ScreenColorSampler.SampleCursor(); status.Text = "채집했습니다. 이름과 분류를 입력하고 저장하세요."; }
                catch (Win32Exception ex) { status.Text = ex.Message; }
            };
            Button("3초 후 색상 채집", () => { StopPick(); status.Text = "3초 후 채집합니다. 원하는 위치로 마우스를 옮기세요."; timer.Start(); });
            Button("채집 취소", () => { StopPick(); status.Text = "채집을 취소했습니다."; });
            window.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { StopPick(); status.Text = "채집을 취소했습니다."; } };
            Button("HEX 복사", () =>
            {
                StopPick();
                if (!SavedColor.IsHex(hex.Text)) { status.Text = "#RRGGBB 형식으로 입력해 주세요."; return; }
                try { Clipboard.SetText(hex.Text.ToUpperInvariant()); status.Text = "HEX 코드를 복사했습니다."; }
                catch (COMException) { status.Text = "클립보드가 사용 중입니다. 다시 시도해 주세요."; }
            });
            Button("새 색상", () => { if (Discard()) Refresh(null); });
            Button("저장", () =>
            {
                StopPick();
                var color = new SavedColor { Id = selected?.Id ?? Guid.NewGuid().ToString("N"), Name = name.Text.Trim(), Group = group.Text.Trim(), Hex = hex.Text.ToUpperInvariant() };
                var updated = memory.SavedColors.Where(c => c.Id != color.Id).Append(color).ToList();
                try { SavedColor.ValidateAll(updated); } catch (InvalidDataException ex) { status.Text = ex.Message; return; }
                if (SaveSetting(() => memory.SavedColors, value => memory.SavedColors = value, updated)) { Refresh(color); status.Text = "저장했습니다."; }
            });
            Button("선택 색상 삭제", () =>
            {
                StopPick();
                if (selected == null || MessageBox.Show(window, "선택한 저장 색상을 삭제할까요?", "색상 삭제", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                if (SaveSetting(() => memory.SavedColors, value => memory.SavedColors = value,
                    memory.SavedColors.Where(c => c.Id != selected.Id).ToList())) Refresh(null);
            });
            window.Closing += (_, e) => { StopPick(); if (!Discard()) e.Cancel = true; };
            window.Closed += (_, _) => StopPick();
            Refresh(null); window.ShowDialog();
        }
    }
}
