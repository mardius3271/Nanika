using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Navigation;

namespace Nanika.Services
{
    /// <summary>
    /// OpenAI API 사용 여부, 모델 ID, 개인 API 키를 설정하는 간단한 WPF 창입니다.
    /// </summary>
    public sealed class OpenAiSettingsWindow : Window
    {
        private readonly CheckBox enabledCheckBox;
        private readonly ComboBox modelComboBox;
        private readonly PasswordBox apiKeyPasswordBox;
        private readonly TextBlock statusText;
        private readonly Button testButton;
        private readonly OpenAiApiClient apiClient = new();

        public OpenAiSettings? SavedSettings { get; private set; }

        public OpenAiSettingsWindow(OpenAiSettings currentSettings)
        {
            Title = "AI 연결 설정";
            Width = 520;
            Height = 600;
            MinWidth = 520;
            MinHeight = 600;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = Brushes.White;

            var root = new StackPanel
            {
                Margin = new Thickness(22)
            };
            Content = root;

            root.Children.Add(new TextBlock
            {
                Text = "AI 연결 설정",
                FontSize = 21,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 14)
            });

            enabledCheckBox = new CheckBox
            {
                Content = "일반 대화에 AI 사용",
                IsChecked = currentSettings.Enabled,
                Margin = new Thickness(0, 0, 0, 14)
            };
            root.Children.Add(enabledCheckBox);

            root.Children.Add(new TextBlock
            {
                Text = "모델 ID (목록에서 선택하거나 직접 입력)",
                Margin = new Thickness(0, 0, 0, 5)
            });

            modelComboBox = new ComboBox
            {
                IsEditable = true,
                IsTextSearchEnabled = true,
                ItemsSource = new[]
                {
                    "gpt-6-luna",
                    "gpt-6.1-sol",
                    "gpt-6-astra"
                },
                Text = string.IsNullOrWhiteSpace(currentSettings.Model)
                    ? "gpt-6-luna"
                    : currentSettings.Model,
                Height = 32,
                ToolTip = "목록에서 모델을 고르거나 모델 ID를 직접 입력하세요.",
                Margin = new Thickness(0, 0, 0, 12)
            };
            root.Children.Add(modelComboBox);

            root.Children.Add(new TextBlock
            {
                Text = "기본 모델은 gpt-6-luna입니다. 모델별 요금과 사용 가능 여부는 계정에 따라 다를 수 있어요.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, -7, 0, 12)
            });

            root.Children.Add(new TextBlock
            {
                Text = "OpenAI API 키 (ChatGPT 비밀번호가 아닙니다)",
                Margin = new Thickness(0, 0, 0, 5)
            });

            apiKeyPasswordBox = new PasswordBox
            {
                Password = currentSettings.ApiKey ?? "",
                Height = 30,
                Padding = new Thickness(7, 4, 7, 4),
                Margin = new Thickness(0, 0, 0, 8)
            };
            root.Children.Add(apiKeyPasswordBox);

            var apiKeyHelpText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            };
            apiKeyHelpText.Inlines.Add(new System.Windows.Documents.Run("키가 없으신가요? "));
            var apiKeyLink = new System.Windows.Documents.Hyperlink(
                new System.Windows.Documents.Run("OpenAI API 키 발급 페이지"))
            {
                NavigateUri = new Uri("https://platform.openai.com/api-keys")
            };
            apiKeyLink.RequestNavigate += ApiKeyLink_RequestNavigate;
            apiKeyHelpText.Inlines.Add(apiKeyLink);
            root.Children.Add(apiKeyHelpText);

