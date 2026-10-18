
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Nanika.Conversation
{
    public class FreeConversationEngine : IConversationEngine
    {
        private readonly Random random = new Random();
        // 대화 분류별로 최근에 선택한 대사 최대 3개를 기억합니다.
        private readonly Dictionary<string, Queue<string>> recentPickedResponses = new();
        private bool lastReplyAskedQuestion = false;
        private string lastShortAnswer = "";

        // 직전 대화의 주제를 기억해 후속 대화에 활용합니다.
        private string lastConversationTopic = "general";
        // 직전 대화에서 다룬 일반적인 화제를 기억합니다.
        private string lastSubjectTopic = "general";
        private string lastSubjectDetail = "";

        private readonly List<IntentPattern> intents = new();
        private readonly List<string> fallbackResponses = new();
        private readonly PreferenceMemory preferenceMemory;
        private readonly List<string> nanikaLikes;
        private readonly Func<string> dialogueStyleProvider;
        private readonly Dictionary<string, Dictionary<string, List<string>>> styleResponses =
            CreateStyleResponses();

        public FreeConversationEngine(
            PreferenceMemory preferenceMemory,
            List<string> nanikaLikes,
            Func<string>? dialogueStyleProvider = null)
        {
            this.preferenceMemory = preferenceMemory;
            this.nanikaLikes = nanikaLikes;
            this.dialogueStyleProvider =
                dialogueStyleProvider ?? (() => "tsundere");
            LoadIntents();
        }

        public void ResetConversationTopic()
        {
            lastConversationTopic = "general";
            lastSubjectTopic = "general";
            lastSubjectDetail = "";
            lastReplyAskedQuestion = false;
            lastShortAnswer = "";
            // 새 대화를 시작할 때 최근에 고른 대사 기록도 비웁니다.
            recentPickedResponses.Clear();

        }

        public string GenerateReply(string userMessage)
        {
            if (string.IsNullOrWhiteSpace(userMessage))
            {
                return Pick("empty_input");
            }

            string message = userMessage.Trim();
            string normalizedMessage = NormalizeMessage(message);
            string? interestReply = TryGetNanikaInterestReply(message, normalizedMessage);
            if (interestReply != null)
            {
                return interestReply;
            }

            if (IsFeelingBetter(normalizedMessage))
            {
                lastConversationTopic = "general";
                lastReplyAskedQuestion = false;
                lastShortAnswer = "";

                RememberSubjectTopic(normalizedMessage);

                return Pick(new List<string>
    {
        "다행이에요. 조금은 마음이 놓였나 보네요.",
        "좋아요. 이제 조금 편해졌다니 저도 안심이에요.",
        "그랬군요. 천천히 기운을 되찾으면 돼요."
    }, "emotion_recovery");
            }

            // 짧은 후속 표현이면 직전 대화 주제에 맞춰 답합니다.
            string? followUpReply = TryGetFollowUpReply(normalizedMessage);
            if (followUpReply != null)
            {
                return AddRememberedShortAnswer(followUpReply);
            }

            lastShortAnswer = "";

            string? answerReply =
                TryGetAnswerReply(userMessage, normalizedMessage);

            if (answerReply != null)
            {
                return answerReply;
            }

            // 새로운 주제를 기억해 다음 메시지의 맥락으로 활용합니다.
            RememberConversationTopic(normalizedMessage);
            RememberSubjectTopic(normalizedMessage);

            // 부정적인 감정 표현은 행복 키워드보다 먼저 처리합니다.
            bool deniesHappiness =
                normalizedMessage.Contains("행복하지") ||
                normalizedMessage.Contains("행복하진") ||
                normalizedMessage.Contains("행복하지는") ||
                normalizedMessage.Contains("기쁘지") ||
                normalizedMessage.Contains("기쁘진") ||
                normalizedMessage.Contains("기쁘지는") ||
                normalizedMessage.Contains("기뻐하지") ||
                normalizedMessage.Contains("신나지") ||
                normalizedMessage.Contains("즐겁지") ||
                normalizedMessage.Contains("뿌듯하지") ||
                normalizedMessage.Contains("보람이없") ||
                normalizedMessage.Contains("보람없") ||
                normalizedMessage.Contains("성취감이없") ||
                normalizedMessage.Contains("자랑스럽지않");

            if (deniesHappiness)
            {
                var sadReplies = new[]
                {
                    "…그렇군요. 억지로 행복한 척할 필요는 없어요. 무슨 일인지 말해 줄래요?",
                    "흥, 기분이 좋지 않은 날도 있는 거예요. 혼자 참지만 말아요.",
                    "오늘은 마음이 편하지 않은가 보네요. …제가 들어 줄 테니까 천천히 말해 봐요."
                };

                return Pick(sadReplies.ToList(), "sad_denial");
            }


            // 1. 기억하고 있는 취향을 물어보면 알려줍니다.
            if (normalizedMessage.Contains("내취향") ||
                normalizedMessage.Contains("내가좋아") ||
                normalizedMessage.Contains("내가싫어") ||
                normalizedMessage.Contains("내가뭘좋아") ||
                normalizedMessage.Contains("기억하고있") ||
                normalizedMessage.Contains("기억해"))
            {
                if (preferenceMemory.Likes.Count > 0 &&
                    preferenceMemory.Dislikes.Count > 0)
                {
                    string likes = string.Join(", ", preferenceMemory.Likes);
                    string dislikes = string.Join(", ", preferenceMemory.Dislikes);

                    return Pick(new List<string>
                    {
                        "기억하고 있어요! 좋아하는 건 {likes}이고, 싫어하는 건 {dislikes}예요."
                    }, "user_preferences_both")
                        .Replace("{likes}", likes)
                        .Replace("{dislikes}", dislikes);
                }

                if (preferenceMemory.Likes.Count > 0)
                {
                    string likes = string.Join(", ", preferenceMemory.Likes);

                    return Pick(new List<string>
                    {
                        "좋아하는 건 {likes}인 걸로 기억하고 있어요!"
                    }, "user_preferences_likes")
                        .Replace("{likes}", likes);
                }

                if (preferenceMemory.Dislikes.Count > 0)
                {
                    string dislikes = string.Join(", ", preferenceMemory.Dislikes);

                    return Pick(new List<string>
                    {
                        "싫어하는 건 {dislikes}인 걸로 기억하고 있어요."
                    }, "user_preferences_dislikes")
                        .Replace("{dislikes}", dislikes);
                }

                return Pick(new List<string>
                {
                    "아직 기억해 둔 취향이 없어요. 좋아하거나 싫어하는 걸 알려주시겠어요?"
                }, "user_preferences_none");
            }

            // 2. 취향을 새로 알려 주면 기존처럼 반응합니다.
            if (normalizedMessage.Contains("좋아해") ||
                normalizedMessage.Contains("좋아해요") ||
                normalizedMessage.Contains("좋아한다") ||
                normalizedMessage.Contains("좋아합니다"))
            {
                return Pick(new List<string>
                {
                    "그렇군요! 말씀해 주신 취향을 잘 기억해 둘게요."
                }, "user_preference_like_ack");
            }

            if (normalizedMessage.Contains("싫어해") ||
                normalizedMessage.Contains("싫어해요") ||
                normalizedMessage.Contains("싫어한다") ||
                normalizedMessage.Contains("싫어합니다"))
            {
                return Pick(new List<string>
                {
                    "알겠어요. 싫어하는 것도 잊지 않도록 기억해 둘게요."
                }, "user_preference_dislike_ack");
            }

            if (IsAngryMessage(normalizedMessage))
            {
                return Pick(new List<string>
    {
                "많이 화가 났나 보네요. 무슨 일이 있었는지 말해 줄래요?",
                "억울하고 속상했겠어요. 천천히 이야기해 봐요.",
                "... 혼자 참지 말고 무슨 일인지 저한테도 말해 봐요."
    }, "angry");
            }

            // 3. 기쁜 소식에는 새침하게 관심을 보입니다.
            bool isHappy =
                normalizedMessage.Contains("행복") ||
                normalizedMessage.Contains("기뻐") ||
                normalizedMessage.Contains("신나") ||
                normalizedMessage.Contains("보람") ||
                normalizedMessage.Contains("성취감") ||
                normalizedMessage.Contains("자랑스럽") ||
                normalizedMessage.Contains("즐거워") ||
                normalizedMessage.Contains("기분좋") ||
                normalizedMessage.Contains("뿌듯") ||
                normalizedMessage.Contains("좋은일이있");

            if (isHappy)
            {
                var happyReplies = new[]
                {
            "흥, 그렇게 좋으면 저한테도 좀 알려 주시지 그래요? ...뭐, 궁금해서 묻는 건 아니지만요!",
            "좋은 일이 있었나 봐요? 흐흥, 조금은 같이 기뻐해 드릴게요. 무슨 일인데요?",
            "그렇게 웃으니까 보기 좋네요. 아, 딱히 특별한 뜻은 없어요!"
        };

                return Pick(happyReplies.ToList(), "happy");
            }

            // 4. 놀라거나 당황한 말에는 함께 반응합니다.
            bool isSurprised =
                normalizedMessage.Contains("깜짝") ||
                normalizedMessage.Contains("놀랐") ||
                normalizedMessage.Contains("말도안돼") ||
                normalizedMessage.Contains("헐") ||
                normalizedMessage.Contains("대박");

            if (isSurprised)
            {
                var surprisedReplies = new[]
                {
            "어, 뭐예요? 갑자기 그렇게 말하면 놀라잖아요!",
            "자, 잠깐만요! 무슨 일이 있었는지 처음부터 설명해 봐요.",
            "흥, 조금 궁금하긴 하네요. 그러니까 무슨 일인데요?"
        };

                return Pick(surprisedReplies.ToList(), "surprised");
            }

            // 5. 부끄럽거나 설레는 말에는 쑥스러워합니다.
            bool isShy =
                normalizedMessage.Contains("부끄") ||
                normalizedMessage.Contains("쑥스") ||
                normalizedMessage.Contains("설레");

            if (isShy)
            {
                var shyReplies = new[]
                {
            "뭐, 뭐예요 갑자기! 그런 말은 반칙이잖아요...",
            "흥, 사람을 괜히 부끄럽게 만들고 그래요. ...싫다는 건 아니지만요.",
            "그런 말은 갑자기 하지 말아요. 심장이 놀라잖아요!"
        };

                return Pick(shyReplies.ToList(), "shy");
            }

            // 6. 사용자가 피곤하거나 힘들다고 하면 좋아하는 음료를 활용합니다.
            bool isTired =
                normalizedMessage.Contains("피곤") ||
                normalizedMessage.Contains("힘들") ||
                normalizedMessage.Contains("지쳤") ||
                normalizedMessage.Contains("졸려") ||
                normalizedMessage.Contains("스트레스") ||
                normalizedMessage.Contains("쉬고싶");

            if (isTired)
            {
                string? favoriteDrink = preferenceMemory.Likes.FirstOrDefault(item =>
                    item.Contains("홍차") ||
                    item.Contains("녹차") ||
                    item.Contains("커피") ||
                    item.Contains("차"));

                if (!string.IsNullOrWhiteSpace(favoriteDrink))
                {
                    bool disliked = preferenceMemory.Dislikes.Any(item =>
                        string.Equals(
                            item,
                            favoriteDrink,
                            StringComparison.OrdinalIgnoreCase));

                    if (!disliked)
                    {
                        var replies = new[]
                        {
                    $"많이 피곤하셨군요. 좋아하시는 {favoriteDrink} 한 잔 마시면서 쉬는 건 어때요?",
                    $"오늘 고생 많으셨어요. {favoriteDrink}도 마시고 잠깐 쉬어요.",
                    $"전에 {favoriteDrink}를 좋아한다고 하셨죠? 오늘은 그걸 마시며 여유를 가져 보는 건 어때요?"
                };

                        return Pick(replies.ToList(), "tired_emotion")
                            .Replace("{favoriteDrink}", favoriteDrink);
                    }
                }


                var comfortReplies = new[]
                {
    "오늘 꽤 고생했나 보네요. 흥, 오늘만큼은 좀 쉬어요. 걱정돼서 하는 말은 아니고요!",
    "많이 힘들었죠? ...여기서는 괜찮으니까 잠깐 쉬어도 돼요.",
    "무리하지 말아요. 쓰러지기라도 하면 제가 걱정...아무튼 쉬어요!"
};

                return Pick(comfortReplies.ToList(), "tired_emotion");

            }

            // 7. 배고프다고 하면 좋아하는 음식 취향을 활용합니다.
            bool isHungry =
                normalizedMessage.Contains("배고파") ||
                normalizedMessage.Contains("배고프다") ||
                normalizedMessage.Contains("뭐먹지") ||
                normalizedMessage.Contains("뭐먹을까") ||
                normalizedMessage.Contains("먹을거추천");

            if (isHungry)
            {
                string? favoriteFood = preferenceMemory.Likes.FirstOrDefault(item =>
                    item.Contains("밥") ||
                    item.Contains("빵") ||
                    item.Contains("라면") ||
                    item.Contains("피자") ||
                    item.Contains("치킨") ||
                    item.Contains("초밥") ||
                    item.Contains("떡볶이") ||
                    item.Contains("초콜릿") ||
                    item.Contains("아이스크림"));

                if (!string.IsNullOrWhiteSpace(favoriteFood))
                {
                    bool disliked = preferenceMemory.Dislikes.Any(item =>
                        string.Equals(
                            item,
                            favoriteFood,
                            StringComparison.OrdinalIgnoreCase));

                    if (!disliked)
                    {
                        var foodReplies = new[]
                        {
                    $"배고프시군요! 좋아하시는 {favoriteFood}는 어때요?",
                    $"음, 전에 {favoriteFood}를 좋아한다고 하셨죠? 오늘 먹어 보는 것도 좋겠어요.",
                    $"뭘 먹을지 고민될 때는 좋아하는 {favoriteFood}도 괜찮겠네요!"
                };

                        return Pick(foodReplies.ToList(), "hungry_emotion")
                            .Replace("{favoriteFood}", favoriteFood);
                    }
                }

                return Pick(new List<string>
                {
                    "배고프시군요! 지금은 따뜻한 식사나 좋아하는 간식을 먹어 보는 건 어때요?"
                }, "hungry_emotion");
            }

            // 8. 우울하거나 기분이 좋지 않을 때 좋아하는 음악을 활용합니다.
            bool isSad =
                normalizedMessage.Contains("우울") ||
                normalizedMessage.Contains("슬퍼") ||
                normalizedMessage.Contains("슬펐") ||
                normalizedMessage.Contains("속상") ||
                normalizedMessage.Contains("어렵") ||
                normalizedMessage.Contains("어려워") ||
                normalizedMessage.Contains("어려웠") ||
                normalizedMessage.Contains("막막") ||
                normalizedMessage.Contains("기분이안좋") ||
                normalizedMessage.Contains("기분안좋");

            if (isSad)
            {
                string? favoriteMusic = preferenceMemory.Likes.FirstOrDefault(item =>
                    item.Contains("음악") ||
                    item.Contains("노래") ||
                    item.Contains("팝송") ||
                    item.Contains("클래식") ||
                    item.Contains("재즈") ||
                    item.Contains("케이팝") ||
                    item.Contains("K-pop"));

                if (!string.IsNullOrWhiteSpace(favoriteMusic))
                {
                    var musicReplies = new[]
                    {
                $"마음이 안 좋으시군요. 좋아하시는 {favoriteMusic}을 들으면서 잠깐 쉬어 보는 건 어때요?",
                $"속상한 일이 있었나 봐요. 좋아하시는 {favoriteMusic}이 기분 전환에 도움이 될지도 몰라요.",
                $"오늘은 좋아하시는 {favoriteMusic}을 들으며 조금 편하게 있어 봐요. 제가 곁에 있을게요."
            };

                    return AddSadSubjectContext(
                        Pick(musicReplies.ToList(), "sad")
                            .Replace("{favoriteMusic}", favoriteMusic));
                }

                var sadReplies = new[]
 {
    "무슨 일이 있었나요? ...말하기 싫으면 억지로 말하지 않아도 돼요. 그래도 들어 줄 수는 있으니까요.",
    "흥, 혼자 끙끙 앓지 말아요. 제가 들어 줄 테니까 천천히 이야기해 봐요.",
    "오늘은 조금 힘들어도 괜찮아요. ...그러니까 너무 애쓰지 말아요."
};

                return AddSadSubjectContext(Pick(sadReplies.ToList(), "sad"));
            }
            // 9. 여행 화제와 세부 정보를 활용합니다.
            bool isPastTravel =
                normalizedMessage.Contains("다녀왔") ||
                normalizedMessage.Contains("다녀온") ||
                normalizedMessage.Contains("갔다왔") ||
                normalizedMessage.Contains("갔어") ||
                normalizedMessage.Contains("갔었");

            bool isPlannedTravel =
                normalizedMessage.Contains("가고싶") ||
                normalizedMessage.Contains("가보고싶") ||
                normalizedMessage.Contains("갈거") ||
                normalizedMessage.Contains("갈예정") ||
                normalizedMessage.Contains("가려") ||
                normalizedMessage.Contains("갈까") ||
                normalizedMessage.Contains("떠나고싶") ||
                normalizedMessage.Contains("여행준비");

            bool isTravelContext =
                lastSubjectTopic == "travel" ||
                normalizedMessage.Contains("여행") ||
                normalizedMessage.Contains("놀러");

            if (isTravelContext &&
                !string.IsNullOrWhiteSpace(lastSubjectDetail))
            {
                if (isPastTravel)
                {
                    return Pick("followup_travel_detail")
                        .Replace("{subjectDetail}", lastSubjectDetail);
                }

                if (isPlannedTravel)
                {
                    return Pick("travel_plan_detail")
                        .Replace("{subjectDetail}", lastSubjectDetail);
                }
            }

            // 10. 기존 JSON 대화 의도 검색을 유지합니다.
            var matchedIntent = intents.FirstOrDefault(intent =>
                intent.Keywords.Any(keyword =>
                    !string.IsNullOrWhiteSpace(keyword) &&
                    message.Contains(
                        keyword,
                        StringComparison.OrdinalIgnoreCase)));

            if (matchedIntent != null &&
                matchedIntent.Responses.Count > 0)
            {
                return Pick(matchedIntent.Responses, matchedIntent.Name);
            }

            // JSON 기본 답변이 없을 때도 선택한 말투의 기본 답변을 사용합니다.
            return Pick(fallbackResponses, "fallback");
        }


        public string GenerateReply(string userMessage, string emotion)
        {
            // null 또는 빈 입력을 안전하게 처리합니다.
            if (string.IsNullOrWhiteSpace(userMessage))
            {
                return Pick("empty_input");
            }

            // 감정이 지정되지 않았으면 기존 대화 처리를 사용합니다.
            if (string.IsNullOrWhiteSpace(emotion) ||
    emotion.Equals("Neutral", StringComparison.OrdinalIgnoreCase) ||
    emotion.Equals("Normal", StringComparison.OrdinalIgnoreCase))
            {
                return GenerateReply(userMessage);
            }

            string normalizedMessage = NormalizeMessage(userMessage);
            string? interestReply = TryGetNanikaInterestReply(userMessage, normalizedMessage);
            if (interestReply != null)
            {
                return interestReply;
            }

            if (IsFeelingBetter(normalizedMessage))
            {
                return GenerateReply(userMessage);
            }

            // 취향 기억 및 취향 등록 처리는 기존 메서드에 맡깁니다.
            if (normalizedMessage.Contains("내취향") ||
                normalizedMessage.Contains("내가좋아") ||
                normalizedMessage.Contains("내가싫어") ||
                normalizedMessage.Contains("기억해") ||
                normalizedMessage.Contains("좋아해") ||
                normalizedMessage.Contains("싫어해"))
            {
                return GenerateReply(userMessage);
            }

            // 짧은 후속 표현이면 현재 감정보다 대화 흐름을 우선합니다.
            string? followUpReply = TryGetFollowUpReply(normalizedMessage);
            if (followUpReply != null)
            {
                return AddRememberedShortAnswer(followUpReply);
            }

            lastShortAnswer = "";

            RememberConversationTopic(normalizedMessage);
            RememberSubjectTopic(normalizedMessage);
            RememberEmotion(emotion);

            switch (emotion.Trim().ToLowerInvariant())
            {
                case "happy":
                    return Pick(new List<string>
            {
                "흥, 그렇게 좋으면 저한테도 좀 알려 주시지 그래요? ...뭐, 궁금해서 묻는 건 아니지만요!",
                "좋은 일이 있었나 봐요? 흐흥, 조금은 같이 기뻐해 드릴게요.",
                "그렇게 웃으니까 보기 좋네요. 아, 딱히 특별한 뜻은 없어요!"
            }, "happy");

                case "angry":
                    return Pick(new List<string>
    {
        "많이 화가 났나 보네요. 무슨 일이 있었는지 말해 줄래요?",
        "억울하고 속상했겠어요. 천천히 이야기해 봐요.",
        "혼자 참지 말고 무슨 일인지 저한테도 말해 봐요."
    }, "angry");

                case "sad":
                    {
                        // 기쁨과 불안이 함께 표현된 경우를 먼저 확인합니다.
                        bool hasMixedEmotion =
                            (normalizedMessage.Contains("기쁘") ||
                             normalizedMessage.Contains("기뻐") ||
                             normalizedMessage.Contains("행복") ||
                             normalizedMessage.Contains("기대")) &&
                            (normalizedMessage.Contains("불안") ||
                             normalizedMessage.Contains("걱정") ||
                             normalizedMessage.Contains("두려"));

                        if (hasMixedEmotion)
                        {
                            return Pick(new List<string>
                {
                    "기쁜 마음도 있지만 한편으로는 불안한가 보네요. ...어떤 점이 걱정되는지 이야기해 줄래요?",
                    "좋은 일인데도 마음 한구석이 편하지 않을 수 있죠. 억지로 괜찮은 척하지 않아도 돼요.",
                    "흠, 기쁘면서도 걱정되는 거군요. 서두르지 말고 하나씩 이야기해 봐요. 제가 들어 줄게요."
                }, "sad_mixed");
                        }

                        // 기쁨을 부정하는 표현은 위로 대사를 선택합니다.
                        bool deniesHappiness =
                            normalizedMessage.Contains("행복하지") ||
                            normalizedMessage.Contains("행복하진") ||
                            normalizedMessage.Contains("행복하지는") ||
                            normalizedMessage.Contains("기쁘지") ||
                            normalizedMessage.Contains("기쁘진") ||
                            normalizedMessage.Contains("기쁘지는") ||
                            normalizedMessage.Contains("기뻐하지") ||
                            normalizedMessage.Contains("신나지") ||
                            normalizedMessage.Contains("즐겁지");

                        if (deniesHappiness)
                        {
                            return Pick(new List<string>
                {
                    "…그렇군요. 억지로 행복한 척할 필요는 없어요. 무슨 일인지 말해 줄래요?",
                    "흥, 기분이 좋지 않은 날도 있는 거예요. 혼자 참지만 말아요.",
                    "오늘은 마음이 편하지 않은가 보네요. …제가 들어 줄 테니까 천천히 말해 봐요."
                }, "sad_denial");
                        }

                        // 그 외의 슬픔 표현은 기존 대화 처리에 맡깁니다.
                        return GenerateReply(userMessage);
                    }

                case "surprised":
                    return Pick(new List<string>
            {
                "어, 뭐예요? 갑자기 그렇게 말하면 놀라잖아요!",
                "자, 잠깐만요! 무슨 일이 있었는지 처음부터 설명해 봐요.",
                "흥, 조금 궁금하긴 하네요. 그러니까 무슨 일인데요?"
            }, "surprised");

                case "shy":
                    return Pick(new List<string>
            {
                "뭐, 뭐예요 갑자기! 그런 말은 반칙이잖아요...",
                "흥, 사람을 괜히 부끄럽게 만들고 그래요. ...싫다는 건 아니지만요.",
                "그런 말은 갑자기 하지 말아요. 심장이 놀라잖아요!"
            }, "shy");

                default:
                    return GenerateReply(userMessage);
            }
        }
        private string? TryGetNanikaInterestReply(
    string userMessage,
    string normalizedMessage)
        {
            string input = userMessage.Trim();

            const string addPrefix = "서포터 취향 추가 ";

            if (input.Equals("서포터 취향 추가", StringComparison.Ordinal))
            {
                return Pick(new List<string>
                {
                    "추가할 취향을 뒤에 붙여서 입력해 주세요. 예: 서포터 취향 추가 고양이"
                }, "supporter_like_add_help");
            }

            if (input.StartsWith(addPrefix, StringComparison.Ordinal))
            {
                string newLike = input.Substring(addPrefix.Length).Trim();

                if (string.IsNullOrWhiteSpace(newLike))
                {
                    return Pick(new List<string>
                    {
                        "추가할 취향을 입력해 주세요. 예: 서포터 취향 추가 고양이"
                    }, "supporter_like_empty");
                }

                bool alreadyExists = nanikaLikes.Any(item =>
                    string.Equals(item, newLike, StringComparison.OrdinalIgnoreCase));

                if (alreadyExists)
                {
                    return Pick(new List<string>
                    {
                        "그건 이미 제 취향으로 기억하고 있어요. ...꼼꼼하죠?"
                    }, "supporter_like_duplicate");
                }

                nanikaLikes.Add(newLike);
                return Pick(new List<string>
                {
                    "좋아요. {newLike}도 제가 좋아하는 것으로 기억해 둘게요!"
                }, "supporter_like_added")
                    .Replace("{newLike}", newLike);
            }

            bool asksWhat =
                normalizedMessage.Contains("뭐") ||
                normalizedMessage.Contains("무엇") ||
                normalizedMessage.Contains("어떤");

            bool mentionsNanika =
                normalizedMessage.Contains("너는") ||
                normalizedMessage.Contains("넌") ||
                normalizedMessage.Contains("너가") ||
                normalizedMessage.Contains("네가") ||
                normalizedMessage.Contains("너의");

            bool asksAboutPreference =
                normalizedMessage.Contains("좋아") ||
                normalizedMessage.Contains("취향");

            if (!asksWhat || !mentionsNanika || !asksAboutPreference)
            {
                return null;
            }

            if (nanikaLikes.Count == 0)
            {
                return Pick(new List<string>
                {
                    "아직 정해 둔 취향이 없어요. 저한테 좋아하는 걸 알려 주세요!"
                }, "supporter_likes_empty");
            }

            string likes = string.Join(", ", nanikaLikes);

            return Pick(new List<string>
    {
        $"제가 좋아하는 건 {likes}예요.",
        $"음, {likes}를 좋아해요. 당신이 알려 준 취향도 기억하고 있어요.",
        $"저는 {likes} 쪽이 좋아요. ...더 추가해 줘도 괜찮아요."
    }, "supporter_likes_list")
                .Replace("{likes}", likes);
        }

        private static string NormalizeMessage(string message)
        {
            return new string(
                message
                    .Where(character => !char.IsWhiteSpace(character))
                    .ToArray());
        }
        private static bool IsAngryMessage(string normalizedMessage)
        {
            return normalizedMessage.Contains("화가나") ||
                   normalizedMessage.Contains("화가났") ||
                   normalizedMessage.Contains("화가난") ||
                   normalizedMessage.Contains("화났") ||
                   normalizedMessage.Contains("짜증") ||
                   normalizedMessage.Contains("열받") ||
                   normalizedMessage.Contains("분노") ||
                   normalizedMessage.Contains("억울");
        }

        private static bool IsFeelingBetter(string normalizedMessage)
        {
            return normalizedMessage.Contains("괜찮아졌") ||
                   normalizedMessage.Contains("이제괜찮") ||
                   normalizedMessage.Contains("나아졌") ||
                   normalizedMessage.Contains("해결됐") ||
                   normalizedMessage.Contains("마음이놓였");
        }

        private void RememberSubjectTopic(string normalizedMessage)
        {
            bool mentionsSubject =
                normalizedMessage.Contains("여행") ||
                normalizedMessage.Contains("놀러") ||
                normalizedMessage.Contains("여행지") ||
                normalizedMessage.Contains("학교") ||
                normalizedMessage.Contains("수업") ||
                normalizedMessage.Contains("시험") ||
                normalizedMessage.Contains("숙제") ||
                normalizedMessage.Contains("회사") ||
                normalizedMessage.Contains("직장") ||
                normalizedMessage.Contains("업무") ||
                normalizedMessage.Contains("일하기") ||
                normalizedMessage.Contains("게임") ||
                normalizedMessage.Contains("취미") ||
                normalizedMessage.Contains("그림") ||
                normalizedMessage.Contains("음악");

            bool mentionsEmotion =
                IsAngryMessage(normalizedMessage) ||
                normalizedMessage.Contains("속상") ||
                normalizedMessage.Contains("억울") ||
                normalizedMessage.Contains("속상") ||
                normalizedMessage.Contains("우울") ||
                normalizedMessage.Contains("슬퍼") ||
                normalizedMessage.Contains("슬펐") ||
                normalizedMessage.Contains("걱정") ||
                normalizedMessage.Contains("불안") ||
                normalizedMessage.Contains("두렵") ||
                normalizedMessage.Contains("기분이안좋") ||
                normalizedMessage.Contains("기분안좋") ||
                normalizedMessage.Contains("힘들") ||
                normalizedMessage.Contains("피곤") ||
                normalizedMessage.Contains("지쳤") ||
                normalizedMessage.Contains("어렵") ||
                normalizedMessage.Contains("뿌듯") ||
                normalizedMessage.Contains("행복") ||
                normalizedMessage.Contains("기뻐") ||
                normalizedMessage.Contains("보람") ||
                normalizedMessage.Contains("성취감") ||
                normalizedMessage.Contains("자랑스럽") ||
                normalizedMessage.Contains("신나");

            if (mentionsEmotion && !mentionsSubject)
            {
                // 감정만 새로 말한 경우에는 직전에 기억한 화제를 유지합니다.
                return;
            }
            if (mentionsSubject && !mentionsEmotion)
            {
                lastConversationTopic = "general";
            }
            if (normalizedMessage.Contains("여행") ||
                normalizedMessage.Contains("놀러") ||
                normalizedMessage.Contains("여행지"))
            {
                lastSubjectTopic = "travel";
                lastSubjectDetail = FindTravelDetail(normalizedMessage);
            }
            else if (normalizedMessage.Contains("학교") ||
                     normalizedMessage.Contains("수업") ||
                     normalizedMessage.Contains("시험") ||
                     normalizedMessage.Contains("숙제"))
            {
                lastSubjectTopic = "school";
                lastSubjectDetail = FindSchoolDetail(normalizedMessage);
            }
            else if (normalizedMessage.Contains("회사") ||
                     normalizedMessage.Contains("직장") ||
                     normalizedMessage.Contains("업무") ||
                     normalizedMessage.Contains("일하기"))
            {
                lastSubjectTopic = "work";
                lastSubjectDetail = "";
            }
            else if (normalizedMessage.Contains("게임") ||
                         normalizedMessage.Contains("취미") ||
                         normalizedMessage.Contains("그림") ||
                         normalizedMessage.Contains("음악"))
            {
                lastSubjectTopic = "hobby";
                lastSubjectDetail = "";

            }
        }
        private string FindSchoolDetail(string normalizedMessage)
        {
            string[] schoolSubjects =
            {
        "수학", "영어", "국어", "과학", "사회",
        "역사", "체육", "음악", "미술"
    };

            return schoolSubjects.FirstOrDefault(
                subject => normalizedMessage.Contains(subject)) ?? "";
        }
        private string FindTravelDetail(string normalizedMessage)
        {
            string[] travelPlaces =
            {
        "제주도", "부산", "서울", "강릉", "경주", "전주",
        "일본", "도쿄", "오사카", "후쿠오카"
    };

            return travelPlaces.FirstOrDefault(
                place => normalizedMessage.Contains(place)) ?? "";
        }


        private void RememberConversationTopic(string normalizedMessage)


        {
            // 문장부호와 공백을 정리해 맞장구를 일관되게 인식합니다.
            string cleanedMessage = new string(
                normalizedMessage
                    .Where(c => !char.IsPunctuation(c) && !char.IsWhiteSpace(c))
                    .ToArray());

            // 짧은 맞장구는 기존 대화 주제를 유지합니다.
            if (cleanedMessage == "응" ||
                cleanedMessage == "응응" ||
                cleanedMessage == "맞아" ||
                cleanedMessage == "맞아요" ||
                cleanedMessage == "그래" ||
                cleanedMessage == "그래요" ||
                cleanedMessage == "그랬어" ||
                cleanedMessage == "그랬어요" ||
                cleanedMessage == "진짜" ||
                cleanedMessage == "정말" ||
                cleanedMessage == "아하" ||
                cleanedMessage == "그렇구나" ||
                cleanedMessage == "그렇군요" ||
                cleanedMessage == "그랬구나" ||
                cleanedMessage == "그랬군요")
            {
                return;
            }

            // 우선순위를 고려해 주제를 기록합니다.
            if (normalizedMessage.Contains("행복하지") ||
                normalizedMessage.Contains("기쁘지") ||
                normalizedMessage.Contains("우울") ||
                normalizedMessage.Contains("슬퍼") ||
                normalizedMessage.Contains("슬펐") ||
                normalizedMessage.Contains("속상") ||
                normalizedMessage.Contains("어렵") ||
                normalizedMessage.Contains("어려워") ||
                normalizedMessage.Contains("어려웠") ||
                normalizedMessage.Contains("막막") ||
                normalizedMessage.Contains("기분이안좋") ||
                normalizedMessage.Contains("기분안좋") ||
                normalizedMessage.Contains("뿌듯하지") ||
                normalizedMessage.Contains("보람이없") ||
                normalizedMessage.Contains("보람없") ||
                normalizedMessage.Contains("성취감이없") ||
                normalizedMessage.Contains("자랑스럽지않") ||
                normalizedMessage.Contains("걱정") ||
                normalizedMessage.Contains("불안") ||
                normalizedMessage.Contains("두렵"))
            {
                lastConversationTopic = "sad";
            }
            else if (IsAngryMessage(normalizedMessage))
            {
                lastConversationTopic = "angry";
            }

            else if (normalizedMessage.Contains("행복") ||
                     normalizedMessage.Contains("기뻐") ||
                     normalizedMessage.Contains("신나") ||
                     normalizedMessage.Contains("즐거워") ||
                     normalizedMessage.Contains("기분좋") ||
                     normalizedMessage.Contains("보람") ||
                     normalizedMessage.Contains("성취감") ||
                     normalizedMessage.Contains("자랑스럽") ||
                     normalizedMessage.Contains("좋은일이있") ||
                     normalizedMessage.Contains("좋은일") ||
                     normalizedMessage.Contains("기분이좋") ||
                     normalizedMessage.Contains("신난다") ||
                     normalizedMessage.Contains("뿌듯"))
            {
                lastConversationTopic = "happy";
            }
            else if (normalizedMessage.Contains("피곤") ||
                     normalizedMessage.Contains("힘들") ||
                     normalizedMessage.Contains("지쳤") ||
                     normalizedMessage.Contains("졸려") ||
                     normalizedMessage.Contains("스트레스") ||
                     normalizedMessage.Contains("쉬고싶") ||
                     normalizedMessage.Contains("기운없") ||
                     normalizedMessage.Contains("녹초") ||
                     normalizedMessage.Contains("지쳐"))
            {
                lastConversationTopic = "tired";
            }
            else if (normalizedMessage.Contains("배고파") ||
                     normalizedMessage.Contains("배고프다") ||
                     normalizedMessage.Contains("뭐먹지") ||
                     normalizedMessage.Contains("뭐먹을까") ||
                     normalizedMessage.Contains("먹을거추천"))
            {
                lastConversationTopic = "hungry";
            }
            else if (normalizedMessage.Contains("깜짝") ||
                     normalizedMessage.Contains("놀랐") ||
                     normalizedMessage.Contains("말도안돼") ||
                     normalizedMessage.Contains("헐") ||
                     normalizedMessage.Contains("대박") ||
                     normalizedMessage.Contains("믿기지않") ||
                     normalizedMessage.Contains("어이없"))
            {
                lastConversationTopic = "surprised";
            }
            else if (normalizedMessage.Contains("부끄") ||
                     normalizedMessage.Contains("쑥스") ||
                     normalizedMessage.Contains("설레"))
            {
                lastConversationTopic = "shy";
            }
        }

        private string? TryGetFollowUpReply(string normalizedMessage)
        {
            // 문장부호와 공백을 정리합니다.
            string cleanedMessage = new string(
                normalizedMessage
                    .Where(c => !char.IsPunctuation(c) && !char.IsWhiteSpace(c))
                    .ToArray());

            // 짧은 이어 말하기 표현인지 확인합니다.
            bool isFollowUp =
                cleanedMessage == "응" ||
                cleanedMessage == "응응" ||
                cleanedMessage == "맞아" ||
                cleanedMessage == "맞아요" ||
                cleanedMessage == "그래" ||
                cleanedMessage == "그래요" ||
                cleanedMessage == "그랬어" ||
                cleanedMessage == "그랬어요" ||
                cleanedMessage == "진짜" ||
                cleanedMessage == "정말" ||
                cleanedMessage == "아하" ||
                cleanedMessage == "그렇구나" ||
                cleanedMessage == "그렇군요" ||
                cleanedMessage == "그랬구나" ||
                cleanedMessage == "그랬군요" ||
                cleanedMessage == "그런데" ||
                cleanedMessage == "근데" ||
                cleanedMessage == "그래서" ||
                cleanedMessage.StartsWith("그래서말인데") ||
                cleanedMessage.StartsWith("그런데말이야") ||
                cleanedMessage.StartsWith("근데말이야");

            if (!isFollowUp)
            {
                return null;
            }

            // 감정과 화제가 모두 기억되어 있으면 둘을 함께 반영합니다.
            if (lastConversationTopic != "general" &&
                lastSubjectTopic != "general")
            {
                string emotionReply = lastConversationTopic switch
                {
                    "happy" => "좋은 기분인가 보네요.",
                    "sad" => "마음이 조금 힘든가 봐요.",
                    "tired" => "많이 지쳤나 보네요.",
                    "hungry" => "배가 고픈가 봐요.",
                    "surprised" => "정말 놀랐나 보네요.",
                    "shy" => "조금 부끄러운가 봐요.",
                    "angry" => "화가 많이 났나 보네요.",
                    _ => ""
                };

                if (!string.IsNullOrEmpty(emotionReply))
                {
                    List<string> subjectQuestions = lastSubjectTopic switch
                    {
                        "school" when !string.IsNullOrWhiteSpace(lastSubjectDetail) =>
                            new List<string>
                            {
                        $"{lastSubjectDetail} 시험은 어땠어요?",
                        $"{lastSubjectDetail} 수업은 요즘 어때요?",
                        $"{lastSubjectDetail} 공부에서 어떤 부분이 가장 기억에 남아요?"
                            },

                        "school" =>
                            new List<string>
                            {
                        "학교에서는 어떤 일이 있었는지 더 들려줘요.",
                        "시험이나 수업은 어땠어요?",
                        "요즘 학교생활은 괜찮아요?"
                            },

                        "travel" when !string.IsNullOrWhiteSpace(lastSubjectDetail) =>
                            new List<string>
                            {
                        $"{lastSubjectDetail}에서는 뭐가 가장 기억에 남았어요?",
                        $"{lastSubjectDetail} 여행은 어땠어요?",
                        $"{lastSubjectDetail}에서 특별히 해 본 게 있어요?"
                            },

                        "travel" =>
                            new List<string>
                            {
                        "여행에서는 어떤 일이 있었는지 더 들려줘요.",
                        "여행에서 가장 기억에 남은 게 뭐예요?",
                        "여행 준비나 일정은 어땠어요?"
                            },

                        "work" =>
                            new List<string>
                            {
                        "일하면서 어떤 일이 있었는지 더 들려줘요.",
                        "오늘 일에서 가장 기억에 남은 게 뭐예요?",
                        "요즘 업무는 어때요?"
                            },

                        "hobby" =>
                            new List<string>
                            {
                        "그 취미에 대해 조금 더 들려줘요.",
                        "요즘도 그 취미를 자주 즐겨요?",
                        "그 취미의 어떤 점이 제일 좋아요?"
                            },

                        _ =>
                            new List<string>
                            {
                        "조금 더 이야기해 줘요.",
                        "그다음엔 어떻게 됐어요?",
                        "어떤 점이 가장 기억에 남았어요?"
                            }
                    };

                    List<string> combinedReplies = subjectQuestions
                        .Select(question => $"{emotionReply} {question}")
                        .ToList();

                    string combinedCategory =
                        $"followup_{lastConversationTopic}_{lastSubjectTopic}";

                    string combinedReply = Pick(combinedReplies, combinedCategory)
     .Replace(
         "{subjectDetail}",
         lastSubjectDetail ?? string.Empty);

                    lastConversationTopic = "general";
                    return combinedReply;
                }
            }

            if (lastConversationTopic == "angry")
            {
                string angryFollowUpReply = Pick(new List<string>
    {
        "아직 화가 풀리지 않았나 보네요. 조금 더 이야기해도 괜찮아요.",
        "그 일이 계속 마음에 걸리는군요. 제가 듣고 있어요.",
        "혼자 삭이지 말고 무슨 일이었는지 더 말해 봐요."
    }, "followup_angry");

                lastConversationTopic = "general";
                return angryFollowUpReply;
            }

            // 감정만 기억되어 있으면 감정에 맞는 JSON 대사를 사용합니다.
            string emotionCategory = lastConversationTopic switch
            {
                "happy" => "followup_happy",
                "sad" => "followup_sad",
                "tired" => "followup_tired",
                "hungry" => "followup_hungry",
                "surprised" => "followup_surprised",
                "shy" => "followup_shy",
                _ => ""
            };

            if (!string.IsNullOrEmpty(emotionCategory))
            {
                string emotionalFollowUpReply = Pick(emotionCategory);

                lastConversationTopic = "general";
                return emotionalFollowUpReply;
            }

            // 감정이 없으면 기억한 화제에 맞는 JSON 대사를 사용합니다.
            switch (lastSubjectTopic)
            {
                case "travel":
                    {
                        string travelCategory =
                            string.IsNullOrWhiteSpace(lastSubjectDetail)
                                ? "followup_travel"
                                : "followup_travel_detail";

                        return Pick(travelCategory)
                            .Replace(
                                "{subjectDetail}",
                                lastSubjectDetail ?? string.Empty);
                    }

                case "school":
                    return Pick("followup_school");

                case "work":
                    return Pick("followup_work");

                case "hobby":
                    return Pick("followup_hobby");

                default:
                    return Pick("followup_general");
            }
        }

        private void RememberEmotion(string emotion)
        {
            switch (emotion.Trim().ToLowerInvariant())
            {
                case "happy":
                    lastConversationTopic = "happy";
                    break;
                case "sad":
                    lastConversationTopic = "sad";
                    break;
                case "angry":
                    lastConversationTopic = "angry";
                    break;
                case "tired":
                    lastConversationTopic = "tired";
                    break;
                case "hungry":
                    lastConversationTopic = "hungry";
                    break;
                case "surprised":
                    lastConversationTopic = "surprised";
                    break;
                case "shy":
                    lastConversationTopic = "shy";
                    break;
                    // Neutral이나 알 수 없는 값이면 기존 기억을 유지합니다.
            }
        }

        private string? TryGetAnswerReply(
    string userMessage,
    string normalizedMessage)
        {
            if (!lastReplyAskedQuestion)
            {
                return null;
            }

            // 직전 질문은 이번 입력에 대해 한 번만 사용합니다.
            lastReplyAskedQuestion = false;

            // 새 질문은 기존 처리 흐름으로 넘깁니다.
            if (normalizedMessage.Contains("?") ||
                normalizedMessage.Contains("？"))
            {
                return null;
            }

            string cleanedMessage = new string(
                normalizedMessage
                    .Where(c => !char.IsPunctuation(c) && !char.IsWhiteSpace(c))
                    .ToArray());

            // 너무 긴 글은 기존 대화 처리에 맡깁니다.
            if (cleanedMessage.Length == 0 || cleanedMessage.Length > 60)
            {
                return null;
            }

            if (cleanedMessage == "네" ||
                cleanedMessage == "네네" ||
                cleanedMessage == "아니" ||
                cleanedMessage == "아니요")
            {
                return null;
            }

            // "근데 학교에서 시험을 봤어요"처럼 새 화제로 넘어가는 표현은 넘깁니다.
            bool startsNewTopic =
                cleanedMessage.StartsWith("근데") ||
                cleanedMessage.StartsWith("그런데") ||
                cleanedMessage.StartsWith("다른얘기") ||
                cleanedMessage.StartsWith("다른이야기");

            bool mentionsDifferentSubject =
                (lastSubjectTopic != "travel" &&
                    (cleanedMessage.Contains("여행") ||
                     cleanedMessage.Contains("놀러") ||
                     cleanedMessage.Contains("여행지"))) ||
                (lastSubjectTopic != "school" &&
                    (cleanedMessage.Contains("학교") ||
                     cleanedMessage.Contains("수업") ||
                     cleanedMessage.Contains("시험") ||
                     cleanedMessage.Contains("숙제"))) ||
                (lastSubjectTopic != "work" &&
                    (cleanedMessage.Contains("회사") ||
                     cleanedMessage.Contains("직장") ||
                     cleanedMessage.Contains("업무") ||
                     cleanedMessage.Contains("일하기"))) ||
                (lastSubjectTopic != "hobby" &&
                    (cleanedMessage.Contains("게임") ||
                     cleanedMessage.Contains("취미") ||
                     cleanedMessage.Contains("그림") ||
                     cleanedMessage.Contains("음악")));

            if (startsNewTopic || mentionsDifferentSubject)
            {
                return null;
            }

            string answerText = new string(
                userMessage.Trim()
                    .Where(c => !char.IsPunctuation(c))
                    .ToArray())
                .Trim();

            if (string.IsNullOrWhiteSpace(answerText))
            {
                return null;
            }
            // 질문에 대한 답변의 감정과 화제도 기억합니다.
            RememberConversationTopic(normalizedMessage);
            RememberSubjectTopic(normalizedMessage);

            if (cleanedMessage.Length <= 8)
            {
                lastShortAnswer = answerText;
                var answerIntent = intents.FirstOrDefault(intent =>
                    intent.Name == "answer_to_question");

                // JSON에 대사가 없을 때는 기존 대사를 사용합니다.
                if (answerIntent == null || answerIntent.Responses.Count == 0)
                {
                    return Pick(new List<string>
        {
            $" “{answerText}”군요. 조금 더 들려주세요.",
            $"그렇군요. “{answerText}”... 어땠었나요?",
            $"오, “{answerText}”가 기억에 남았군요. 어떤 점이 가장 좋았어요?"
        }, "answer_to_question");
                }

                string answerReply = Pick(
                    answerIntent.Responses,
                    "answer_to_question");

                return answerReply.Replace("{answerText}", answerText);
            }

            var longAnswerIntent = intents.FirstOrDefault(intent =>
        intent.Name == "answer_to_question_long");

            // JSON에 긴 답변 대사가 없을 때는 기존 대사를 사용합니다.
            if (longAnswerIntent == null ||
                longAnswerIntent.Responses.Count == 0)
            {
                return Pick(new List<string>
            {
                $"“{answerText}”라고 하셨군요. 그중에서 어떤 점이 가장 기억에 남았어요?",
                $"그렇군요. “{answerText}”라고 느끼셨군요. 그때는 어땠어요?",
                "아, 그런 일이 있었군요. 그 이야기를 조금 더 들려주세요."
            }, "answer_to_question_long");
            }

            string longAnswerReply = Pick(
                longAnswerIntent.Responses,
                "answer_to_question_long");

            return longAnswerReply.Replace("{answerText}", answerText);
        }


        private void LoadIntents()
        {
            string filePath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Data",
                "conversationIntents.json");

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException(
                    "대화 데이터 파일을 찾을 수 없습니다. 파일 복사 설정을 확인해 주세요.",
                    filePath);
            }

            string json = File.ReadAllText(filePath);

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var data = JsonSerializer.Deserialize<ConversationData>(
                json, options);

            if (data == null)
            {
                throw new InvalidDataException(
                    "대화 데이터 파일의 내용을 읽을 수 없습니다.");
            }

            intents.Clear();
            intents.AddRange(data.Intents ?? new List<IntentPattern>());

            fallbackResponses.Clear();
            fallbackResponses.AddRange(
                data.FallbackResponses ?? new List<string>());
        }
        private string Pick(string category)
        {
            return Pick(new List<string>(), category);
        }
        private string Pick(List<string> responses)
        {
            return Pick(responses, "general");
        }

        private string GetStyleFallbackResponse()
        {
            string selectedStyle =
                dialogueStyleProvider()?.Trim() ?? "tsundere";

            if (string.Equals(
                    selectedStyle,
                    "neutral",
                    StringComparison.OrdinalIgnoreCase))
            {
                return "죄송합니다. 적절한 답변을 찾지 못했습니다.";
            }

            if (string.Equals(
                    selectedStyle,
                    "littleSister",
                    StringComparison.OrdinalIgnoreCase))
            {
                return "어? 뭐라고 답해야 할지 모르겠어, 오빠.";
            }

            // 기존 츤데레 말투의 기본 답변을 유지합니다.
            return "음음, 조금 더 이야기해 주시겠어요?";
        }

        private string Pick(List<string> responses, string category)
        {
            string selectedStyle =
                dialogueStyleProvider()?.Trim() ?? "tsundere";

            if (styleResponses.TryGetValue(selectedStyle, out var styleCategories) &&
                styleCategories.TryGetValue(category, out var customizedResponses) &&
                customizedResponses.Count > 0)
            {
                responses = customizedResponses;
            }
            else if (TryCreateCombinedFollowUpResponses(
                         selectedStyle,
                         category,
                         out List<string> combinedResponses))
            {
                responses = combinedResponses;
            }
            else
            {
                var jsonResponseGroup = intents.FirstOrDefault(intent =>
                    string.Equals(
                        intent.Name,
                        category,
                        StringComparison.OrdinalIgnoreCase));

                if (jsonResponseGroup != null &&
                    jsonResponseGroup.Responses.Count > 0)
                {
                    responses = jsonResponseGroup.Responses;
                }
            }

            var usableResponses = responses
                .Where(response => !string.IsNullOrWhiteSpace(response))
                .Distinct()
                .ToList();

            if (usableResponses.Count == 0)
            {
                return GetStyleFallbackResponse();
            }

            if (!recentPickedResponses.TryGetValue(category, out var recentResponses))
            {
                recentResponses = new Queue<string>();
                recentPickedResponses[category] = recentResponses;
            }

            // 최근 대사 3개에 포함된 대사를 우선 제외합니다.
            var alternatives = usableResponses
                .Where(response => !recentResponses.Contains(response))
                .ToList();

            // 사용 가능한 대사가 없다면 가장 오래된 기록부터 지우고 다시 선택합니다.
            while (alternatives.Count == 0 && recentResponses.Count > 0)
            {
                recentResponses.Dequeue();

                alternatives = usableResponses
                    .Where(response => !recentResponses.Contains(response))
                    .ToList();
            }

            string selectedResponse =
                alternatives[random.Next(alternatives.Count)];
            lastReplyAskedQuestion =
    selectedResponse.Contains("?") ||
    selectedResponse.Contains("？");

            recentResponses.Enqueue(selectedResponse);

            // 최근 대사는 최대 3개까지만 기억합니다.
            while (recentResponses.Count > 3)
            {
                recentResponses.Dequeue();
            }

            return selectedResponse;

        }
        private static Dictionary<string, Dictionary<string, List<string>>>
            CreateStyleResponses()
        {
            var styles = new Dictionary<string, Dictionary<string, List<string>>>(
                StringComparer.OrdinalIgnoreCase);

            styles["neutral"] = new Dictionary<string, List<string>>(
                StringComparer.OrdinalIgnoreCase)
            {
                ["Greeting"] = new List<string>
                {
                    "예, 무엇을 도와드릴까요?",
                    "대기 중입니다.",
                    "용건을 말씀해 주십시오."
                },
                ["answer_to_question"] = new List<string>
                {
                    "“{answerText}”라고 하셨습니다. 조금 더 설명해 주시겠습니까?",
                    "확인했습니다. 그때 기분은 어떠셨습니까?",
                    "그 내용에서 가장 기억에 남는 점은 무엇입니까?"
                },
                ["answer_to_question_long"] = new List<string>
                {
                    "“{answerText}”였군요. 어떤 부분이 가장 인상적이었습니까?",
                    "그렇게 느끼신 이유를 더 말씀해 주십시오.",
                    "확인했습니다. 당시 상황을 더 설명해 주시겠습니까?"
                },
                ["followup_general"] = new List<string>
                {
                    "네. 듣고 있습니다.",
                    "계속 말씀해 주십시오.",
                    "그다음 내용은 무엇입니까?"
                },
                ["followup_school"] = new List<string>
                {
                    "학교에서는 어떤 일이 있었습니까?",
                    "시험이나 수업은 어떠셨습니까?",
                    "학교생활 중 가장 신경 쓰이는 점은 무엇입니까?"
                },
                ["followup_sad_school"] = new List<string>
                {
                    "학교에서 마음이 힘든 일이 있었군요. 더 말씀해 주십시오.",
                    "어떤 점이 가장 속상하셨습니까?",
                    "천천히 설명해 주셔도 괜찮습니다."
                },
                ["followup_tired_travel"] = new List<string>
                {
                    "여행 준비가 피곤하셨습니까? 출발은 언제입니까?",
                    "여행에서 가장 기대되는 일은 무엇입니까?",
                    "잠시 쉬어 가십시오. 여행 이야기를 더 들려주십시오."
                },
                ["followup_sad_travel"] = new List<string>
                {
                    "여행과 관련해 마음에 걸리는 일이 있습니까?",
                    "여행 이야기든 기분이든, 편한 쪽을 말씀해 주십시오.",
                    "무슨 일이 있었는지 천천히 들려주십시오."
                },
                ["followup_sad"] = new List<string>
                {
                    "마음이 힘드셨군요. 원하시면 더 말씀해 주십시오.",
                    "천천히 이야기하셔도 됩니다. 듣고 있습니다.",
                    "혼자 감당하지 않으셔도 됩니다."
                },
                ["followup_tired"] = new List<string>
                {
                    "많이 지치셨습니까? 잠시 쉬는 것을 권합니다.",
                    "오늘은 무리하지 마십시오. 잠깐 쉬어 가시죠.",
                    "계속 듣고 있습니다. 서두르지 않으셔도 됩니다."
                },
                ["followup_happy"] = new List<string>
                {
                    "좋은 일이 있었군요. 자세히 말씀해 주십시오.",
                    "기쁜 소식이군요. 어떤 일이었습니까?",
                    "더 자랑하셔도 괜찮습니다. 듣고 있습니다."
                },
                ["followup_hungry"] = new List<string>
                {
                    "어떤 음식이 가장 먹고 싶으십니까?",
                    "든든한 식사를 하시는 편이 좋겠습니다.",
                    "좋아하는 음식이 있으십니까?"
                },
                ["followup_surprised"] = new List<string>
                {
                    "놀랄 만한 일이었군요. 더 설명해 주십시오.",
                    "그다음에는 어떻게 되었습니까?",
                    "무슨 일이었는지 궁금합니다."
                },
                ["followup_shy"] = new List<string>
                {
                    "그 말씀은 조금 부끄럽습니다.",
                    "갑작스러운 칭찬이군요. 고맙습니다.",
                    "무슨 말씀을 드려야 할지 잠시 생각하겠습니다."
                },
                ["followup_travel"] = new List<string>
                {
                    "여행에서는 어떤 일이 있었습니까?",
                    "가장 기억에 남은 장소는 어디입니까?",
                    "여행 일정은 어떠셨습니까?"
                },
                ["followup_travel_detail"] = new List<string>
                {
                    "{subjectDetail}에서는 무엇이 가장 기억에 남았습니까?",
                    "{subjectDetail} 여행은 어떠셨습니까?",
                    "{subjectDetail}에서 특별히 해 본 일이 있습니까?"
                },
                ["followup_work"] = new List<string>
                {
                    "직장에서는 어떤 일이 있었습니까?",
                    "오늘 업무는 어떠셨습니까?",
                    "일하면서 가장 기억에 남는 일은 무엇입니까?"
                },
                ["followup_hobby"] = new List<string>
                {
                    "그 취미의 어떤 점이 좋으십니까?",
                    "요즘도 자주 즐기십니까?",
                    "최근에 새로 해 본 것이 있습니까?"
                },
                ["travel_plan_detail"] = new List<string>
                {
                    "{subjectDetail} 여행을 계획 중이시군요. 가장 기대되는 일정은 무엇입니까?",
                    "{subjectDetail}에 가면 꼭 해 보고 싶은 일이 있습니까?",
                    "여행 준비는 어디까지 진행하셨습니까?"
                },
                ["followup_angry"] = new List<string>
                {
                    "아직 화가 풀리지 않으셨군요. 더 말씀하셔도 됩니다.",
                    "그 일이 계속 마음에 걸리시는군요. 듣고 있습니다.",
                    "무슨 일이었는지 천천히 말씀해 주십시오."
                },
                ["emotion_recovery"] = new List<string>
                {
                    "기분이 나아지셨군요. 다행입니다.",
                    "조금 편해지셨다니 안심입니다.",
                    "천천히 기운을 되찾으시면 됩니다."
                },
                ["angry"] = new List<string>
                {
                    "화가 나셨군요. 무슨 일이 있었는지 말씀해 주십시오.",
                    "속상하셨겠습니다. 천천히 이야기해 주십시오.",
                    "필요하다면 제가 듣겠습니다."
                },
                ["happy"] = new List<string>
                {
                    "좋은 일이 있었군요. 함께 기뻐하겠습니다.",
                    "기쁜 소식이군요. 무슨 일이었습니까?",
                    "좋은 기분이 계속되면 좋겠습니다."
                },
                ["sad_mixed"] = new List<string>
                {
                    "기쁘면서도 걱정되는군요. 어떤 점이 불안하십니까?",
                    "마음이 복잡하실 수 있습니다. 걱정되는 점을 말씀해 주십시오.",
                    "하나씩 이야기해 주시면 듣겠습니다."
                },
                ["sad_denial"] = new List<string>
                {
                    "행복한 척하지 않으셔도 됩니다. 무슨 일이 있었습니까?",
                    "기분이 좋지 않은 날도 있습니다. 필요하면 말씀해 주십시오.",
                    "마음이 편하지 않으시군요. 천천히 이야기해 주십시오."
                },
                ["surprised"] = new List<string>
                {
                    "놀라셨군요. 무슨 일이 있었는지 설명해 주십시오.",
                    "상황을 처음부터 말씀해 주시겠습니까?",
                    "그다음에는 어떻게 되었습니까?"
                },
                ["shy"] = new List<string>
                {
                    "그 말씀은 조금 부끄럽습니다.",
                    "갑작스러운 칭찬이군요. 감사합니다.",
                    "잠시 답변을 생각하겠습니다."
                },
                ["tired_emotion"] = new List<string>
                {
                    "많이 피곤하셨군요. 좋아하시는 {favoriteDrink}를 마시며 쉬십시오.",
                    "오늘 고생하셨습니다. {favoriteDrink} 한 잔과 함께 잠시 쉬십시오.",
                    "무리하지 마십시오. 지금은 휴식이 필요합니다."
                },
                ["Tired"] = new List<string>
                {
                    "피곤하신가 보군요. 잠시 휴식을 권합니다.",
                    "오늘 수고하셨습니다. 잠깐 쉬어 가십시오.",
                    "따뜻한 물을 마시고 쉬는 편이 좋겠습니다."
                },
                ["hungry_emotion"] = new List<string>
                {
                    "배가 고프시군요. 좋아하시는 {favoriteFood}는 어떻습니까?",
                    "좋아하시는 음식인 {favoriteFood}를 드시는 것도 좋겠습니다.",
                    "따뜻한 식사나 간식이 필요하신 것 같습니다."
                },
                ["sad"] = new List<string>
                {
                    "마음이 힘드셨군요. 원하시면 이야기해 주십시오.",
                    "천천히 말씀하셔도 됩니다. 듣고 있습니다.",
                    "혼자 감당하지 않으셔도 됩니다."
                },
                ["user_preferences_both"] = new List<string>
                {
                    "좋아하는 것은 {likes}, 싫어하는 것은 {dislikes}로 기억하고 있습니다.",
                    "기억 중입니다. 좋아하는 것: {likes}. 싫어하는 것: {dislikes}.",
                    "저장된 취향은 좋아하는 것 {likes}, 싫어하는 것 {dislikes}입니다."
                },
                ["user_preferences_likes"] = new List<string>
                {
                    "좋아하는 것은 {likes}로 기억하고 있습니다.",
                    "기억 중인 선호 항목은 {likes}입니다.",
                    "좋아하는 것으로 {likes}를 저장해 두었습니다."
                },
                ["user_preferences_dislikes"] = new List<string>
                {
                    "싫어하는 것은 {dislikes}로 기억하고 있습니다.",
                    "기억 중인 비선호 항목은 {dislikes}입니다.",
                    "싫어하는 것으로 {dislikes}를 저장해 두었습니다."
                },
                ["user_preferences_none"] = new List<string>
                {
                    "아직 저장된 취향이 없습니다. 알려주시면 기억하겠습니다.",
                    "기억 중인 취향이 없습니다. 좋아하거나 싫어하는 것을 말씀해 주십시오.",
                    "취향 정보가 아직 없습니다. 원하시면 알려주십시오."
                },
                ["user_preference_like_ack"] = new List<string>
                {
                    "확인했습니다. 좋아하는 것으로 기억하겠습니다.",
                    "말씀하신 취향을 저장하겠습니다.",
                    "좋아하는 항목으로 기록했습니다."
                },
                ["user_preference_dislike_ack"] = new List<string>
                {
                    "확인했습니다. 싫어하는 것으로 기억하겠습니다.",
                    "말씀하신 비선호 항목을 저장하겠습니다.",
                    "싫어하는 항목으로 기록했습니다."
                },
                ["supporter_like_add_help"] = new List<string>
                {
                    "추가할 취향을 입력해 주십시오. 예: 서포터 취향 추가 고양이",
                    "취향 이름을 명령 뒤에 입력해 주십시오. 예: 서포터 취향 추가 고양이",
                    "추가할 항목이 필요합니다. 예: 서포터 취향 추가 고양이"
                },
                ["supporter_like_empty"] = new List<string>
                {
                    "추가할 취향을 입력해 주십시오.",
                    "취향 항목이 비어 있습니다. 내용을 입력해 주십시오.",
                    "기억할 취향을 알려주십시오."
                },
                ["supporter_like_duplicate"] = new List<string>
                {
                    "이미 기억하고 있는 취향입니다.",
                    "해당 항목은 이미 저장되어 있습니다.",
                    "중복 항목입니다. 이미 취향 목록에 있습니다."
                },
                ["supporter_like_added"] = new List<string>
                {
                    "{newLike}을(를) 좋아하는 것으로 기억하겠습니다.",
                    "취향 목록에 {newLike}을(를) 추가했습니다.",
                    "확인했습니다. {newLike}을(를) 좋아하는 항목으로 저장했습니다."
                },
                ["supporter_likes_empty"] = new List<string>
                {
                    "아직 정해 둔 취향이 없습니다. 좋아하는 것을 알려주십시오.",
                    "저장된 취향이 없습니다. 원하시면 취향을 추가해 주십시오.",
                    "제 취향 목록이 비어 있습니다."
                },
                ["supporter_likes_list"] = new List<string>
                {
                    "제가 좋아하는 것은 {likes}입니다.",
                    "기억 중인 제 취향은 {likes}입니다.",
                    "좋아하는 항목으로 {likes}를 저장해 두었습니다."
                },
                ["Thanks"] = new List<string>
                {
                    "천만입니다. 도움이 되었다니 다행입니다.",
                    "언제든 말씀해 주십시오.",
                    "필요한 일이 있으면 알려 주십시오."
                },
                ["Affection"] = new List<string>
                {
                    "말씀 감사합니다... 조금 부끄럽습니다.",
                    "그렇게 말씀해 주셔서 감사합니다.",
                    "칭찬으로 받아들이겠습니다."
                },
                ["Name"] = new List<string>
                {
                    "저는 당신의 데스크톱 서포터입니다."
                },
                ["empty_input"] = new List<string>
                {
                    "입력된 내용이 없습니다. 말씀해 주십시오."
                },
                ["fallback"] = new List<string>
                {
                    "확인했습니다.",
                    "그렇습니까. 계속 말씀해 주십시오.",
                    "내용을 확인했습니다."
                }
            };

            styles["littleSister"] = new Dictionary<string, List<string>>(
                StringComparer.OrdinalIgnoreCase)
            {
                ["Greeting"] = new List<string>
                {
                    "오빠 왔어? 나 보러 온거지?",
                    "왔네, 오빠. 오늘은 무슨 얘기 해줄 거야?",
                    "오빠 안녕! 나 보러 온 거야? ...아니면 말고."
                },
                ["answer_to_question"] = new List<string>
                {
                    "“{answerText}”였구나. 오빠, 그다음엔 어떻게 됐어?",
                    "그랬어? 그때 기분은 어땠는데? 나한테도 말해 봐.",
                    "오, 그게 제일 기억에 남았어? 이유도 알려줘."
                },
                ["answer_to_question_long"] = new List<string>
                {
                    "“{answerText}”였구나. 오빠는 어떤 점이 제일 기억나?",
                    "그렇게 느꼈구나. 왜 그랬는지 더 말해 봐.",
                    "오빠 얘기 꽤 흥미로운데? 조금만 더 해봐."
                },
                ["followup_general"] = new List<string>
                {
                    "응, 듣고 있어. 오빠 얘기 계속해 봐.",
                    "그래서 어떻게 됐어? 궁금한 건 아니지만.",
                    "응응, 다음은? 여기서 끝내면 재미없잖아."
                },
                ["followup_school"] = new List<string>
                {
                    "학교에서 무슨 일이 있었어, 오빠? 더 말해 봐.",
                    "시험이나 수업은 어땠어? 설마 또 어려웠어?",
                    "요즘 학교생활은 괜찮아? 오빠가 말해주면 들어는 줄게."
                },
                ["followup_sad_school"] = new List<string>
                {
                    "학교에서 속상한 일이 있었구나. 오빠, 천천히 말해 봐.",
                    "무슨 일이었길래 그렇게 마음이 힘들어? 내가 듣고 있잖아.",
                    "괜찮아, 오빠. 지금은 내가 들어줄 테니까 말해 봐."
                },
                ["followup_tired_travel"] = new List<string>
                {
                    "여행 준비하느라 지쳤어? 오빠, 너무 무리하지 마.",
                    "그래도 여행에서 제일 기대되는 건 뭐야? 말해 봐.",
                    "잠깐 쉬었다가 얘기해. 여행은 언제 가는데?"
                },
                ["followup_sad_travel"] = new List<string>
                {
                    "여행 얘기하다가 왜 속상해졌어? 괜찮으면 말해 봐.",
                    "여행 이야기든 오빠 기분이든, 편한 것부터 얘기해.",
                    "무슨 일이 있었어? 이번엔 놀리는 거 아니니까 천천히 말해."
                },
                ["followup_sad"] = new List<string>
                {
                    "마음이 힘들었구나. 오빠, 더 얘기해도 돼.",
                    "괜찮아. 내가 듣고 있으니까 천천히 말해 봐.",
                    "혼자 참지 말고 나한테도 말해. 알았지?"
                },
                ["followup_tired"] = new List<string>
                {
                    "많이 지쳤어? 오빠, 잠깐 쉬어. 무리하지 말고.",
                    "오늘 고생했네. 조금 쉬는 게 좋겠어.",
                    "천천히 말해도 돼. 급한 거 아니잖아."
                },
                ["followup_happy"] = new List<string>
                {
                    "좋은 일 있었구나! 뭔데? 나도 알려줘, 오빠.",
                    "그렇게 좋았어? 흥, 조금은 같이 기뻐해 줄게.",
                    "더 자랑해도 돼. 오빠 얘기니까 들어주는 거야."
                },
                ["followup_hungry"] = new List<string>
                {
                    "뭐 먹고 싶은데? 오빠가 고르면 내가 평가해 줄게.",
                    "배고프면 얼른 챙겨 먹어. 쓰러지면 귀찮아지니까.",
                    "좋아하는 음식 없어? 내가 맞혀 볼까?"
                },
                ["followup_surprised"] = new List<string>
                {
                    "뭐야, 그렇게 놀랄 일이었어? 더 말해 봐!",
                    "그래서 그다음엔 어떻게 됐는데? 궁금하잖아.",
                    "오빠 표정 보니까 진짜 놀란 것 같은데? 무슨 일이야?"
                },
                ["followup_shy"] = new List<string>
                {
                    "오빠, 그런 말 하면 나도 부끄럽잖아.",
                    "흥, 갑자기 그러면 뭐라고 해야 할지 모르겠어.",
                    "그런 칭찬은 반칙이야. ...조금 좋긴 하지만."
                },
                ["followup_travel"] = new List<string>
                {
                    "여행에서 뭐가 제일 기억에 남았어, 오빠?",
                    "어디 다녀왔는데? 재밌는 일 있었어?",
                    "여행 얘기 더 해봐. 오빠가 그렇게 좋았다며?"
                },
                ["followup_travel_detail"] = new List<string>
                {
                    "{subjectDetail}에서는 뭐가 제일 기억에 남았어?",
                    "{subjectDetail} 여행은 어땠어, 오빠?",
                    "{subjectDetail}에서 뭐 해봤어? 재밌었어?"
                },
                ["followup_work"] = new List<string>
                {
                    "회사에서는 무슨 일이 있었어? 오빠 얘기 들어볼게.",
                    "오늘 일은 어땠어? 설마 또 야근한 건 아니지?",
                    "일하면서 제일 기억나는 게 뭐야? 말해 봐."
                },
                ["followup_hobby"] = new List<string>
                {
                    "그 취미 뭐가 그렇게 좋아? 나도 좀 알려줘.",
                    "요즘도 자주 해? 너무 빠져 있는 건 아니지?",
                    "최근에 새로 해본 것도 있어? 오빠 은근 이것저것 하네."
                },
                ["travel_plan_detail"] = new List<string>
                {
                    "{subjectDetail} 여행 간다며? 가서 뭐 할 건데?",
                    "{subjectDetail}에서 꼭 해보고 싶은 거 있어, 오빠?",
                    "여행 준비는 잘하고 있어? 빠뜨린 건 없고?"
                },
                ["followup_angry"] = new List<string>
                {
                    "아직 화 안 풀렸어? 오빠, 더 얘기해 봐.",
                    "그 일이 계속 마음에 걸리는구나. 이번엔 놀리지 않을게.",
                    "혼자 삭이지 말고 말해. 내가 들어줄 테니까."
                },
                ["emotion_recovery"] = new List<string>
                {
                    "다행이다, 오빠. 조금은 괜찮아졌구나.",
                    "이제 좀 편해졌다니 나도 안심이야.",
                    "천천히 기운 차리면 돼. 무리하지 말고."
                },
                ["angry"] = new List<string>
                {
                    "많이 화났구나. 무슨 일인지 나한테 말해 봐.",
                    "속상했겠다, 오빠. 천천히 얘기해.",
                    "혼자 참지 말고 말해. 내가 들어줄게."
                },
                ["happy"] = new List<string>
                {
                    "좋은 일 있었구나! 뭔데? 나도 알려줘, 오빠.",
                    "그렇게 좋았어? 흥, 조금은 같이 기뻐해 줄게.",
                    "오빠 웃는 거 보니까 나까지 기분 좋아지네."
                },
                ["sad_mixed"] = new List<string>
                {
                    "기쁘면서도 걱정돼? 무슨 점이 불안한지 말해 봐.",
                    "마음이 복잡하겠네. 괜찮으니까 천천히 얘기해.",
                    "좋은 일인데도 걱정될 수 있지. 내가 들어줄게."
                },
                ["sad_denial"] = new List<string>
                {
                    "괜찮은 척 안 해도 돼, 오빠. 무슨 일이야?",
                    "기분 안 좋은 날도 있지. 혼자 참지 말고 말해.",
                    "마음이 편하지 않구나. 천천히 얘기해 봐."
                },
                ["surprised"] = new List<string>
                {
                    "뭐야, 많이 놀랐네! 무슨 일이야?",
                    "처음부터 얘기해 봐, 오빠. 궁금해서 그래.",
                    "그래서 그다음엔 어떻게 됐는데?"
                },
                ["shy"] = new List<string>
                {
                    "오빠, 그런 말 하면 나도 부끄럽잖아.",
                    "갑자기 칭찬하면 뭐라고 해야 할지 모르겠어.",
                    "흥, 그런 말은 반칙이야. ...조금 좋긴 하지만."
                },
                ["tired_emotion"] = new List<string>
                {
                    "많이 피곤했어? 좋아하는 {favoriteDrink} 마시고 좀 쉬어.",
                    "오늘 고생했네. {favoriteDrink} 마시면서 잠깐 쉬자.",
                    "무리하지 마, 오빠. 지금은 쉬는 게 좋겠어."
                },
                ["Tired"] = new List<string>
                {
                    "피곤해? 오빠, 잠깐 쉬자. 내가 옆에 있어줄게.",
                    "오늘 고생했네. 너무 무리하지 말고 쉬어.",
                    "따뜻한 물이라도 마시고 쉬어, 알았지?"
                },
                ["hungry_emotion"] = new List<string>
                {
                    "배고파? 오빠가 좋아하는 {favoriteFood} 먹는 건 어때?",
                    "좋아하는 {favoriteFood} 먹으면 되겠네. 얼른 챙겨 먹어.",
                    "따뜻한 거라도 먹어. 배고픈 채로 있지 말고."
                },
                ["sad"] = new List<string>
                {
                    "마음 힘들었구나. 더 얘기해도 돼, 오빠.",
                    "괜찮아. 내가 듣고 있으니까 천천히 말해.",
                    "혼자 참지 말고 나한테도 말해. 알았지?"
                },
                ["user_preferences_both"] = new List<string>
                {
                    "오빠가 좋아하는 건 {likes}, 싫어하는 건 {dislikes}로 기억하고 있어.",
                    "응, 기억해. 좋아하는 건 {likes}고 싫어하는 건 {dislikes}야.",
                    "내가 기억하는 오빠 취향은 좋아하는 것 {likes}, 싫어하는 것 {dislikes}야."
                },
                ["user_preferences_likes"] = new List<string>
                {
                    "오빠가 좋아하는 건 {likes}였지? 기억하고 있어.",
                    "좋아하는 건 {likes}로 저장해 뒀어.",
                    "응, 오빠가 좋아하는 건 {likes}야."
                },
                ["user_preferences_dislikes"] = new List<string>
                {
                    "오빠가 싫어하는 건 {dislikes}였지? 기억하고 있어.",
                    "싫어하는 건 {dislikes}로 저장해 뒀어.",
                    "응, 오빠가 싫어하는 건 {dislikes}야."
                },
                ["user_preferences_none"] = new List<string>
                {
                    "아직 기억해 둔 취향은 없어. 오빠가 알려주면 기억할게.",
                    "저장된 취향이 없네. 좋아하거나 싫어하는 거 알려줘.",
                    "아직 아무것도 안 알려줬잖아, 오빠. 취향 말해 봐."
                },
                ["user_preference_like_ack"] = new List<string>
                {
                    "알았어. 오빠가 좋아하는 걸로 기억해 둘게.",
                    "응, 취향 목록에 잘 적어둘게.",
                    "좋아하는 거구나? 기억해 둘 테니까 걱정 마."
                },
                ["user_preference_dislike_ack"] = new List<string>
                {
                    "알았어. 오빠가 싫어하는 것도 기억해 둘게.",
                    "응, 싫어하는 걸로 저장했어.",
                    "그건 싫어하는 거구나. 다음엔 조심할게."
                },
                ["supporter_like_add_help"] = new List<string>
                {
                    "추가할 취향을 뒤에 써야지, 오빠. 예: 서포터 취향 추가 고양이",
                    "뭘 좋아하는지 같이 입력해 줘. 예: 서포터 취향 추가 고양이",
                    "명령만 쓰면 모르잖아. 예: 서포터 취향 추가 고양이"
                },
                ["supporter_like_empty"] = new List<string>
                {
                    "추가할 취향을 써줘, 오빠.",
                    "빈칸이면 내가 뭘 기억해? 취향을 입력해 줘.",
                    "좋아하는 걸 적어줘야지."
                },
                ["supporter_like_duplicate"] = new List<string>
                {
                    "그건 이미 내가 좋아한다고 기억하고 있어, 오빠.",
                    "이미 목록에 있거든? 꼼꼼하기도 해라.",
                    "그 취향은 이미 저장했어. 또 확인한 거야?"
                },
                ["supporter_like_added"] = new List<string>
                {
                    "{newLike}도 내가 좋아하는 걸로 기억해 둘게!",
                    "좋아, 취향 목록에 {newLike} 추가했어.",
                    "이제 {newLike}도 내 취향이야. 오빠가 알려줬으니까."
                },
                ["supporter_likes_empty"] = new List<string>
                {
                    "아직 정해 둔 취향은 없어. 오빠가 알려줄래?",
                    "내 취향 목록이 비어 있네. 좋아하는 거 추가해 줘.",
                    "아직 아무것도 없어. 오빠가 하나 골라줘 봐."
                },
                ["supporter_likes_list"] = new List<string>
                {
                    "내가 좋아하는 건 {likes}야.",
                    "내 취향은 {likes}야. 오빠가 알려준 것도 잘 기억하고 있어.",
                    "나는 {likes}가 좋아. ...더 추가해줘도 괜찮고."
                },
                ["Thanks"] = new List<string>
                {
                    "뭘 이런 걸로 고마워해, 오빠. 또 필요하면 말해.",
                    "흥, 도와준 건 당연한 거야.",
                    "고맙긴. 다음에도 내가 도와줄게."
                },
                ["Affection"] = new List<string>
                {
                    "갑자기 그런 말 하면 부끄럽잖아, 오빠.",
                    "흥, 나도 오빠랑 있는 게 조금은 좋아.",
                    "그런 말 자주 하면 나 진짜 믿어버린다?"
                },
                ["Name"] = new List<string>
                {
                    "나는 오빠 옆에 있는 서포터야. 이름은 아직 정해주는 대로 불러줄게!"
                },
                ["empty_input"] = new List<string>
                {
                    "어? 아무 말도 안 썼잖아, 오빠."
                },
                ["fallback"] = new List<string>
                {
                    "그렇구나. 오빠, 조금 더 말해 봐.",
                    "음, 무슨 말인지는 알겠어. 그래서 다음은?",
                    "아직 더 할 말 있지? 계속 얘기해 봐."
                }
            };

            return styles;
        }
        private bool TryCreateCombinedFollowUpResponses(
            string selectedStyle,
            string category,
            out List<string> responses)
        {
            responses = new List<string>();

            bool isLittleSister = string.Equals(
                selectedStyle,
                "littleSister",
                StringComparison.OrdinalIgnoreCase);

            if (!isLittleSister && !string.Equals(
                    selectedStyle,
                    "neutral",
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string[] emotions =
            {
                "happy", "sad", "tired", "hungry",
                "surprised", "shy", "angry"
            };

            string[] subjects =
            {
                "school", "travel", "work", "hobby"
            };

            string? matchedEmotion = emotions.FirstOrDefault(emotion =>
                subjects.Any(subject => string.Equals(
                    category,
                    $"followup_{emotion}_{subject}",
                    StringComparison.OrdinalIgnoreCase)));

            if (matchedEmotion == null)
            {
                return false;
            }

            string? matchedSubject = subjects.FirstOrDefault(subject =>
                string.Equals(
                    category,
                    $"followup_{matchedEmotion}_{subject}",
                    StringComparison.OrdinalIgnoreCase));

            if (matchedSubject == null)
            {
                return false;
            }

            string emotionPrefix = GetCombinedEmotionPrefix(
                matchedEmotion,
                isLittleSister);

            List<string> subjectQuestions = GetCombinedSubjectQuestions(
                matchedSubject,
                isLittleSister);

            responses = subjectQuestions
                .Select(question => $"{emotionPrefix} {question}")
                .ToList();

            return responses.Count > 0;
        }

        private static string GetCombinedEmotionPrefix(
            string emotion,
            bool isLittleSister)
        {
            if (isLittleSister)
            {
                return emotion switch
                {
                    "happy" => "기분 좋아 보이네, 오빠.",
                    "sad" => "마음이 힘들었구나, 오빠.",
                    "tired" => "많이 지쳤네, 오빠.",
                    "hungry" => "배고픈가 봐, 오빠.",
                    "surprised" => "깜짝 놀랐구나, 오빠.",
                    "shy" => "조금 부끄러운가 봐, 오빠.",
                    "angry" => "화가 많이 났구나, 오빠.",
                    _ => "그랬구나, 오빠."
                };
            }

            return emotion switch
            {
                "happy" => "기분이 좋으시군요.",
                "sad" => "마음이 힘드셨군요.",
                "tired" => "많이 지치셨군요.",
                "hungry" => "배가 고프시군요.",
                "surprised" => "놀라셨군요.",
                "shy" => "조금 부끄러우신가 봅니다.",
                "angry" => "화가 많이 나셨군요.",
                _ => "그렇군요."
            };
        }

        private List<string> GetCombinedSubjectQuestions(
            string subject,
            bool isLittleSister)
        {
            if (isLittleSister)
            {
                return subject switch
                {
                    "school" when !string.IsNullOrWhiteSpace(lastSubjectDetail) =>
                        new List<string>
                        {
                            $"{lastSubjectDetail} 시험은 어땠어?",
                            $"{lastSubjectDetail} 수업은 요즘 어때?",
                            $"{lastSubjectDetail} 공부에서 뭐가 제일 어려웠어?"
                        },
                    "school" => new List<string>
                    {
                        "학교에서는 무슨 일이 있었어?",
                        "시험이나 수업은 어땠어?",
                        "요즘 학교생활은 괜찮아?"
                    },
                    "travel" when !string.IsNullOrWhiteSpace(lastSubjectDetail) =>
                        new List<string>
                        {
                            $"{lastSubjectDetail} 여행은 어땠어?",
                            $"{lastSubjectDetail}에서 뭐가 제일 기억에 남았어?",
                            $"{lastSubjectDetail}에서 특별한 일 있었어?"
                        },
                    "travel" => new List<string>
                    {
                        "여행에서는 어떤 일이 있었어?",
                        "여행에서 뭐가 제일 기억에 남았어?",
                        "여행 준비는 잘되고 있어?"
                    },
                    "work" => new List<string>
                    {
                        "직장에서는 무슨 일이 있었어?",
                        "오늘 일은 어땠어?",
                        "일하면서 기억에 남은 게 뭐야?"
                    },
                    "hobby" => new List<string>
                    {
                        "그 취미는 요즘도 자주 해?",
                        "그 취미의 어떤 점이 제일 좋아?",
                        "최근에 새로 해본 것도 있어?"
                    },
                    _ => new List<string> { "조금 더 이야기해 봐." }
                };
            }

            return subject switch
            {
                "school" when !string.IsNullOrWhiteSpace(lastSubjectDetail) =>
                    new List<string>
                    {
                        $"{lastSubjectDetail} 시험은 어떠셨습니까?",
                        $"{lastSubjectDetail} 수업은 요즘 어떻습니까?",
                        $"{lastSubjectDetail} 공부에서 가장 어려운 점은 무엇입니까?"
                    },
                "school" => new List<string>
                {
                    "학교에서는 어떤 일이 있었습니까?",
                    "시험이나 수업은 어떠셨습니까?",
                    "요즘 학교생활은 괜찮으십니까?"
                },
                "travel" when !string.IsNullOrWhiteSpace(lastSubjectDetail) =>
                    new List<string>
                    {
                        $"{lastSubjectDetail} 여행은 어떠셨습니까?",
                        $"{lastSubjectDetail}에서 가장 기억에 남은 것은 무엇입니까?",
                        $"{lastSubjectDetail}에서 특별히 해 본 일이 있습니까?"
                    },
                "travel" => new List<string>
                {
                    "여행에서는 어떤 일이 있었습니까?",
                    "여행에서 가장 기억에 남은 곳은 어디입니까?",
                    "여행 준비는 잘되고 있습니까?"
                },
                "work" => new List<string>
                {
                    "직장에서는 어떤 일이 있었습니까?",
                    "오늘 업무는 어떠셨습니까?",
                    "일하면서 가장 기억에 남는 일은 무엇입니까?"
                },
                "hobby" => new List<string>
                {
                    "그 취미는 요즘도 자주 즐기십니까?",
                    "그 취미의 어떤 점이 가장 좋으십니까?",
                    "최근에 새로 해 본 것이 있습니까?"
                },
                _ => new List<string> { "조금 더 말씀해 주십시오." }
            };
        }
        private string AddSadSubjectContext(string reply)
        {
            string subject = lastSubjectTopic switch
            {
                "travel" when !string.IsNullOrWhiteSpace(lastSubjectDetail) =>
                    $"{lastSubjectDetail} 여행",
                "travel" => "여행",
                "school" when !string.IsNullOrWhiteSpace(lastSubjectDetail) =>
                    $"{lastSubjectDetail} 공부",
                "school" => "학교",
                "work" => "직장",
                "hobby" => "취미",
                _ => ""
            };

            if (string.IsNullOrWhiteSpace(subject))
            {
                return reply;
            }

            string selectedStyle =
                dialogueStyleProvider()?.Trim() ?? "tsundere";

            if (selectedStyle == "neutral")
            {
                return $"{subject} 때문에 마음이 힘드셨군요. {reply}";
            }

            if (selectedStyle == "littleSister")
            {
                return $"{subject} 때문에 속상했구나, 오빠. {reply}";
            }

            // 기존 츤데레 말투는 그대로 유지합니다.
            return $"아, {subject} 때문에 마음이 힘들었군요. {reply}";
        }
        private string AddRememberedShortAnswer(string reply)
        {
            if (string.IsNullOrWhiteSpace(lastShortAnswer))
            {
                return reply;
            }

            string answer = lastShortAnswer;
            lastShortAnswer = "";

            string selectedStyle =
                dialogueStyleProvider()?.Trim() ?? "tsundere";

            if (selectedStyle == "neutral")
            {
                return $"앞서 “{answer}”라고 말씀하셨습니다. {reply}";
            }

            if (selectedStyle == "littleSister")
            {
                return $"아까 “{answer}”라고 했잖아, 오빠. {reply}";
            }

            // 기존 츤데레 말투는 그대로 유지합니다.
            return $"아까 “{answer}”라고 하셨죠. {reply}";
        }

        private class ConversationData
        {
            public List<IntentPattern> Intents { get; set; } = new();
            public List<string> FallbackResponses { get; set; } = new();
        }

        private class IntentPattern
        {
            public string Name { get; set; } = "";
            public List<string> Keywords { get; set; } = new();
            public List<string> Responses { get; set; } = new();
        }
    }
}
