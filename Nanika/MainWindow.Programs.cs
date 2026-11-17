using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Nanika.Character;

namespace Nanika
{
    public partial class MainWindow
    {
        private DateTime lastRegisteredLaunch;
        private string lastRegisteredPath = "";
        private bool TryLaunchRegisteredProgram(string text)
        {
            var program = memory.Programs.FirstOrDefault(p => p.Matches(text));
            if (program == null) return false;
            LaunchRegisteredProgram(program);
            return true;
        }
        private void LaunchRegisteredProgram(RegisteredProgram program)
        {
            try
            {
                program.Validate();
                if (!File.Exists(program.Path)) { ShowDialogue("파일을 찾지 못했어요. ‘프로그램 등록 관리’에서 경로를 다시 지정해 주세요."); return; }
                if (lastRegisteredPath == program.Path && DateTime.UtcNow - lastRegisteredLaunch < TimeSpan.FromSeconds(3)) return;
                using var process = Process.Start(new ProcessStartInfo { FileName = program.Path, UseShellExecute = true,
                    WorkingDirectory = System.IO.Path.GetDirectoryName(program.Path)! });
                lastRegisteredPath = program.Path; lastRegisteredLaunch = DateTime.UtcNow;
                ShowDialogue(program.Name + " 실행을 요청했습니다.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or System.ComponentModel.Win32Exception or UnauthorizedAccessException or InvalidOperationException)
            { ShowDialogue("프로그램을 실행하지 못했어요.\n" + ex.Message); }
        }
        private MenuItem CreateProgramMenu()
        {
            var item = new MenuItem { Header = "프로그램 등록 관리" };
            item.Click += (_, _) =>
            {
                var window = new Window { Owner = this, Title = "프로그램 등록 관리", Width = 520, Height = 620, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var panel = new StackPanel { Margin = new Thickness(16) }; window.Content = new ScrollViewer { Content = panel };
                panel.Children.Add(new TextBlock { Text = "클립 스튜디오 관리 화면과 PAINT는 각각 등록하세요.\n기존 기능 명령·선택 대화가 우선입니다. 별칭은 문장 전체가 일치할 때만 실행됩니다.\n바로가기는 원래 설정된 실행 대상과 인수를 사용합니다.", TextWrapping = TextWrapping.Wrap });
                var list = new ListBox { Height = 130, DisplayMemberPath = "Name" }; panel.Children.Add(list);
                TextBox Field(string label, bool multiline = false)
                {
                    panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 3) });
                    var box = new TextBox { AcceptsReturn = multiline, Height = multiline ? 90 : 28, TextWrapping = TextWrapping.Wrap, MaxLength = multiline ? 1100 : 1000 };
                    panel.Children.Add(box); return box;
                }
                var name = Field("프로그램 이름"); var path = Field("실행 파일 / 바로가기"); path.IsReadOnly = true;
                var commands = Field("실행 문장 — 한 줄에 하나 (예: 클튜 켜줘, 그림 그리자는 각각 다른 줄)", true);
                void Refresh() { list.ItemsSource = memory.Programs.ToArray(); }
                list.SelectionChanged += (_, _) => { if (list.SelectedItem is RegisteredProgram p) { name.Text = p.Name; path.Text = p.Path; commands.Text = string.Join("\n", p.Commands); } };
                void Button(string label, Action action) { var button = new Button { Content = label, Margin = new Thickness(0, 5, 0, 0) }; button.Click += (_, _) => action(); panel.Children.Add(button); }
                Button("파일 선택", () => { var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "프로그램 또는 바로가기|*.exe;*.lnk", DereferenceLinks = false }; if (dialog.ShowDialog(window) == true) path.Text = dialog.FileName; });
                Button("새 항목 작성", () => { list.SelectedItem = null; name.Clear(); path.Clear(); commands.Clear(); });
                Button("저장", () =>
                {
                    var candidate = new RegisteredProgram { Name = name.Text.Trim(), Path = path.Text, Commands = CustomChatRule.ParseAliases(commands.Text) };
                    var updated = memory.Programs.Where(p => !ReferenceEquals(p, list.SelectedItem)).Append(candidate).ToList();
                    try { RegisteredProgram.ValidateAll(updated); if (!File.Exists(candidate.Path)) throw new InvalidDataException("파일이 존재하지 않습니다."); }
                    catch (Exception ex) when (ex is InvalidDataException or ArgumentException) { MessageBox.Show(window, ex.Message); return; }
                    if (SaveSetting(() => memory.Programs, value => memory.Programs = value, updated)) { Refresh(); list.SelectedItem = candidate; }
                });
                Button("선택 항목 실행 테스트 (저장된 설정)", () => { if (list.SelectedItem is RegisteredProgram p) LaunchRegisteredProgram(p); });
                Button("선택 항목 등록 삭제", () =>
                {
                    if (list.SelectedItem is not RegisteredProgram p) return;
                    if (MessageBox.Show(window, p.Name + "의 등록을 삭제할까요? 프로그램 파일은 삭제하지 않습니다.", "등록 삭제", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    if (SaveSetting(() => memory.Programs, value => memory.Programs = value, memory.Programs.Where(x => !ReferenceEquals(x, p)).ToList())) { Refresh(); name.Clear(); path.Clear(); commands.Clear(); }
                });
                Refresh(); window.ShowDialog();
            };
            return item;
        }
    }
}
