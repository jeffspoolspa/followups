using Domain.Events;
using Domain.FollowUps;
using static Domain.Tests.Make;

namespace Domain.Tests;

public class ConversationTests
{
    private readonly Make _make = new();
    private static DateTimeOffset At(int minute) => Office.At.AddMinutes(minute);

    [Fact]
    public void A_reply_shows_until_the_office_has_seen_that_far()
    {
        var talk = new Conversation(Guid.NewGuid());
        Assert.False(talk.Replied);
        talk.Heard(Way.Text, At(1));
        Assert.True(talk.Replied);
        talk.Seen(Way.Text, At(1));
        Assert.False(talk.Replied);
        talk.Heard(Way.Text, At(2));
        Assert.True(talk.Replied);
    }

    [Fact]
    public void An_email_that_arrives_late_still_shows_after_a_newer_text_was_seen()
    {
        var talk = new Conversation(Guid.NewGuid());
        talk.Seen(Way.Text, At(10));
        talk.Heard(Way.Email, At(5));
        Assert.True(talk.Replied);
    }

    [Fact]
    public void Neither_goes_back_when_an_older_one_is_heard_or_an_older_page_was_open()
    {
        var talk = new Conversation(Guid.NewGuid());
        talk.Heard(Way.Call, At(5));
        talk.Heard(Way.Call, At(1));
        talk.Seen(Way.Call, At(4));
        Assert.True(talk.Replied);
        talk.Seen(Way.Call, At(5));
        talk.Seen(Way.Call, At(1));
        Assert.False(talk.Replied);
    }

    [Fact]
    public void The_office_writes_only_to_where_it_was_sent_and_only_once_it_was()
    {
        var followUp = _make.FollowUp(Calcium);
        Assert.Throws<RuleBroken>(() => followUp.AddressFor(Way.Email));
        followUp.Send(new("pat@example.com"), "key", Office);
        Assert.Equal("pat@example.com", followUp.AddressFor(Way.Email));
        Assert.Throws<RuleBroken>(() => followUp.AddressFor(Way.Text));
        Assert.Throws<RuleBroken>(() => followUp.AddressFor(Way.Call));
    }

    [Fact]
    public void Sent_a_second_time_it_keeps_the_address_the_first_one_had()
    {
        var followUp = _make.FollowUp(Calcium, Dead);
        followUp.SkipIssues([followUp.Issues[1]], Office);
        followUp.Send(new("pat@example.com"), "key", Office);
        followUp.ReopenIssue(followUp.Issues[1], Office);
        followUp.Send(new(null, "912-555-0142"), "key", Office with { At = At(9) });
        Assert.Equal((new SendTo("pat@example.com", "(912) 555-0142"), Office.At), (followUp.SentTo, followUp.SentAt));
    }

    [Fact]
    public void What_it_sent_is_every_time_it_went_and_every_message()
    {
        var followUp = _make.FollowUp(Calcium);
        Assert.Empty(followUp.Outgoing);
        followUp.Send(new("pat@example.com"), "key", Office);
        var message = Guid.NewGuid();
        followUp.MessageSent(message, Way.Email, Office);
        Assert.Equal([followUp.History.OfType<FollowUpSent>().Single().Id, message], followUp.Outgoing);
    }

    [Fact]
    public void A_message_is_kept_once_in_the_history_without_its_words()
    {
        var followUp = _make.Sent(Calcium);
        var id = Guid.NewGuid();
        followUp.MessageSent(id, Way.Email, Office);
        followUp.MessageSent(id, Way.Email, Office);
        var kept = Assert.IsType<MessageWritten>(Assert.Single(followUp.TakeRaised()));
        Assert.Equal((followUp.Id, id, Way.Email, Office), (kept.FollowUpId, kept.MessageId, kept.Way, kept.Stamp));
    }

    [Fact]
    public void A_message_needs_words_and_a_text_has_a_limit()
    {
        Assert.Throws<RuleBroken>(() => FollowUp.Checked(Way.Email, " "));
        Assert.Equal("Hi", FollowUp.Checked(Way.Text, " Hi\n"));
        Assert.Throws<RuleBroken>(() => FollowUp.Checked(Way.Text, new string('a', 1001)));
        Assert.Equal(1001, FollowUp.Checked(Way.Email, new string('a', 1001)).Length);
    }

    [Fact]
    public void Looking_at_the_texts_leaves_an_email_new()
    {
        var (talk, at) = (new Conversation(Guid.NewGuid()), new DateTimeOffset(2026, 12, 30, 15, 0, 0, TimeSpan.Zero));
        Assert.True(talk.IsNew(Way.Email, at));
        talk.Seen(Way.Text, at);
        Assert.True(talk.IsNew(Way.Email, at));
        Assert.False(talk.IsNew(Way.Text, at));
        Assert.True(talk.IsNew(Way.Text, at.AddMinutes(1)));
    }
}
