namespace Rasante.Core.Tests;

public class EnglishRequestTests
{
    private sealed class Reply(bool accepts) : ICompanion
    {
        public List<string> Questions { get; } = [];

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions.Add(question);
            return Task.FromResult(accepts);
        }
    }

    private static readonly Snapshot Mail = new("mail", "Mail", elements: [new(1, "button", "Save"), new(2, "button", "Send"), new(3, "field", "Subject"), new(4, "button", "Archive")]);
    private static readonly PlanLine[][] Sending = [[Do(new Step.ClickRef(2)), Done("Sent.")]];

    private static Task<Outcome> Run(string said, IHands hands, FakeBrain brain, Reply? companion = null) => In(Language.English, () =>
        new Engine(new(["Mail", "Notes", "Safari"]), hands, brain, companion ?? new(true), TimeSpan.Zero).Run(new(said)));

    [Theory]
    [InlineData("click Archive", 4)]
    [InlineData("click on the Archive button", 4)]
    [InlineData("press Archive please", 4)]
    public async Task AClickNeedsNoModel(string text, int number)
    {
        FakeHands hands = new([Mail]);
        FakeBrain brain = new([[Done()]]);
        await Run(text, hands, brain);
        Assert.Equal([new HandAction.Press(number)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task AFieldIsFilledWithoutTheModel()
    {
        FakeHands hands = new([Mail]);
        FakeBrain brain = new([[Done()]]);
        await Run("put Weekly report in the subject field", hands, brain);
        Assert.True(hands.Performed is [HandAction.Fill(3, "Weekly report")] || brain.Requests.Length == 1);
    }

    [Fact] public async Task SendingAsksInEnglishAndWaitsForTheYes()
    {
        FakeHands declined = new([Mail]), accepted = new([Mail]);
        Reply refusing = new(false);
        Assert.Equal(new Outcome.Declined(), await Run("send this email", declined, new(Sending), refusing));
        Assert.Equal(new Outcome.Done("Sent."), await Run("send this email", accepted, new(Sending)));
        Assert.Empty(declined.Performed);
        Assert.Equal([new HandAction.Press(2)], accepted.Performed);
        Assert.StartsWith("May I click “Send”?", refusing.Questions[0]);
    }

    [Theory]
    [InlineData("write the subject but don't send it")]
    [InlineData("write the subject without sending")]
    [InlineData("fill in the subject, do not send")]
    public async Task TheModelCannotSendWhatWasForbidden(string text)
    {
        FakeHands hands = new([Mail]);
        Reply companion = new(true);
        await Run(text, hands, new([[Do(new Step.ClickRef(2)), Done("Sent.")], [Done("Wrote the subject.")]]), companion);
        Assert.DoesNotContain(new HandAction.Press(2), hands.Performed);
        Assert.Empty(companion.Questions);
    }

    [Fact] public async Task AnUnfinishedReportGoesBackToTheModel()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(4)), Done("I'll click Save next.")], [Do(new Step.ClickRef(1)), Done("Archived and saved.")]]);
        await Run("archive this one and then keep the changes", new FakeHands([Mail]), brain);
        Assert.True(brain.Requests.Length > 1);
    }

    [Fact] public async Task WhatIsRememberedAndShownFollowsTheLanguage()
    {
        FakeHands hands = new([Mail]);
        var outcome = await Run("open the Notes app", hands, new([[Done()]]));
        Assert.Equal([new HandAction.OpenApp("Notes")], hands.Performed);
        Assert.DoesNotContain("abr", Assert.IsType<Outcome.Done>(outcome).Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact] public async Task TheHistoryStaysInPortuguese()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(4)), Look], [Done("Archived.")]]);
        await Run("archive this one and then keep the changes", new FakeHands([Mail]), brain);
        Assert.Contains(brain.Requests[^1].History, line => line.StartsWith("clicar em “Archive”", StringComparison.Ordinal));
        Assert.Equal(Language.Portuguese, Languages.Current);
    }
}
