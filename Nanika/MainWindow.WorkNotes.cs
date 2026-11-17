using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Nanika.Character;

namespace Nanika
{
    public partial class MainWindow
    {
        private bool TryHandleWorkNoteCommand(string text)
        {
            string command = CustomChatRule.Normalize(text);
            if (command is not ("작업기억" or "작업기억해줘" or "작업메모" or "작업이어가기" or "뭐하던중이었지")) return false;
            OpenWorkNotes();
            return true;
        }

        private MenuItem CreateWorkNotesMenu()
        {
            var item = new MenuItem { Header = "작업 이어가기 메모" };
            item.Click += (_, _) => OpenWorkNotes();
            return item;
        }

        private void OpenWorkNotes()
        {
            var window = new Window { Owner = this, Title = "작업 이어가기 메모", Width = 540, Height = 720,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new StackPanel { Margin = new Thickness(16) };
            window.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            panel.Children.Add(new TextBlock { Text = "어디까지 했나요? 다음에 할 일도 남겨 두세요.\n최근 미완료 작업부터 표시합니다. 완료한 작업도 보관됩니다.", TextWrapping = TextWrapping.Wrap });
            var list = new ListBox { Height = 120, DisplayMemberPath = "Title" };
            panel.Children.Add(list);
            TextBox Field(string label, int limit, int height)
            {
                panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 3) });
                var field = new TextBox { MaxLength = limit, Height = height, AcceptsReturn = height > 30,
                    TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                panel.Children.Add(field);
                return field;
            }
            var title = Field("작업 이름", 80, 28);
            var progress = Field("여기까지 했어요", 2000, 85);
            var next = Field("다음에 할 일", 2000, 85);
            var completed = new CheckBox { Content = "완료한 작업", Margin = new Thickness(0, 8, 0, 8) };
            panel.Children.Add(completed);
            panel.Children.Add(new TextBlock { Text = "연결할 등록 프로그램 (선택 사항)" });
            var program = new ComboBox { DisplayMemberPath = "Name", Margin = new Thickness(0, 4, 0, 4) };
            program.Items.Add(new RegisteredProgram { Name = "연결 없음" });
            foreach (var entry in memory.Programs) program.Items.Add(entry);
            program.SelectedIndex = 0;
            panel.Children.Add(program);
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5) };
            panel.Children.Add(status);
            WorkNote? selected = null;
            bool dirty = false, loading = false;
            void Load(WorkNote? note)
            {
                loading = true;
                selected = note;
                title.Text = note?.Title ?? ""; progress.Text = note?.Progress ?? ""; next.Text = note?.NextStep ?? "";
                completed.IsChecked = note?.Completed ?? false;
                program.SelectedItem = memory.Programs.FirstOrDefault(p => p.Path.Equals(note?.ProgramPath, StringComparison.OrdinalIgnoreCase));
                if (program.SelectedItem == null) program.SelectedIndex = 0;
                status.Text = note == null ? "새 작업을 작성하세요." : $"마지막 저장: {note.UpdatedAt:g}";
                if (!string.IsNullOrEmpty(note?.ProgramPath) && program.SelectedIndex == 0)
                    status.Text += "\n연결했던 프로그램이 없습니다. 다시 선택해 주세요.";
                loading = false; dirty = false;
            }
            bool CanDiscard() => !dirty || MessageBox.Show(window, "저장하지 않은 변경을 버릴까요?", "작업 메모", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
            list.SelectionChanged += (_, _) =>
            {
                if (loading) return;
                if (!CanDiscard()) { loading = true; list.SelectedItem = selected; loading = false; return; }
                Load(list.SelectedItem as WorkNote);
            };
            foreach (var field in new[] { title, progress, next }) field.TextChanged += (_, _) => { if (!loading) dirty = true; };
            completed.Checked += (_, _) => { if (!loading) dirty = true; };
            completed.Unchecked += (_, _) => { if (!loading) dirty = true; };
            program.SelectionChanged += (_, _) => { if (!loading) dirty = true; };
            void Refresh(WorkNote? note)
            {
                loading = true;
                list.ItemsSource = memory.WorkNotes.OrderBy(n => n.Completed).ThenByDescending(n => n.UpdatedAt).ToArray();
                list.SelectedItem = note;
                loading = false;
                Load(note);
            }
            void Button(string label, Action action)
            {
                var button = new Button { Content = label, Margin = new Thickness(0, 4, 0, 0) };
                button.Click += (_, _) => action(); panel.Children.Add(button);
            }
            Button("새 작업", () => { if (CanDiscard()) Refresh(null); });
            Button("저장 (완료 상태 포함)", () =>
            {
                var note = new WorkNote { Id = selected?.Id ?? Guid.NewGuid().ToString("N"), Title = title.Text.Trim(),
                    Progress = progress.Text.Trim(), NextStep = next.Text.Trim(), Completed = completed.IsChecked == true,
                    ProgramPath = (program.SelectedItem as RegisteredProgram)?.Path ?? "", UpdatedAt = DateTime.Now };
                var updated = memory.WorkNotes.Where(n => n.Id != note.Id).Append(note).ToList();
                try { WorkNote.ValidateAll(updated); }
                catch (InvalidDataException ex) { MessageBox.Show(window, ex.Message); return; }
                if (SaveSetting(() => memory.WorkNotes, value => memory.WorkNotes = value, updated))
                { Refresh(note); status.Text = note.Completed ? "완료 상태로 저장했습니다." : "다음에 이어갈 수 있도록 저장했습니다."; }
            });
            Button("연결 프로그램 실행", () =>
            {
                if (dirty) { status.Text = "변경 내용을 먼저 저장해 주세요."; return; }
                var target = memory.Programs.FirstOrDefault(p => p.Path.Equals(selected?.ProgramPath, StringComparison.OrdinalIgnoreCase));
                if (target == null) { status.Text = "작업을 저장하고 등록 프로그램을 연결해 주세요."; return; }
                LaunchRegisteredProgram(target);
            });
            Button("선택한 메모 삭제", () =>
            {
                if (selected == null) return;
                if (MessageBox.Show(window, "이 작업 메모를 삭제할까요? 되돌릴 수 없습니다.", "작업 메모 삭제", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                var updated = memory.WorkNotes.Where(n => n.Id != selected.Id).ToList();
                if (SaveSetting(() => memory.WorkNotes, value => memory.WorkNotes = value, updated)) Refresh(null);
            });
            window.Closing += (_, e) => { if (!CanDiscard()) e.Cancel = true; };
            Refresh(memory.WorkNotes.OrderBy(n => n.Completed).ThenByDescending(n => n.UpdatedAt).FirstOrDefault());
            window.ShowDialog();
        }
    }
}
