namespace Rasante.Core.Tests;

public class EnglishTests
{
    private readonly ReflexParser parser = new(["Safari", "Notes", "Google Chrome", "Mail", "Calendar"]);

    private static T InEnglish<T>(Func<T> work) => In(Language.English, work);

    private static Step.FillField Field(string name, string text) => new(name, text, true);

    public static readonly TheoryData<string, Step> Orders = new()
    {
        { "open Safari", new Step.OpenApp("Safari") }, { "Open the Notes app.", new Step.OpenApp("Notes") }, { "launch Chrome", new Step.OpenApp("Google Chrome") }, { "go to Mail", new Step.OpenApp("Mail") },
        { "please open Safari for me", new Step.OpenApp("Safari") }, { "can you open the calendar", new Step.OpenApp("Calendar") }, { "switch to Notes", new Step.OpenApp("Notes") },
        { "click Save", new Step.Click("Save") }, { "click on the Save button", new Step.Click("Save button") }, { "tap Continue", new Step.Click("Continue") },
        { "press the Send button please", new Step.Click("Send button") },
        { "select Large", new Step.Choose("Large") }, { "choose Express shipping", new Step.Choose("Express shipping") }, { "pick the Blue option", new Step.Choose("Blue option") },
        { "scroll down", ScrollDown }, { "scroll down a bit", ScrollDown }, { "scroll up a little more", ScrollUp }, { "scroll", ScrollDown }, { "page down", ScrollDown },
        { "scroll to the right", new Step.Scroll(ScrollDirection.Right) },
        { "type good morning", new Step.Type("good morning") }, { "press enter", new Step.Key("return") }, { "hit return", new Step.Key("return") },
        { "press the escape key", new Step.Key("esc") }, { "press tab", new Step.Key("tab") },
        { "copy", new Step.Key("ctrl+c") }, { "copy that", new Step.Key("ctrl+c") }, { "paste it", new Step.Key("ctrl+v") }, { "undo that", new Step.Key("ctrl+z") },
        { "save", new Step.Key("ctrl+s") }, { "select all", new Step.Key("ctrl+a") },
        { "new tab", new Step.Key("ctrl+t") }, { "open a new tab", new Step.Key("ctrl+t") }, { "close this tab", new Step.Key("ctrl+w") }, { "next tab", new Step.Key("ctrl+tab") },
        { "go to the previous tab", new Step.Key("ctrl+shift+tab") },
        { "stop", new Step.Stop() }, { "cancel", new Step.Stop() }, { "stop it", new Step.Stop() }, { "please stop now", new Step.Stop() }, { "never mind", new Step.Stop() },
        { "clear the drawings", new Step.Clear() }, { "erase the arrows", new Step.Clear() }, { "stop watching", new Step.StopWatching() },
        { "put Maria in the name field", Field("name", "Maria") }, { "fill the city field with Recife", Field("city", "Recife") }, { "change the city to Olinda", Field("city", "Olinda") },
    };

    [Theory, MemberData(nameof(Orders))]
    public void ASpokenOrderBecomesOneStep(string text, Step step) => Assert.Equal(step, InEnglish(() => parser.Commands(new Heard(text)).FirstOrDefault()));

    public static readonly TheoryData<string, Step[]> Rows = new()
    {
        { "open Safari and scroll down", [new Step.OpenApp("Safari"), ScrollDown] }, { "copy that then paste it", [new Step.Key("ctrl+c"), new Step.Key("ctrl+v")] },
        { "open Notes and type good morning", [new Step.OpenApp("Notes"), new Step.Type("good morning")] }, { "click Filters, then scroll down", [new Step.Click("Filters"), ScrollDown] },
    };

    [Theory, MemberData(nameof(Rows))]
    public void OrdersInARowBecomeSteps(string text, Step[] steps) => Assert.Equal(steps, InEnglish(() => parser.Sequence(new Heard(text))));

    [Theory]
    [InlineData("click Save and close")]
    [InlineData("click Copy and paste")]
    [InlineData("write an email to Ana saying that I will open the store")]
    [InlineData("the dog wants to open the door")]
    [InlineData("tell me when the download is done")]
    public void WhatIsNotOneClearOrderGoesToTheModel(string text) => Assert.Empty(InEnglish(() => parser.Sequence(new Heard(text))));

    [Theory]
    [InlineData("yes", true)]
    [InlineData("yes, go ahead", true)]
    [InlineData("yeah", true)]
    [InlineData("yes please", true)]
    [InlineData("no", false)]
    [InlineData("no, don't", false)]
    [InlineData("don't do it", false)]
    [InlineData("no way", false)]
    public void AClearAnswerIsUnderstood(string text, bool answer) => Assert.Equal(answer, InEnglish(() => HandsFree.SpokenAnswer(new Heard(text), "May I click “Send”?")));

