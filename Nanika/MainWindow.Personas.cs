using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Nanika.Character;
using Nanika.Services;

namespace Nanika
{
    public partial class MainWindow
    {
        private CustomPersona? ActiveCustomPersona => memory.CustomPersonas.FirstOrDefault(p => p.Id == memory.DialogueStyle);
        private string EffectiveDialogueStyle => ActiveCustomPersona?.BaseStyle ??
            (ChoiceConversationState.Supports(memory.DialogueStyle) ? memory.DialogueStyle : "tsundere");

        private void AddCustomPersonaMenu(MenuItem menu)
        {
            menu.Items.Add(new Separator());
            foreach (var persona in memory.CustomPersonas)
                AddDialogueStyleOption(menu, persona.Name + " (사용자)", persona.Id);
            var create = new MenuItem { Header = "새 사용자 성격 만들기…" };
            create.Click += (_, _) => OpenPersonaEditor(null);
            menu.Items.Add(create);
            var edit = new MenuItem { Header = "현재 사용자 성격 편집…", IsEnabled = ActiveCustomPersona != null };
            edit.Click += (_, _) => { if (ActiveCustomPersona is { } current) OpenPersonaEditor(current); };
            menu.Items.Add(edit);
            void AddAction(string label, bool enabled, Action action)
            {
                var item = new MenuItem { Header = label, IsEnabled = enabled };
                item.Click += (_, _) => action(); menu.Items.Add(item);
            }
            AddAction("현재 사용자 성격 복제…", ActiveCustomPersona != null,
                () => { if (ActiveCustomPersona is { } current) OpenPersonaEditor(current, true); });
            AddAction("현재 사용자 성격 내보내기…", ActiveCustomPersona != null, ExportPersona);
            AddAction("사용자 성격 가져오기…", true, ImportPersona);
            AddAction("현재 사용자 성격 삭제…", ActiveCustomPersona != null, DeletePersona);
        }

        private void ExportPersona()
        {
            if (ActiveCustomPersona is not { } current) return;
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "나니카 성격 JSON|*.json|나니카 성격 Markdown|*.md", FileName = "Nanika-persona", DefaultExt = ".json" };
            if (dialog.ShowDialog(this) != true) return;
            try { PersonaFile.Export(dialog.FileName, current); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            { MessageBox.Show(this, "내보내지 못했습니다.\n" + ex.Message, "사용자 성격"); }
        }

