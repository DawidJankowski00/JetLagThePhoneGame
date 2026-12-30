using TransitGames.Core.Games;
using static TransitGames.Games.StationControl.Tests.Table;

namespace TransitGames.Games.StationControl.Tests;

public class BoardTests
{
    private const string A = Teams.First;
    private const string B = Teams.Second;

    [Fact]
    public void A_free_station_costs_the_chips_put_on_it()
    {
        var table = new Table();
        Assert.Equal(MoveProblem.None, table.Play(Claim(A, 1, 0, 3)));

        Assert.Equal((17, 1), (table.Board.Score(A).Chips, table.Board.Score(A).Stations));
        Assert.Equal(3, table.Board.LeadOf(A, "S0"));
    }

    [Fact]
    public void Taking_a_station_costs_the_rivals_chips_and_the_own_lead()
    {
        var table = new Table();
        table.Play(Claim(B, 1, 0, 3));

        Assert.Equal(MoveProblem.TooFewForRival, table.Play(Claim(A, 2, 0, 3)));
        Assert.Equal(4, table.Board.CostToPass(A, "S0"));
        Assert.Equal(8, table.Board.CostOfLead(A, "S0", 5));
        Assert.Equal(MoveProblem.None, table.Play(Claim(A, 3, 0, 4)));

        Assert.Equal((A, 1), (table.Board.HoldOf("S0")!.Team, table.Board.HoldOf("S0")!.Lead));
        Assert.Equal((16, 1, 0), (table.Board.Score(A).Chips, table.Board.Score(A).Stations, table.Board.Score(B).Stations));
        Assert.Equal(17, table.Board.Score(B).Chips); // chips on a station never come back
    }

    [Fact]
    public void The_lead_is_capped_and_the_rest_stays_with_the_team()
    {
        var table = new Table();
        table.Play(Claim(A, 1, 0, 9));
        Assert.Equal((5, 15), (table.Board.LeadOf(A, "S0"), table.Board.Score(A).Chips));
        Assert.Equal(MoveProblem.AtLimit, table.Play(Claim(A, 2, 0, 1, seen: 5)));
    }

    [Fact]
    public void Two_phones_of_a_team_do_not_pay_twice()
    {
        var table = new Table();
        table.Play(Claim(A, 1, 0, 1));
        Assert.Equal(MoveProblem.TeammateWasFirst, table.Play(Claim(A, 1.1, 0, 1)));
        Assert.Equal(19, table.Board.Score(A).Chips);

        Assert.Equal(MoveProblem.None, table.Play(Claim(A, 2, 0, 1, seen: 1))); // a real reinforcement
        Assert.Equal(2, table.Board.LeadOf(A, "S0"));
    }

    [Fact]
    public void Chips_cannot_be_overspent()
    {
        var table = new Table(s => s.StartingChips = 3);
        Assert.Equal(MoveProblem.NotEnoughChips, table.Play(Claim(A, 1, 0, 4)));
        Assert.Equal(MoveProblem.None, table.Play(Claim(A, 1, 0, 3)));
        Assert.Equal(MoveProblem.NotEnoughChips, table.Play(Claim(A, 2, 1, 1)));
    }

    [Fact]
    public void A_team_without_chips_pays_the_rival_for_every_station_it_rides_through()
    {
        var table = new Table(s => s.StartingChips = 5);
        table.Play(Claim(B, 1, 1, 4));
        Assert.Equal(MoveProblem.NoTollHere, table.Play(Toll(A, 2, 1))); // still has chips
        table.Play(Claim(A, 3, 0, 5));
        Assert.Equal(MoveProblem.NoTollHere, table.Play(Toll(A, 4, 2))); // a free station

        Assert.Equal(MoveProblem.None, table.Play(Toll(A, 5, 1)));
        Assert.Equal(MoveProblem.TeammateWasFirst, table.Play(Toll(A, 6, 1)));
        Assert.Equal(MoveProblem.None, table.Play(Toll(A, 60, 1)));

        Assert.Equal((-8, 9), (table.Board.Score(A).Chips, table.Board.Score(B).Chips));
        Assert.Equal(B, table.Board.HoldOf("S1")!.Team);
        Assert.Equal(MoveProblem.NotEnoughChips, table.Play(Claim(A, 61, 2, 1)));
    }

    [Fact]
    public void Three_challenges_at_the_start_and_two_new_ones_for_each_done()
    {
        var table = new Table();
        Assert.Equal([0, 1, 2], table.Board.OpenSites);
        table.Do(A, 1, 0, true);

        Assert.Equal([1, 2, 3, 4], table.Board.OpenSites);
        Assert.Equal((60, 1), (table.Board.Score(A).Chips, table.Board.Score(A).ChallengesDone));
        Assert.Equal(MoveProblem.ChallengeGone, table.Play(Open(B, 2, 0)));
    }

    [Fact]
    public void A_failure_raises_the_reward_for_the_rival_and_ends_the_own_chance()
    {
        var table = new Table();
        table.Do(A, 1, 0, false);

        Assert.Equal([0, 1, 2], table.Board.OpenSites);
        Assert.False(table.Board.IsAvailable(0, A));
        Assert.Equal((40, 60), (table.Board.RewardOf(0, A), table.Board.RewardOf(0, B)));
        Assert.Equal(MoveProblem.TeammateWasFirst, table.Play(Open(A, 2, 0)));

        table.Do(B, 3, 0, true);
        Assert.Equal(80, table.Board.Score(B).Chips);
    }

