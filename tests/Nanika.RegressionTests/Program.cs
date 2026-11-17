using System.Text.Json;
using System.Xml.Linq;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Nanika.Services;
using Nanika.Character;

// 외부 패키지/API 없이 실제 저장 코드를 임시 디렉터리에서 실행합니다.
internal static class Program
{
    private static int failures;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.SequenceEqual(new[] { "--live-weather" }))
        {
            Run("Live weather: Seoul geocoding and current forecast", TestLiveSeoulWeather);
            return failures == 0 ? 0 : 1;
        }
        Run("Settings: missing file and legacy model", TestSettingsDefaults);
        Run("Settings: failed replacement preserves old settings", TestSettingsFailure);
        Run("Settings: corrupt JSON and invalid encrypted key", TestSettingsCorruption);
        Run("Settings: synthetic key DPAPI round trip without plaintext on disk", TestSettingsProtection);
        Run("Memory: missing file and existing data compatibility", TestMemoryCompatibility);
        Run("Memory: corrupt or locked file never becomes empty defaults", TestMemoryFailure);
        Run("Memory: legacy fallback only when primary file is absent", TestMemoryLegacy);
        Run("Planner: failed add/delete/complete/date edits roll back", TestPlannerRollback);
        Run("Planner: saved edits survive reload; disk failure preserves memory", TestPlannerDisk);
        Run("Preview: line endings, line cap and Unicode", TestTextPreview);
        Run("Preview: bounded reads on an endless line", TestPreviewReadLimit);
        Run("Images: copy and persist without overwriting old images", TestImageImport);
        Run("Images: copy failure and failed save restore original state", TestImageImportFailure);
        Run("Portrait: saved path, failed save and validation rollback", TestPortraitImport);
        Run("Bitmap: real PNG decode, no file lock, optional invalid image", TestBitmapLoader);
        Run("Bitmap: reuse current image and reduce repeated allocations", TestBitmapReuse);
        Run("Preferences: failed changes restore values before error handling", TestSettingRollback);
        Run("Preferences: saved changes survive reload", TestSettingDisk);
        Run("App scan: failure discards partial results and allows recovery", TestAppScanFailure);
        Run("App scan: case insensitive results and real process query", TestAppScan);
        Run("Focus timer: countdown, one-shot completion and restart", TestFocusTimer);
        Run("Focus timer: pause, resume, cancellation and invalid duration", TestFocusTimerControls);
        Run("Focus timer: compact XAML layout fits at minimum width", TestFocusTimerLayout);
        Run("Focus timer: custom minutes boundaries and invalid input", TestCustomMinutes);
        Run("Focus timer: remembers focus and break independently", TestRememberedTimerMinutes);
        Run("Reminders: selector compatibility and allocations", TestDueReminderSelector);
        Run("Geocoding: request, parsing and culture compatibility", TestGeocoding);
        Run("Geocoding: missing results and failures", TestGeocodingFailures);
        Run("Weather commands: natural Korean and existing syntax", TestWeatherCommands);
        Run("Geocoding: Korean aliases and country filtering", TestKoreanGeocoding);
        Run("Requests: suppress duplicate and allow different keys", TestPendingRequests);
        Run("Requests: release after failure and cancellation", TestPendingRequestFailures);
        Run("Requests: active count follows overlapping requests", TestRequestCount);
        Run("Currency: aliases share request key", TestCurrencyAliases);
        Run("Currency: invalid amounts and separators", TestCurrencyInvalid);
        Run("Character: touch sequence and affinity tiers", TestCharacterSequence);
        Run("Character: afterglow expiry, cooldown and boundaries", TestCharacterAfterglow);
        Run("Character: persona switch and session reset", TestCharacterPersona);
        Run("Character: all four personas have complete reaction data", TestCharacterReactionData);
        Run("Character: respectful pause timing and reset", TestRespectfulPause);
        Run("Character: reunion threshold, once-only and persona isolation", TestCharacterReunion);
        Run("Character: conversation continuity and touch boundaries", TestConversationContinuity);
        Run("Character: appreciation recognition, expiry and boundaries", TestAppreciation);
        Run("Character: care continuity, topic replacement and quiet afterglow", TestCare);
        Run("Character: motion profiles, animation return and cancellation", TestReactionMotion);
        Run("Character: choice timing, rotation, expiry and single consumption", TestChoiceConversation);
        Run("Character: choice shortcuts preserve ordinary numeric input", TestChoiceShortcuts);
        Run("Window: popup button input is not window resizing", TestWindowPointerPolicy);
        Run("Window position: lock policy and safe home coordinates", TestWindowPosition);
        Run("Window position: persisted home, legacy defaults and rollback", TestWindowPositionStorage);
        Run("History: deletion confirmation resolves for every persona", TestHistoryDeleteConfirmation);
        Run("Character: interactive follow-up branches and cancellation", TestChoiceFollowUps);
        Run("Character: typed choices distinguish replies from ordinary input", TestTypedChoices);
        Run("Conversation: starters and context-specific functional answers", TestConversationStarters);
        Run("Conversation: offline question recall, expiry and persona isolation", TestChoiceQuestionRecall);
        Run("Custom personas: clone four bases and literal dialogue overrides", TestCustomPersonaClone);
        Run("Custom personas: persistence, validation and legacy compatibility", TestCustomPersonaStorage);
        Run("Custom personas: failed save rolls back selection and edited copy", TestCustomPersonaRollback);
        Run("Custom personas: multiple lines, expressions and legacy compatibility", TestPersonaAlternatives);
        Run("Custom personas: portable file roundtrip and invalid input", TestPersonaFiles);
        Run("Custom personas: editable Markdown roundtrip and malformed documents", TestPersonaMarkdown);
        Run("Custom personas: exact local chat matching and duplicate validation", TestCustomChatRules);
        Run("Custom personas: chat rules persist through memory and portable files", TestCustomChatFiles);
        Run("Custom personas: grouped input aliases and cross-rule conflicts", TestChatAliases);
        Run("Custom personas: alias storage, file roundtrip and legacy rules", TestChatAliasFiles);
        Run("Custom personas: chat answer rotation and paired expressions", TestChatAnswers);
        Run("Custom personas: answer candidates survive storage and portable files", TestChatAnswerFiles);
        Run("Timer conversation: reject changed and completed timers", TestTimerChoiceContext);
        Run("Timer conversation: custom durations and guarded confirmation", TestTimerConversationRequest);
        Run("Forecast: values and optional precipitation", TestDailyForecast);
        Run("Forecast: empty and invalid required data", TestDailyForecastFailures);
        Run("Current conditions: normal values and unknown weather code", TestCurrentConditions);
        Run("Current conditions: malformed and invalid numeric data", TestCurrentConditionsFailures);
        Run("Text tools: Unicode, whitespace and line endings", TestTextStatistics);
        Run("Programs: aliases, validation and persistence", TestRegisteredPrograms);
        Run("Reference images: bounded decode, unlock, recent paths and compatibility", TestReferenceImages);
        Run("Colors: format, channels, legacy storage and rollback", TestSavedColors);
        Run("Work notes: legacy, roundtrip, completion, rollback and invalid data", TestWorkNotes);
        Console.WriteLine($"Failures: {failures}");
        return failures == 0 ? 0 : 1;
    }

    private static void TestTimerConversationRequest(string directory)
    {
        foreach (var (input, minutes, isBreak) in new[] { ("집중 40분", 40, false), ("휴식10분", 10, true), (" 집중 1 분 시작해 줘! ", 1, false), ("휴식 1440분 시작", 1440, true) })
            Check(TimerConversationRequest.Parse(input) == new TimerConversationRequest(minutes, isBreak), input);
        foreach (string input in new[] { "집중 0분", "휴식 1441분", "집중 -1분", "휴식 1.5분", "집중 99999999999999분" })
            Check(TimerConversationRequest.Parse(input)?.Minutes == 0, "Invalid duration: " + input);
        foreach (string input in new[] { "날씨 서울", "집중하자", "집중 40분 말고", "휴식 10분이 좋을까?", "일정 추가 집중 40분", new string('1', 81) })
            Check(TimerConversationRequest.Parse(input) == null, "Ordinary input: " + input);
        var request = new TimerConversationRequest(40, false);
        Check(request.CanStart(3, 3, FocusTimerState.Idle, false), "Idle start");
        Check(request.CanStart(3, 3, FocusTimerState.Finished, false), "Acknowledged completion");
        Check(!request.CanStart(3, 4, FocusTimerState.Idle, false), "Replaced then stopped timer");
        foreach (var state in Enum.GetValues<FocusTimerState>())
        {
            Check(!request.CanStart(3, 3, state, true), "Pending notice");
            if (state is FocusTimerState.Running or FocusTimerState.Paused)
                Check(!request.CanStart(3, 3, state, false), "Active timer preserved");
        }
        var choices = new ChoiceConversationState();
        string next = choices.NextTopic;
        choices.Begin("neutral", "customTimer");
        Check(choices.Choose(1, "neutral") == "choice.customTimer.1", "Cancel reply");
        Check(choices.Choose(0, "neutral") == null && choices.NextTopic == next, "Single consumption and automatic rotation");
        Check(ChoiceConversationState.MatchText("시작!", "시작", "취소") == 0, "Typed start");
        Check(ChoiceConversationState.MatchText("취소", "시작", "취소") == 1, "Typed cancel");
    }

    private static void TestChoiceQuestionRecall(string directory)
    {
        var clock = new TimerTestClock();
        var recall = new ChoiceQuestionRecall(clock);
        Check(recall.Find("neutral") == null, "No question on startup");
        foreach (string topic in new[] { "rest", "mood", "chat", "taste", "pastime", "restPlan", "carePlan", "chatPlan" })
        {
            recall.Remember(topic, "neutral");
            Check(recall.Find("neutral") == topic, "Recall supported topic");
        }
        clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromTicks(1));
        Check(recall.Find("neutral") == "chatPlan", "Valid before boundary");
        clock.Advance(TimeSpan.FromTicks(1));
        Check(recall.Find("neutral") == null, "Expires at ten minutes");
        recall.Remember("taste", "neutral");
        Check(recall.Find("tsundere") == null && recall.Find("neutral") == null, "Different persona cannot restore old recall");
        foreach (string topic in new[] { "focusPlan", "timerRunning", "timerPaused", "customTimer", "weatherMenu", "plannerMenu", "unknown" })
        {
            recall.Remember("chat", "neutral");
            recall.Remember(topic, "neutral");
            Check(recall.Find("neutral") == null, "Functional question replaces old memory without executable recall");
        }
        recall.Remember("chat", "unknown");
        Check(recall.Find("unknown") == null, "Unsupported persona");
        foreach (string text in new[] { "아까 질문", "선택지 다시!", "다시 물어봐" })
            Check(ConversationStarter.FindTopic(text) == "recall", "Offline recall starter");
        Check(ConversationStarter.FindTopic("아까 질문 말고") == null, "Do not intercept sentences");
        var state = new ChoiceConversationState(clock);
        recall.Remember("carePlan", "neutral");
        state.Begin("neutral", "carePlan");
        state.Cancel();
        state.Begin("neutral", recall.Find("neutral"));
        Check(state.Choose(1, "neutral") == "choice.carePlan.1" && state.Choose(1, "neutral") == null,
            "Reopened question still requires a fresh single answer");
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Preview", "dialogue.json")));
        foreach (string key in new[] { "choice.recall.intro", "choice.recall.empty" })
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
            Check(!string.IsNullOrWhiteSpace(json.RootElement.GetProperty("messages").GetProperty(key).GetProperty(style).GetString()), "Recall dialogue for each persona");
    }

    private static void TestCustomPersonaClone(string directory)
    {
        DialogueCatalog.Initialize(Path.Combine(AppContext.BaseDirectory, "Preview", "dialogue.json"));
        try
        {
            foreach (string style in new[] { "neutral", "tsundere", "littleSister", "roliBaba" })
            {
                var persona = CustomPersonaFactory.Create(style);
                persona.Validate();
                Check(persona.Lines.Count == CustomPersona.Scenarios.Length && persona.Lines.Values.All(s => !string.IsNullOrWhiteSpace(s)), "Complete initial dialogue copy");
                var edit = persona.Copy();
                edit.Lines["choice.taste.prompt"] = "학생, {말버릇}은 그대로 보여 줍니다.";
                Check(persona.Line("choice.taste.prompt") != edit.Line("choice.taste.prompt"), "Editing a draft must not mutate original");
                DialogueCatalog.StyleProvider = () => style;
                DialogueCatalog.CustomTextProvider = key => edit.Line(key);
                Check(DialogueCatalog.Text("choice.taste.prompt") == edit.Line("choice.taste.prompt"), "Literal braces are not format syntax");
                string inherited = DialogueCatalog.Text("choice.chatPlan.prompt");
                DialogueCatalog.CustomTextProvider = null;
                Check(DialogueCatalog.Text("choice.chatPlan.prompt") == inherited, "Unedited situations inherit base");
                edit.Lines["choice.taste.prompt"] = "  ";
                Check(edit.Line("choice.taste.prompt") == null, "Blank uses fallback");
                var choices = new ChoiceConversationState();
                choices.Begin(edit.BaseStyle, "taste");
                Check(choices.Choose(0, edit.BaseStyle) == "choice.taste.0", "Custom base retains interactive choices");
            }
        }
        finally { DialogueCatalog.CustomTextProvider = null; DialogueCatalog.StyleProvider = () => "tsundere"; }
    }

    private static void TestCustomPersonaStorage(string directory)
    {
        string path = Path.Combine(directory, "memory.json");
        var persona = new CustomPersona { Name = "쿨데레 선생님", Role = "선생님 / 학생", SpeechStyle = "차분한 존댓말" };
        persona.Lines["OnHeadPat"] = "수업 중에는 집중하세요.";
        var memory = new DialogueMemory { DialogueStyle = persona.Id, CustomPersonas = new() { persona }, Affinity = 321 };
        AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory));
        var loaded = DialogueMemoryStore.Load(path);
        Check(loaded.DialogueStyle == persona.Id && loaded.Affinity == 321 && loaded.CustomPersonas[0].Line("OnHeadPat") == persona.Line("OnHeadPat"), "Custom selection and lines survive reload");
        foreach (Action<CustomPersona> corrupt in new Action<CustomPersona>[] {
            p => p.Name = "", p => p.BaseStyle = "unknown", p => p.Id = "../unsafe",
            p => p.Lines["unknown"] = "x", p => p.Lines["OnHeadPat"] = new string('x', 501), p => p.Lines = null! })
        {
            var invalid = persona.Copy(); corrupt(invalid);
            memory.CustomPersonas = new() { invalid };
            string json = JsonSerializer.Serialize(memory); File.WriteAllText(path, json);
            bool rejected = false;
            try { DialogueMemoryStore.Load(path); } catch (InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllText(path) == json, "Corrupt persona must not overwrite stored data");
        }
        memory.CustomPersonas = new() { persona, persona.Copy() };
        File.WriteAllText(path, JsonSerializer.Serialize(memory));
        bool duplicateRejected = false;
        try { DialogueMemoryStore.Load(path); } catch (InvalidDataException) { duplicateRejected = true; }
        Check(duplicateRejected, "Duplicate IDs rejected");
        File.WriteAllText(path, "{\"DialogueStyle\":\"neutral\",\"Affinity\":123}");
        loaded = DialogueMemoryStore.Load(path);
        Check(loaded.CustomPersonas.Count == 0 && loaded.DialogueStyle == "neutral" && loaded.Affinity == 123, "Legacy data remains compatible");
    }

    private static void TestCustomPersonaRollback(string directory)
    {
        var original = new CustomPersona { Name = "기존 성격" };
        var memory = new DialogueMemory { CustomPersonas = new() { original }, DialogueStyle = original.Id };
        string path = Path.Combine(directory, "memory.json");
        AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory));
        string before = File.ReadAllText(path);
        var draft = original.Copy(); draft.Name = "변경한 성격";
        var updated = new List<CustomPersona> { draft };
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool failed = false;
            try
            {
                SettingPersistence.TrySet(() => (memory.CustomPersonas, memory.DialogueStyle),
                    value => { memory.CustomPersonas = value.Item1; memory.DialogueStyle = value.Item2; }, (updated, "neutral"),
                    () => { AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory)); return true; });
            }
            catch (IOException) { failed = true; }
            Check(failed && memory.CustomPersonas[0].Name == "기존 성격" && memory.DialogueStyle == original.Id && File.ReadAllText(path) == before,
                "Failed write preserves memory, selection and file");
        }
    }

    private static void TestPersonaAlternatives(string directory)
    {
        var persona = new CustomPersona();
        persona.Lines["OnHeadPat"] = "기존\n여러 줄";
        Check(persona.EditorText("OnHeadPat") == "기존\n여러 줄" && persona.Line("OnHeadPat") == "기존\n여러 줄", "Legacy multiline preserved");
        persona.SetEditorText("OnHeadPat", "첫째\r\n---\r\n둘째\n---\n셋째");
        persona.Expressions["OnHeadPat"] = "shy";
        persona.Validate();
        string? previous = null;
        for (int i = 0; i < 100; i++)
        {
            string? line = persona.Line("OnHeadPat");
            Check(line != previous && persona.Candidates("OnHeadPat").Contains(line!), "No immediate repeat");
            previous = line;
        }
        var copy = persona.Copy();
        copy.Alternatives["OnHeadPat"][0] = "복사본";
        copy.Expressions["OnHeadPat"] = "happy";
        Check(persona.Alternatives["OnHeadPat"][0] == "첫째" && persona.Expression("OnHeadPat") == "shy", "Deep copy of alternatives and expressions");
        string path = Path.Combine(directory, "memory.json");
        AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(new DialogueMemory { CustomPersonas = new() { persona }, DialogueStyle = persona.Id }));
        var loaded = DialogueMemoryStore.Load(path).CustomPersonas[0];
        Check(loaded.Candidates("OnHeadPat").Count == 3 && loaded.Expression("OnHeadPat") == "shy", "Reload preserves candidates and expression");
        bool rejected = false;
        try { persona.SetEditorText("OnHeadPat", string.Join("\n---\n", Enumerable.Range(0, 6))); } catch (InvalidDataException) { rejected = true; }
        Check(rejected && persona.Candidates("OnHeadPat").Count == 3, "Invalid edit preserves old candidates");
        persona.SetEditorText("OnHeadPat", "");
        Check(persona.Line("OnHeadPat") == null, "Clear all candidates to inherit");
        persona.Expressions["OnHeadPat"] = "../bad";
        rejected = false;
        try { persona.Validate(); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Expression allowlist");
    }

    private static void TestPersonaFiles(string directory)
    {
        var persona = new CustomPersona { Name = "선생님", Role = "교사", Preferences = "차와 독서" };
        persona.SetEditorText("OnBoot", "안녕하세요\n---\n어서 와요");
        persona.Expressions["OnBoot"] = "happy";
        string path = Path.Combine(directory, "persona.json");
        PersonaFile.Export(path, persona);
        string original = File.ReadAllText(path);
        var imported = PersonaFile.Import(path);
        Check(imported.Id != persona.Id && imported.Id != PersonaFile.Import(path).Id && imported.Name == persona.Name && imported.Candidates("OnBoot").Count == 2 && imported.Expression("OnBoot") == "happy", "Independent identity and full roundtrip");
        Check(File.ReadAllText(path) == original, "Import does not rewrite file");
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool failed = false;
            try { PersonaFile.Export(path, new CustomPersona()); } catch (IOException) { failed = true; }
            Check(failed && File.ReadAllText(path) == original, "Failed export preserves old file");
        }
        foreach (string json in new[] { "null", "{}", "{broken", original.Replace("\"Version\": 1", "\"Version\": 99"), original.Replace("\"happy\"", "\"bad\"") })
        {
            File.WriteAllText(path, json);
            bool rejected = false;
            try { PersonaFile.Import(path); } catch (InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllText(path) == json, "Invalid package preserved and rejected");
        }
        File.WriteAllText(path, new string('x', 1024 * 1024 + 1));
        bool oversized = false;
        try { PersonaFile.Import(path); } catch (InvalidDataException) { oversized = true; }
        Check(oversized, "Bounded import size");
    }

    private static void TestPersonaMarkdown(string directory)
    {
        var persona = new CustomPersona { Name = "선생님", Role = "선생님 / 학생", Personality = "차분함\n장난기", SpeechStyle = "어미: ~군요", Preferences = "차" };
        persona.Lines["OnBoot"] = "첫 줄\n## Name — 제목 같은 대사\n```\n---\n끝\n";
        persona.SetEditorText("OnHeadPat", "괜찮아요\n---\n수업 중이에요");
        persona.Expressions["OnHeadPat"] = "shy";
        string path = Path.Combine(directory, "persona.md");
        PersonaFile.Export(path, persona);
        string markdown = File.ReadAllText(path);
        var imported = PersonaFile.Import(path);
        Check(imported.Id != persona.Id && imported.Name == persona.Name && imported.Personality == persona.Personality, "Independent identity and metadata");
        Check(imported.Line("OnBoot") == persona.Line("OnBoot") && imported.Candidates("OnHeadPat").SequenceEqual(persona.Candidates("OnHeadPat")) && imported.Expression("OnHeadPat") == "shy", "Fences, headings, trailing newline, candidates and expression roundtrip");
        Check(File.ReadAllText(path) == markdown, "Import does not rewrite Markdown");
        var windows = PersonaMarkdown.Import("\uFEFF" + markdown.Replace("\n", "\r\n"));
        Check(windows.Line("OnBoot") == imported.Line("OnBoot"), "BOM and Windows newlines");
        var edited = PersonaMarkdown.Import(markdown.Replace("~군요", "~란다"));
        Check(edited.SpeechStyle == "어미: ~란다", "Edit plain Markdown text");
        var editorCopy = imported.Copy();
        editorCopy.SetEditorText("OnBoot", imported.EditorText("OnBoot"));
        Check(editorCopy.Candidates("OnBoot").Count == 1 && editorCopy.Line("OnBoot") == imported.Line("OnBoot")!.Trim(), "Literal separator survives editor save");
        editorCopy.Lines["OnIdle"] = "첫 줄\n\\---\n\\경로\n끝";
        string escaped = editorCopy.EditorText("OnIdle");
        editorCopy.SetEditorText("OnIdle", escaped);
        Check(editorCopy.Line("OnIdle") == "첫 줄\n\\---\n\\경로\n끝", "Backslash escaping roundtrip");
        foreach (string bad in new[] {
            markdown.Replace("# Nanika Persona v1", "# Nanika Persona v2"),
            markdown + "## Name\n```\n중복\n```\n",
            markdown + "## Unknown\n```\n내용\n```\n",
            markdown + "## Line/OnBoot/6\n```\n초과\n```\n",
            markdown.Replace("## Line/OnHeadPat/2", "## Line/OnHeadPat/3"),
            markdown.Replace("## SpeechStyle", "# SpeechStyle"),
            markdown + "## Line/OnBoot/2\n```\n닫히지 않음",
            markdown.Replace("\nshy\n", "\nbad\n") })
        {
            bool rejected = false;
            try { PersonaMarkdown.Import(bad); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Malformed Markdown must not silently drop content");
        }
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool failed = false;
            try { PersonaFile.Export(path, new CustomPersona()); } catch (IOException) { failed = true; }
            Check(failed && File.ReadAllText(path) == markdown, "Locked Markdown preserved");
        }
    }

    private static void TestCustomChatRules(string directory)
    {
        var persona = new CustomPersona { ChatRules = new() { new() { Trigger = "다녀왔어", Reply = "어서 와요, 학생.", Expression = "happy" } } };
        persona.Validate();
        foreach (string input in new[] { "다녀왔어", " 다녀 왔어! ", "다녀왔어？" })
            Check(persona.MatchChat(input)?.Reply == "어서 와요, 학생.", "Normalized whole sentence");
        foreach (string input in new[] { "아직 안 다녀왔어", "다녀왔어 말고", "메모 추가 다녀왔어", "", new string('a', 101) })
            Check(persona.MatchChat(input) == null, "Do not match partial or unrelated input");
        var copy = persona.Copy(); copy.ChatRules[0].Reply = "복사본";
        Check(persona.ChatRules[0].Reply != copy.ChatRules[0].Reply, "Independent chat edits");
        persona.ChatRules.Add(new CustomChatRule { Trigger = "다녀 왔어!", Reply = "중복" });
        bool rejected = false;
        try { persona.Validate(); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Ambiguous duplicate rejected");
        foreach (var rule in new[] { new CustomChatRule { Trigger = "!!!", Reply = "x" }, new CustomChatRule { Trigger = "hi", Reply = "" }, new CustomChatRule { Trigger = "hi", Reply = "x", Expression = "bad" } })
        {
            rejected = false; try { rule.Validate(); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Malformed chat rule rejected");
        }
        Check(new CustomChatRule { Trigger = "Hello" }.Matches("HELLO!"), "Case normalization");
    }

    private static void TestCustomChatFiles(string directory)
    {
        var persona = new CustomPersona { ChatRules = new() { new() { Trigger = "수업 끝", Reply = "수고했어요.\n내일 또 봐요.", Expression = "happy" } } };
        string memoryPath = Path.Combine(directory, "memory.json");
        AtomicFileWriter.WriteAllText(memoryPath, JsonSerializer.Serialize(new DialogueMemory { CustomPersonas = new() { persona }, DialogueStyle = persona.Id }));
        Check(DialogueMemoryStore.Load(memoryPath).CustomPersonas[0].MatchChat("수업끝!")?.Expression == "happy", "Memory roundtrip");
        foreach (string extension in new[] { ".json", ".md" })
        {
            string path = Path.Combine(directory, "persona" + extension);
            PersonaFile.Export(path, persona);
            var imported = PersonaFile.Import(path);
            Check(imported.Id != persona.Id && imported.MatchChat("수업 끝")?.Reply == persona.ChatRules[0].Reply, "Portable chat roundtrip");
        }
        Check(PersonaMarkdown.Import(PersonaMarkdown.Export(new CustomPersona())).ChatRules.Count == 0, "Old/no-rule persona remains valid");
        string bad = PersonaMarkdown.Export(persona).Replace("Chat/1/", "Chat/2/");
        bool rejected = false;
        try { PersonaMarkdown.Import(bad); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Gapped rule numbering rejected");
    }

    private static void TestChatAliases(string directory)
    {
        var rule = new CustomChatRule { Trigger = "다녀왔어", Aliases = CustomChatRule.ParseAliases("나 왔어\r\n\r\n 돌아왔어 \n"), Reply = "어서 와요.", Expression = "happy" };
        var persona = new CustomPersona { ChatRules = new() { rule } };
        persona.Validate();
        foreach (string input in new[] { "다녀왔어", "나왔어!", "돌아왔어？" })
            Check(ReferenceEquals(persona.MatchChat(input), rule), "Aliases share one response and expression");
        foreach (string input in new[] { "아직 안 돌아왔어", "나 왔어 말고", "메모 추가 나 왔어", "왔다", "" })
            Check(persona.MatchChat(input) == null, "No partial or inferred match");
        var copy = persona.Copy(); copy.ChatRules[0].Aliases[0] = "복사본";
        Check(rule.Aliases[0] == "나 왔어", "Deep copy of aliases");
        foreach (var other in new[] {
            new CustomChatRule { Trigger = "나왔어!", Reply = "겹침" },
            new CustomChatRule { Trigger = "인사", Aliases = new() { "돌아 왔어" }, Reply = "겹침" },
            new CustomChatRule { Trigger = "인사", Aliases = new() { "다녀왔어" }, Reply = "겹침" } })
        {
            var conflict = new CustomPersona { ChatRules = new() { rule, other } };
            bool rejected = false;
            try { conflict.Validate(); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Primary/alias and alias/alias conflicts rejected");
        }
        foreach (var aliases in new List<string>[] { new() { "다녀 왔어!" }, new() { "나왔어", "나 왔어!" }, new() { "!!!" }, new() { "두\n줄" }, new() { new string('a', 101) }, Enumerable.Range(0, 10).Select(i => i.ToString()).ToList(), null! })
        {
            var invalid = rule.Copy(); invalid.Aliases = aliases;
            bool rejected = false;
            try { invalid.Validate(); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Invalid alias group rejected");
        }
        var maximum = rule.Copy(); maximum.Aliases = Enumerable.Range(0, 9).Select(i => "표현" + i).ToList(); maximum.Validate();
        Check(maximum.Inputs().Count() == 10, "Ten expressions per response");
    }

    private static void TestChatAliasFiles(string directory)
    {
        var persona = new CustomPersona { ChatRules = new() { new() { Trigger = "다녀왔어", Aliases = new() { "나 왔어", "돌아왔어" }, Reply = "어서 와요.", Expression = "happy" } } };
        string path = Path.Combine(directory, "memory.json");
        AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(new DialogueMemory { CustomPersonas = new() { persona }, DialogueStyle = persona.Id }));
        Check(DialogueMemoryStore.Load(path).CustomPersonas[0].MatchChat("나왔어")?.Expression == "happy", "Aliases survive memory reload");
        foreach (string extension in new[] { ".json", ".md" })
        {
            string export = Path.Combine(directory, "persona" + extension);
            PersonaFile.Export(export, persona);
            var imported = PersonaFile.Import(export);
            Check(imported.Id != persona.Id && imported.ChatRules[0].Aliases.SequenceEqual(persona.ChatRules[0].Aliases) && imported.MatchChat("돌아왔어")?.Reply == "어서 와요.", "Portable aliases roundtrip");
        }
        var legacy = JsonSerializer.Deserialize<CustomChatRule>("{\"Trigger\":\"안녕\",\"Reply\":\"반가워\",\"Expression\":\"normal\"}")!;
        legacy.Validate();
        Check(legacy.Aliases.Count == 0 && legacy.Matches("안녕!"), "Legacy JSON has no aliases");
        persona.ChatRules[0].Aliases.Clear();
        Check(PersonaMarkdown.Import(PersonaMarkdown.Export(persona)).ChatRules[0].Aliases.Count == 0, "Legacy/no-alias Markdown supported");
    }

    private static void TestChatAnswers(string directory)
    {
        var rule = new CustomChatRule { Trigger = "안녕", Aliases = new() { "반가워" }, Reply = "어서 와", Expression = "happy",
            AdditionalAnswers = new() { new() { Reply = "기다렸어", Expression = "shy" }, new() { Reply = "어서 와", Expression = "normal" } } };
        rule.Validate();
        var persona = new CustomPersona { ChatRules = new() { rule } };
        string? previous = null;
        for (int i = 0; i < 100; i++)
        {
            var chosen = persona.MatchChat(i % 2 == 0 ? "안녕" : "반가워")!.ChooseAnswer();
            Check(chosen.Reply != previous, "Aliases share last answer and duplicate text is excluded");
            Check(rule.Answers().Any(a => a.Reply == chosen.Reply && a.Expression == chosen.Expression), "Reply and expression stay paired");
            previous = chosen.Reply;
        }
        var copy = rule.Copy(); copy.AdditionalAnswers[0].Reply = "복사본";
        Check(rule.AdditionalAnswers[0].Reply == "기다렸어", "Candidate copy is independent");
        var single = new CustomChatRule { Trigger = "x", Reply = "유일", Expression = "sigh" };
        Check(single.ChooseAnswer().Reply == "유일" && single.ChooseAnswer().Expression == "sigh", "Single answer remains usable");
        single.AdditionalAnswers.Add(new() { Reply = "유일", Expression = "happy" });
        Check(single.ChooseAnswer().Reply == "유일", "All duplicate texts still yield an answer");
        foreach (var answers in new List<CustomChatAnswer>[] { null!, new() { null! }, new() { new() { Reply = "" } }, new() { new() { Reply = "x", Expression = "bad" } }, Enumerable.Range(0, 5).Select(i => new CustomChatAnswer { Reply = i.ToString() }).ToList() })
        {
            var invalid = rule.Copy(); invalid.AdditionalAnswers = answers;
            bool rejected = false; try { invalid.Validate(); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Invalid candidate data rejected");
        }
    }

    private static void TestChatAnswerFiles(string directory)
    {
        var persona = new CustomPersona { ChatRules = new() { new() { Trigger = "안녕", Reply = "어서 와", Expression = "happy",
            AdditionalAnswers = new() { new() { Reply = "반가워\n정말로", Expression = "shy" } } } } };
        string memoryPath = Path.Combine(directory, "memory.json");
        AtomicFileWriter.WriteAllText(memoryPath, JsonSerializer.Serialize(new DialogueMemory { CustomPersonas = new() { persona }, DialogueStyle = persona.Id }));
        Check(DialogueMemoryStore.Load(memoryPath).CustomPersonas[0].ChatRules[0].AdditionalAnswers[0].Expression == "shy", "Memory roundtrip");
        foreach (string extension in new[] { ".json", ".md" })
        {
            string path = Path.Combine(directory, "persona" + extension); PersonaFile.Export(path, persona);
            var imported = PersonaFile.Import(path);
            Check(imported.ChatRules[0].AdditionalAnswers[0].Reply == "반가워\n정말로" && imported.ChatRules[0].AdditionalAnswers[0].Expression == "shy", "Portable roundtrip");
        }
        var legacy = JsonSerializer.Deserialize<CustomChatRule>("{\"Trigger\":\"hi\",\"Reply\":\"hello\"}")!;
        legacy.Validate(); Check(legacy.AdditionalAnswers.Count == 0 && legacy.ChooseAnswer().Reply == "hello", "Old single answer compatibility");
        string md = PersonaMarkdown.Export(persona);
        foreach (string bad in new[] { md.Replace("/Answer/1/", "/Answer/2/"), md.Replace("/Answer/1/Expression", "/Answer/1/Missing") })
        {
            bool rejected = false; try { PersonaMarkdown.Import(bad); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Incomplete or gapped candidates rejected");
        }
    }

    private static void TestWindowPosition(string directory)
    {
        Check(!WindowPositionPolicy.CanDrag(true, 100, 100) && WindowPositionPolicy.CanDrag(false, 6, 0), "Locked drag blocked; unlocked drag allowed");
        Check(!WindowPositionPolicy.CanDrag(false, 5, 5) && !WindowPositionPolicy.CanDrag(false, double.NaN, 20), "Threshold and invalid displacement");
        Check(!WindowPositionPolicy.HasHome(null, 0) && !WindowPositionPolicy.HasHome(0, double.PositiveInfinity), "Invalid home disabled");
        var area = new System.Windows.Rect(0, 0, 1920, 1040);
        Check(WindowPositionPolicy.ClampHome(500, 300, 400, 500, area) == new System.Windows.Point(500, 300), "Home preserved within screen");
        Check(WindowPositionPolicy.ClampHome(3000, 2000, 400, 500, area) == new System.Windows.Point(1520, 540), "Offscreen home clamped");
        Check(WindowPositionPolicy.ClampHome(-100, -200, 400, 500, area) == new System.Windows.Point(0, 0), "Negative offscreen home clamped");
        Check(WindowPositionPolicy.ClampHome(100, 100, 2400, 1200, area) == new System.Windows.Point(0, 0), "Oversized window anchors accessibly");
        var negativeArea = new System.Windows.Rect(-1920, 40, 1920, 1000);
        Check(WindowPositionPolicy.ClampHome(-1600, 100, 400, 500, negativeArea) == new System.Windows.Point(-1600, 100), "Geometry accepts negative work area origin");
        bool rejected = false;
        try { WindowPositionPolicy.ClampHome(double.NaN, 0, 400, 500, area); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "Non-finite placement rejected");
    }

    private static void TestWindowPositionStorage(string directory)
    {
        string path = Path.Combine(directory, "memory.json");
        File.WriteAllText(path, "{\"WindowLeft\":20,\"WindowTop\":30}");
        var memory = DialogueMemoryStore.Load(path);
        Check(!memory.PositionLocked && memory.HomeLeft == null && memory.HomeTop == null, "Legacy data remains unlocked with no home");
        memory.PositionLocked = true; memory.HomeLeft = 100; memory.HomeTop = 200;
        AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory));
        memory = DialogueMemoryStore.Load(path);
        Check(memory.PositionLocked && memory.HomeLeft == 100 && memory.HomeTop == 200 && memory.WindowLeft == 20, "Home and last position stored independently");
        string before = File.ReadAllText(path);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool failed = false;
            try
            {
                SettingPersistence.TrySet(() => (memory.HomeLeft, memory.HomeTop),
                    value => { memory.HomeLeft = value.Item1; memory.HomeTop = value.Item2; }, ((double?)700, (double?)800),
                    () => { AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory)); return true; });
            }
            catch (IOException) { failed = true; }
            Check(failed && memory.HomeLeft == 100 && memory.HomeTop == 200 && File.ReadAllText(path) == before, "Failed home update preserves memory and disk");
        }
        Check(!SettingPersistence.TrySet(() => memory.PositionLocked, value => memory.PositionLocked = value, false, () => false) && memory.PositionLocked, "Failed lock save rolls back");
    }

    private static void TestHistoryDeleteConfirmation(string directory)
    {
        DialogueCatalog.Initialize(Path.Combine(AppContext.BaseDirectory, "Preview", "dialogue.json"));
        var previousStyle = DialogueCatalog.StyleProvider;
        var previousCustom = DialogueCatalog.CustomTextProvider;
        try
        {
            DialogueCatalog.CustomTextProvider = null;
            foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
            {
                DialogueCatalog.StyleProvider = () => style;
                string confirmation = DialogueCatalog.Text("history.DeleteHistory.Confirm");
                Check(confirmation.Contains("전체") && confirmation.Contains("삭제") && confirmation.Contains("되돌"),
                    "Deletion confirmation must explain scope and irreversibility");
            }
        }
        finally { DialogueCatalog.StyleProvider = previousStyle; DialogueCatalog.CustomTextProvider = previousCustom; }
    }

    private static void TestTextStatistics(string directory)
    {
        Check(TextStatistics.Count("") == new TextStatistics(0, 0, 0, 0), "Empty input");
        Check(TextStatistics.Count("안녕 세계") == new TextStatistics(5, 4, 2, 1), "Korean spaces");
        Check(TextStatistics.Count("a\r\nb\rc\n") == new TextStatistics(6, 3, 3, 4), "Mixed newlines");
        Check(TextStatistics.Count("👨‍👩‍👧‍👦 e\u0301") == new TextStatistics(3, 2, 2, 1), "Grapheme clusters");
        Check(TextStatistics.Count(" \t\n") == new TextStatistics(3, 0, 0, 2), "Whitespace");
        Check(TextStatistics.Count(new string('가', 100000)).Characters == 100000, "Input limit");
    }

    private static void TestReferenceImages(string directory)
    {
        string path = Path.Combine(directory, "reference.png");
        var pixels = new byte[3000 * 100 * 4];
        var bitmap = BitmapSource.Create(3000, 100, 96, 96, PixelFormats.Bgra32, null, pixels, 3000 * 4);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = File.Create(path)) encoder.Save(output);
        var loaded = ReferenceImageLoader.Load(path);
        Check(loaded.IsFrozen && loaded.PixelWidth == 2048 && loaded.PixelHeight <= 69, "Bounded aspect-ratio decode");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        var recent = ReferenceImageLoader.Remember(Enumerable.Range(0, 15).Select(i => Path.Combine(directory, i + ".png")), path);
        recent = ReferenceImageLoader.Remember(recent, path.ToUpperInvariant());
        Check(recent.Count == 10 && recent.Count(p => p.Equals(path, StringComparison.OrdinalIgnoreCase)) == 1, "Recent cap and case insensitive deduplication");
        string memoryPath = Path.Combine(directory, "memory.json");
        File.WriteAllText(memoryPath, "{}");
        Check(DialogueMemoryStore.Load(memoryPath).RecentReferenceImages.Count == 0, "Legacy compatibility");
        AtomicFileWriter.WriteAllText(memoryPath, JsonSerializer.Serialize(new DialogueMemory { RecentReferenceImages = recent }));
        Check(DialogueMemoryStore.Load(memoryPath).RecentReferenceImages.SequenceEqual(recent), "Recent paths persist");
        File.WriteAllText(path, "broken");
        bool rejected = false;
        try { ReferenceImageLoader.Load(path); } catch (Exception ex) when (ex is NotSupportedException or FileFormatException) { rejected = true; }
        Check(rejected, "Corrupt image rejected");
    }

    private static void TestSavedColors(string directory)
    {
        Check(SavedColor.FromColorRef(0x00332211) == "#112233" && SavedColor.FromColorRef(0) == "#000000", "COLORREF channel order");
        Check(SavedColor.IsHex("#abcdef") && !SavedColor.IsHex("#12345") && !SavedColor.IsHex("#123456\n") && !SavedColor.IsHex(null), "Strict RGB format");
        string path = Path.Combine(directory, "colors.json");
        File.WriteAllText(path, "{}");
        Check(DialogueMemoryStore.Load(path).SavedColors.Count == 0, "Legacy color defaults");
        var color = new SavedColor { Name = "피부 기본", Group = "피부", Hex = "#EFA080" };
        var memory = new DialogueMemory { SavedColors = new() { color } };
        SavedColor.ValidateAll(memory.SavedColors);
        AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory));
        var loaded = DialogueMemoryStore.Load(path).SavedColors.Single();
        Check(loaded.Id == color.Id && loaded.Hex == color.Hex && loaded.Group == color.Group, "Palette roundtrip");
        Check(!SettingPersistence.TrySet(() => memory.SavedColors, value => memory.SavedColors = value,
            new List<SavedColor>(), () => false) && memory.SavedColors.Single() == color, "Failed deletion rolls back");
        bool rejected = false;
        try { SavedColor.ValidateAll(new() { color, color }); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Duplicate color IDs rejected");
        color.Hex = "red";
        string invalid = JsonSerializer.Serialize(memory);
        File.WriteAllText(path, invalid);
        rejected = false;
        try { DialogueMemoryStore.Load(path); } catch (InvalidDataException) { rejected = true; }
        Check(rejected && File.ReadAllText(path) == invalid, "Invalid palette preserves original file");
    }

    private static void TestWorkNotes(string directory)
    {
        string path = Path.Combine(directory, "work-memory.json");
        File.WriteAllText(path, "{}");
        Check(DialogueMemoryStore.Load(path).WorkNotes.Count == 0, "Legacy memory defaults to no notes");
        var note = new WorkNote { Title = "그림 작업", Progress = "선화 완료", NextStep = "머리카락 채색",
            ProgramPath = Path.Combine(directory, "paint.exe") };
        var memory = new DialogueMemory { WorkNotes = new() { note } };
        WorkNote.ValidateAll(memory.WorkNotes);
        AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory));
        var loaded = DialogueMemoryStore.Load(path).WorkNotes.Single();
        Check(loaded.Id == note.Id && loaded.Progress == note.Progress && loaded.NextStep == note.NextStep &&
            loaded.ProgramPath == note.ProgramPath && !loaded.Completed, "Note and missing program link survive reload");
        var completed = new WorkNote { Id = note.Id, Title = note.Title, Progress = note.Progress,
            NextStep = note.NextStep, ProgramPath = note.ProgramPath, Completed = true };
        var updated = new List<WorkNote> { completed };
        Check(!SettingPersistence.TrySet(() => memory.WorkNotes, value => memory.WorkNotes = value, updated, () => false)
            && ReferenceEquals(memory.WorkNotes[0], note) && !note.Completed, "Failed completion preserves original note");
        Check(SettingPersistence.TrySet(() => memory.WorkNotes, value => memory.WorkNotes = value, updated,
            () => { AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory)); return true; }), "Completion saved");
        Check(DialogueMemoryStore.Load(path).WorkNotes.Single().Completed, "Completion survives restart");
        bool rejected = false;
        try { WorkNote.ValidateAll(new() { note, note }); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Duplicate IDs rejected");
        note.NextStep = new string('x', 2001);
        string invalid = JsonSerializer.Serialize(new DialogueMemory { WorkNotes = new() { note } });
        File.WriteAllText(path, invalid);
        rejected = false;
        try { DialogueMemoryStore.Load(path); } catch (InvalidDataException) { rejected = true; }
        Check(rejected && File.ReadAllText(path) == invalid, "Invalid notes do not overwrite original file");
    }

    private static void TestRegisteredPrograms(string directory)
    {
        var program = new RegisteredProgram { Name = "PAINT", Path = Path.Combine(directory, "paint.exe"), Commands = new() { "클튜 켜줘", "그림 그리자" } };
        RegisteredProgram.ValidateAll(new() { program });
        Check(program.Matches("클튜켜줘!") && program.Matches("그림 그리자") && !program.Matches("그림 그리자 말고"), "Exact launch aliases");
        bool rejected = false;
        try { RegisteredProgram.ValidateAll(new() { program, program }); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Duplicate commands rejected");
        string path = Path.Combine(directory, "memory.json");
        AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(new DialogueMemory { Programs = new() { program } }));
        Check(DialogueMemoryStore.Load(path).Programs[0].Matches("클튜 켜줘"), "Program settings roundtrip without launching");
        program.Path = "https://example.com";
        rejected = false; try { program.Validate(); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Non-file target rejected");
    }

    private static void Run(string name, Action<string> test)
    {
        string directory = Path.Combine(Path.GetTempPath(), "NanikaRegression-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            test(directory);
            Console.WriteLine("PASS: " + name);
        }
        catch (Exception ex)
        {
            failures++;
            Console.Error.WriteLine($"FAIL: {name}: {ex}");
        }
        finally
        {
            // 이 실행에서 만든 임시 폴더 바로 아래의 테스트 파일만 삭제합니다.
            foreach (string file in Directory.GetFiles(directory))
                File.Delete(file);
            Directory.Delete(directory);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void TestSettingsDefaults(string directory)
    {
        string path = Path.Combine(directory, "settings.json");
        var defaults = OpenAiSettingsStore.Load(path);
        Check(!defaults.Enabled && defaults.ApiKey == "", "Missing file should disable AI.");
        OpenAiSettingsStore.Save(new OpenAiSettings { Model = " gpt-5-mini ", ApiKey = "" }, path);
        var loaded = OpenAiSettingsStore.Load(path);
        Check(loaded.Model == "gpt-6-luna", "Legacy model mapping changed.");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        Check(json.RootElement.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(
            new[] { "Enabled", "Model", "ProtectedApiKey" }.Order()), "Settings schema changed.");
        Check(json.RootElement.GetProperty("ProtectedApiKey").GetString() == "", "Empty key changed.");
    }

    private static void TestSettingsFailure(string directory)
    {
        string path = Path.Combine(directory, "settings.json");
        OpenAiSettingsStore.Save(new OpenAiSettings { Model = "original" }, path);
        byte[] original = File.ReadAllBytes(path);
        // 이전 고정 임시 파일이 있어도 건드리지 않아야 합니다.
        File.WriteAllText(path + ".tmp", "another writer's data");
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool failed = false;
            try { OpenAiSettingsStore.Save(new OpenAiSettings { Model = "updated" }, path); }
            catch (IOException) { failed = true; }
            Check(failed, "Locked target should reject the save.");
            Check(original.SequenceEqual(File.ReadAllBytes(path)), "Old settings were damaged.");
            Check(Directory.GetFiles(directory, "*.tmp").Length == 1, "Temporary file leaked.");
        }
        OpenAiSettingsStore.Save(new OpenAiSettings { Model = " updated " }, path);
        Check(OpenAiSettingsStore.Load(path).Model == "updated", "Retry or model trimming failed.");
        Check(File.ReadAllText(path + ".tmp") == "another writer's data", "Shared temporary file was changed.");
    }

    private static void TestSettingsCorruption(string directory)
    {
        string path = Path.Combine(directory, "settings.json");
        foreach (string invalid in new[] { "{broken", "null", "{\"Enabled\":true,\"ProtectedApiKey\":\"not-base64!\"}" })
        {
            File.WriteAllText(path, invalid);
            Check(!OpenAiSettingsStore.Load(path).Enabled, "Invalid settings enabled AI.");
            Check(File.ReadAllText(path) == invalid, "Loading rewrote settings.");
        }
    }

    private static void TestSettingsProtection(string directory)
    {
        string path = Path.Combine(directory, "settings.json");
        const string syntheticKey = "nanika-regression-fake-key-not-valid-for-any-api";
        OpenAiSettingsStore.Save(new OpenAiSettings { Enabled = true, ApiKey = " " + syntheticKey + " " }, path);
        Check(!File.ReadAllText(path).Contains(syntheticKey), "Plaintext key was persisted.");
        var loaded = OpenAiSettingsStore.Load(path);
        Check(loaded.Enabled && loaded.ApiKey == syntheticKey, "DPAPI round trip failed.");
        OpenAiSettingsStore.Save(new OpenAiSettings { ApiKey = "" }, path);
        Check(OpenAiSettingsStore.Load(path).ApiKey == "", "Clearing the key failed.");
    }

    private static void TestMemoryCompatibility(string directory)
    {
        string path = Path.Combine(directory, "memory.json");
        Check(DialogueMemoryStore.Load(path).LaunchCount == 0, "First launch changed.");
        Check(!File.Exists(path), "Loading created a file.");
        string json = """
            {"Affinity":456,"LaunchCount":7,"DialogueStyle":"neutral",
             "History":[{"Dialogue":"기존 대화","EventName":"OnClick"}],
             "PlannerItems":[{"Type":0,"Title":"기존 할 일"}],"CharacterImagePaths":{"happy":"custom.png"}}
            """;
        File.WriteAllText(path, json);
        var memory = DialogueMemoryStore.Load(path);
        Check(memory.Affinity == 456 && memory.LaunchCount == 7 && memory.DialogueStyle == "neutral", "Existing state changed.");
        Check(memory.History[0].Dialogue == "기존 대화" && memory.PlannerItems[0].Title == "기존 할 일", "User records changed.");
        Check(memory.CharacterImagePaths["happy"] == "custom.png", "Custom image path changed.");
        Check(File.ReadAllText(path) == json, "Loading modified disk data.");
        File.WriteAllText(path, "{\"History\":null,\"PlannerItems\":null,\"CharacterImagePaths\":null}");
        memory = DialogueMemoryStore.Load(path);
        Check(memory.History.Count == 0 && memory.PlannerItems.Count == 0 && memory.CharacterImagePaths.Count == 0,
            "Null collections were not normalized.");
    }

    private static void TestMemoryFailure(string directory)
    {
        string path = Path.Combine(directory, "memory.json");
        foreach (string invalid in new[] { "", "{broken", "null", "[]", "{\"Affinity\":\"invalid\"}",
            "{\"History\":[null]}", "{\"History\":[{\"Dialogue\":null}]}",
            "{\"PlannerItems\":[null]}", "{\"PlannerItems\":[{\"Title\":null}]}" })
        {
            File.WriteAllText(path, invalid);
            bool failed = false;
            try { DialogueMemoryStore.Load(path); }
            catch (InvalidDataException ex) { failed = ex.Message.Contains(path); }
            Check(failed, "Invalid data must stop loading with its path.");
            Check(File.ReadAllText(path) == invalid, "Corrupt data was overwritten.");
        }
        File.WriteAllText(path, "{\"Affinity\":456}");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            bool failed = false;
            try { DialogueMemoryStore.Load(path); }
            catch (IOException ex) { failed = ex.Message.Contains(path); }
            Check(failed, "Locked file must not fall back to empty data.");
        }
        Check(DialogueMemoryStore.Load(path).Affinity == 456, "Locked data was lost.");
    }

    private static void TestMemoryLegacy(string directory)
    {
        string primary = Path.Combine(directory, "primary.json");
        string legacy = Path.Combine(directory, "legacy.json");
        Check(DialogueMemoryStore.Load(primary, legacy).Affinity == 0, "Fresh profile fallback failed.");
        File.WriteAllText(legacy, "{\"Affinity\":123}");
        Check(DialogueMemoryStore.Load(primary, legacy).Affinity == 123, "Legacy data was not loaded.");
        Check(DialogueMemoryStore.Load(Path.Combine(directory, "missing", "memory.json"), legacy).Affinity == 123,
            "Missing parent directory did not load legacy data.");
        File.WriteAllText(primary, "{\"Affinity\":456}");
        Check(DialogueMemoryStore.Load(primary, legacy).Affinity == 456, "Legacy data replaced newer data.");
        using (File.Open(primary, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            bool failed = false;
            try { DialogueMemoryStore.Load(primary, legacy); }
            catch (IOException) { failed = true; }
            Check(failed, "Locked primary fell back to stale legacy data.");
        }
        File.WriteAllText(primary, "{broken");
        bool corruptFailed = false;
        try { DialogueMemoryStore.Load(primary, legacy); }
        catch (InvalidDataException) { corruptFailed = true; }
        Check(corruptFailed && File.ReadAllText(primary) == "{broken", "Corrupt primary fell back to legacy data.");
        Check(File.ReadAllText(legacy) == "{\"Affinity\":123}", "Legacy file was modified.");
    }

    private static void TestPlannerRollback(string directory)
    {
        var first = new PlannerItem { Title = "first" };
        var second = new PlannerItem { Title = "second", Date = new DateTime(2026, 11, 20) };
        var third = new PlannerItem { Title = "third" };
        var items = new List<PlannerItem> { first, second, third };
        var added = new PlannerItem { Title = "new" };
        Check(!PlannerPersistence.TryAdd(items, added, () => false), "Failure was reported as success.");
        Check(items.SequenceEqual(new[] { first, second, third }), "Failed addition left a record.");
        Check(!PlannerPersistence.TryRemove(items, second, () => false), "Deletion failure was ignored.");
        Check(items.SequenceEqual(new[] { first, second, third }), "Failed deletion changed ordering or identity.");
        Check(!PlannerPersistence.TryComplete(second, () => false) && !second.IsCompleted, "Failed completion was not undone.");
        Check(!PlannerPersistence.TrySetDate(second, null, () => false) && second.Date == new DateTime(2026, 11, 20),
            "Failed date removal was not undone.");
        bool threw = false;
        try { PlannerPersistence.TryRemove(items, second, () => throw new IOException("simulated")); }
        catch (IOException) { threw = true; }
        Check(threw && items[1] == second, "Exception did not roll back and propagate.");
        int calls = 0;
        Check(!PlannerPersistence.TryRemove(items, added, () => { calls++; return true; }) && calls == 0,
            "Missing record unexpectedly triggered persistence.");
    }

    private static void TestPlannerDisk(string directory)
    {
        string path = Path.Combine(directory, "memory.json");
        var memory = new DialogueMemory();
        bool Save()
        {
            try { AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory)); return true; }
            catch (IOException) { return false; }
        }
        var item = new PlannerItem { Title = "일정", Date = new DateTime(2026, 11, 20) };
        Check(PlannerPersistence.TryAdd(memory.PlannerItems, item, Save), "Add failed.");
        Check(DialogueMemoryStore.Load(path).PlannerItems.Single().Title == "일정", "Added item did not persist.");
        byte[] before = File.ReadAllBytes(path);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Check(!PlannerPersistence.TryRemove(memory.PlannerItems, item, Save), "Locked disk did not fail.");
            Check(memory.PlannerItems.Single() == item, "Locked disk lost the in-memory item.");
            Check(before.SequenceEqual(File.ReadAllBytes(path)), "Locked disk lost persisted data.");
        }
        Check(PlannerPersistence.TrySetDate(item, null, Save), "Date clear failed.");
        Check(DialogueMemoryStore.Load(path).PlannerItems.Single().Date == null, "Cleared date did not persist.");
        Check(PlannerPersistence.TryComplete(item, Save), "Completion failed.");
        Check(DialogueMemoryStore.Load(path).PlannerItems.Single().IsCompleted, "Completion did not persist.");
        Check(PlannerPersistence.TryRemove(memory.PlannerItems, item, Save), "Delete failed.");
        Check(DialogueMemoryStore.Load(path).PlannerItems.Count == 0, "Delete did not persist.");
    }

    private static void TestTextPreview(string directory)
    {
        string Preview(string text) { using var reader = new StringReader(text); return TextFilePreview.Read(reader); }
        Check(Preview("") == "", "Empty file changed.");
        Check(Preview("첫줄\r\n둘째\r셋째\n넷째\n다섯째\n여섯째") ==
            string.Join(Environment.NewLine, "첫줄", "둘째", "셋째", "넷째", "다섯째"), "Line cap or newline handling failed.");
        Check(Preview("\n\n") == Environment.NewLine, "Empty line handling changed.");
        Check(Preview(new string('a', 180)) == new string('a', 180), "Exact boundary was truncated.");
        Check(Preview(new string('a', 181) + "\nnext") == new string('a', 180) + "…" + Environment.NewLine + "next",
            "Long line preview or following line changed.");
        Check(Preview(new string('a', 179) + "😀") == new string('a', 179) + "…", "Truncation split a surrogate pair.");
    }

    private static void TestPreviewReadLimit(string directory)
    {
        using var reader = new EndlessReader();
        string preview = TextFilePreview.Read(reader);
        Check(reader.ReadCount == TextFilePreview.MaximumCharactersRead, "Read budget exceeded.");
        Check(preview == new string('x', 180) + "…", "Bounded preview content was wrong.");
    }

    private sealed class EndlessReader : TextReader
    {
        public int ReadCount { get; private set; }
        public override int Peek() => 'x';
        public override int Read()
        {
            if (++ReadCount > TextFilePreview.MaximumCharactersRead)
                throw new InvalidOperationException("Unbounded input read.");
            return 'x';
        }
    }

    private static void TestImageImport(string directory)
    {
        string source = Path.Combine(directory, "chosen.png");
        string old = Path.Combine(directory, "normal.png");
        string savePath = Path.Combine(directory, "memory.json");
        File.WriteAllText(source, "new image bytes");
        File.WriteAllText(old, "old image bytes");
        var memory = new DialogueMemory { CharacterImagePaths = new() { ["normal"] = old, ["happy"] = old } };
        Check(CharacterImageImporter.TryImport(new Dictionary<string, string> { ["normal"] = source }, directory, memory, () =>
        {
            Check(File.ReadAllText(memory.CharacterImagePaths["normal"]) == "new image bytes", "Save ran before the copy completed.");
            AtomicFileWriter.WriteAllText(savePath, JsonSerializer.Serialize(memory));
            return true;
        }), "Import failed.");
        string imported = memory.CharacterImagePaths["normal"];
        Check(imported != source && imported != old && Path.GetExtension(imported) == ".png", "Import overwrote a source or changed extension.");
        Check(File.ReadAllText(old) == "old image bytes" && File.ReadAllText(source) == "new image bytes", "Original files were changed.");
        Check(memory.CharacterImagePaths["happy"] == old, "Unselected expression was lost.");
        Check(DialogueMemoryStore.Load(savePath).CharacterImagePaths["normal"] == imported, "Imported path did not persist.");
    }

    private static void TestImageImportFailure(string directory)
    {
        string source = Path.Combine(directory, "chosen.png");
        string old = Path.Combine(directory, "normal.png");
        File.WriteAllText(source, "new bytes");
        File.WriteAllText(old, "old bytes");
        var originalPaths = new Dictionary<string, string> { ["normal"] = old };
        var memory = new DialogueMemory { CharacterImagePaths = originalPaths };
        var sources = new Dictionary<string, string> { ["normal"] = source, ["happy"] = Path.Combine(directory, "missing.png") };
        int saves = 0;
        bool failed = false;
        try { CharacterImageImporter.TryImport(sources, directory, memory, () => { saves++; return true; }); }
        catch (FileNotFoundException) { failed = true; }
        Check(failed && saves == 0 && ReferenceEquals(originalPaths, memory.CharacterImagePaths), "Copy failure changed settings or attempted save.");
        Check(Directory.GetFiles(directory).Length == 2, "Partial copy was left behind.");
        sources.Remove("happy");
        Check(!CharacterImageImporter.TryImport(sources, directory, memory, () => false), "Failed save was reported as success.");
        Check(ReferenceEquals(originalPaths, memory.CharacterImagePaths) && Directory.GetFiles(directory).Length == 2,
            "Failed save did not restore paths and clean its files.");
        failed = false;
        try { CharacterImageImporter.TryImport(sources, directory, memory, () => throw new IOException("simulated save failure")); }
        catch (IOException) { failed = true; }
        Check(failed && ReferenceEquals(originalPaths, memory.CharacterImagePaths) && Directory.GetFiles(directory).Length == 2,
            "Save exception did not restore paths and clean its files.");
        Check(File.ReadAllText(old) == "old bytes" && File.ReadAllText(source) == "new bytes", "Failure damaged original images.");
    }

    private static void TestPortraitImport(string directory)
    {
        string source = Path.Combine(directory, "source.png");
        string old = Path.Combine(directory, "compact-portrait.png");
        string savePath = Path.Combine(directory, "memory.json");
        File.WriteAllText(source, "new portrait bytes");
        File.WriteAllText(old, "old portrait bytes");
        var memory = new DialogueMemory { CompactPortraitImagePath = old };
        Check(!CharacterImageImporter.TryImportPortrait(source, directory, memory, () => false), "Failed portrait save was reported as success.");
        Check(memory.CompactPortraitImagePath == old && Directory.GetFiles(directory).Length == 2, "Failed portrait save was not rolled back.");
        bool failed = false;
        int saves = 0;
        try
        {
            CharacterImageImporter.TryImportPortrait(source, directory, memory, () => { saves++; return true; },
                copiedPath => { Check(copiedPath != source, "Validation must check the copy."); throw new InvalidDataException("invalid image"); });
        }
        catch (InvalidDataException) { failed = true; }
        Check(failed && saves == 0 && memory.CompactPortraitImagePath == old && Directory.GetFiles(directory).Length == 2,
            "Validation failure changed the portrait or left a file.");
        int validations = 0;
        Check(CharacterImageImporter.TryImportPortrait(source, directory, memory, () =>
        {
            Check(validations == 1, "Save ran before validation.");
            AtomicFileWriter.WriteAllText(savePath, JsonSerializer.Serialize(memory));
            return true;
        }, copiedPath => { Check(File.ReadAllText(copiedPath) == "new portrait bytes", "Copy bytes changed."); validations++; }),
            "Portrait import failed.");
        Check(DialogueMemoryStore.Load(savePath).CompactPortraitImagePath == memory.CompactPortraitImagePath,
            "Portrait path did not persist.");
        Check(File.ReadAllText(old) == "old portrait bytes", "Old portrait was overwritten.");
    }

    private static void TestBitmapReuse(string directory)
    {
        string path = Path.Combine(directory, "first.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32,
            null, new byte[] { 0, 0, 255, 255 }, 4)));
        using (var stream = File.Create(path)) encoder.Save(stream);
        string other = Path.Combine(directory, "second.png");
        File.Copy(path, other);
        var first = CharacterBitmapLoader.LoadOrReuse(null, path);
        Check(first.IsFrozen && first.PixelWidth == 1, "Initial load failed.");
        Check(ReferenceEquals(first, CharacterBitmapLoader.LoadOrReuse(first, Path.Combine(directory, ".", "first.png"))),
            "Equivalent path was not reused.");
        Check(ReferenceEquals(first, CharacterBitmapLoader.LoadOrReuse(first, path.ToUpperInvariant())),
            "Windows case-insensitive path was not reused.");
        var second = CharacterBitmapLoader.LoadOrReuse(first, other);
        Check(!ReferenceEquals(first, second) && second.PixelWidth == 1, "Different file reused old bitmap.");
        bool failed = false;
        try { CharacterBitmapLoader.LoadOrReuse(first, Path.Combine(directory, "absent.png")); }
        catch (IOException) { failed = true; }
        Check(failed, "Missing new file silently reused old image.");
        for (int i = 0; i < 10; i++) { CharacterBitmapLoader.Load(path); CharacterBitmapLoader.LoadOrReuse(first, path); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) CharacterBitmapLoader.Load(path);
        long oldBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) CharacterBitmapLoader.LoadOrReuse(first, path);
        long newBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"Same-image managed allocations (100 calls): {oldBytes} -> {newBytes} bytes");
        Check(newBytes < oldBytes, "Repeated image allocations did not decrease.");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
    }

    private static void TestBitmapLoader(string directory)
    {
        string png = Path.Combine(directory, "valid.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32,
            null, new byte[] { 0, 0, 255, 255 }, 4)));
        using (var stream = File.Create(png)) encoder.Save(stream);
        var loaded = CharacterBitmapLoader.Load(png);
        Check(loaded.PixelWidth == 1 && loaded.PixelHeight == 1 && loaded.IsFrozen, "PNG decode failed.");
        using (File.Open(png, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        Check(CharacterBitmapLoader.LoadOrNull(null) == null && CharacterBitmapLoader.LoadOrNull("") == null,
            "Empty optional path should be ignored.");
        Check(CharacterBitmapLoader.LoadOrNull(Path.Combine(directory, "missing.png")) == null, "Missing optional image threw.");
        string corrupt = Path.Combine(directory, "corrupt.png");
        File.WriteAllText(corrupt, "not an image");
        Check(CharacterBitmapLoader.LoadOrNull(corrupt) == null, "Corrupt optional image should be ignored.");
        var memory = new DialogueMemory { CompactPortraitImagePath = png };
        int saves = 0;
        bool failed = false;
        try
        {
            CharacterImageImporter.TryImportPortrait(corrupt, directory, memory,
                () => { saves++; return true; }, path => { _ = CharacterBitmapLoader.Load(path); });
        }
        catch (Exception ex) when (ex is IOException || ex is NotSupportedException || ex is FormatException) { failed = true; }
        Check(failed && saves == 0 && memory.CompactPortraitImagePath == png && Directory.GetFiles(directory).Length == 2,
            "Actual image validation failure did not roll back.");
    }

    private static void TestSettingRollback(string directory)
    {
        var memory = new DialogueMemory { WeatherCity = "서울", DialogueStyle = "tsundere", ClipboardMonitorEnabled = false };
        Check(!SettingPersistence.TrySet(() => memory.WeatherCity, value => memory.WeatherCity = value, "부산", () => false),
            "Save failure was reported as success.");
        Check(memory.WeatherCity == "서울", "Failed city change was retained.");
        bool threw = false;
        try
        {
            SettingPersistence.TrySet(() => memory.ClipboardMonitorEnabled, value => memory.ClipboardMonitorEnabled = value,
                true, () => throw new IOException("simulated"));
        }
        catch (IOException)
        {
            threw = true;
            Check(!memory.ClipboardMonitorEnabled, "Rollback must occur before the caller reports an error.");
        }
        Check(threw, "Save exception was swallowed.");
    }

    private static void TestSettingDisk(string directory)
    {
        string path = Path.Combine(directory, "memory.json");
        var memory = new DialogueMemory { Affinity = 321 };
        bool Save() { AtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(memory)); return true; }
        Check(SettingPersistence.TrySet(() => memory.DialogueStyle, value => memory.DialogueStyle = value, "neutral", Save),
            "Style save failed.");
        Check(SettingPersistence.TrySet(() => memory.ClipboardMonitorEnabled, value => memory.ClipboardMonitorEnabled = value,
            true, Save), "Clipboard preference save failed.");
        var loaded = DialogueMemoryStore.Load(path);
        Check(loaded.DialogueStyle == "neutral" && loaded.ClipboardMonitorEnabled && loaded.Affinity == 321,
            "Preference save changed other data or failed to persist.");
    }

    private static void TestAppScanFailure(string directory)
    {
        string[] names = { "first", "second", "third" };
        foreach (Exception failure in new Exception[] { new System.ComponentModel.Win32Exception(5),
            new InvalidOperationException("unavailable"), new NotSupportedException("unavailable") })
        {
            int calls = 0;
            Check(!RunningAppSnapshot.TryRead(names, out var partial, name =>
            {
                calls++;
                if (name == "second") throw failure;
                return true;
            }), "Failed scan was reported as success.");
            Check(partial.Count == 0 && calls == 2, "Partial results escaped or failed scan continued.");
            Check(RunningAppSnapshot.TryRead(names, out var recovered, _ => true) && recovered.Count == 3,
                "Scan did not recover on the next attempt.");
        }
    }

    private static void TestAppScan(string directory)
    {
        Check(RunningAppSnapshot.TryRead(new[] { "EDITOR", "editor", "missing" }, out var result,
            name => !name.Equals("missing", StringComparison.OrdinalIgnoreCase)), "Successful scan failed.");
        Check(result.Count == 1 && result.Contains("Editor"), "Process names should be case insensitive.");
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        string absent = "NanikaAbsent_" + Guid.NewGuid().ToString("N");
        Check(RunningAppSnapshot.TryRead(new[] { current.ProcessName, absent }, out var actual), "Real process scan failed.");
        Check(actual.Contains(current.ProcessName) && !actual.Contains(absent), "Real process snapshot was incorrect.");
    }

    private sealed class TimerTestClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }

    private const string ForecastJson = """{"daily":{"time":["2026-11-15","2026-11-16"],"temperature_2m_min":[-2.5,3],"temperature_2m_max":[10.5,12],"weather_code":[0,61],"precipitation_probability_max":[0,100]}}""";

    private static void TestCurrentConditions(string directory)
    {
        var weather = CurrentConditionsParser.ParseWeather("""{"current":{"temperature_2m":-12.5,"apparent_temperature":-20,"weather_code":999}}""");
        Check(weather.Temperature == -12.5 && weather.ApparentTemperature == -20 && weather.WeatherCode == 999,
            "Negative temperature or unknown code changed.");
        var air = CurrentConditionsParser.ParseAirQuality("""{"current":{"pm10":0,"pm2_5":35.5}}""");
        Check(air.Pm10 == 0 && air.Pm25 == 35.5, "Valid air quality values changed.");
    }

    private static void TestCurrentConditionsFailures(string directory)
    {
        const string weather = """{"current":{"temperature_2m":10,"apparent_temperature":5,"weather_code":0}}""";
        const string air = """{"current":{"pm10":30,"pm2_5":15}}""";
        void Reject(string json, bool isWeather)
        {
            bool rejected = false;
            try
            {
                if (isWeather) CurrentConditionsParser.ParseWeather(json);
                else CurrentConditionsParser.ParseAirQuality(json);
            }
            catch (JsonException) { rejected = true; }
            Check(rejected, "Invalid current conditions accepted: " + json);
        }
        foreach (string invalid in new[] { "{", "[]", "null", "{}", "{\"current\":null}", "{\"current\":[]}" })
        { Reject(invalid, true); Reject(invalid, false); }
        foreach (string value in new[] { "null", "\"10\"", "true", "1e999" })
        {
            Reject(weather.Replace(":10", ":" + value), true);
            Reject(weather.Replace(":5", ":" + value), true);
            Reject(air.Replace(":30", ":" + value), false);
            Reject(air.Replace(":15", ":" + value), false);
        }
        Reject(weather.Replace("temperature_2m", "missing"), true);
        Reject(weather.Replace("weather_code", "missing"), true);
        Reject(weather.Replace(":0", ":1.5"), true);
        Reject(air.Replace("pm10", "missing"), false);
        Reject(air.Replace(":30", ":-1"), false);
        Reject(air.Replace(":15", ":-0.1"), false);
    }

    private static void TestDailyForecast(string directory)
    {
        var forecasts = DailyForecastParser.Parse(ForecastJson);
        Check(forecasts.Count == 2 && forecasts[0].Date == new DateTime(2026, 11, 15) &&
            forecasts[0].MinimumTemperature == -2.5 && forecasts[0].MaximumTemperature == 10.5 &&
            forecasts[1].WeatherCode == 61 && forecasts[0].PrecipitationProbability == 0 &&
            forecasts[1].PrecipitationProbability == 100, "Forecast values changed.");
        foreach (string replacement in new[] { "null", "[]", "[null]", "[\"bad\",-1]", "[101,1e999]" })
        {
            var result = DailyForecastParser.Parse(ForecastJson.Replace("[0,100]", replacement));
            Check(result.All(x => x.PrecipitationProbability == null), "Missing/invalid optional value was fabricated.");
            Check(result[1].MaximumTemperature == 12, "Optional failure discarded temperature.");
        }
        var missing = DailyForecastParser.Parse(ForecastJson.Replace(",\"precipitation_probability_max\":[0,100]", ""));
        Check(missing.All(x => x.PrecipitationProbability == null), "Absent probability was not optional.");
        var shortArray = DailyForecastParser.Parse(ForecastJson.Replace("[0,100]", "[12.5]"));
        Check(shortArray[0].PrecipitationProbability == 12.5 && shortArray[1].PrecipitationProbability == null,
            "Short optional array or fractional probability failed.");
    }

    private static void TestDailyForecastFailures(string directory)
    {
        Check(DailyForecastParser.Parse("{\"daily\":{\"time\":[]}}").Count == 0, "Empty forecast failed.");
        foreach (string invalid in new[] { "{", "[]", "{}", "{\"daily\":null}", "{\"daily\":{\"time\":null}}",
            ForecastJson.Replace("[-2.5,3]", "[-2.5]"), ForecastJson.Replace("[10.5,12]", "[10.5,12,13]"),
            ForecastJson.Replace("[-2.5,3]", "[null,3]"), ForecastJson.Replace("[-2.5,3]", "[1e999,3]"),
            ForecastJson.Replace("[0,61]", "[0,1.5]"), ForecastJson.Replace("2026-11-16", "2026-02-30"),
            ForecastJson.Replace("temperature_2m_max", "missing") })
        {
            bool failed = false;
            try { DailyForecastParser.Parse(invalid); } catch (JsonException) { failed = true; }
            Check(failed, "Invalid required forecast was accepted: " + invalid);
        }
    }

    private static void TestCharacterSequence(string directory)
    {
        var clock = new TimerTestClock();
        var state = new InteractionReactionState(clock);
        Check(state.Select("OnHeadPat", "tsundere", 299) == "reaction.HeadFirst.Reserved.tsundere", "First/low affinity incorrect.");
        Check(state.Select("OnHeadPat", "tsundere", 300) == "reaction.HeadAgain.Warm.tsundere", "Second/middle affinity incorrect.");
        Check(state.Select("OnHeadPat", "tsundere", 800) == "reaction.HeadBoundary.Close.tsundere", "Repeated boundary incorrect.");
        Check(state.Select("OnHeadPat", "tsundere", 1000) == "reaction.HeadBoundary.Close.tsundere", "Repeat count should saturate.");
        clock.Advance(TimeSpan.FromSeconds(46));
        Check(state.Select("OnHeadPat", "tsundere", 799) == "reaction.RespectPause.Warm.tsundere", "Respectful return missing.");
        Check(state.Select("OnBodyClick", "tsundere", 500) == "reaction.BodyFirst.Warm.tsundere", "Changed action kept old sequence.");
        Check(state.Select("OnBodyClick", "tsundere", 500) == "reaction.BodyAgain.Warm.tsundere", "Body repeat missing.");
        Check(state.Select("OnBodyClickCombo", "tsundere", 500) == "reaction.BodyCombo.Warm.tsundere", "Combo missing.");
        Check(state.Select("OnAffinityStageUp", "tsundere", 500) == null, "Stage-up was replaced.");
    }

    private static void TestCharacterAfterglow(string directory)
    {
        var clock = new TimerTestClock();
        var state = new InteractionReactionState(clock);
        state.Select("OnHeadPat", "neutral", 500);
        clock.Advance(TimeSpan.FromSeconds(19));
        Check(state.Select("OnIdle", "neutral", 500) == null, "Afterglow appeared too early.");
        clock.Advance(TimeSpan.FromSeconds(1));
        Check(state.Select("OnIdle", "neutral", 500) == "reaction.AfterPat.Warm.neutral", "Afterglow missing.");
        Check(state.Select("OnAutoTalk", "neutral", 500) == null, "Afterglow repeated without touch.");
        state.Select("OnBodyClick", "neutral", 500);
        clock.Advance(TimeSpan.FromSeconds(20));
        Check(state.Select("OnIdle", "neutral", 500) == null, "Afterglow cooldown ignored.");
        clock.Advance(TimeSpan.FromSeconds(100));
        Check(state.Select("OnAutoTalk", "neutral", 500) == "reaction.AfterPlay.Warm.neutral", "Cooldown did not release.");
        state.Reset();
        state.Select("OnHeadPat", "neutral", 500);
        state.Select("OnHeadPat", "neutral", 500);
        state.Select("OnHeadPat", "neutral", 500);
        clock.Advance(TimeSpan.FromSeconds(30));
        Check(state.Select("OnIdle", "neutral", 500) == null, "Boundary was followed by unsolicited afterglow.");
        state.Reset();
        state.Select("OnBodyClick", "neutral", 500);
        clock.Advance(TimeSpan.FromSeconds(181));
        Check(state.Select("OnIdle", "neutral", 500) == null, "Stale afterglow was shown.");
    }

    private static void TestCharacterPersona(string directory)
    {
        var clock = new TimerTestClock();
        var state = new InteractionReactionState(clock);
        state.Select("OnHeadPat", "littleSister", 900);
        clock.Advance(TimeSpan.FromSeconds(30));
        Check(state.Select("OnIdle", "roliBaba", 900) == null, "Old persona memory leaked.");
        Check(state.Select("OnHeadPat", "roliBaba", 900) == "reaction.HeadFirst.Close.roliBaba", "Persona sequence did not reset.");
        state.Reset();
        clock.Advance(TimeSpan.FromSeconds(30));
        Check(state.Select("OnIdle", "roliBaba", 900) == null, "Explicit reset kept afterglow.");
        Check(state.Select("OnHeadPat", "newPersona", 900) == null, "Unknown persona used another persona's reactions.");
        Check(new InteractionReactionState(clock).Select("OnIdle", "tsundere", 900) == null, "New session inherited memory.");
    }

    private static void TestTimerChoiceContext(string directory)
    {
        foreach (var expected in new[] { FocusTimerState.Running, FocusTimerState.Paused })
        {
            var snapshot = new TimerChoiceContext(3, expected);
            Check(snapshot.Matches(3, expected, false), "Current timer choice rejected.");
            Check(!snapshot.Matches(4, expected, false), "Replaced or toggled timer accepted old choice.");
            Check(!snapshot.Matches(3, expected, true), "Completion notice discarded.");
            foreach (var actual in Enum.GetValues<FocusTimerState>())
                if (actual != expected) Check(!snapshot.Matches(3, actual, false), "Changed timer state accepted.");
        }
        var clock = new TimerTestClock();
        var timer = new FocusTimer(clock);
        timer.StartMinutes(1, false);
        var before = new TimerChoiceContext(1, timer.State);
        clock.Advance(TimeSpan.FromMinutes(1));
        Check(timer.Tick() && !before.Matches(1, timer.State, true), "Expired timer could be paused by an old question.");
        foreach (string phrase in new[] { "타이머 도와줘", "타이머 관리", "타이머 상태" })
            Check(ConversationStarter.FindTopic(phrase) == "timerControl", "Timer starter missing.");
        var choices = new ChoiceConversationState();
        foreach (string topic in new[] { "timerRunning", "timerPaused" })
        {
            choices.Begin("neutral", topic);
            Check(choices.Choose(0, "neutral") == $"choice.{topic}.0", "Timer answer mismatch.");
            Check(choices.Choose(1, "neutral") == null, "Timer action repeated.");
        }
    }

    private static void TestConversationStarters(string directory)
    {
        foreach (var (text, topic) in new[] { ("잠깐 수다", "cycle"), ("수다 떨자!", "chat"), ("이야기하자", "chat"),
            ("대화하자", "chat"), ("심심해", "chat"), ("뭐 좋아해?", "taste"), ("같이 쉬자", "restPlan"),
            ("휴식 도와줘", "restPlan"), ("집중하자", "focusPlan"), ("집중 도와줘", "focusPlan"),
            ("날씨 도와줘", "weatherMenu"), ("일정 도와줘", "plannerMenu") })
            Check(ConversationStarter.FindTopic(text) == topic, "Starter mapping failed.");
        foreach (string text in new[] { "날씨 서울", "내일 날씨 부산", "메모 추가 집중하자", "같이 쉬자고 했어", "집중하지 말자", "수다 떨자 말고", new string('a', 81) })
            Check(ConversationStarter.FindTopic(text) == null, "Existing command or ordinary sentence intercepted.");
        foreach (var (text, left, right, expected) in new[] {
            ("25분", "25분 집중 시작", "50분 집중 시작", 0), ("50분", "25분 집중 시작", "50분 집중 시작", 1),
            ("지금", "현재 날씨", "내일 날씨", 0), ("내일", "현재 날씨", "내일 날씨", 1),
            ("목록", "일정 목록", "등록 방법", 0), ("5분", "5분 휴식 시작", "타이머 없이 쉬기", 0) })
            Check(ChoiceConversationState.MatchText(text, left, right) == expected, "Context-specific short answer failed.");
        Check(ChoiceConversationState.MatchText("25분", "현재 날씨", "내일 날씨") == null, "Short answer leaked across contexts.");
        foreach (string topic in new[] { "focusPlan", "weatherMenu", "plannerMenu" })
        {
            var state = new ChoiceConversationState();
            string next = state.NextTopic;
            state.Begin("neutral", topic);
            Check(state.Choose(1, "neutral") == $"choice.{topic}.1", "Functional selection failed.");
            Check(state.Choose(0, "neutral") == null && state.NextTopic == next, "Functional topic changed automatic sequence or repeated.");
        }
    }

    private static void TestTypedChoices(string directory)
    {
        foreach (string text in new[] { "같이 쉬자", " 같이쉬자! ", "첫 번째", "첫번째 답변" })
            Check(ChoiceConversationState.MatchText(text, "같이 쉬자", "조금만 더 할게") == 0, "First typed choice missed.");
        foreach (string text in new[] { "조금만 더 할게", "조금만더할게.", "두 번째", "두번째 답변" })
            Check(ChoiceConversationState.MatchText(text, "같이 쉬자", "조금만 더 할게") == 1, "Second typed choice missed.");
        foreach (string text in new[] { "", " ", "1", "2", "아니 같이 쉬자 말고", "메모 추가 같이 쉬자", "같이 쉬자?", "날씨 서울", new string('a', 81) })
            Check(ChoiceConversationState.MatchText(text, "같이 쉬자", "조금만 더 할게") == null, "Ordinary input consumed as a choice.");
        var clock = new TimerTestClock();
        var state = new ChoiceConversationState(clock);
        Check(!state.HasPendingFor("neutral"), "Empty state allows typed reply.");
        state.Begin("neutral");
        Check(state.HasPendingFor("neutral") && !state.HasPendingFor("tsundere"), "Persona guard failed.");
        clock.Advance(TimeSpan.FromSeconds(30));
        Check(!state.HasPendingFor("neutral"), "Expired typed reply allowed.");
        state.Begin("neutral");
        state.Choose(0, "neutral");
        Check(!state.HasPendingFor("neutral"), "Consumed typed reply remained pending.");
    }

    private static void TestChoiceFollowUps(string directory)
    {
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
        foreach (var (topic, option, next) in new[] { ("rest", 0, "restPlan"), ("mood", 1, "carePlan"),
            ("chat", 0, "chatPlan"), ("chatPlan", 0, "taste"), ("chatPlan", 1, "pastime") })
        {
            var clock = new TimerTestClock();
            var state = new ChoiceConversationState(clock);
            state.Begin(style, topic);
            string? answer = state.Choose(option, style);
            Check(answer != null && ChoiceConversationState.FollowUpFor(answer) == next, "Wrong follow-up branch.");
            string scheduled = state.NextTopic;
            state.Begin(style, next);
            if (next.EndsWith("Plan")) Check(state.NextTopic == scheduled, "Follow-up changed automatic topic order.");
            state.Cancel();
            Check(state.Choose(0, style) == null, "Cancelled follow-up accepted.");
            state.Begin(style, next);
            clock.Advance(TimeSpan.FromSeconds(30));
            Check(state.Choose(1, style) == null, "Expired follow-up accepted.");
        }
        foreach (string key in new[] { "choice.rest.1", "choice.restPlan.0", "choice.restPlan.1", "choice.carePlan.0", "choice.carePlan.1", "choice.taste.0" })
            Check(ChoiceConversationState.FollowUpFor(key) == null, "Terminal answer unexpectedly opens a question.");
    }

    private static void TestWindowPointerPolicy(string directory)
    {
        foreach (var point in new[] { new System.Windows.Point(-180, 50), new System.Windows.Point(381, 50),
            new System.Windows.Point(50, -1), new System.Windows.Point(50, 621), new System.Windows.Point(double.NaN, 50) })
            Check(WindowPointerPolicy.GetResizeEdges(point, 380, 620) == 0, "Popup/outside coordinate starts resizing.");
        Check(WindowPointerPolicy.GetResizeEdges(new System.Windows.Point(0, 0), 380, 620) == 5, "Top-left resize broken.");
        Check(WindowPointerPolicy.GetResizeEdges(new System.Windows.Point(380, 620), 380, 620) == 10, "Bottom-right resize broken.");
        Check(WindowPointerPolicy.GetResizeEdges(new System.Windows.Point(100, 100), 380, 620) == 0, "Interior starts resizing.");
        var label = new System.Windows.Controls.TextBlock { Text = "선택" };
        var border = new System.Windows.Controls.Border { Child = label };
        var button = new System.Windows.Controls.Button { Content = border };
        Check(WindowPointerPolicy.IsControlInput(button) && WindowPointerPolicy.IsControlInput(label), "Button content input was not protected.");
        Check(WindowPointerPolicy.IsControlInput(new System.Windows.Controls.TextBox()), "Text input was not protected.");
        Check(!WindowPointerPolicy.IsControlInput(new System.Windows.Controls.Border()), "Character surface incorrectly protected.");
    }

    private static void TestChoiceShortcuts(string directory)
    {
        foreach (var (key, expected) in new[] {
            (System.Windows.Input.Key.D1, 0), (System.Windows.Input.Key.NumPad1, 0),
            (System.Windows.Input.Key.D2, 1), (System.Windows.Input.Key.NumPad2, 1) })
        {
            Check(ChoiceConversationShortcut.GetOption(key, System.Windows.Input.Key.None, System.Windows.Input.ModifierKeys.Alt) == expected, "Alt shortcut failed.");
            Check(ChoiceConversationShortcut.GetOption(System.Windows.Input.Key.System, key, System.Windows.Input.ModifierKeys.Alt) == expected, "WPF SystemKey shortcut failed.");
            foreach (var modifiers in new[] { System.Windows.Input.ModifierKeys.None, System.Windows.Input.ModifierKeys.Control,
                System.Windows.Input.ModifierKeys.Alt | System.Windows.Input.ModifierKeys.Control,
                System.Windows.Input.ModifierKeys.Alt | System.Windows.Input.ModifierKeys.Shift })
                Check(ChoiceConversationShortcut.GetOption(key, System.Windows.Input.Key.None, modifiers) == null, "Ordinary input or other shortcut intercepted.");
        }
        Check(ChoiceConversationShortcut.GetOption(System.Windows.Input.Key.D3, System.Windows.Input.Key.None, System.Windows.Input.ModifierKeys.Alt) == null, "Unknown answer shortcut accepted.");
    }

    private static void TestChoiceConversation(string directory)
    {
        var clock = new TimerTestClock();
        var state = new ChoiceConversationState(clock);
        clock.Advance(TimeSpan.FromMinutes(4));
        Check(!state.IsDue, "Question appeared too soon after startup.");
        clock.Advance(TimeSpan.FromMinutes(1));
        Check(state.IsDue, "Startup delay never released.");
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
        {
            Check(state.Begin(style) == "rest", "Topic rotation failed.");
            Check(!state.IsDue, "Question cooldown missing.");
            Check(state.Choose(0, style) == "choice.rest.0", "First answer mapping failed.");
            Check(state.Choose(1, style) == null, "Double click accepted twice.");
            Check(state.Begin(style) == "mood", "Mood topic missing.");
            clock.Advance(TimeSpan.FromSeconds(29));
            Check(state.Choose(1, style) == "choice.mood.1", "Second answer mapping failed.");
            Check(state.Begin(style) == "chat", "Chat topic missing.");
            clock.Advance(TimeSpan.FromSeconds(30));
            Check(state.Choose(0, style) == null, "Expired answer accepted.");
            Check(state.Begin(style) == "taste", "Taste topic missing from rotation.");
            Check(state.Choose(0, style) == "choice.taste.0", "Taste choice mapping failed.");
            Check(state.Begin(style) == "pastime", "Pastime topic missing from rotation.");
            Check(state.Choose(1, style) == "choice.pastime.1", "Pastime choice mapping failed.");
        }
        state.Begin("neutral");
        Check(state.Choose(0, "tsundere") == null, "Answer crossed personas.");
        state.Begin("neutral");
        state.Cancel();
        Check(state.Choose(0, "neutral") == null, "Replaced speech retained choice.");
        state.Begin("neutral");
        Check(state.Choose(2, "neutral") == null, "Invalid option accepted.");
        clock.Advance(TimeSpan.FromMinutes(14));
        Check(!state.IsDue, "Automatic cooldown too short.");
        clock.Advance(TimeSpan.FromMinutes(1));
        Check(state.IsDue, "Automatic cooldown never expired.");
        Check(!ChoiceConversationState.Supports("custom"), "Unknown persona accepted.");
        Check(state.Begin("neutral", "taste") == "taste", "Direct taste command failed.");
        Check(state.NextTopic == "pastime", "Direct topic did not advance sequence.");
        Check(state.Choose(1, "neutral") == "choice.taste.1", "Direct topic answer failed.");
        bool rejected = false;
        try { state.Begin("neutral", "unknown"); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "Unknown topic accepted.");
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Preview", "dialogue.json")));
        var messages = json.RootElement.GetProperty("messages");
        foreach (string topic in new[] { "rest", "mood", "chat", "taste", "pastime", "restPlan", "carePlan", "chatPlan", "focusPlan", "weatherMenu", "plannerMenu", "timerRunning", "timerPaused", "customTimer" })
        foreach (string part in new[] { "prompt", "0", "1" })
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
            Check(!string.IsNullOrWhiteSpace(messages.GetProperty($"choice.{topic}.{part}").GetProperty(style).GetString()), "Missing choice dialogue.");
    }

    private static void TestReactionMotion(string directory)
    {
        var profiles = new HashSet<ReactionMotion>();
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
        {
            var normal = CharacterReactionMotion.Select($"reaction.AfterAppreciation.Warm.{style}")!.Value;
            var care = CharacterReactionMotion.Select($"reaction.AfterCare.Warm.{style}")!.Value;
            profiles.Add(normal);
            Check(Math.Abs(normal.Angle) <= 3 && Math.Abs(normal.X) <= 4 && Math.Abs(normal.Y) <= 7, "Excessive motion.");
            Check(Math.Abs(care.Angle) < Math.Abs(normal.Angle) && care.Seconds >= normal.Seconds, "Care is not gentler.");
            foreach (double peak in new[] { normal.Angle, normal.X, normal.Y })
            {
                var animation = CharacterReactionMotion.CreateAnimation(peak, normal.Seconds);
                Check(animation.FillBehavior == System.Windows.Media.Animation.FillBehavior.Stop, "Animation retains displaced value.");
                Check(animation.KeyFrames[0].Value == 0 && animation.KeyFrames[^1].Value == 0, "Motion does not return to origin.");
                Check(animation.KeyFrames[1].Value == peak && animation.KeyFrames[^1].KeyTime.TimeSpan == animation.Duration.TimeSpan, "Incorrect peak or end time.");
            }
        }
        Check(profiles.Count == 4, "Persona motion profiles are identical.");
        foreach (string? key in new string?[] { null, "", "reaction.Bad.Warm.neutral", "reaction.AfterCare.Bad.neutral", "reaction.AfterCare.Warm.other" })
            Check(CharacterReactionMotion.Select(key) == null, "Unknown reaction has motion.");
        var layer = new System.Windows.Controls.Grid();
        var motion = new CharacterReactionMotion(layer);
        var transforms = (TransformGroup)layer.RenderTransform;
        var rotation = (RotateTransform)transforms.Children[0];
        var shift = (TranslateTransform)transforms.Children[1];
        for (int i = 0; i < 20; i++) motion.Play("reaction.Reunion.Close.littleSister", true);
        Check(transforms.Children.Count == 2 && rotation.HasAnimatedProperties, "Repeated playback grows transforms or fails to start.");
        motion.Play("reaction.Reunion.Close.littleSister", false);
        Check(!rotation.HasAnimatedProperties && !shift.HasAnimatedProperties && rotation.Angle == 0 && shift.X == 0 && shift.Y == 0, "Disabled motion does not cancel cleanly.");
        motion.Play("reaction.HeadAgain.Warm.tsundere", true);
        motion.Stop();
        Check(!rotation.HasAnimatedProperties && !shift.HasAnimatedProperties, "Drag cancellation retained clocks.");
    }

    private static void TestCare(string directory)
    {
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
        {
            var clock = new TimerTestClock();
            var state = new InteractionReactionState(clock);
            foreach (var (affinity, tier) in new[] { (299, "Reserved"), (300, "Warm"), (800, "Close") })
            foreach (string phrase in new[] { "피곤해", "피곤해요", "힘들어", "힘들어요", "지쳤어", "지쳤어요", "오늘 힘들었어", "오늘 힘들었어요", "  피곤해...  " })
            {
                state.Reset();
                state.RecordConversation(style, phrase);
                clock.Advance(TimeSpan.FromSeconds(120));
                Check(state.Select("OnAutoTalk", style, affinity) == null, "Care triggered unsolicited speech.");
                Check(state.Select("OnBodyClick", style, affinity) == $"reaction.AfterCare.{tier}.{style}", "Care phrase/tier/threshold failed.");
                clock.Advance(TimeSpan.FromSeconds(20));
                Check(state.Select("OnIdle", style, affinity) == null, "Care was followed by self-focused touch afterglow.");
                Check(state.Select("OnBodyClick", style, affinity) == $"reaction.BodyAgain.{tier}.{style}", "Care repeated.");
            }
            foreach (string phrase in new[] { "안 피곤해", "피곤하지 않아", "힘들어요?", "메모 추가 피곤해", "친구가 힘들어", "피곤해도 괜찮아" })
            {
                state.Reset();
                state.RecordConversation(style, phrase);
                Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Unrelated phrase matched care.");
            }
            state.RecordConversation(style, "피곤해");
            clock.Advance(TimeSpan.FromSeconds(121));
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Care did not expire.");
            state.RecordConversation(style, "피곤해");
            state.RecordConversation(style, "고마워");
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.AfterAppreciation.Warm.{style}", "Latest appreciation did not replace care.");
            state.RecordConversation(style, "피곤해");
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadBoundary.Warm.{style}", "Care bypassed boundary.");
            state.RecordConversation(style, "피곤해");
            Check(state.Select("OnBodyClickCombo", style, 500) == $"reaction.BodyCombo.Warm.{style}", "Care bypassed combo.");
            state.RecordConversation(style, "피곤해");
            state.Reset();
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Reset retained care.");
            state.RecordConversation(style, "피곤해");
            string other = style == "neutral" ? "tsundere" : "neutral";
            Check(state.Select("OnHeadPat", other, 500) == $"reaction.HeadFirst.Warm.{other}", "Care crossed personas.");
        }
    }

    private static void TestAppreciation(string directory)
    {
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
        {
            var clock = new TimerTestClock();
            var state = new InteractionReactionState(clock);
            foreach (string phrase in new[] { "고마워", "고마워요", "감사해", "감사해요", "감사합니다", "잘했어", "잘했어요", "수고했어", "수고했어요", "  잘했어!!  " })
            {
                state.Reset();
                state.RecordConversation(style, phrase);
                clock.Advance(TimeSpan.FromSeconds(120));
                Check(state.Select("OnIdle", style, 500) == null, "Appreciation triggered unsolicited speech.");
                Check(state.Select("OnHeadPat", style, 500) == $"reaction.AfterAppreciation.Warm.{style}", "Appreciation phrase or boundary not recognized.");
                Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadAgain.Warm.{style}", "Appreciation repeated.");
            }
            foreach (string phrase in new[] { "", "고마워하지 마", "안 고마워", "잘했어?", "메모 추가 고마워", "친구가 잘했어", "날씨 서울" })
            {
                state.Reset();
                state.RecordConversation(style, phrase);
                Check(state.Select("OnBodyClick", style, 500) == $"reaction.BodyFirst.Warm.{style}", "Unrelated input treated as appreciation.");
            }
            state.RecordConversation(style, "고마워");
            clock.Advance(TimeSpan.FromSeconds(121));
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Stale appreciation was remembered.");
            state.RecordConversation(style, "고마워");
            state.RecordConversation(style, "날씨 서울");
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadAgain.Warm.{style}", "New topic did not clear appreciation.");
            state.RecordConversation(style, "잘했어");
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadBoundary.Warm.{style}", "Appreciation bypassed boundary.");
            state.RecordConversation(style, "고마워");
            Check(state.Select("OnBodyClickCombo", style, 500) == $"reaction.BodyCombo.Warm.{style}", "Appreciation replaced combo boundary.");
            state.RecordConversation(style, "고마워");
            state.Reset();
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Reset retained appreciation.");
            state.RecordConversation(style, "고마워");
            string other = style == "neutral" ? "tsundere" : "neutral";
            Check(state.Select("OnHeadPat", other, 500) == $"reaction.HeadFirst.Warm.{other}", "Appreciation crossed personas.");
        }
    }

    private static void TestConversationContinuity(string directory)
    {
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
        {
            var clock = new TimerTestClock();
            var state = new InteractionReactionState(clock);
            state.Select("OnHeadPat", style, 500);
            clock.Advance(TimeSpan.FromMinutes(10));
            state.RecordConversation(style);
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Recent conversation was ignored.");
            state.RecordConversation(style);
            clock.Advance(TimeSpan.FromSeconds(30));
            Check(state.Select("OnIdle", style, 500) == null, "Old touch afterglow interrupted new topic.");
            clock.Advance(TimeSpan.FromSeconds(569));
            Check(state.Select("OnBodyClick", style, 500) == $"reaction.BodyFirst.Warm.{style}", "Conversation silence threshold was too short.");
            clock.Advance(TimeSpan.FromMinutes(10));
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.Reunion.Warm.{style}", "Reunion never resumed after conversation.");
            state.Select("OnHeadPat", style, 500);
            state.RecordConversation(style);
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadBoundary.Warm.{style}", "Conversation bypassed repeated-touch boundary.");
            state.RecordConversation(style);
            clock.Advance(TimeSpan.FromSeconds(20));
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.RespectPause.Warm.{style}", "Conversation erased respected pause.");
            state.RecordConversation(style);
            state.Reset();
            clock.Advance(TimeSpan.FromHours(1));
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Reset retained interaction history.");
            string other = style == "neutral" ? "tsundere" : "neutral";
            state.RecordConversation(other);
            clock.Advance(TimeSpan.FromMinutes(10));
            Check(state.Select("OnHeadPat", other, 500) == $"reaction.HeadFirst.Warm.{other}", "Conversation persona change retained old touch history.");
            state.RecordConversation(other);
            clock.Advance(TimeSpan.FromMinutes(10));
            Check(state.Select("OnHeadPat", other, 500) == $"reaction.Reunion.Warm.{other}", "Exact conversation threshold failed.");
        }
    }

    private static void TestCharacterReunion(string directory)
    {
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
        {
            foreach (var (affinity, tier) in new[] { (299, "Reserved"), (300, "Warm"), (800, "Close") })
            {
                var clock = new TimerTestClock();
                var state = new InteractionReactionState(clock);
                clock.Advance(TimeSpan.FromHours(1));
                Check(state.Select("OnHeadPat", style, affinity) == $"reaction.HeadFirst.{tier}.{style}", "First-ever touch pretended to remember a reunion.");
                clock.Advance(TimeSpan.FromSeconds(599));
                Check(state.Select("OnHeadPat", style, affinity) == $"reaction.HeadFirst.{tier}.{style}", "Reunion appeared too early.");
                clock.Advance(TimeSpan.FromMinutes(10));
                Check(state.Select("OnAutoTalk", style, affinity) == null, "Automatic speech consumed reunion.");
                Check(state.Select("OnBodyClick", style, affinity) == $"reaction.Reunion.{tier}.{style}", "Reunion threshold or changed touch kind failed.");
                Check(state.Select("OnBodyClick", style, affinity) == $"reaction.BodyAgain.{tier}.{style}", "Reunion repeated.");
                clock.Advance(TimeSpan.FromMinutes(10));
                Check(state.Select("OnBodyClickCombo", style, affinity) == $"reaction.BodyCombo.{tier}.{style}", "Reunion replaced combo boundary.");
                state.Reset();
                clock.Advance(TimeSpan.FromMinutes(10));
                Check(state.Select("OnHeadPat", style, affinity) == $"reaction.HeadFirst.{tier}.{style}", "Reset retained reunion memory.");
                clock.Advance(TimeSpan.FromMinutes(10));
                string other = style == "neutral" ? "tsundere" : "neutral";
                Check(state.Select("OnHeadPat", other, affinity) == $"reaction.HeadFirst.{tier}.{other}", "Reunion leaked across personas.");
            }
        }
    }

    private static void TestRespectfulPause(string directory)
    {
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
        {
            var clock = new TimerTestClock();
            var state = new InteractionReactionState(clock);
            state.Select("OnBodyClickCombo", style, 500);
            clock.Advance(TimeSpan.FromSeconds(19));
            Check(state.Select("OnIdle", style, 500) == null, "Combo sent unsolicited afterglow.");
            Check(state.Select("OnHeadPat", style, 500) != $"reaction.RespectPause.Warm.{style}", "Pause accepted too early.");
            state.Select("OnBodyClickCombo", style, 500);
            clock.Advance(TimeSpan.FromSeconds(20));
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.RespectPause.Warm.{style}", "20-second return missing.");
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadAgain.Warm.{style}", "Acknowledgment repeated or sequence not restarted.");
            state.Select("OnBodyClickCombo", style, 500);
            clock.Advance(TimeSpan.FromSeconds(121));
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Stale pause remembered.");
            state.Select("OnBodyClickCombo", style, 500);
            state.Reset();
            clock.Advance(TimeSpan.FromSeconds(20));
            Check(state.Select("OnHeadPat", style, 500) == $"reaction.HeadFirst.Warm.{style}", "Reset retained pause.");
        }
    }

    private static void TestCharacterReactionData(string directory)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Preview", "dialogue.json")));
        var events = json.RootElement.GetProperty("events");
        var texts = new HashSet<string>();
        string[] contexts = { "HeadFirst", "HeadAgain", "HeadBoundary", "BodyFirst", "BodyAgain", "BodyCombo", "AfterPat", "AfterPlay", "RespectPause", "Reunion", "AfterAppreciation", "AfterCare" };
        var expressions = new HashSet<string> { "normal", "happy", "shy", "sigh", "surprised" };
        foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
            foreach (string tier in new[] { "Reserved", "Warm", "Close" })
                foreach (string context in contexts)
                {
                    var choices = events.GetProperty($"reaction.{context}.{tier}.{style}");
                    Check(choices.GetArrayLength() >= 2, "Reaction has no variation.");
                    foreach (var choice in choices.EnumerateArray())
                    {
                        string text = choice.GetProperty("dialogue").GetString()!;
                        Check(!string.IsNullOrWhiteSpace(text) && expressions.Contains(choice.GetProperty("expression").GetString()!), "Invalid authored reaction.");
                        texts.Add(text);
                        if (style == "littleSister") Check(!text.Contains("주인님"), "Maid persona leaked into sister.");
                        if (style == "neutral") Check(!text.Contains("오빠"), "Sister persona leaked into maid.");
                    }
                }
        Check(texts.Count >= 128, "Reaction variety was lost.");
    }

    private static void TestCurrencyAliases(string directory)
    {
        var oldCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
            foreach (string text in new[] { "1000달러", "1,000 USD", " 1000.00usd ", "01000.000\tUSD" })
            {
                Check(CurrencyRequestParser.Parse(text, out var request) == CurrencyRequestError.None &&
                    request!.Amount == 1000 && request.Code == "USD" && request.Key == "currency:USD:1000", "USD alias failed: " + text);
            }
            foreach (string text in new[] { "25엔", "25엔화", "25jpy" })
                Check(CurrencyRequestParser.Parse(text, out var r) == CurrencyRequestError.None && r!.Key == "currency:JPY:25", "JPY alias failed.");
            Check(CurrencyRequestParser.Parse("12.5 유로", out var euro) == CurrencyRequestError.None && euro!.Key == "currency:EUR:12.5", "EUR failed.");
            var gate = new PendingRequestGate();
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            CurrencyRequestParser.Parse("100달러", out var first);
            CurrencyRequestParser.Parse("100.00 USD", out var second);
            var running = gate.TryRunAsync(first!.Key, () => done.Task);
            Check(!gate.TryRunAsync(second!.Key, () => throw new Exception("Duplicate executed")).GetAwaiter().GetResult(), "Equivalent amount was not blocked.");
            done.SetResult(true);
            running.GetAwaiter().GetResult();
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = oldCulture; }
    }

    private static void TestCurrencyInvalid(string directory)
    {
        foreach (string text in new[] { "", "1,5달러", "1,,000USD", "1 00달러", "-1USD", "1e3USD", "100원", "100USD extra", new string('1', 257) })
            Check(CurrencyRequestParser.Parse(text, out var request) == CurrencyRequestError.Format && request == null, "Bad format accepted: " + text);
        foreach (string text in new[] { "0USD", "0.00엔", "999999999999999999999999999999999999USD" })
            Check(CurrencyRequestParser.Parse(text, out var request) == CurrencyRequestError.Amount && request == null, "Bad amount accepted.");
    }

    private static void TestRequestCount(string directory)
    {
        var gate = new PendingRequestGate();
        var first = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Check(gate.Count == 0, "Initial count not zero.");
        var a = gate.TryRunAsync("a", () => first.Task);
        var b = gate.TryRunAsync("b", () => second.Task);
        Check(gate.Count == 2, "Overlapping requests not counted.");
        Check(!gate.TryRunAsync("a", () => Task.CompletedTask).GetAwaiter().GetResult() && gate.Count == 2,
            "Duplicate changed count.");
        second.SetResult(true);
        b.GetAwaiter().GetResult();
        Check(gate.Count == 1, "First completion hid remaining request.");
        first.SetException(new IOException("test failure"));
        try { a.GetAwaiter().GetResult(); } catch (IOException) { }
        Check(gate.Count == 0, "Failure left status active.");
    }

    private static void TestPendingRequests(string directory)
    {
        var gate = new PendingRequestGate();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var first = gate.TryRunAsync("weather:Seoul", () => { calls++; return completion.Task; });
        Check(!first.IsCompleted, "Request did not remain pending.");
        for (int i = 0; i < 100; i++)
            Check(!gate.TryRunAsync("WEATHER:SEOUL", () => { calls++; return Task.CompletedTask; }).GetAwaiter().GetResult(),
                "Duplicate request started.");
        Check(gate.TryRunAsync("weather:Busan", () => { calls++; return Task.CompletedTask; }).GetAwaiter().GetResult(),
            "Different city was blocked.");
        Check(gate.TryRunAsync("air:Seoul", () => { calls++; return Task.CompletedTask; }).GetAwaiter().GetResult(),
            "Different request type was blocked.");
        Check(calls == 3, "Duplicate operation executed.");
        completion.SetResult(true);
        Check(first.GetAwaiter().GetResult(), "Original request failed.");
        Check(gate.TryRunAsync("weather:Seoul", () => Task.CompletedTask).GetAwaiter().GetResult(), "Completed key was retained.");
    }

    private static void TestPendingRequestFailures(string directory)
    {
        var gate = new PendingRequestGate();
        foreach (Func<Task> operation in new Func<Task>[] {
            () => throw new IOException("sync"),
            () => Task.FromException(new IOException("async")),
            () => Task.FromCanceled(new CancellationToken(true)) })
        {
            bool failed = false;
            try { gate.TryRunAsync("key", operation).GetAwaiter().GetResult(); }
            catch (Exception ex) when (ex is IOException or OperationCanceledException) { failed = true; }
            Check(failed, "Failure was swallowed.");
            Check(gate.TryRunAsync("key", () => Task.CompletedTask).GetAwaiter().GetResult(), "Failed key remained blocked.");
        }
    }

    private static void TestLiveSeoulWeather(string directory)
    {
        Check(WeatherCommandParser.Normalize("날씨 서울") == "날씨 서울", "Seoul command changed.");
        using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var place = new GeocodingService(client).FindAsync("서울").GetAwaiter().GetResult();
        Check(place != null && place.Latitude > 37 && place.Latitude < 38 && place.Longitude > 126 && place.Longitude < 128,
            "Seoul was not resolved.");
        string url = "https://api.open-meteo.com/v1/forecast?latitude=" + place!.LatitudeText +
            "&longitude=" + place.LongitudeText + "&current=temperature_2m,apparent_temperature,weather_code&timezone=auto";
        var weather = CurrentConditionsParser.ParseWeather(client.GetStringAsync(url).GetAwaiter().GetResult());
        Console.WriteLine($"Live result: {place.Name}; weather code {weather.WeatherCode}");
    }

    private static void TestWeatherCommands(string directory)
    {
        foreach (var pair in new[] {
            ("날씨 서울", "날씨 서울"), ("서울 날씨 알려줘", "날씨 서울"),
            ("서울의 날씨 알려 주세요!", "날씨 서울"), ("내일 서울 날씨", "날씨 내일 서울"),
            ("서울 내일 날씨 어때?", "날씨 내일 서울"), ("날씨 내일 서울", "날씨 내일 서울"),
            ("이번 주 부산 날씨 알려줘요", "주간 날씨 부산"), ("주간 날씨 서울", "주간 날씨 서울"),
            ("날씨 서울 내일", "날씨 내일 서울"), ("오늘날씨알려줘", "날씨"),
            ("내일 날씨 어때요", "날씨 내일"), ("  서울   날씨  ", "날씨 서울"),
            ("날씨 New York", "날씨 New York"), ("날씨", "날씨") })
            Check(WeatherCommandParser.Normalize(pair.Item1) == pair.Item2, "Weather command failed: " + pair.Item1);
        foreach (string text in new[] { "날씨에 대한 이야기를 해줘", "서울 여행 추천해줘", "일정 내일 날씨 확인", new string('x', 201) })
            Check(WeatherCommandParser.Normalize(text) == null, "Non-command captured: " + text);
    }

    private static void TestKoreanGeocoding(string directory)
    {
        using var handler = new GeocodingHandler();
        using var client = new System.Net.Http.HttpClient(handler);
        var service = new GeocodingService(client);
        handler.Responses.Enqueue("{}");
        handler.Responses.Enqueue("""{"results":[{"name":"wrong","latitude":1,"longitude":2,"country_code":"US"},{"name":"서울특별시","latitude":37.566,"longitude":126.9784,"country_code":"KR"}]}""");
        Check(service.FindAsync("서울").GetAwaiter().GetResult()!.Name == "서울특별시", "Korean fallback failed.");
        Check(handler.Requests.Count == 2 && handler.Requests[1].Contains("name=Seoul&count=10"), "Fallback query incorrect.");
        handler.Requests.Clear();
        handler.Json = """{"results":[{"name":"서울","latitude":37.5,"longitude":127}]}""";
        Check(service.FindAsync("서울").GetAwaiter().GetResult() != null && handler.Requests.Count == 1, "Successful query retried.");
        handler.Json = "{}";
        handler.Requests.Clear();
        Check(service.FindAsync("알수없는지역").GetAwaiter().GetResult() == null && handler.Requests.Count == 1, "Unknown city fabricated.");
        handler.Responses.Enqueue("{}");
        handler.Responses.Enqueue("""{"results":[{"name":"foreign","latitude":1,"longitude":2,"country_code":"US"}]}""");
        Check(service.FindAsync("서울특별시").GetAwaiter().GetResult() == null, "Foreign fallback accepted.");
        handler.Requests.Clear();
        handler.Status = System.Net.HttpStatusCode.ServiceUnavailable;
        try { service.FindAsync("서울").GetAwaiter().GetResult(); } catch (System.Net.Http.HttpRequestException) { }
        Check(handler.Requests.Count == 1, "HTTP failure triggered alias retry.");
    }

    private sealed class GeocodingHandler : System.Net.Http.HttpMessageHandler
    {
        public string Json = "{}";
        public System.Net.HttpStatusCode Status = System.Net.HttpStatusCode.OK;
        public Uri? RequestedUri;
        public Queue<string> Responses = new();
        public List<string> Requests = new();
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequestedUri = request.RequestUri;
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new System.Net.Http.HttpResponseMessage(Status)
            { Content = new System.Net.Http.StringContent(Responses.Count > 0 ? Responses.Dequeue() : Json) });
        }
    }

    private static void TestGeocoding(string directory)
    {
        using var handler = new GeocodingHandler
        {
            Json = """{"results":[{"name":"서울","latitude":37.5,"longitude":127.25},{"name":"ignored"}]}"""
        };
        using var client = new System.Net.Http.HttpClient(handler);
        var service = new GeocodingService(client);
        var oldCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
            var place = service.FindAsync("서울 & 인천").GetAwaiter().GetResult();
            Check(place != null && place.Name == "서울" && place.LatitudeText == "37.5" && place.LongitudeText == "127.25",
                "First result or invariant coordinates changed.");
            Check(handler.RequestedUri!.AbsoluteUri == "https://geocoding-api.open-meteo.com/v1/search?name=" +
                Uri.EscapeDataString("서울 & 인천") + "&count=1&language=ko&format=json", "Request parameters or city escaping changed.");
            handler.Json = """{"results":[{"name":null,"latitude":0,"longitude":0}]}""";
            Check(service.FindAsync("fallback").GetAwaiter().GetResult()!.Name == "fallback", "Missing name fallback changed.");
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = oldCulture; }
    }

    private static void TestGeocodingFailures(string directory)
    {
        using var handler = new GeocodingHandler();
        using var client = new System.Net.Http.HttpClient(handler);
        var service = new GeocodingService(client);
        foreach (string json in new[] { "{}", "{\"results\":[]}" })
        {
            handler.Json = json;
            Check(service.FindAsync("city").GetAwaiter().GetResult() == null, "Empty results must return null.");
        }
        foreach (string json in new[] { "{", "{\"results\":null}", "{\"results\":[{}]}" })
        {
            handler.Json = json;
            bool failed = false;
            try { service.FindAsync("city").GetAwaiter().GetResult(); }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException) { failed = true; }
            Check(failed, "Malformed response was treated as valid.");
        }
        handler.Status = System.Net.HttpStatusCode.ServiceUnavailable;
        bool httpFailed = false;
        try { service.FindAsync("city").GetAwaiter().GetResult(); }
        catch (System.Net.Http.HttpRequestException) { httpFailed = true; }
        Check(httpFailed, "HTTP failure was swallowed.");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        bool wasCanceled = false;
        try { service.FindAsync("city", canceled.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { wasCanceled = true; }
        Check(wasCanceled, "Cancellation was swallowed.");
        handler.Status = System.Net.HttpStatusCode.OK;
        handler.Json = "{}";
        Check(service.FindAsync("city").GetAwaiter().GetResult() == null, "Shared client cannot recover after failure.");
    }

    private static void TestDueReminderSelector(string directory)
    {
        DateTime now = new(2026, 11, 15, 12, 0, 0);
        PlannerItem? Previous(List<PlannerItem> items) => items.Where(item => item.Type == PlannerItemType.Reminder &&
            !item.IsCompleted && item.Date.HasValue && item.Date.Value <= now).OrderBy(item => item.Date).FirstOrDefault();
        var random = new Random(17);
        var items = new List<PlannerItem>();
        Check(DueReminderSelector.Find(items, now) == null, "Empty list returned a reminder.");
        for (int i = 0; i < 500; i++)
        {
            items.Add(new PlannerItem { Type = (PlannerItemType)random.Next(3), IsCompleted = random.Next(4) == 0,
                Date = i % 7 == 0 ? null : now.AddMinutes(random.Next(-10, 11)) });
            Check(ReferenceEquals(Previous(items), DueReminderSelector.Find(items, now)), "Selection differs from old query.");
        }
        var first = new PlannerItem { Type = PlannerItemType.Reminder, Date = now };
        var second = new PlannerItem { Type = PlannerItemType.Reminder, Date = now };
        Check(ReferenceEquals(DueReminderSelector.Find(new() { first, second }, now), first), "Tie or exact deadline changed.");
        first.IsCompleted = true;
        Check(ReferenceEquals(DueReminderSelector.Find(new() { first, second }, now), second), "Completed reminder was selected.");
        Check(DueReminderSelector.Find(new() { new PlannerItem { Type = PlannerItemType.Reminder, Date = now.AddTicks(1) } }, now) == null,
            "Future reminder was selected.");
        for (int i = 0; i < 100; i++) { Previous(items); DueReminderSelector.Find(items, now); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) Previous(items);
        long oldBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) DueReminderSelector.Find(items, now);
        long newBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"Reminder search allocations (1000 calls / 500 items): {oldBytes} -> {newBytes} bytes");
        Check(newBytes < oldBytes, "Selector did not reduce allocations.");
    }

    private static void TestRememberedTimerMinutes(string directory)
    {
        var clock = new TimerTestClock();
        var timer = new FocusTimer(clock);
        Check(timer.FocusMinutes == 25 && timer.BreakMinutes == 5, "Incorrect initial durations.");
        timer.StartMinutes(40, false);
        clock.Advance(TimeSpan.FromMinutes(40));
        Check(timer.Tick(), "Custom focus did not finish.");
        timer.StartMinutes(10, true);
        Check(timer.FocusMinutes == 40 && timer.BreakMinutes == 10, "Break overwrote focus duration.");
        timer.Stop();
        Check(timer.FocusMinutes == 40 && timer.BreakMinutes == 10, "Stop erased remembered durations.");
        timer.StartMinutes(timer.FocusMinutes, false);
        Check(timer.Remaining == TimeSpan.FromMinutes(40) && !timer.IsBreak, "Next focus lost custom duration.");
        foreach (int invalid in new[] { 0, -1, 1441, int.MaxValue })
        {
            bool rejected = false;
            try { timer.StartMinutes(invalid, true); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected && timer.FocusMinutes == 40 && timer.BreakMinutes == 10 && !timer.IsBreak &&
                timer.Remaining == TimeSpan.FromMinutes(40), "Invalid start changed timer or remembered duration.");
        }
        timer.StartMinutes(25, false);
        Check(timer.FocusMinutes == 25 && timer.BreakMinutes == 10, "Preset failed to update focus only.");
        var fresh = new FocusTimer();
        Check(fresh.FocusMinutes == 25 && fresh.BreakMinutes == 5, "Durations leaked to a new session.");
    }

    private static void TestCustomMinutes(string directory)
    {
        foreach (var pair in new[] { ("1", 1), ("1440", 1440), (" 90 ", 90), ("005", 5) })
        {
            Check(FocusTimer.TryParseMinutes(pair.Item1, out int minutes) && minutes == pair.Item2,
                "Valid custom duration rejected.");
            var timer = new FocusTimer(new TimerTestClock());
            timer.Start(TimeSpan.FromMinutes(minutes), true);
            Check(timer.Remaining == TimeSpan.FromMinutes(pair.Item2) && timer.IsBreak, "Duration did not reach timer.");
        }
        foreach (string? text in new string?[] { null, "", " ", "0", "-1", "+1", "1441", "1.5", "1,000", "1e2", "10분", "999999999999999" })
            Check(!FocusTimer.TryParseMinutes(text, out int minutes) && minutes == 0, "Invalid custom duration accepted.");
    }

    private static void TestFocusTimer(string directory)
    {
        var clock = new TimerTestClock();
        var timer = new FocusTimer(clock);
        Check(timer.State == FocusTimerState.Idle && !timer.Tick(), "New timer should be idle.");
        timer.Start(TimeSpan.FromMinutes(25), false);
        clock.Advance(TimeSpan.FromMinutes(24));
        Check(timer.Remaining == TimeSpan.FromMinutes(1) && !timer.Tick(), "Timer completed early.");
        clock.Advance(TimeSpan.FromMinutes(1));
        Check(timer.Tick() && timer.State == FocusTimerState.Finished && timer.Remaining == TimeSpan.Zero,
            "Exact deadline did not complete.");
        Check(!timer.Tick(), "Completion should fire only once.");
        timer.Start(TimeSpan.FromMinutes(5), true);
        clock.Advance(TimeSpan.FromMinutes(10));
        Check(timer.IsBreak && timer.Tick() && timer.Remaining == TimeSpan.Zero, "Delayed tick or break restart failed.");
    }

    private static void TestFocusTimerControls(string directory)
    {
        var clock = new TimerTestClock();
        var timer = new FocusTimer(clock);
        timer.Start(TimeSpan.FromMinutes(50), false);
        clock.Advance(TimeSpan.FromMinutes(10));
        timer.Pause();
        clock.Advance(TimeSpan.FromHours(1));
        Check(timer.Remaining == TimeSpan.FromMinutes(40) && !timer.Tick(), "Paused timer advanced.");
        timer.Resume();
        clock.Advance(TimeSpan.FromMinutes(39));
        Check(timer.Remaining == TimeSpan.FromMinutes(1), "Resume lost the remaining time.");
        bool failed = false;
        try { timer.Start(TimeSpan.Zero, true); } catch (ArgumentOutOfRangeException) { failed = true; }
        Check(failed && !timer.IsBreak && timer.Remaining == TimeSpan.FromMinutes(1), "Invalid start changed the timer.");
        timer.Stop();
        clock.Advance(TimeSpan.FromHours(1));
        Check(timer.State == FocusTimerState.Idle && timer.Remaining == TimeSpan.Zero && !timer.Tick(), "Canceled timer fired.");
        timer.Start(TimeSpan.FromSeconds(1), false);
        clock.Advance(TimeSpan.FromSeconds(1));
        timer.Pause();
        Check(timer.Tick(), "Pause at the deadline lost completion.");
    }

    private static void TestFocusTimerLayout(string directory)
    {
        // 코드 비하인드와 이벤트를 제거한 XAML만 로드해 실제 사용자 프로필에 접근하지 않습니다.
        var document = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Preview", "MainWindow.xaml"));
        var events = new HashSet<string> { "Click", "KeyDown", "Loaded", "SizeChanged", "LocationChanged", "DragOver", "Drop" };
        foreach (var attribute in document.Descendants().Attributes().ToList())
        {
            if (attribute.Name.LocalName == "Class" || events.Contains(attribute.Name.LocalName) ||
                attribute.Name.LocalName.StartsWith("Preview", StringComparison.Ordinal) ||
                attribute.Name.LocalName == "MouseLeftButtonDown") attribute.Remove();
        }
        var window = (System.Windows.Window)System.Windows.Markup.XamlReader.Parse(document.ToString());
        var choicePanel = (System.Windows.Controls.StackPanel)window.FindName("ChoiceConversationPanel");
        Check(choicePanel.Visibility == System.Windows.Visibility.Collapsed, "Choice buttons visible without a question.");
        var firstChoice = (System.Windows.Controls.Button)window.FindName("ChoiceFirstButton");
        var secondChoice = (System.Windows.Controls.Button)window.FindName("ChoiceSecondButton");
        choicePanel.Visibility = System.Windows.Visibility.Visible;
        foreach (var labels in new[] { ("같이 쉬자", "조금만 더 할게"), ("괜찮아", "조금 지쳤어"), ("좋아, 얘기하자", "지금은 바빠") })
        {
            firstChoice.Content = labels.Item1;
            secondChoice.Content = labels.Item2;
            choicePanel.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            Check(choicePanel.DesiredSize.Width <= 328, "Choice buttons exceed speech bubble content width.");
        }
        using (var choiceJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Preview", "dialogue.json"))))
        {
            var choiceMessages = choiceJson.RootElement.GetProperty("messages");
            foreach (string topic in new[] { "taste", "pastime", "restPlan", "carePlan", "chatPlan", "focusPlan", "weatherMenu", "plannerMenu", "timerRunning", "timerPaused", "customTimer" })
            foreach (string style in new[] { "tsundere", "neutral", "littleSister", "roliBaba" })
            {
                string left = choiceMessages.GetProperty($"choice.{topic}.left").GetProperty(style).GetString()!;
                string right = choiceMessages.GetProperty($"choice.{topic}.right").GetProperty(style).GetString()!;
                Check(!string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) && left != right, "Invalid persona choices.");
                firstChoice.Content = left;
                secondChoice.Content = right;
                choicePanel.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                Check(choicePanel.DesiredSize.Width <= 328, "Persona choices exceed speech bubble width.");
            }
        }
        choicePanel.Visibility = System.Windows.Visibility.Collapsed;
        var root = (System.Windows.Controls.Grid)window.Content;
        ((System.Windows.Controls.Border)window.FindName("CharacterArea")).Visibility = System.Windows.Visibility.Collapsed;
        ((System.Windows.Controls.Border)window.FindName("AffinityPanel")).Visibility = System.Windows.Visibility.Collapsed;
        ((System.Windows.Controls.RowDefinition)window.FindName("CharacterRow")).Height = new System.Windows.GridLength(0);
        var input = (System.Windows.Controls.Border)window.FindName("InputPanel");
        input.Margin = new System.Windows.Thickness(0);
        var panel = (System.Windows.Controls.Grid)window.FindName("FocusTimerPanel");
        panel.Visibility = System.Windows.Visibility.Visible;
        ((System.Windows.Controls.TextBlock)window.FindName("FocusTimerText")).Text = "집중 25:00 · 정지";
        root.Measure(new System.Windows.Size(320, 150));
        root.Arrange(new System.Windows.Rect(0, 0, 320, 150));
        root.UpdateLayout();
        Check(root.DesiredSize.Height <= 150 && panel.ActualHeight >= 20, "Timer does not fit the compact height.");
        var pause = (System.Windows.Controls.Button)window.FindName("FocusTimerPauseButton");
        Check(pause.ActualWidth >= 40 && panel.ActualWidth > pause.ActualWidth, "Timer controls were clipped.");
        var bitmap = new RenderTargetBitmap(320, 150, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(AppContext.BaseDirectory, "focus-timer-preview.png"));
        encoder.Save(stream);
        var requestText = (System.Windows.Controls.TextBlock)window.FindName("InformationRequestText");
        Check(requestText.Visibility == System.Windows.Visibility.Collapsed, "Request status initially visible.");
        ((System.Windows.Controls.TextBlock)window.FindName("AiUsageText")).Visibility = System.Windows.Visibility.Collapsed;
        requestText.Text = "정보 조회 중 · 2건";
        requestText.Visibility = System.Windows.Visibility.Visible;
        root.Measure(new System.Windows.Size(320, 150));
        root.Arrange(new System.Windows.Rect(0, 0, 320, 150));
        root.UpdateLayout();
        Check(root.DesiredSize.Height <= 150 && requestText.ActualHeight > 0 && requestText.ActualWidth >= requestText.DesiredSize.Width,
            "Request status clipped the compact layout.");
        var requestBitmap = new RenderTargetBitmap(320, 150, 96, 96, PixelFormats.Pbgra32);
        requestBitmap.Render(root);
        var requestEncoder = new PngBitmapEncoder();
        requestEncoder.Frames.Add(BitmapFrame.Create(requestBitmap));
        using var requestStream = File.Create(Path.Combine(AppContext.BaseDirectory, "information-request-preview.png"));
        requestEncoder.Save(requestStream);
        window.Close();
    }
}