            root.Children.Add(new TextBlock
            {
                Text = "페이지에서 ‘Create new secret key’를 선택해 키를 만들고 복사하세요. 전체 키는 생성 직후에만 확인할 수 있어요.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var clearKeyButton = new Button
            {
                Content = "저장된 키 지우기",
                Padding = new Thickness(9, 4, 9, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 12)
            };
            clearKeyButton.Click += ClearKeyButton_Click;
            root.Children.Add(clearKeyButton);

            root.Children.Add(new TextBlock
            {
                Text = "키는 이 Windows 계정으로 보호해 저장합니다. 일반 대화 입력, 최근 대화 일부, 선택한 말투, 저장된 취향, 호감도 단계와 기분 상태가 답변을 위해 OpenAI로 전송됩니다. OpenAI API 요금은 ChatGPT 구독과 별도입니다.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, 0, 0, 12)
            });

            statusText = new TextBlock
            {
                Text = "목록에서 모델을 선택하거나 ID를 직접 입력하세요. 계정별 사용 가능 모델은 다를 수 있어요.",
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 34,
                Foreground = Brushes.SlateGray,
                Margin = new Thickness(0, 0, 0, 12)
            };
            root.Children.Add(statusText);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            testButton = new Button
            {
                Content = "연결 확인",
                MinWidth = 88,
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 8, 0)
            };
            testButton.Click += TestConnection_Click;
            buttons.Children.Add(testButton);

            var saveButton = new Button
            {
                Content = "저장",
                IsDefault = true,
                MinWidth = 72,
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 8, 0)
            };
            saveButton.Click += SaveButton_Click;
            buttons.Children.Add(saveButton);

            var cancelButton = new Button
            {
                Content = "취소",
                IsCancel = true,
                MinWidth = 72,
                Padding = new Thickness(10, 5, 10, 5)
            };
            buttons.Children.Add(cancelButton);

            root.Children.Add(buttons);
        }

        private void ApiKeyLink_RequestNavigate(
            object sender,
            RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    $"API 키 페이지를 열지 못했어요.\n{ex.Message}",
                    "페이지 열기 오류",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            e.Handled = true;
        }

        private void ClearKeyButton_Click(object sender, RoutedEventArgs e)
        {
            apiKeyPasswordBox.Clear();
            statusText.Text = "키를 지우려면 저장을 눌러 주세요.";
        }

        private async void TestConnection_Click(object sender, RoutedEventArgs e)
        {
            string apiKey = apiKeyPasswordBox.Password.Trim();
            string model = modelComboBox.Text.Trim();

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                statusText.Text = "먼저 OpenAI API 키를 입력해 주세요.";
                return;
            }

            if (string.IsNullOrWhiteSpace(model))
            {
                statusText.Text = "모델 ID를 입력해 주세요.";
                return;
            }

            testButton.IsEnabled = false;
            statusText.Text = "키와 모델 접근 권한을 확인하고 있어요…";

            try
            {
                await apiClient.VerifyModelAccessAsync(apiKey, model);
                statusText.Text = "연결과 모델 접근을 확인했어요. 저장을 눌러 설정을 적용해 주세요.";
                statusText.Foreground = Brushes.DarkGreen;
            }
            catch (Exception ex)
            {
                statusText.Text = $"확인에 실패했어요.\n{ex.Message}";
                statusText.Foreground = Brushes.Firebrick;
            }
            finally
            {
                testButton.IsEnabled = true;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            string apiKey = apiKeyPasswordBox.Password.Trim();
            string model = modelComboBox.Text.Trim();
            bool enabled = enabledCheckBox.IsChecked == true;

            if (enabled && string.IsNullOrWhiteSpace(apiKey))
            {
                MessageBox.Show(
                    this,
                    "AI 대화를 켜려면 API 키를 입력해 주세요.",
                    "API 키 필요",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (enabled && string.IsNullOrWhiteSpace(model))
            {
                MessageBox.Show(
                    this,
                "모델 ID를 입력해 주세요. 예: gpt-6-luna",
                    "모델 ID 필요",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            SavedSettings = new OpenAiSettings
            {
                Enabled = enabled,
                Model = string.IsNullOrWhiteSpace(model)
                    ? "gpt-6-luna"
                    : model,
                ApiKey = apiKey
            };

            DialogResult = true;
            Close();
        }
    }
}
