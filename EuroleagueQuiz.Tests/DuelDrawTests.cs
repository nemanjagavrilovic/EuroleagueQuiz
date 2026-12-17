using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Services;
namespace EuroleagueQuiz.Tests;

[Collection("DuelCatalog")]
public sealed class DuelDrawTests
{
    private static DuelCommand Offer(DuelView r) => new(Guid.NewGuid(), "offer-draw", r.Turn, MatchId: r.MatchId);
    private static DuelCommand Respond(DuelView r, bool accept) => new(Guid.NewGuid(), accept ? "accept-draw" : "decline-draw", MatchId: r.MatchId, DrawOfferId: r.DrawOfferId);

    [Fact]
    public async Task Accepting_opponents_offer_records_one_draw_and_audit_without_advancing_the_clock()
    {
        var f = new DuelServiceTests.Fixture(); var r = await f.Start(); var before = r;
        Assert.True(r.CanOfferDraw); var command = Offer(r);
        r = await f.Service.CommandAsync(f.Host, r.Id, command, default);
        Assert.Equal(command.CommandId, r.DrawOfferId); Assert.Equal(command.CommandId, r.LastDrawOfferId);
        Assert.Equal(f.Host, r.DrawOfferedBy); Assert.False(r.CanOfferDraw);
        Assert.Equal(before.DeadlineUtc, r.DeadlineUtc); Assert.Equal(before.Turn, r.Turn); Assert.Equal(before.TurnUserId, r.TurnUserId);
        Assert.Empty(f.State(r.Id).Match!.Moves); Assert.Empty(f.Repo.Results);
        var own = await f.Service.CommandAsync(f.Host, r.Id, Respond(r, true), default);
        Assert.Equal("Playing", own.Phase); Assert.Equal(command.CommandId, own.DrawOfferId);
        var accept = Respond(r, true);
        r = await f.Service.CommandAsync(f.Guest, r.Id, accept, default);
        Assert.Equal("Finished", r.Phase); Assert.Equal("Draw", r.Outcome); Assert.Null(r.WinnerId); Assert.Null(r.DrawOfferId); Assert.Null(r.DeadlineUtc);
        await f.Service.CommandAsync(f.Guest, r.Id, accept, default);
        Assert.Equal("Draw", Assert.Single(f.Repo.Results).Outcome); Assert.Null(f.Repo.Results[0].WinnerId);
        Assert.Single(f.Repo.Audits.Where(a => a.Action == "Duel.DrawOffered")); Assert.Single(f.Repo.Audits.Where(a => a.Action == "Duel.DrawAccepted"));
    }

    [Fact]
    public async Task Decline_keeps_clock_and_turn_and_limits_repeat_offers_to_one_per_player_per_turn()
    {
        var f = new DuelServiceTests.Fixture(); var r = await f.Start(); var deadline = r.DeadlineUtc;
        r = await f.Service.CommandAsync(f.Host, r.Id, Offer(r), default); var oldOffer = r.DrawOfferId;
        var decline = Respond(r, false); r = await f.Service.CommandAsync(f.Guest, r.Id, decline, default);
        Assert.Equal("Playing", r.Phase); Assert.Null(r.DrawOfferId); Assert.Equal(f.Guest, r.DrawDeclinedBy);
        Assert.Equal(deadline, r.DeadlineUtc); Assert.Empty(f.Repo.Results);
        r = await f.Service.CommandAsync(f.Host, r.Id, Offer(r), default); Assert.Null(r.DrawOfferId); Assert.False(r.CanOfferDraw);
        f.Clock.Advance(30); await f.Service.TickAsync(r.Id, default); r = await f.Service.GetAsync(f.Host, r.Id, default);
        Assert.Equal(2, r.Turn); Assert.True(r.CanOfferDraw);
        r = await f.Service.CommandAsync(f.Host, r.Id, Offer(r), default); var newOffer = r.DrawOfferId;
        Assert.NotEqual(oldOffer, newOffer);
        r = await f.Service.CommandAsync(f.Guest, r.Id, new(Guid.NewGuid(), "accept-draw", MatchId:r.MatchId, DrawOfferId:oldOffer), default);
        Assert.Equal("Playing", r.Phase); Assert.Equal(newOffer, r.DrawOfferId);
        Assert.Single(f.Repo.Audits.Where(a => a.Action == "Duel.DrawDeclined"));
    }

