using System;

namespace Nanika.Character
{
    // 현재 실행에서만 기억합니다. 저장된 성격/호감도나 보상 규칙은 바꾸지 않습니다.
    internal sealed class InteractionReactionState
    {
        private readonly TimeProvider clock;
        private string style = "";
        private string lastKind = "";
        private long lastTouch;
        private int count;
        private string? afterglow;
        private long lastAfterglow;
        private bool hasShownAfterglow;
        private bool pauseRequested;
        private long lastConversation;
        private bool hasConversation;
        private string? pendingConversationReaction;

        public InteractionReactionState(TimeProvider? clock = null) => this.clock = clock ?? TimeProvider.System;

        public void Reset()
        {
            lastKind = "";
            count = 0;
            afterglow = null;
            hasShownAfterglow = false;
            pauseRequested = false;
            hasConversation = false;
            pendingConversationReaction = null;
        }

        public void RecordConversation(string selectedStyle, string? message = null)
        {
            if (selectedStyle != style) { Reset(); style = selectedStyle; }
            lastConversation = clock.GetTimestamp();
            hasConversation = true;
            string? phrase = message?.Trim().TrimEnd('!', '.', '！', '。').TrimEnd();
            pendingConversationReaction = phrase switch
            {
                "고마워" or "고마워요" or "감사해" or "감사해요" or "감사합니다"
                    or "잘했어" or "잘했어요" or "수고했어" or "수고했어요" => "AfterAppreciation",
                "피곤해" or "피곤해요" or "힘들어" or "힘들어요"
                    or "지쳤어" or "지쳤어요" or "오늘 힘들었어" or "오늘 힘들었어요" => "AfterCare",
                _ => null
            };
            // A new topic supersedes an unsolicited recollection of the previous touch.
            afterglow = null;
        }

        public string? Select(string eventName, string selectedStyle, int affinity)
        {
            if (selectedStyle != style) { Reset(); style = selectedStyle; }
            if (style is not ("tsundere" or "neutral" or "littleSister" or "roliBaba")) return null;
            string? context = null;
            if (eventName is "OnHeadPat" or "OnBodyClick" or "OnBodyClickCombo")
            {
                string kind = eventName == "OnHeadPat" ? "Head" : "Body";
                TimeSpan quietTime = clock.GetElapsedTime(lastTouch);
                bool reunion = lastKind.Length > 0 && quietTime >= TimeSpan.FromMinutes(10) &&
                    (!hasConversation || clock.GetElapsedTime(lastConversation) >= TimeSpan.FromMinutes(10)) &&
                    eventName != "OnBodyClickCombo";
                bool respectedPause = pauseRequested && eventName != "OnBodyClickCombo" &&
                    quietTime >= TimeSpan.FromSeconds(20) && quietTime <= TimeSpan.FromMinutes(2);
                count = kind == lastKind && clock.GetElapsedTime(lastTouch) <= TimeSpan.FromSeconds(45)
                    ? Math.Min(count + 1, 3) : 1;
                if (respectedPause) count = 1;
                lastKind = kind;
                lastTouch = clock.GetTimestamp();
                context = eventName == "OnBodyClickCombo" ? "BodyCombo" :
                    kind == "Head" ? (count == 1 ? "HeadFirst" : count == 2 ? "HeadAgain" : "HeadBoundary") :
                    (count == 1 ? "BodyFirst" : "BodyAgain");
                if (respectedPause) context = "RespectPause";
                if (reunion) context = "Reunion";
                if (pendingConversationReaction != null && clock.GetElapsedTime(lastConversation) <= TimeSpan.FromMinutes(2) &&
                    (context is "HeadFirst" or "HeadAgain" or "BodyFirst" or "BodyAgain") && count < 3)
                    context = pendingConversationReaction;
                pendingConversationReaction = null;
                pauseRequested = context is "HeadBoundary" or "BodyCombo";
                // 중단을 요청한 직후에 다시 만져 달라는 여운이 나오지 않도록 합니다.
                afterglow = pauseRequested || count >= 3 || context == "AfterCare" ? null : kind == "Head" ? "AfterPat" : "AfterPlay";
            }
            else if (eventName is "OnIdle" or "OnAutoTalk")
            {
                if (afterglow == null) return null;
                TimeSpan elapsed = clock.GetElapsedTime(lastTouch);
                if (elapsed > TimeSpan.FromMinutes(3)) { afterglow = null; return null; }
                if (elapsed < TimeSpan.FromSeconds(20) ||
                    (hasShownAfterglow && clock.GetElapsedTime(lastAfterglow) < TimeSpan.FromMinutes(2))) return null;
                context = afterglow;
                afterglow = null;
                hasShownAfterglow = true;
                lastAfterglow = clock.GetTimestamp();
            }
            if (context == null) return null;
            string tier = affinity < 300 ? "Reserved" : affinity < 800 ? "Warm" : "Close";
            return $"reaction.{context}.{tier}.{style}";
        }
    }
}
