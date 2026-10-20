using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Nanika.Services;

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
        private readonly Dictionary<string, Dictionary<string, List<string>>> styleResponses = CreateStyleResponses();
        public FreeConversationEngine(PreferenceMemory preferenceMemory, List<string> nanikaLikes, Func<string>? dialogueStyleProvider = null)
        {
            this.preferenceMemory = preferenceMemory;
            this.nanikaLikes = nanikaLikes;
            this.dialogueStyleProvider = dialogueStyleProvider ?? (() => "tsundere");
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
                return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.001"), DialogueCatalog.Text("conversation.GenerateReply.002"), DialogueCatalog.Text("conversation.GenerateReply.003") }, "emotion_recovery");
            }

            // 짧은 후속 표현이면 직전 대화 주제에 맞춰 답합니다.
            string? followUpReply = TryGetFollowUpReply(normalizedMessage);
            if (followUpReply != null)
            {
                return AddRememberedShortAnswer(followUpReply);
            }

            lastShortAnswer = "";
            string? answerReply = TryGetAnswerReply(userMessage, normalizedMessage);
            if (answerReply != null)
            {
                return answerReply;
            }

            // 새로운 주제를 기억해 다음 메시지의 맥락으로 활용합니다.
            RememberConversationTopic(normalizedMessage);
            RememberSubjectTopic(normalizedMessage);
            // 부정적인 감정 표현은 행복 키워드보다 먼저 처리합니다.
            bool deniesHappiness = normalizedMessage.Contains("행복하지") || normalizedMessage.Contains("행복하진") || normalizedMessage.Contains("행복하지는") || normalizedMessage.Contains("기쁘지") || normalizedMessage.Contains("기쁘진") || normalizedMessage.Contains("기쁘지는") || normalizedMessage.Contains("기뻐하지") || normalizedMessage.Contains("신나지") || normalizedMessage.Contains("즐겁지") || normalizedMessage.Contains("뿌듯하지") || normalizedMessage.Contains("보람이없") || normalizedMessage.Contains("보람없") || normalizedMessage.Contains("성취감이없") || normalizedMessage.Contains("자랑스럽지않");
            if (deniesHappiness)
            {
                var sadReplies = new[]
                {
                    DialogueCatalog.Text("conversation.GenerateReply.004"),
                    DialogueCatalog.Text("conversation.GenerateReply.005"),
                    DialogueCatalog.Text("conversation.GenerateReply.006")
                };
                return Pick(sadReplies.ToList(), "sad_denial");
            }

            // 1. 기억하고 있는 취향을 물어보면 알려줍니다.
            if (normalizedMessage.Contains("내취향") || normalizedMessage.Contains("내가좋아") || normalizedMessage.Contains("내가싫어") || normalizedMessage.Contains("내가뭘좋아") || normalizedMessage.Contains("기억하고있") || normalizedMessage.Contains("기억해"))
            {
                if (preferenceMemory.Likes.Count > 0 && preferenceMemory.Dislikes.Count > 0)
                {
                    string likes = string.Join(", ", preferenceMemory.Likes);
                    string dislikes = string.Join(", ", preferenceMemory.Dislikes);
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.056") }, "user_preferences_both").Replace("{likes}", likes).Replace("{dislikes}", dislikes);
                }

                if (preferenceMemory.Likes.Count > 0)
                {
                    string likes = string.Join(", ", preferenceMemory.Likes);
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.057") }, "user_preferences_likes").Replace("{likes}", likes);
                }

                if (preferenceMemory.Dislikes.Count > 0)
                {
                    string dislikes = string.Join(", ", preferenceMemory.Dislikes);
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.058") }, "user_preferences_dislikes").Replace("{dislikes}", dislikes);
                }

                return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.007") }, "user_preferences_none");
            }

            // 2. 취향을 새로 알려 주면 기존처럼 반응합니다.
            if (normalizedMessage.Contains("좋아해") || normalizedMessage.Contains("좋아해요") || normalizedMessage.Contains("좋아한다") || normalizedMessage.Contains("좋아합니다"))
            {
                return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.008") }, "user_preference_like_ack");
            }

            if (normalizedMessage.Contains("싫어해") || normalizedMessage.Contains("싫어해요") || normalizedMessage.Contains("싫어한다") || normalizedMessage.Contains("싫어합니다"))
            {
                return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.009") }, "user_preference_dislike_ack");
            }

            if (IsAngryMessage(normalizedMessage))
            {
                return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.010"), DialogueCatalog.Text("conversation.GenerateReply.011"), DialogueCatalog.Text("conversation.GenerateReply.012") }, "angry");
            }

            // 3. 기쁜 소식에는 새침하게 관심을 보입니다.
            bool isHappy = normalizedMessage.Contains("행복") || normalizedMessage.Contains("기뻐") || normalizedMessage.Contains("신나") || normalizedMessage.Contains("보람") || normalizedMessage.Contains("성취감") || normalizedMessage.Contains("자랑스럽") || normalizedMessage.Contains("즐거워") || normalizedMessage.Contains("기분좋") || normalizedMessage.Contains("뿌듯") || normalizedMessage.Contains("좋은일이있");
            if (isHappy)
            {
                var happyReplies = new[]
                {
                    DialogueCatalog.Text("conversation.GenerateReply.013"),
                    DialogueCatalog.Text("conversation.GenerateReply.014"),
                    DialogueCatalog.Text("conversation.GenerateReply.015")
                };
                return Pick(happyReplies.ToList(), "happy");
            }

            // 4. 놀라거나 당황한 말에는 함께 반응합니다.
            bool isSurprised = normalizedMessage.Contains("깜짝") || normalizedMessage.Contains("놀랐") || normalizedMessage.Contains("말도안돼") || normalizedMessage.Contains("헐") || normalizedMessage.Contains("대박");
            if (isSurprised)
            {
                var surprisedReplies = new[]
                {
                    DialogueCatalog.Text("conversation.GenerateReply.016"),
                    DialogueCatalog.Text("conversation.GenerateReply.017"),
                    DialogueCatalog.Text("conversation.GenerateReply.018")
                };
                return Pick(surprisedReplies.ToList(), "surprised");
            }

            // 5. 부끄럽거나 설레는 말에는 쑥스러워합니다.
            bool isShy = normalizedMessage.Contains("부끄") || normalizedMessage.Contains("쑥스") || normalizedMessage.Contains("설레");
            if (isShy)
            {
                var shyReplies = new[]
                {
                    DialogueCatalog.Text("conversation.GenerateReply.019"),
                    DialogueCatalog.Text("conversation.GenerateReply.020"),
                    DialogueCatalog.Text("conversation.GenerateReply.021")
                };
                return Pick(shyReplies.ToList(), "shy");
            }

            // 6. 사용자가 피곤하거나 힘들다고 하면 좋아하는 음료를 활용합니다.
            bool isTired = normalizedMessage.Contains("피곤") || normalizedMessage.Contains("힘들") || normalizedMessage.Contains("지쳤") || normalizedMessage.Contains("졸려") || normalizedMessage.Contains("스트레스") || normalizedMessage.Contains("쉬고싶");
            if (isTired)
            {
                string? favoriteDrink = preferenceMemory.Likes.FirstOrDefault(item => item.Contains("홍차") || item.Contains("녹차") || item.Contains("커피") || item.Contains("차"));
                if (!string.IsNullOrWhiteSpace(favoriteDrink))
                {
                    bool disliked = preferenceMemory.Dislikes.Any(item => string.Equals(item, favoriteDrink, StringComparison.OrdinalIgnoreCase));
                    if (!disliked)
                    {
                        var replies = new[]
                        {
                            DialogueCatalog.Text("conversation.GenerateReply.022", favoriteDrink),
                            DialogueCatalog.Text("conversation.GenerateReply.023", favoriteDrink),
                            DialogueCatalog.Text("conversation.GenerateReply.024", favoriteDrink)
                        };
                        return Pick(replies.ToList(), "tired_emotion").Replace("{favoriteDrink}", favoriteDrink);
                    }
                }

                var comfortReplies = new[]
                {
                    DialogueCatalog.Text("conversation.GenerateReply.025"),
                    DialogueCatalog.Text("conversation.GenerateReply.026"),
                    DialogueCatalog.Text("conversation.GenerateReply.027")
                };
                return Pick(comfortReplies.ToList(), "tired_emotion");
            }

            // 7. 배고프다고 하면 좋아하는 음식 취향을 활용합니다.
            bool isHungry = normalizedMessage.Contains("배고파") || normalizedMessage.Contains("배고프다") || normalizedMessage.Contains("뭐먹지") || normalizedMessage.Contains("뭐먹을까") || normalizedMessage.Contains("먹을거추천");
            if (isHungry)
            {
                string? favoriteFood = preferenceMemory.Likes.FirstOrDefault(item => item.Contains("밥") || item.Contains("빵") || item.Contains("라면") || item.Contains("피자") || item.Contains("치킨") || item.Contains("초밥") || item.Contains("떡볶이") || item.Contains("초콜릿") || item.Contains("아이스크림"));
                if (!string.IsNullOrWhiteSpace(favoriteFood))
                {
                    bool disliked = preferenceMemory.Dislikes.Any(item => string.Equals(item, favoriteFood, StringComparison.OrdinalIgnoreCase));
                    if (!disliked)
                    {
                        var foodReplies = new[]
                        {
                            DialogueCatalog.Text("conversation.GenerateReply.028", favoriteFood),
                            DialogueCatalog.Text("conversation.GenerateReply.029", favoriteFood),
                            DialogueCatalog.Text("conversation.GenerateReply.030", favoriteFood)
                        };
                        return Pick(foodReplies.ToList(), "hungry_emotion").Replace("{favoriteFood}", favoriteFood);
                    }
                }

                return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.031") }, "hungry_emotion");
            }

            // 8. 우울하거나 기분이 좋지 않을 때 좋아하는 음악을 활용합니다.
            bool isSad = normalizedMessage.Contains("우울") || normalizedMessage.Contains("슬퍼") || normalizedMessage.Contains("슬펐") || normalizedMessage.Contains("속상") || normalizedMessage.Contains("어렵") || normalizedMessage.Contains("어려워") || normalizedMessage.Contains("어려웠") || normalizedMessage.Contains("막막") || normalizedMessage.Contains("기분이안좋") || normalizedMessage.Contains("기분안좋");
            if (isSad)
            {
                string? favoriteMusic = preferenceMemory.Likes.FirstOrDefault(item => item.Contains("음악") || item.Contains("노래") || item.Contains("팝송") || item.Contains("클래식") || item.Contains("재즈") || item.Contains("케이팝") || item.Contains("K-pop"));
                if (!string.IsNullOrWhiteSpace(favoriteMusic))
                {
                    var musicReplies = new[]
                    {
                        DialogueCatalog.Text("conversation.GenerateReply.032", favoriteMusic),
                        DialogueCatalog.Text("conversation.GenerateReply.033", favoriteMusic),
                        DialogueCatalog.Text("conversation.GenerateReply.034", favoriteMusic)
                    };
                    return AddSadSubjectContext(Pick(musicReplies.ToList(), "sad").Replace("{favoriteMusic}", favoriteMusic));
                }

                var sadReplies = new[]
                {
                    DialogueCatalog.Text("conversation.GenerateReply.035"),
                    DialogueCatalog.Text("conversation.GenerateReply.036"),
                    DialogueCatalog.Text("conversation.GenerateReply.037")
                };
                return AddSadSubjectContext(Pick(sadReplies.ToList(), "sad"));
            }

            // 9. 여행 화제와 세부 정보를 활용합니다.
            bool isPastTravel = normalizedMessage.Contains("다녀왔") || normalizedMessage.Contains("다녀온") || normalizedMessage.Contains("갔다왔") || normalizedMessage.Contains("갔어") || normalizedMessage.Contains("갔었");
            bool isPlannedTravel = normalizedMessage.Contains("가고싶") || normalizedMessage.Contains("가보고싶") || normalizedMessage.Contains("갈거") || normalizedMessage.Contains("갈예정") || normalizedMessage.Contains("가려") || normalizedMessage.Contains("갈까") || normalizedMessage.Contains("떠나고싶") || normalizedMessage.Contains("여행준비");
            bool isTravelContext = lastSubjectTopic == "travel" || normalizedMessage.Contains("여행") || normalizedMessage.Contains("놀러");
            if (isTravelContext && !string.IsNullOrWhiteSpace(lastSubjectDetail))
            {
                if (isPastTravel)
                {
                    return Pick("followup_travel_detail").Replace("{subjectDetail}", lastSubjectDetail);
                }

                if (isPlannedTravel)
                {
                    return Pick("travel_plan_detail").Replace("{subjectDetail}", lastSubjectDetail);
                }
            }

            // 10. 기존 JSON 대화 의도 검색을 유지합니다.
            var matchedIntent = intents.FirstOrDefault(intent => intent.Keywords.Any(keyword => !string.IsNullOrWhiteSpace(keyword) && message.Contains(keyword, StringComparison.OrdinalIgnoreCase)));
            if (matchedIntent != null && matchedIntent.Responses.Count > 0)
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
            if (string.IsNullOrWhiteSpace(emotion) || emotion.Equals("Neutral", StringComparison.OrdinalIgnoreCase) || emotion.Equals("Normal", StringComparison.OrdinalIgnoreCase))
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
            if (normalizedMessage.Contains("내취향") || normalizedMessage.Contains("내가좋아") || normalizedMessage.Contains("내가싫어") || normalizedMessage.Contains("기억해") || normalizedMessage.Contains("좋아해") || normalizedMessage.Contains("싫어해"))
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
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.038"), DialogueCatalog.Text("conversation.GenerateReply.039"), DialogueCatalog.Text("conversation.GenerateReply.040") }, "happy");
                case "angry":
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.041"), DialogueCatalog.Text("conversation.GenerateReply.042"), DialogueCatalog.Text("conversation.GenerateReply.043") }, "angry");
                case "sad":
                {
                    // 기쁨과 불안이 함께 표현된 경우를 먼저 확인합니다.
                    bool hasMixedEmotion = (normalizedMessage.Contains("기쁘") || normalizedMessage.Contains("기뻐") || normalizedMessage.Contains("행복") || normalizedMessage.Contains("기대")) && (normalizedMessage.Contains("불안") || normalizedMessage.Contains("걱정") || normalizedMessage.Contains("두려"));
                    if (hasMixedEmotion)
                    {
                        return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.044"), DialogueCatalog.Text("conversation.GenerateReply.045"), DialogueCatalog.Text("conversation.GenerateReply.046") }, "sad_mixed");
                    }

                    // 기쁨을 부정하는 표현은 위로 대사를 선택합니다.
                    bool deniesHappiness = normalizedMessage.Contains("행복하지") || normalizedMessage.Contains("행복하진") || normalizedMessage.Contains("행복하지는") || normalizedMessage.Contains("기쁘지") || normalizedMessage.Contains("기쁘진") || normalizedMessage.Contains("기쁘지는") || normalizedMessage.Contains("기뻐하지") || normalizedMessage.Contains("신나지") || normalizedMessage.Contains("즐겁지");
                    if (deniesHappiness)
                    {
                        return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.047"), DialogueCatalog.Text("conversation.GenerateReply.048"), DialogueCatalog.Text("conversation.GenerateReply.049") }, "sad_denial");
                    }

                    // 그 외의 슬픔 표현은 기존 대화 처리에 맡깁니다.
                    return GenerateReply(userMessage);
                }

                case "surprised":
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.050"), DialogueCatalog.Text("conversation.GenerateReply.051"), DialogueCatalog.Text("conversation.GenerateReply.052") }, "surprised");
                case "shy":
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.GenerateReply.053"), DialogueCatalog.Text("conversation.GenerateReply.054"), DialogueCatalog.Text("conversation.GenerateReply.055") }, "shy");
                default:
                    return GenerateReply(userMessage);
            }
        }

        private string? TryGetNanikaInterestReply(string userMessage, string normalizedMessage)
        {
            string input = userMessage.Trim();
            const string addPrefix = "서포터 취향 추가 ";
            if (input.Equals("서포터 취향 추가", StringComparison.Ordinal))
            {
                return Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetNanikaInterestReply.001") }, "supporter_like_add_help");
            }

            if (input.StartsWith(addPrefix, StringComparison.Ordinal))
            {
                string newLike = input.Substring(addPrefix.Length).Trim();
                if (string.IsNullOrWhiteSpace(newLike))
                {
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetNanikaInterestReply.002") }, "supporter_like_empty");
                }

                bool alreadyExists = nanikaLikes.Any(item => string.Equals(item, newLike, StringComparison.OrdinalIgnoreCase));
                if (alreadyExists)
                {
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetNanikaInterestReply.003") }, "supporter_like_duplicate");
                }

                nanikaLikes.Add(newLike);
                return Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetNanikaInterestReply.005") }, "supporter_like_added").Replace("{newLike}", newLike);
            }

            bool asksWhat = normalizedMessage.Contains("뭐") || normalizedMessage.Contains("무엇") || normalizedMessage.Contains("어떤");
            bool mentionsNanika = normalizedMessage.Contains("너는") || normalizedMessage.Contains("넌") || normalizedMessage.Contains("너가") || normalizedMessage.Contains("네가") || normalizedMessage.Contains("너의");
            bool asksAboutPreference = normalizedMessage.Contains("좋아") || normalizedMessage.Contains("취향");
            if (!asksWhat || !mentionsNanika || !asksAboutPreference)
            {
                return null;
            }

            if (nanikaLikes.Count == 0)
            {
                return Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetNanikaInterestReply.004") }, "supporter_likes_empty");
            }

            string likes = string.Join(", ", nanikaLikes);
            return Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetNanikaInterestReply.006", likes), DialogueCatalog.Text("conversation.TryGetNanikaInterestReply.007", likes), DialogueCatalog.Text("conversation.TryGetNanikaInterestReply.008", likes) }, "supporter_likes_list").Replace("{likes}", likes);
        }

        private static string NormalizeMessage(string message)
        {
            return new string (message.Where(character => !char.IsWhiteSpace(character)).ToArray());
        }

        private static bool IsAngryMessage(string normalizedMessage)
        {
            return normalizedMessage.Contains("화가나") || normalizedMessage.Contains("화가났") || normalizedMessage.Contains("화가난") || normalizedMessage.Contains("화났") || normalizedMessage.Contains("짜증") || normalizedMessage.Contains("열받") || normalizedMessage.Contains("분노") || normalizedMessage.Contains("억울");
        }

        private static bool IsFeelingBetter(string normalizedMessage)
        {
            return normalizedMessage.Contains("괜찮아졌") || normalizedMessage.Contains("이제괜찮") || normalizedMessage.Contains("나아졌") || normalizedMessage.Contains("해결됐") || normalizedMessage.Contains("마음이놓였");
        }

        private void RememberSubjectTopic(string normalizedMessage)
        {
            bool mentionsSubject = normalizedMessage.Contains("여행") || normalizedMessage.Contains("놀러") || normalizedMessage.Contains("여행지") || normalizedMessage.Contains("학교") || normalizedMessage.Contains("수업") || normalizedMessage.Contains("시험") || normalizedMessage.Contains("숙제") || normalizedMessage.Contains("회사") || normalizedMessage.Contains("직장") || normalizedMessage.Contains("업무") || normalizedMessage.Contains("일하기") || normalizedMessage.Contains("게임") || normalizedMessage.Contains("취미") || normalizedMessage.Contains("그림") || normalizedMessage.Contains("음악");
            bool mentionsEmotion = IsAngryMessage(normalizedMessage) || normalizedMessage.Contains("속상") || normalizedMessage.Contains("억울") || normalizedMessage.Contains("속상") || normalizedMessage.Contains("우울") || normalizedMessage.Contains("슬퍼") || normalizedMessage.Contains("슬펐") || normalizedMessage.Contains("걱정") || normalizedMessage.Contains("불안") || normalizedMessage.Contains("두렵") || normalizedMessage.Contains("기분이안좋") || normalizedMessage.Contains("기분안좋") || normalizedMessage.Contains("힘들") || normalizedMessage.Contains("피곤") || normalizedMessage.Contains("지쳤") || normalizedMessage.Contains("어렵") || normalizedMessage.Contains("뿌듯") || normalizedMessage.Contains("행복") || normalizedMessage.Contains("기뻐") || normalizedMessage.Contains("보람") || normalizedMessage.Contains("성취감") || normalizedMessage.Contains("자랑스럽") || normalizedMessage.Contains("신나");
            if (mentionsEmotion && !mentionsSubject)
            {
                // 감정만 새로 말한 경우에는 직전에 기억한 화제를 유지합니다.
                return;
            }

            if (mentionsSubject && !mentionsEmotion)
            {
                lastConversationTopic = "general";
            }

            if (normalizedMessage.Contains("여행") || normalizedMessage.Contains("놀러") || normalizedMessage.Contains("여행지"))
            {
                lastSubjectTopic = "travel";
                lastSubjectDetail = FindTravelDetail(normalizedMessage);
            }
            else if (normalizedMessage.Contains("학교") || normalizedMessage.Contains("수업") || normalizedMessage.Contains("시험") || normalizedMessage.Contains("숙제"))
            {
                lastSubjectTopic = "school";
                lastSubjectDetail = FindSchoolDetail(normalizedMessage);
            }
            else if (normalizedMessage.Contains("회사") || normalizedMessage.Contains("직장") || normalizedMessage.Contains("업무") || normalizedMessage.Contains("일하기"))
            {
                lastSubjectTopic = "work";
                lastSubjectDetail = "";
            }
            else if (normalizedMessage.Contains("게임") || normalizedMessage.Contains("취미") || normalizedMessage.Contains("그림") || normalizedMessage.Contains("음악"))
            {
                lastSubjectTopic = "hobby";
                lastSubjectDetail = "";
            }
        }

        private string FindSchoolDetail(string normalizedMessage)
        {
            string[] schoolSubjects =
            {
                "수학",
                "영어",
                "국어",
                "과학",
                "사회",
                "역사",
                "체육",
                "음악",
                "미술"
            };
            return schoolSubjects.FirstOrDefault(subject => normalizedMessage.Contains(subject)) ?? "";
        }

        private string FindTravelDetail(string normalizedMessage)
        {
            string[] travelPlaces =
            {
                "제주도",
                "부산",
                "서울",
                "강릉",
                "경주",
                "전주",
                "일본",
                "도쿄",
                "오사카",
                "후쿠오카"
            };
            return travelPlaces.FirstOrDefault(place => normalizedMessage.Contains(place)) ?? "";
        }

        private void RememberConversationTopic(string normalizedMessage)
        {
            // 문장부호와 공백을 정리해 맞장구를 일관되게 인식합니다.
            string cleanedMessage = new string (normalizedMessage.Where(c => !char.IsPunctuation(c) && !char.IsWhiteSpace(c)).ToArray());
            // 짧은 맞장구는 기존 대화 주제를 유지합니다.
            if (cleanedMessage == "응" || cleanedMessage == "응응" || cleanedMessage == "맞아" || cleanedMessage == "맞아요" || cleanedMessage == "그래" || cleanedMessage == "그래요" || cleanedMessage == "그랬어" || cleanedMessage == "그랬어요" || cleanedMessage == "진짜" || cleanedMessage == "정말" || cleanedMessage == "아하" || cleanedMessage == "그렇구나" || cleanedMessage == "그렇군요" || cleanedMessage == "그랬구나" || cleanedMessage == "그랬군요")
            {
                return;
            }

            // 우선순위를 고려해 주제를 기록합니다.
            if (normalizedMessage.Contains("행복하지") || normalizedMessage.Contains("기쁘지") || normalizedMessage.Contains("우울") || normalizedMessage.Contains("슬퍼") || normalizedMessage.Contains("슬펐") || normalizedMessage.Contains("속상") || normalizedMessage.Contains("어렵") || normalizedMessage.Contains("어려워") || normalizedMessage.Contains("어려웠") || normalizedMessage.Contains("막막") || normalizedMessage.Contains("기분이안좋") || normalizedMessage.Contains("기분안좋") || normalizedMessage.Contains("뿌듯하지") || normalizedMessage.Contains("보람이없") || normalizedMessage.Contains("보람없") || normalizedMessage.Contains("성취감이없") || normalizedMessage.Contains("자랑스럽지않") || normalizedMessage.Contains("걱정") || normalizedMessage.Contains("불안") || normalizedMessage.Contains("두렵"))
            {
                lastConversationTopic = "sad";
            }
            else if (IsAngryMessage(normalizedMessage))
            {
                lastConversationTopic = "angry";
            }
            else if (normalizedMessage.Contains("행복") || normalizedMessage.Contains("기뻐") || normalizedMessage.Contains("신나") || normalizedMessage.Contains("즐거워") || normalizedMessage.Contains("기분좋") || normalizedMessage.Contains("보람") || normalizedMessage.Contains("성취감") || normalizedMessage.Contains("자랑스럽") || normalizedMessage.Contains("좋은일이있") || normalizedMessage.Contains("좋은일") || normalizedMessage.Contains("기분이좋") || normalizedMessage.Contains("신난다") || normalizedMessage.Contains("뿌듯"))
            {
                lastConversationTopic = "happy";
            }
            else if (normalizedMessage.Contains("피곤") || normalizedMessage.Contains("힘들") || normalizedMessage.Contains("지쳤") || normalizedMessage.Contains("졸려") || normalizedMessage.Contains("스트레스") || normalizedMessage.Contains("쉬고싶") || normalizedMessage.Contains("기운없") || normalizedMessage.Contains("녹초") || normalizedMessage.Contains("지쳐"))
            {
                lastConversationTopic = "tired";
            }
            else if (normalizedMessage.Contains("배고파") || normalizedMessage.Contains("배고프다") || normalizedMessage.Contains("뭐먹지") || normalizedMessage.Contains("뭐먹을까") || normalizedMessage.Contains("먹을거추천"))
            {
                lastConversationTopic = "hungry";
            }
            else if (normalizedMessage.Contains("깜짝") || normalizedMessage.Contains("놀랐") || normalizedMessage.Contains("말도안돼") || normalizedMessage.Contains("헐") || normalizedMessage.Contains("대박") || normalizedMessage.Contains("믿기지않") || normalizedMessage.Contains("어이없"))
            {
                lastConversationTopic = "surprised";
            }
            else if (normalizedMessage.Contains("부끄") || normalizedMessage.Contains("쑥스") || normalizedMessage.Contains("설레"))
            {
                lastConversationTopic = "shy";
            }
        }

        private string? TryGetFollowUpReply(string normalizedMessage)
        {
            // 문장부호와 공백을 정리합니다.
            string cleanedMessage = new string (normalizedMessage.Where(c => !char.IsPunctuation(c) && !char.IsWhiteSpace(c)).ToArray());
            // 짧은 이어 말하기 표현인지 확인합니다.
            bool isFollowUp = cleanedMessage == "응" || cleanedMessage == "응응" || cleanedMessage == "맞아" || cleanedMessage == "맞아요" || cleanedMessage == "그래" || cleanedMessage == "그래요" || cleanedMessage == "그랬어" || cleanedMessage == "그랬어요" || cleanedMessage == "진짜" || cleanedMessage == "정말" || cleanedMessage == "아하" || cleanedMessage == "그렇구나" || cleanedMessage == "그렇군요" || cleanedMessage == "그랬구나" || cleanedMessage == "그랬군요" || cleanedMessage == "그런데" || cleanedMessage == "근데" || cleanedMessage == "그래서" || cleanedMessage.StartsWith("그래서말인데") || cleanedMessage.StartsWith("그런데말이야") || cleanedMessage.StartsWith("근데말이야");
            if (!isFollowUp)
            {
                return null;
            }

            // 감정과 화제가 모두 기억되어 있으면 둘을 함께 반영합니다.
            if (lastConversationTopic != "general" && lastSubjectTopic != "general")
            {
                string emotionReply = lastConversationTopic switch
                {
                    "happy" => DialogueCatalog.Text("conversation.TryGetFollowUpReply.001"),
                    "sad" => DialogueCatalog.Text("conversation.TryGetFollowUpReply.002"),
                    "tired" => DialogueCatalog.Text("conversation.TryGetFollowUpReply.003"),
                    "hungry" => DialogueCatalog.Text("conversation.TryGetFollowUpReply.004"),
                    "surprised" => DialogueCatalog.Text("conversation.TryGetFollowUpReply.005"),
                    "shy" => DialogueCatalog.Text("conversation.TryGetFollowUpReply.006"),
                    "angry" => DialogueCatalog.Text("conversation.TryGetFollowUpReply.007"),
                    _ => ""
                };
                if (!string.IsNullOrEmpty(emotionReply))
                {
                    List<string> subjectQuestions = lastSubjectTopic switch
                    {
                        "school" when !string.IsNullOrWhiteSpace(lastSubjectDetail) => new List<string>
                        {
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.008", lastSubjectDetail),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.009", lastSubjectDetail),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.010", lastSubjectDetail)
                        },
                        "school" => new List<string>
                        {
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.011"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.012"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.013")
                        },
                        "travel" when !string.IsNullOrWhiteSpace(lastSubjectDetail) => new List<string>
                        {
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.014", lastSubjectDetail),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.015", lastSubjectDetail),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.016", lastSubjectDetail)
                        },
                        "travel" => new List<string>
                        {
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.017"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.018"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.019")
                        },
                        "work" => new List<string>
                        {
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.020"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.021"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.022")
                        },
                        "hobby" => new List<string>
                        {
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.023"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.024"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.025")
                        },
                        _ => new List<string>
                        {
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.026"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.027"),
                            DialogueCatalog.Text("conversation.TryGetFollowUpReply.028")
                        }
                    };
                    List<string> combinedReplies = subjectQuestions.Select(question => $"{emotionReply} {question}").ToList();
                    string combinedCategory = $"followup_{lastConversationTopic}_{lastSubjectTopic}";
                    string combinedReply = Pick(combinedReplies, combinedCategory).Replace("{subjectDetail}", lastSubjectDetail ?? string.Empty);
                    lastConversationTopic = "general";
                    return combinedReply;
                }
            }

            if (lastConversationTopic == "angry")
            {
                string angryFollowUpReply = Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetFollowUpReply.029"), DialogueCatalog.Text("conversation.TryGetFollowUpReply.030"), DialogueCatalog.Text("conversation.TryGetFollowUpReply.031") }, "followup_angry");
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
                    string travelCategory = string.IsNullOrWhiteSpace(lastSubjectDetail) ? "followup_travel" : "followup_travel_detail";
                    return Pick(travelCategory).Replace("{subjectDetail}", lastSubjectDetail ?? string.Empty);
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

        private string? TryGetAnswerReply(string userMessage, string normalizedMessage)
        {
            if (!lastReplyAskedQuestion)
            {
                return null;
            }

            // 직전 질문은 이번 입력에 대해 한 번만 사용합니다.
            lastReplyAskedQuestion = false;
            // 새 질문은 기존 처리 흐름으로 넘깁니다.
            if (normalizedMessage.Contains("?") || normalizedMessage.Contains("？"))
            {
                return null;
            }

            string cleanedMessage = new string (normalizedMessage.Where(c => !char.IsPunctuation(c) && !char.IsWhiteSpace(c)).ToArray());
            // 너무 긴 글은 기존 대화 처리에 맡깁니다.
            if (cleanedMessage.Length == 0 || cleanedMessage.Length > 60)
            {
                return null;
            }

            if (cleanedMessage == "네" || cleanedMessage == "네네" || cleanedMessage == "아니" || cleanedMessage == "아니요")
            {
                return null;
            }

            // "근데 학교에서 시험을 봤어요"처럼 새 화제로 넘어가는 표현은 넘깁니다.
            bool startsNewTopic = cleanedMessage.StartsWith("근데") || cleanedMessage.StartsWith("그런데") || cleanedMessage.StartsWith("다른얘기") || cleanedMessage.StartsWith("다른이야기");
            bool mentionsDifferentSubject = (lastSubjectTopic != "travel" && (cleanedMessage.Contains("여행") || cleanedMessage.Contains("놀러") || cleanedMessage.Contains("여행지"))) || (lastSubjectTopic != "school" && (cleanedMessage.Contains("학교") || cleanedMessage.Contains("수업") || cleanedMessage.Contains("시험") || cleanedMessage.Contains("숙제"))) || (lastSubjectTopic != "work" && (cleanedMessage.Contains("회사") || cleanedMessage.Contains("직장") || cleanedMessage.Contains("업무") || cleanedMessage.Contains("일하기"))) || (lastSubjectTopic != "hobby" && (cleanedMessage.Contains("게임") || cleanedMessage.Contains("취미") || cleanedMessage.Contains("그림") || cleanedMessage.Contains("음악")));
            if (startsNewTopic || mentionsDifferentSubject)
            {
                return null;
            }

            string answerText = new string (userMessage.Trim().Where(c => !char.IsPunctuation(c)).ToArray()).Trim();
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
                var answerIntent = intents.FirstOrDefault(intent => intent.Name == "answer_to_question");
                // JSON에 대사가 없을 때는 기존 대사를 사용합니다.
                if (answerIntent == null || answerIntent.Responses.Count == 0)
                {
                    return Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetAnswerReply.001", answerText), DialogueCatalog.Text("conversation.TryGetAnswerReply.002", answerText), DialogueCatalog.Text("conversation.TryGetAnswerReply.003", answerText) }, "answer_to_question");
                }

                string answerReply = Pick(answerIntent.Responses, "answer_to_question");
                return answerReply.Replace("{answerText}", answerText);
            }

            var longAnswerIntent = intents.FirstOrDefault(intent => intent.Name == "answer_to_question_long");
            // JSON에 긴 답변 대사가 없을 때는 기존 대사를 사용합니다.
            if (longAnswerIntent == null || longAnswerIntent.Responses.Count == 0)
            {
                return Pick(new List<string> { DialogueCatalog.Text("conversation.TryGetAnswerReply.004", answerText), DialogueCatalog.Text("conversation.TryGetAnswerReply.005", answerText), DialogueCatalog.Text("conversation.TryGetAnswerReply.006") }, "answer_to_question_long");
            }

            string longAnswerReply = Pick(longAnswerIntent.Responses, "answer_to_question_long");
            return longAnswerReply.Replace("{answerText}", answerText);
        }

        private void LoadIntents()
        {
            var data = JsonSerializer.Deserialize<ConversationData>(DialogueCatalog.ReadSection("conversation").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("Invalid conversation data.");
            intents.Clear();
            intents.AddRange(data.Intents ?? new());
            fallbackResponses.Clear();
            fallbackResponses.AddRange(data.FallbackResponses ?? new());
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
            string selectedStyle = dialogueStyleProvider()?.Trim() ?? "tsundere";
            if (string.Equals(selectedStyle, "neutral", StringComparison.OrdinalIgnoreCase))
            {
                return DialogueCatalog.Text("conversation.GetStyleFallbackResponse.001");
            }

            if (string.Equals(selectedStyle, "littleSister", StringComparison.OrdinalIgnoreCase))
            {
                return DialogueCatalog.Text("conversation.GetStyleFallbackResponse.002");
            }

            // 기존 츤데레 말투의 기본 답변을 유지합니다.
            return DialogueCatalog.Text("conversation.GetStyleFallbackResponse.003");
        }

        private string Pick(List<string> responses, string category)
        {
            string selectedStyle = dialogueStyleProvider()?.Trim() ?? "tsundere";
            if (styleResponses.TryGetValue(selectedStyle, out var styleCategories) && styleCategories.TryGetValue(category, out var customizedResponses) && customizedResponses.Count > 0)
            {
                responses = customizedResponses;
            }
            else if (TryCreateCombinedFollowUpResponses(selectedStyle, category, out List<string> combinedResponses))
            {
                responses = combinedResponses;
            }
            else
            {
                var jsonResponseGroup = intents.FirstOrDefault(intent => string.Equals(intent.Name, category, StringComparison.OrdinalIgnoreCase));
                if (jsonResponseGroup != null && jsonResponseGroup.Responses.Count > 0)
                {
                    responses = jsonResponseGroup.Responses;
                }
            }

            var usableResponses = responses.Where(response => !string.IsNullOrWhiteSpace(response)).Distinct().ToList();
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
            var alternatives = usableResponses.Where(response => !recentResponses.Contains(response)).ToList();
            // 사용 가능한 대사가 없다면 가장 오래된 기록부터 지우고 다시 선택합니다.
            while (alternatives.Count == 0 && recentResponses.Count > 0)
            {
                recentResponses.Dequeue();
                alternatives = usableResponses.Where(response => !recentResponses.Contains(response)).ToList();
            }

            string selectedResponse = alternatives[random.Next(alternatives.Count)];
            lastReplyAskedQuestion = selectedResponse.Contains("?") || selectedResponse.Contains("？");
            recentResponses.Enqueue(selectedResponse);
            // 최근 대사는 최대 3개까지만 기억합니다.
            while (recentResponses.Count > 3)
            {
                recentResponses.Dequeue();
            }

            return selectedResponse;
        }

        private static Dictionary<string, Dictionary<string, List<string>>> CreateStyleResponses()
        {
            return DialogueCatalog.GetConversationStyles();
        }

        private bool TryCreateCombinedFollowUpResponses(string selectedStyle, string category, out List<string> responses)
        {
            responses = new List<string>();
            bool isLittleSister = string.Equals(selectedStyle, "littleSister", StringComparison.OrdinalIgnoreCase);
            if (!isLittleSister && !string.Equals(selectedStyle, "neutral", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string[] emotions =
            {
                "happy",
                "sad",
                "tired",
                "hungry",
                "surprised",
                "shy",
                "angry"
            };
            string[] subjects =
            {
                "school",
                "travel",
                "work",
                "hobby"
            };
            string? matchedEmotion = emotions.FirstOrDefault(emotion => subjects.Any(subject => string.Equals(category, $"followup_{emotion}_{subject}", StringComparison.OrdinalIgnoreCase)));
            if (matchedEmotion == null)
            {
                return false;
            }

            string? matchedSubject = subjects.FirstOrDefault(subject => string.Equals(category, $"followup_{matchedEmotion}_{subject}", StringComparison.OrdinalIgnoreCase));
            if (matchedSubject == null)
            {
                return false;
            }

            string emotionPrefix = GetCombinedEmotionPrefix(matchedEmotion, isLittleSister);
            List<string> subjectQuestions = GetCombinedSubjectQuestions(matchedSubject, isLittleSister);
            responses = subjectQuestions.Select(question => $"{emotionPrefix} {question}").ToList();
            return responses.Count > 0;
        }

        private static string GetCombinedEmotionPrefix(string emotion, bool isLittleSister)
        {
            if (isLittleSister)
            {
                return emotion switch
                {
                    "happy" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.001"),
                    "sad" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.002"),
                    "tired" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.003"),
                    "hungry" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.004"),
                    "surprised" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.005"),
                    "shy" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.006"),
                    "angry" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.007"),
                    _ => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.008")};
            }

            return emotion switch
            {
                "happy" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.009"),
                "sad" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.010"),
                "tired" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.011"),
                "hungry" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.012"),
                "surprised" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.013"),
                "shy" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.014"),
                "angry" => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.015"),
                _ => DialogueCatalog.Text("conversation.GetCombinedEmotionPrefix.016")};
        }

        private List<string> GetCombinedSubjectQuestions(string subject, bool isLittleSister)
        {
            if (isLittleSister)
            {
                return subject switch
                {
                    "school" when !string.IsNullOrWhiteSpace(lastSubjectDetail) => new List<string>
                    {
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.001", lastSubjectDetail),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.002", lastSubjectDetail),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.003", lastSubjectDetail)
                    },
                    "school" => new List<string>
                    {
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.004"),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.005"),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.006")
                    },
                    "travel" when !string.IsNullOrWhiteSpace(lastSubjectDetail) => new List<string>
                    {
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.007", lastSubjectDetail),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.008", lastSubjectDetail),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.009", lastSubjectDetail)
                    },
                    "travel" => new List<string>
                    {
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.010"),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.011"),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.012")
                    },
                    "work" => new List<string>
                    {
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.013"),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.014"),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.015")
                    },
                    "hobby" => new List<string>
                    {
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.016"),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.017"),
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.018")
                    },
                    _ => new List<string>
                    {
                        DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.019")
                    }
                };
            }

            return subject switch
            {
                "school" when !string.IsNullOrWhiteSpace(lastSubjectDetail) => new List<string>
                {
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.020", lastSubjectDetail),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.021", lastSubjectDetail),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.022", lastSubjectDetail)
                },
                "school" => new List<string>
                {
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.023"),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.024"),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.025")
                },
                "travel" when !string.IsNullOrWhiteSpace(lastSubjectDetail) => new List<string>
                {
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.026", lastSubjectDetail),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.027", lastSubjectDetail),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.028", lastSubjectDetail)
                },
                "travel" => new List<string>
                {
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.029"),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.030"),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.031")
                },
                "work" => new List<string>
                {
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.032"),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.033"),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.034")
                },
                "hobby" => new List<string>
                {
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.035"),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.036"),
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.037")
                },
                _ => new List<string>
                {
                    DialogueCatalog.Text("conversation.GetCombinedSubjectQuestions.038")
                }
            };
        }

        private string AddSadSubjectContext(string reply)
        {
            string subject = lastSubjectTopic switch
            {
                "travel" when !string.IsNullOrWhiteSpace(lastSubjectDetail) => DialogueCatalog.Text("conversation.AddSadSubjectContext.001", lastSubjectDetail),
                "travel" => DialogueCatalog.Text("conversation.AddSadSubjectContext.002"),
                "school" when !string.IsNullOrWhiteSpace(lastSubjectDetail) => DialogueCatalog.Text("conversation.AddSadSubjectContext.003", lastSubjectDetail),
                "school" => DialogueCatalog.Text("conversation.AddSadSubjectContext.004"),
                "work" => DialogueCatalog.Text("conversation.AddSadSubjectContext.005"),
                "hobby" => DialogueCatalog.Text("conversation.AddSadSubjectContext.006"),
                _ => ""
            };
            if (string.IsNullOrWhiteSpace(subject))
            {
                return reply;
            }

            string selectedStyle = dialogueStyleProvider()?.Trim() ?? "tsundere";
            if (selectedStyle == "neutral")
            {
                return DialogueCatalog.Text("conversation.AddSadSubjectContext.007", subject, reply);
            }

            if (selectedStyle == "littleSister")
            {
                return DialogueCatalog.Text("conversation.AddSadSubjectContext.008", subject, reply);
            }

            // 기존 츤데레 말투는 그대로 유지합니다.
            return DialogueCatalog.Text("conversation.AddSadSubjectContext.009", subject, reply);
        }

        private string AddRememberedShortAnswer(string reply)
        {
            if (string.IsNullOrWhiteSpace(lastShortAnswer))
            {
                return reply;
            }

            string answer = lastShortAnswer;
            lastShortAnswer = "";
            string selectedStyle = dialogueStyleProvider()?.Trim() ?? "tsundere";
            if (selectedStyle == "neutral")
            {
                return DialogueCatalog.Text("conversation.AddRememberedShortAnswer.001", answer, reply);
            }

            if (selectedStyle == "littleSister")
            {
                return DialogueCatalog.Text("conversation.AddRememberedShortAnswer.002", answer, reply);
            }

            // 기존 츤데레 말투는 그대로 유지합니다.
            return DialogueCatalog.Text("conversation.AddRememberedShortAnswer.003", answer, reply);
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