        private void ImportPersona()
        {
            if (memory.CustomPersonas.Count >= 20) { MessageBox.Show(this, "사용자 성격은 최대 20개입니다."); return; }
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "나니카 성격 파일|*.json;*.md|나니카 성격 JSON|*.json|나니카 성격 Markdown|*.md" };
            if (dialog.ShowDialog(this) != true) return;
            try { OpenPersonaEditor(PersonaFile.Import(dialog.FileName), true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            { MessageBox.Show(this, "가져오지 못했습니다.\n" + ex.Message, "사용자 성격"); }
        }

        private void DeletePersona()
        {
            if (ActiveCustomPersona is not { } current) return;
            if (MessageBox.Show(this, $"‘{current.Name}’ 성격을 삭제할까요? 필요하면 먼저 내보내기로 보관하세요. 삭제하면 복제 원본 성격으로 전환합니다.",
                "사용자 성격 삭제", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var updated = memory.CustomPersonas.Where(p => p.Id != current.Id).ToList();
            if (!SaveSetting(() => (memory.CustomPersonas, memory.DialogueStyle),
                value => { memory.CustomPersonas = value.Item1; memory.DialogueStyle = value.Item2; }, (updated, current.BaseStyle))) return;
            interactionReactions.Reset(); CancelChoiceConversation(); choiceQuestionRecall.Clear();
            ShowDialogue("사용자 성격을 삭제하고 원본 성격으로 돌아왔습니다.");
        }

        private void OpenPersonaEditor(CustomPersona? original, bool asNew = false)
        {
            if ((original == null || asNew) && memory.CustomPersonas.Count >= 20)
            {
                MessageBox.Show(this, "사용자 성격은 최대 20개입니다.", "사용자 성격");
                return;
            }
            var draft = original?.Copy() ?? CustomPersonaFactory.Create(EffectiveDialogueStyle);
            if (asNew)
            {
                if (memory.CustomPersonas.Any(p => p.Id == draft.Id))
                    draft.Name = draft.Name[..Math.Min(34, draft.Name.Length)] + " (복사본)";
                draft.Id = "custom-" + Guid.NewGuid().ToString("N");
            }
            var window = new Window { Owner = this, Title = "사용자 성격 편집", Width = 620, Height = 720,
                MinWidth = 460, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var root = new DockPanel { Margin = new Thickness(16) };
            window.Content = root;
            var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            var save = new Button { Content = "저장하고 사용", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(4) };
            var cancel = new Button { Content = "취소", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(4) };
            footer.Children.Add(save); footer.Children.Add(cancel);
            var panel = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            panel.Children.Add(new TextBlock { Text = "기존 네 성격은 변경하지 않습니다. 설명은 창작 메모이며 오프라인 대사를 자동 생성하지 않습니다. AI 연결을 켜고 대화하면 설명과 대사 예시를 AI에 전달합니다. 빈 대사와 아직 지원하지 않는 상황은 원본 성격을 따릅니다.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
            TextBox Field(string label, string value, int max, bool multiline = false, StackPanel? container = null)
            {
                var target = container ?? panel;
                target.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 3) });
                var box = new TextBox { Text = value, MaxLength = max, AcceptsReturn = multiline, TextWrapping = TextWrapping.Wrap,
                    MinHeight = multiline ? 60 : 28, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                target.Children.Add(box); return box;
            }
            panel.Children.Add(new TextBlock { Text = "복제 원본 (대사 편집 전에 선택)" });
            var bases = new[] { "neutral", "tsundere", "littleSister", "roliBaba" };
            var basis = new ComboBox { ItemsSource = new[] { "쿨데레 메이드", "존댓말 츤데레", "여동생", "로리바바" },
                SelectedIndex = Array.IndexOf(bases, draft.BaseStyle), IsEnabled = original == null };
            panel.Children.Add(basis);
            var name = Field("성격 이름", draft.Name, 40);
            var role = Field("역할 / 사용자 호칭 (메모)", draft.Role, 1000);
            var personality = Field("성격 설명 (메모)", draft.Personality, 1000, true);
            var preferences = Field("좋아하는 것 / 싫어하는 것 (메모)", draft.Preferences, 1000, true);
            var speech = Field("어미·말버릇·말투 예문 (메모)", draft.SpeechStyle, 1000, true);
            var chatPanel = new StackPanel();
            panel.Children.Add(new Expander { Header = "일반 채팅 맞춤 응답 (최대 20개)", Content = chatPanel, Margin = new Thickness(0, 12, 0, 8) });
            chatPanel.Children.Add(new TextBlock { Text = "예: 다녀왔어 → 어서 와요, 오늘도 수고했어요. 공백·끝의 . ! ?·영문 대소문자는 무시하지만 문장 전체가 일치해야 합니다. 기능 명령·선택 대화는 우선 처리됩니다. 일치한 응답은 AI 연결 중에도 로컬에서 처리합니다.", TextWrapping = TextWrapping.Wrap });
            var chatRows = new List<(TextBox Trigger, TextBox Aliases, TextBox Reply, ComboBox Expression, List<(TextBox Reply, ComboBox Expression)> Answers, Expander Group)>();
            var addChat = new Button { Content = "맞춤 응답 추가", Margin = new Thickness(0, 6, 0, 6) };
            chatPanel.Children.Add(addChat);
            void AddChatRow(CustomChatRule rule)
            {
                if (chatRows.Count >= 20) return;
                var group = new StackPanel { Margin = new Thickness(8) };
                var expander = new Expander { Header = string.IsNullOrWhiteSpace(rule.Trigger) ? "새 맞춤 응답" : rule.Trigger, Content = group, IsExpanded = true };
                chatPanel.Children.Add(expander);
                var trigger = Field("사용자가 입력할 문장", rule.Trigger, 100, false, group);
                var aliases = Field("같은 답변을 사용할 추가 표현 (최대 9개, 한 줄에 하나: 나 왔어 / 돌아왔어 등)", string.Join("\n", rule.Aliases), 1000, true, group);
                var reply = Field("캐릭터 답변", rule.Reply, 500, true, group);
                var expression = new ComboBox { ItemsSource = new[] { "기본", "기쁨", "수줍음", "한숨", "놀람" }, SelectedIndex = Array.IndexOf(CustomPersona.ExpressionIds, rule.Expression) };
                group.Children.Add(expression);
                var answers = new List<(TextBox Reply, ComboBox Expression)>();
                group.Children.Add(new TextBlock { Text = "기본 답변에 추가 후보 4개까지 등록할 수 있습니다. 서로 다른 문장이 있으면 직전 답변을 피하고, 선택된 후보의 표정을 사용합니다.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
                var addAnswer = new Button { Content = "답변 후보 추가", Margin = new Thickness(0, 5, 0, 5) };
                group.Children.Add(addAnswer);
                void AddAnswer(CustomChatAnswer answer)
                {
                    if (answers.Count >= 4) return;
                    var candidatePanel = new StackPanel { Margin = new Thickness(8) };
                    group.Children.Add(candidatePanel);
                    var candidateReply = Field("추가 답변 후보", answer.Reply, 500, true, candidatePanel);
                    var candidateExpression = new ComboBox { ItemsSource = new[] { "기본", "기쁨", "수줍음", "한숨", "놀람" }, SelectedIndex = Array.IndexOf(CustomPersona.ExpressionIds, answer.Expression) };
                    candidatePanel.Children.Add(candidateExpression);
                    var item = (candidateReply, candidateExpression);
                    answers.Add(item);
                    var removeAnswer = new Button { Content = "이 후보 삭제", Margin = new Thickness(0, 4, 0, 0) };
                    removeAnswer.Click += (_, _) => { answers.Remove(item); group.Children.Remove(candidatePanel); addAnswer.IsEnabled = true; };
                    candidatePanel.Children.Add(removeAnswer);
                    addAnswer.IsEnabled = answers.Count < 4;
                }
                foreach (var answer in rule.AdditionalAnswers) AddAnswer(answer);
                addAnswer.Click += (_, _) => AddAnswer(new CustomChatAnswer());
                var row = (trigger, aliases, reply, expression, answers, expander);
                chatRows.Add(row);
                trigger.TextChanged += (_, _) => expander.Header = string.IsNullOrWhiteSpace(trigger.Text) ? "새 맞춤 응답" : trigger.Text;
                var remove = new Button { Content = "이 응답 삭제", Margin = new Thickness(0, 5, 0, 0) };
                remove.Click += (_, _) => { chatRows.Remove(row); chatPanel.Children.Remove(expander); addChat.IsEnabled = true; };
                group.Children.Add(remove);
                addChat.IsEnabled = chatRows.Count < 20;
            }
            foreach (var rule in draft.ChatRules) AddChatRow(rule);
            addChat.Click += (_, _) => AddChatRow(new CustomChatRule());
            List<CustomChatRule> ReadChatRules() => chatRows.Select(row => new CustomChatRule {
                Trigger = row.Trigger.Text.Trim(), Aliases = CustomChatRule.ParseAliases(row.Aliases.Text), Reply = row.Reply.Text.Trim(),
                Expression = CustomPersona.ExpressionIds[row.Expression.SelectedIndex],
                AdditionalAnswers = row.Answers.Select(answer => new CustomChatAnswer { Reply = answer.Reply.Text.Trim(),
                    Expression = CustomPersona.ExpressionIds[answer.Expression.SelectedIndex] }).ToList() }).ToList();
            var chatTest = Field("맞춤 응답 매칭 테스트 (명령 실행 없이 일치 여부만 확인)", "", 100, false, chatPanel);
            var testButton = new Button { Content = "응답 미리보기" };
            var testResult = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
            chatPanel.Children.Add(testButton); chatPanel.Children.Add(testResult);
            testButton.Click += (_, _) =>
            {
                var test = new CustomPersona { ChatRules = ReadChatRules() };
                try
                {
                    test.Validate();
                    var match = test.MatchChat(chatTest.Text);
                    testResult.Text = match == null ? "일치하는 맞춤 응답이 없습니다." :
                        string.Join("\n\n", match.Answers().Select((answer, index) => $"후보 {index + 1} · 표정: {answer.Expression}\n{answer.Reply}"));
                }
                catch (InvalidDataException ex) { testResult.Text = ex.Message; }
            };
            panel.Children.Add(new TextBlock { Text = "대사 후보는 최대 5개입니다. 후보 사이에 --- 만 적은 줄을 넣으세요. 서로 다른 후보는 직전 대사 반복을 피합니다. 표정은 클릭·인사·혼잣말 상황에 적용됩니다.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
            var boxes = new Dictionary<string, TextBox>();
            var expressionBoxes = new Dictionary<string, ComboBox>();
            foreach (var (key, label) in CustomPersona.Scenarios)
            {
                var group = new StackPanel { Margin = new Thickness(10, 0, 0, 8) };
                panel.Children.Add(new Expander { Header = label, Content = group, Margin = new Thickness(0, 5, 0, 0) });
                boxes[key] = Field("대사 후보 (문장 속 --- 줄은 \\---로 입력)", draft.EditorText(key), 5200, true, group);
                if (key.StartsWith("choice.", StringComparison.Ordinal)) continue;
                var expression = new ComboBox { ItemsSource = new[] { "기본", "기쁨", "수줍음", "한숨", "놀람" },
                    SelectedIndex = Array.IndexOf(CustomPersona.ExpressionIds, draft.Expression(key)), Margin = new Thickness(0, 3, 0, 0) };
                expressionBoxes[key] = expression; group.Children.Add(expression);
            }
            bool changingBase = false;
            basis.SelectionChanged += (_, _) =>
            {
                if (changingBase || basis.SelectedIndex < 0) return;
                if (MessageBox.Show(window, "원본을 바꾸면 아래 상황별 대사 초안이 새 원본으로 교체됩니다. 계속할까요?", "복제 원본 변경", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                {
                    changingBase = true; basis.SelectedIndex = Array.IndexOf(bases, draft.BaseStyle); changingBase = false; return;
                }
                draft.BaseStyle = bases[basis.SelectedIndex];
                var replacement = CustomPersonaFactory.Create(draft.BaseStyle);
                foreach (var (key, box) in boxes) box.Text = replacement.EditorText(key);
                foreach (var box in expressionBoxes.Values) box.SelectedIndex = 0;
            };
            panel.Children.Add(new TextBlock { Text = "대사 미리보기 (실제 캐릭터 동작은 실행하지 않음)", Margin = new Thickness(0, 12, 0, 4) });
            var scenario = new ComboBox { ItemsSource = CustomPersona.Scenarios.Select(s => s.Label).ToArray(), SelectedIndex = 0 };
            panel.Children.Add(scenario);
            var preview = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8), MinHeight = 50 };
            panel.Children.Add(preview);
            void RefreshPreview()
            {
                var key = CustomPersona.Scenarios[Math.Max(0, scenario.SelectedIndex)].Key;
                string expressionLabel = expressionBoxes.TryGetValue(key, out var box) ? $"표정: {box.SelectedItem}\n" : "";
                preview.Text = string.IsNullOrWhiteSpace(boxes[key].Text) ? "(원본 성격의 대사를 사용합니다.)" : expressionLabel + boxes[key].Text;
            }
            scenario.SelectionChanged += (_, _) => RefreshPreview();
            foreach (var box in boxes.Values) box.TextChanged += (_, _) => RefreshPreview();
            foreach (var box in expressionBoxes.Values) box.SelectionChanged += (_, _) => RefreshPreview();
            RefreshPreview();
            save.Click += (_, _) =>
            {
                draft.Name = name.Text.Trim(); draft.Role = role.Text; draft.Personality = personality.Text;
                draft.Preferences = preferences.Text; draft.SpeechStyle = speech.Text;
                try
                {
                    foreach (var (key, box) in boxes) draft.SetEditorText(key, box.Text);
                    draft.Expressions = expressionBoxes.ToDictionary(p => p.Key, p => CustomPersona.ExpressionIds[p.Value.SelectedIndex]);
                    draft.ChatRules = ReadChatRules();
                    draft.Validate();
                }
                catch (InvalidDataException ex) { MessageBox.Show(window, ex.Message, "입력 확인"); return; }
                var updated = memory.CustomPersonas.Where(p => p.Id != draft.Id).Append(draft.Copy()).ToList();
                if (!SaveSetting(() => (memory.CustomPersonas, memory.DialogueStyle),
                    value => { memory.CustomPersonas = value.Item1; memory.DialogueStyle = value.Item2; }, (updated, draft.Id))) return;
                interactionReactions.Reset(); CancelChoiceConversation(); choiceQuestionRecall.Clear();
                window.DialogResult = true;
                ShowDialogue(draft.Name + " 성격을 적용했습니다. 편집하지 않은 상황은 원본 성격을 따릅니다.");
            };
            window.ShowDialog();
        }
    }
}