    [Theory]
    [InlineData("do it")]
    [InlineData("go ahead")]
    [InlineData("sure")]
    [InlineData("okay")]
    [InlineData("yes but not now")]
    [InlineData("yes don't")]
    [InlineData("yes and delete everything")]
    public void OnlyAPlainYesAuthorizes(string text) => Assert.NotEqual(true, InEnglish(() => HandsFree.SpokenAnswer(new Heard(text), "May I click “Send”?")));

    [Theory]
    [InlineData("write to Ana but don't send it", "Send")]
    [InlineData("write to Ana, do not send", "Send")]
    [InlineData("write to Ana without sending", "Send")]
    [InlineData("never send it", "Send email")]
    [InlineData("fill in the form but dont save it", "Save")]
    [InlineData("fill in the form without saving", "Save changes")]
    [InlineData("don't save or send it", "Send")]
    [InlineData("don't save or send it", "Save")]
    [InlineData("don't you dare delete it", "Delete")]
    [InlineData("you must not delete it", "Delete")]
    [InlineData("add it to the cart but do not buy it", "Buy now")]
    [InlineData("add it to the cart, don't check out", "Checkout")]
    [InlineData("add it to the cart, don't check out yet", "Check out")]
    [InlineData("add it to the cart without paying", "Pay")]
    [InlineData("add it to the cart but don't place the order", "Place order")]
    [InlineData("save it as a draft", "Send")]
    [InlineData("leave it in drafts", "Send")]
    [InlineData("I don't want you to send it", "Send")]
    [InlineData("make sure you don't send it", "Send")]
    [InlineData("fill in the form don't click Continue", "Continue")]
    [InlineData("fill in the form without clicking Continue", "Continue")]
    [InlineData("don't click Next or Finish", "Finish")]
    [InlineData("I can't send it yet", "Send")]
    [InlineData("write to Ana don't share it", "Share")]
    [InlineData("write it, just don't post it", "Post")]
    [InlineData("don't publish it yet", "Publish")]
    [InlineData("don't remove anything", "Remove")]
    public void WhatThePersonForbidsIsNeverClicked(string text, string label)
    {
        Assert.NotNull(InEnglish(() => new Restrictions([text]).Forbids(new Step.Click(label))));
        Assert.NotNull(InEnglish(() => new Restrictions(new Heard(text)).Forbids(new Step.Click(label))));
    }

    [Theory]
    [InlineData("send it to Ana", "Send")]
    [InlineData("don't forget to send it", "Send")]
    [InlineData("don't send it yet. Actually, send it", "Send")]
    [InlineData("save it and send it", "Send")]
    [InlineData("send the draft", "Send")]
    [InlineData("open the draft and send it", "Send")]
    [InlineData("why don't you send it", "Send")]
    [InlineData("it didn't save, save it again", "Save")]
    [InlineData("the page does not save by itself, click Save", "Save")]
    [InlineData("write that I don't send emails", "Send")]
    [InlineData("don't save it, just send it", "Send")]
    public void WhatThePersonAskedForStaysAllowed(string text, string label) => Assert.Null(InEnglish(() => new Restrictions([text]).Forbids(new Step.Click(label))));

    [Theory]
    [InlineData("pause", SpokenControl.Pause)]
    [InlineData("resume", SpokenControl.Resume)]
    public void PausingAndResumingAreHeard(string text, SpokenControl control) => Assert.Equal(control, InEnglish(() => SpokenControls.In(new(text))));

    [Theory]
    [InlineData("routine morning", "morning")]
    [InlineData("run routine morning", "morning")]
    [InlineData("run the routine morning", "morning")]
    public void ARoutineIsCalledByItsName(string text, string name) => Assert.Equal(name, InEnglish(() => Routine.Trigger(new(text))));

    [Theory]
    [InlineData("window left")]
    [InlineData("window to the left")]
    [InlineData("maximize the window")]
    public void WindowsAreMovedByRoutines(string text) => Assert.NotNull(InEnglish(() => Routine.PlacementOf(text)));

    [Theory]
    [InlineData("click the blue circle when it appears", true)]
    [InlineData("keep clicking the red dots for ten seconds", true)]
    [InlineData("click every green circle that shows up", true)]
    [InlineData("click Save", false)]
    [InlineData("click the button", false)]
    public void ATargetThatComesAndGoesIsChased(string text, bool isChase) => Assert.Equal(isChase, InEnglish(() => parser.Chase(new Heard(text))) is not null);

    [Theory]
    [InlineData("click the blue circle")]
    [InlineData("what is this")]
    [InlineData("which chart is the tallest")]
    [InlineData("draw an arrow here")]
    [InlineData("find the red icon")]
    public void WhatOnlyTheEyesCanFindAsksForThePicture(string text) => Assert.True(InEnglish(() => parser.NeedsEyes(new(text)) || parser.PointsWithMouse(new(text))));

    [Theory]
    [InlineData("show me where the filters are")]
    [InlineData("teach me how to export")]
    [InlineData("tell me when the download is done")]
    [InlineData("let me know as soon as it finishes, watch it")]
    public void ShowingAndWatchingAreRecognized(string text) => Assert.True(InEnglish(() => Showing.SpeaksOfShowing(text)));