    [Fact]
    public async Task Offer_does_not_block_answers_or_prevent_timeout_and_surrender_clears_it()
    {
        var f = new DuelServiceTests.Fixture(); var r = await f.Start();
        r = await f.Service.CommandAsync(f.Host, r.Id, Offer(r), default); var offer = r.DrawOfferId;
        f.Clock.Advance(30); await f.Service.TickAsync(r.Id, default); r = await f.Service.GetAsync(f.Host, r.Id, default);
        Assert.Equal(2, r.Turn); Assert.Equal(offer, r.DrawOfferId);
        r = await f.Service.CommandAsync(r.TurnUserId!.Value, r.Id, new(Guid.NewGuid(), "answer", r.Turn, 0, 1, MatchId:r.MatchId), default);
        Assert.Equal(3, r.Turn); Assert.Equal(offer, r.DrawOfferId); Assert.NotNull(r.Cells[0].Sign);
        r = await f.Service.CommandAsync(f.Host, r.Id, new(Guid.NewGuid(), "surrender", MatchId:r.MatchId), default);
        Assert.Equal("Surrender", r.Outcome); Assert.Null(r.DrawOfferId);
    }

    [Fact]
    public async Task Paused_and_stale_match_offers_cannot_be_accepted_and_rematch_starts_without_offer()
    {
        var f = new DuelServiceTests.Fixture(); var r = await f.Start();
        r = await f.Service.CommandAsync(f.Host, r.Id, Offer(r), default); var accept = Respond(r, true);
        await f.Service.PresenceAsync(f.Host, r.Id, "host", false, default);
        r = await f.Service.CommandAsync(f.Guest, r.Id, accept, default); Assert.Equal("Paused", r.Phase); Assert.NotNull(r.DrawOfferId);
        await f.Service.PresenceAsync(f.Host, r.Id, "host", true, default);
        r = await f.Service.CommandAsync(f.Guest, r.Id, Respond(r, true), default); Assert.Equal("Draw", r.Outcome);
        var oldMatch = r.MatchId;
        await f.Service.CommandAsync(f.Host, r.Id, new(Guid.NewGuid(), "rematch", MatchId:oldMatch), default);
        r = await f.Service.CommandAsync(f.Guest, r.Id, new(Guid.NewGuid(), "rematch", MatchId:oldMatch), default);
        Assert.Equal("Countdown", r.Phase); Assert.Null(r.DrawOfferId); Assert.Null(r.DrawDeclinedBy);
        r = await f.Service.CommandAsync(f.Guest, r.Id, accept with {CommandId=Guid.NewGuid()}, default);
        Assert.Equal("Countdown", r.Phase); Assert.NotEqual(oldMatch, r.MatchId); Assert.Single(f.Repo.Results);
    }

    [Fact]
    public async Task Nonmembers_cannot_offer_or_respond_and_expired_terminal_matches_reject_acceptance()
    {
        var f = new DuelServiceTests.Fixture(); var r = await f.Start();
        var outsider = Guid.NewGuid(); f.Repo.Users.Add(outsider);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.CommandAsync(outsider, r.Id, Offer(r), default));
        r = await f.Service.CommandAsync(f.Host, r.Id, Offer(r), default); var accept = Respond(r,true);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.CommandAsync(outsider, r.Id, accept, default));
        for (var i=0;i<5;i++) { f.Clock.Advance(30); await f.Service.TickAsync(r.Id,default); }
        r = await f.Service.CommandAsync(f.Guest, r.Id, accept, default);
        Assert.Equal("Inactivity", r.Outcome); Assert.NotNull(r.WinnerId); Assert.Null(r.DrawOfferId); Assert.Single(f.Repo.Results);
    }
}
