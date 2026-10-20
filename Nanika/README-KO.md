# AI 연결 적용 파일

이 묶음은 사용자가 본인의 OpenAI API 키를 등록해 일반 대화에 사용하는 기능입니다.

## 들어 있는 파일

- `MainWindow.xaml.cs`: 현재 프로젝트의 전체 코드에 AI 설정 메뉴와 일반 대화 API 호출을 연결한 수정본
- `Services/OpenAiApiClient.cs`: OpenAI Responses API 호출과 모델 접근 확인
- `Services/OpenAiSettingsStore.cs`: 설정 저장 및 Windows 사용자 계정 기반 API 키 보호
- `Services/OpenAiSettingsWindow.cs`: API 키와 모델 ID를 입력하는 설정 창

## 적용 방법

1. 기존 `MainWindow.xaml.cs`를 백업합니다.
2. 묶음의 `MainWindow.xaml.cs`를 프로젝트의 기존 파일과 교체합니다.
3. 묶음의 `Services` 폴더 안에 있는 세 `.cs` 파일을 프로젝트의 `Services` 폴더에 복사합니다.
4. Visual Studio에서 솔루션을 다시 빌드합니다.
5. 서포터를 실행하고 우클릭 메뉴의 **AI 연결**에서 API 키와 모델을 설정합니다.
6. **연결 확인** 후 **저장**하고, 일반 대화를 입력해 확인합니다.

프로젝트가 SDK 스타일 `.csproj`를 사용하므로 새 `.cs` 파일은 프로젝트 폴더에 복사하면 자동으로 컴파일 대상에 포함됩니다. `.csproj` 수정이나 NuGet 패키지 추가는 필요하지 않습니다.

기본 모델 ID는 `gpt-5-mini`입니다. 설정 창의 목록에서 `gpt-5-mini`, `gpt-6-luna`, `gpt-6.1-sol`, `gpt-6-astra` 중 고르거나, 편집 칸에 다른 모델 ID를 직접 입력할 수 있습니다. 목록은 편의를 위한 예시이며 사용 가능 여부는 API 계정에 따라 다르므로 **연결 확인**을 눌러 주세요. 설정 창에서 **OpenAI API 키 발급 페이지**를 누르면 키를 만들 수 있는 페이지가 열립니다. 페이지에서 `Create new secret key`를 선택해 키를 만들고 복사하세요. 전체 키는 생성 직후에만 확인할 수 있습니다. 연결 확인은 모델 조회만 수행하며, 답변 생성을 요청하지 않습니다. 실제 대화에서는 Responses API에 입력한 문장, 최근 대화 최대 8개 기록, 선택한 말투, 저장된 취향, 호감도 단계와 기분 상태가 전송됩니다. 서버 측 대화 저장은 요청에서 `store: false`로 끕니다.

API 키는 `memory.json`이나 프로젝트 폴더에 저장하지 않습니다. `%LOCALAPPDATA%\DesktopSupporter\openai-settings.json`에 Windows DPAPI로 현재 Windows 사용자에게 묶어 보호합니다. 이 설정 파일을 다른 사람에게 전달해도 다른 Windows 사용자 계정에서는 키를 복호화할 수 없습니다. 단, 실행 중인 앱 프로세스에서는 API 키가 메모리에 사용됩니다.

OpenAI API는 ChatGPT 구독과 별도로 과금될 수 있습니다. API 키를 다른 사람과 공유하지 말고, 이 파일 묶음이나 GitHub에 키를 넣지 마세요.

## 참고

- OpenAI Responses API: https://platform.openai.com/docs/api-reference/responses
- OpenAI API 키 보안 안내: https://platform.openai.com/docs/api-reference/debugging-requests
- ChatGPT와 API 결제는 별도: https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform
