using Domain.Events;
using Domain.FollowUps;
using static Domain.Tests.Make;

namespace Domain.Tests;

public class VisitTests
{
    private static Visit On(int day, string technician, string id = "1") => new(new("ION", "calendar entry", id), new DateOnly(2026, 12, day), technician);

    [Fact]
    public void The_likeliest_visit_is_the_nearest_day_then_the_same_technician()
    {
        var followUp = Submitted(Calcium);   // reported December 29 by Alex
        Visit other = On(29, "Out"), same = On(29, "alex b"), before = On(28, "Alex"), far = On(31, "Alex");
        Assert.Equal([same, other, before, far], followUp.Closest([far, before, other, same], v => v));
        Assert.Equal((new DateOnly(2026, 12, 26), new DateOnly(2027, 1, 1)), followUp.VisitWindow);
    }

    [Fact]
    public void An_evening_report_is_still_that_day_at_the_office()
    {
        var late = FollowUp.Submit(new("1", "Pat"), null, "Alex", false, [new(Calcium, "", [])], new("Alex", new DateTimeOffset(2026, 12, 30, 1, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2026, 12, 29), late.ReportedOn);
    }

    [Fact]
    public void Linking_a_visit_is_kept_in_the_history_and_a_wrong_pick_is_replaced()
    {
        var followUp = Submitted(Calcium);
        followUp.LinkVisit(On(28, "Sam"), Office);
        followUp.LinkVisit(On(29, "Alex", "2"), Office);
        followUp.LinkVisit(On(29, "Alex", "2"), Office);
        Assert.Equal((On(29, "Alex", "2"), 2), (followUp.Visit, followUp.History.OfType<VisitLinked>().Count()));
    }
}
