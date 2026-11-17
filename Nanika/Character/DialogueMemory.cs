using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Nanika.Character
{
    public class DialogueMemory
    {
        public Dictionary<string, string> CharacterImagePaths { get; set; } = new();
        // 선택한 말투를 기억합니다. 기본값은 현재 사용 중인 말투는 존댓말 츤데레 입니다.
        public string DialogueStyle { get; set; } = "tsundere";
        public List<CustomPersona> CustomPersonas { get; set; } = new();
        // 누적 OpenAI 사용량(응답에서 받은 토큰 수)
        public long OpenAiInputTokens { get; set; } = 0;
        public long OpenAiOutputTokens { get; set; } = 0;
        public long OpenAiRequestCount { get; set; } = 0;
        // 창 크기와 간소화 모드 설정
        public double? WindowWidth { get; set; }
        public double? WindowHeight { get; set; }
        public bool CompactViewEnabled { get; set; } = false;
        public bool CompactPortraitEnabled { get; set; } = false;
        public string CompactPortraitImagePath { get; set; } = "";
        // 지금까지 출력한 대화 기록
        public List<DialogueRecord> History { get; set; }
            = new List<DialogueRecord>();

        // 대사가 출력된 횟수
        public int InteractionCount { get; set; } = 0;

        // 나니카가 실행된 횟수
        public int LaunchCount { get; set; } = 0;

        // 가장 최근에 출력한 대사
        public string LastDialogue { get; set; } = "";

        // 마지막으로 검색한 위키백과 정보
        public string LastInformationSearchTerm { get; set; } = "";
        public string LastInformationSearchTitle { get; set; } = "";
        public string LastInformationSearchExtract { get; set; } = "";
        public DateTime? LastInformationSearchAt { get; set; } = null;

        // 친밀도: 0~1000
        public int Affinity { get; set; } = 0;

        // 할 일, 알림 일정, 기념일을 통합해 저장합니다.
        public List<PlannerItem> PlannerItems { get; set; }
            = new List<PlannerItem>();

        // 나니카가 현재 기억하는 기분
        public string CurrentMood { get; set; } = "normal";

        // 나니카가 오늘 정한 작은 목표
        public string DailyGoal { get; set; } = "";

        // 클립보드 반응 기능 사용 여부
        public bool ClipboardMonitorEnabled { get; set; } = false;

        // 오늘의 목표를 정한 날짜
        public string DailyGoalDate { get; set; } = "";

        // 사용자가 지정한 기본 날씨 지역
        public string WeatherCity { get; set; } = "";

        // 사용자가 선택한 리그 오브 레전드 실행 파일 경로
        public string LeagueClientPath { get; set; } = "";

        // 기분 점수: -3은 가라앉은 상태, 3은 들뜬 상태
        public int MoodScore { get; set; } = 0;

        // 기분 점수가 마지막으로 바뀐 시각
        public DateTime? MoodUpdatedAt { get; set; } = DateTime.Now;

        // 오늘 각 시간대에 인사했는지 기억합니다.
        public string LastTimeGreetingKey { get; set; } = "";

        // 나니카 창의 마지막 위치
        public double? WindowLeft { get; set; } = null;
        public double? WindowTop { get; set; } = null;
        public bool PositionLocked { get; set; } = false;
        public List<RegisteredProgram> Programs { get; set; } = new();
        public List<WorkNote> WorkNotes { get; set; } = new();
        public List<SavedColor> SavedColors { get; set; } = new();
        public List<string> RecentReferenceImages { get; set; } = new();
        public string RecommendationItems { get; set; } = "";
        public double? HomeLeft { get; set; }
        public double? HomeTop { get; set; }

        // 나니카가 마지막으로 실행된 시간
        public DateTime? LastLaunchTime { get; set; } = null;

        // 친밀도에 따른 관계 단계
        [JsonIgnore]
        public string AffinityStage
        {
            get
            {
                if (Affinity < 100)
                    return "낯선 사이";

                if (Affinity < 300)
                    return "안면이 있는 사이";

                if (Affinity < 500)
                    return "친근한 사이";

                if (Affinity < 800)
                    return "친밀한 사이";

                return "특별한 사이";
            }
        }
    }

    public enum PlannerItemType
    {
        Todo,
        Reminder,
        ImportantDate
    }

    public class PlannerItem
    {
        public PlannerItemType Type { get; set; } = PlannerItemType.Todo;
        public string Title { get; set; } = "";

        // 할 일의 마감일, 알림 시각, 또는 기념일 날짜
        public DateTime? Date { get; set; }

        public bool IsCompleted { get; set; } = false;
        public bool RepeatsAnnually { get; set; } = false;
        public DateTime? LastNotifiedDate { get; set; } = null;
    }

    public class DialogueRecord
    {
        // 대화가 발생한 시간
        public DateTime Time { get; set; }

        // 어떤 이벤트에서 발생했는지
        public string EventName { get; set; } = "";

        // 실제로 출력한 대사
        public string Dialogue { get; set; } = "";

        // 당시 표정
        public string Expression { get; set; } = "";
    }
}