    [Theory]
    [InlineData("twenty five", "25")]
    [InlineData("one hundred and twenty", "120")]
    [InlineData("three", "3")]
    public void SpokenNumbersAreRead(string text, string digits) => Assert.Equal(digits, InEnglish(() => string.Concat(Numerals.WordsWithDigits(text))));

    [Theory]
    [InlineData("I'll fill in the rest.")]
    [InlineData("I will click Save now.")]
    [InlineData("Done. Now I'm going to open the next one.")]
    public void APromiseIsNotADoneRequest(string text) => Assert.True(InEnglish(text.PromisesMore));

    [Theory]
    [InlineData("Filled in the name and the city.")]
    [InlineData("The download is done.")]
    [InlineData("Opened Safari.")]
    public void AReportIsNotAPromise(string text) =>
        Assert.True(InEnglish(() => !text.PromisesMore() && !text.HandsItBack() && !text.AdmitsALack(new(["fill in the form"]))));

    [Theory]
    [InlineData("I couldn't find the Export button.")]
    [InlineData("I can't see the total.")]
    [InlineData("There is no Export button.")]
    [InlineData("I was unable to open the page.")]
    [InlineData("I still need to click Export.")]
    public void WhatIsMissingIsAdmitted(string text) => Assert.True(InEnglish(() => text.AdmitsALack(new(["export it"]))));

    [Theory]
    [InlineData("Changed the name.", "Changed the name. It isn't saved yet.")]
    [InlineData("Changed the name. It still needs saving.", "Changed the name. It still needs saving.")]
    public void TheUnsavedNoticeIsInEnglish(string text, string told) => Assert.Equal(told, InEnglish(text.TellingItIsUnsaved));

    [Fact] public void TheInstructionsAskForEnglish()
    {
        BrainRequest request = new("open the filters", new("a", "A"), []);
        string Body(Language language) => In(language, () =>
        {
            using var message = ModelBrain.UrlRequest(request, new Credential.ApiKey("test"), now: new(2026, 12, 25, 10, 0, 0));
            using var reader = new StreamReader(message.Content!.ReadAsStream());
            return reader.ReadToEnd();
        });
        string english = Body(Language.English), portuguese = Body(Language.Portuguese);
        Assert.Contains("Write ask and done in English", english);
        Assert.Contains("The user speaks English", english);
        Assert.DoesNotContain("Brazilian Portuguese", english);
        Assert.Contains("Write ask and done in Brazilian Portuguese", portuguese);
        Assert.DoesNotContain("The user speaks English", portuguese);
    }

    [Fact] public void TheDayIsWrittenInTheLanguage()
    {
        BrainRequest request = new("what is due today", new("a", "A"), [], failures: 1);
        string Body(Language language) => In(language, () =>
        {
            using var message = ModelBrain.UrlRequest(request, new Credential.ApiKey("test"), now: new(2026, 12, 25, 10, 0, 0));
            using var reader = new StreamReader(message.Content!.ReadAsStream());
            return reader.ReadToEnd();
        });
        Assert.Contains("Friday, December 25, 2026", Body(Language.English));
        Assert.Contains("sexta-feira, 25/12/2026", Body(Language.Portuguese));
    }

    private static Heard Alone(string text, double confidence) => new(new("", 0), new(text, confidence));

    [Theory]
    [InlineData("scroll down", 0.7, true)]
    [InlineData("yeah", 0.4, false)]
    [InlineData("open the last file please", 0.4, true)]
    public void OneRecognizerAloneIsEnough(string text, double confidence, bool isSpeech) => Assert.Equal(isSpeech, InEnglish(() => parser.NeededPause(Alone(text, confidence))) is not null);

    [Theory]
    [InlineData("yes", 0.9, true)]
    [InlineData("yes", 0.6, null)]
    [InlineData("no", 0.6, false)]
    public void OneRecognizerAloneOnlyAuthorizesWhenSure(string text, double confidence, bool? answer) =>
        Assert.Equal(answer, InEnglish(() => HandsFree.SpokenAnswer(Alone(text, confidence), "May I click “Send”?")));

    [Theory]
    [InlineData(0.9, 1)]
    [InlineData(0.7, 0)]
    public void OneRecognizerAloneOnlyFillsAFieldWhenSure(double confidence, int count) =>
        Assert.Equal(count, InEnglish(() => parser.Commands(Alone("put Maria in the name field", confidence))).Count);

    [Theory]
    [InlineData("Rename the file to report", true)]
    [InlineData("please rename the file to report", true)]
    [InlineData("which file is the largest", false)]
    public void AnOrderToChangeIsRecognized(string text, bool isChange) => Assert.Equal(isChange, InEnglish(() => new BrainRequest(text, new("a", "A"), []).AsksForAChange()));

    [Fact] public void TheLanguagesNeverMix()
    {
        Assert.Empty(parser.Commands(new Heard("click Save")));
        Assert.Empty(InEnglish(() => parser.Commands(new Heard("clica em Salvar"))));
    }
}