    [Fact]
    public void A_challenge_both_failed_makes_room_for_one_new()
    {
        var table = new Table();
        table.Do(A, 1, 0, false);
        table.Do(B, 2, 0, false);
        Assert.Equal([1, 2, 3], table.Board.OpenSites);
    }

    [Fact]
    public void A_called_level_pays_per_level()
    {
        var table = new Table();
        table.Play(Open(A, 1, 1));
        Assert.Equal(MoveProblem.BadLevel, table.Play(Begin(A, 1.1, 1)));
        Assert.Equal(MoveProblem.BadLevel, table.Play(Begin(A, 1.2, 1, 21)));
        table.Play(Begin(A, 2, 1, 7));
        table.Play(Result(A, 9, 1, true));
        Assert.Equal(20 + 35, table.Board.Score(A).Chips);
    }

    [Fact]
    public void Multiplier_and_steal_are_percentages_of_the_chips_at_that_moment()
    {
        var table = new Table();
        table.Do(A, 1, 0, true); // 60, opens the steal
        table.Do(A, 2, 2, true); // +45% = 87
        Assert.Equal(87, table.Board.Score(A).Chips);

        table.Do(B, 3, 3, true); // half of 87
        Assert.Equal((43, 64), (table.Board.Score(A).Chips, table.Board.Score(B).Chips));
    }

    [Fact]
    public void A_team_in_debt_neither_multiplies_nor_loses_to_a_steal()
    {
        var table = new Table(s => s.StartingChips = 0);
        table.Do(B, 0.5, 0, true);
        table.Play(Claim(B, 1, 0, 5));
        table.Play(Toll(A, 2, 0));
        table.Do(A, 3, 2, true);
        table.Do(B, 4, 3, true);
        Assert.Equal((-5, 40), (table.Board.Score(A).Chips, table.Board.Score(B).Chips));
    }

    [Fact]
    public void The_slower_team_loses_its_try_when_the_rival_succeeds()
    {
        var table = new Table();
        table.Play(Open(B, 1, 0));
        table.Play(Begin(B, 1.1, 0));
        table.Do(A, 2, 0, true);

        Assert.Equal(AttemptState.Gone, table.Board.AttemptOf(0, B)!.State);
        Assert.Null(table.Board.RunningAttempt(B));
        Assert.Equal(MoveProblem.ChallengeGone, table.Play(Result(B, 3, 0, true)));
    }

    [Fact]
    public void One_challenge_at_a_time()
    {
        var table = new Table();
        table.Play(Open(A, 1, 0));
        table.Play(Open(A, 1.1, 1));
        table.Play(Begin(A, 1.2, 0));
        Assert.Equal(MoveProblem.AnotherChallenge, table.Play(Begin(A, 1.3, 1, 3)));
    }

    [Fact]
    public void The_map_never_holds_more_challenges_than_allowed()
    {
        var table = new Table(s => s.MaxOpenChallenges = 4);
        table.Do(A, 1, 0, true);
        Assert.Equal(4, table.Board.OpenSites.Count);
        table.Do(A, 2, 1, true, level: 1);
        Assert.Equal(4, table.Board.OpenSites.Count);
    }

    [Fact]
    public void Nothing_counts_at_night_or_after_the_end()
    {
        var table = new Table(s =>
        {
            s.NightBreakEnabled = true;
            s.GameDuration = TimeSpan.FromHours(30);
        });
        Assert.Equal(MoveProblem.Night, table.Play(Claim(A, 10 * 60, 0, 1))); // 18:00
        Assert.Equal(MoveProblem.None, table.Play(Claim(A, 23.6 * 60, 0, 1)));
        Assert.Equal(MoveProblem.GameOver, table.Play(Claim(A, 30 * 60, 1, 1)));
        Assert.Equal(StationControlPhase.Night, table.Session.Phase(At(10 * 60)));
        Assert.False(table.Session.SharesLocation(At(10 * 60)));
        Assert.Equal(StationControlPhase.Over, table.Session.Phase(At(30 * 60)));
    }

    [Fact]
    public void Stations_decide_then_chips_then_challenges()
    {
        var table = new Table();
        Assert.Null(table.Board.Leader);
        table.Play(Claim(A, 1, 0, 1));
        Assert.Equal(A, table.Board.Leader);
        table.Play(Claim(B, 2, 1, 2));
        Assert.Equal(A, table.Board.Leader); // one station each, 19 chips against 18
        table.Play(Claim(B, 3, 2, 1));
        Assert.Equal(B, table.Board.Leader);
    }

    [Fact]
    public void The_host_can_correct_a_link()
    {
        var table = new Table();
        table.Play(new LinkMove("S0", "S9", true) { Id = Guid.NewGuid(), Team = A, At = At(1) });
        Assert.Equal(["S0", "S9"], table.Board.Network.Cheapest("S0", "S9", _ => 1)!.Stations.Select(s => s.Id));
        table.Play(new LinkMove("S9", "S0", false) { Id = Guid.NewGuid(), Team = A, At = At(2) });
        Assert.Equal(10, table.Board.Network.Cheapest("S0", "S9", _ => 1)!.Stations.Count);
    }
}
