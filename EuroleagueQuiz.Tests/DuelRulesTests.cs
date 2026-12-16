using System.Text.Json;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Services;
namespace EuroleagueQuiz.Tests;
public sealed class DuelRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 20, 0, 0, DateTimeKind.Utc);
    private static DuelState State() { var x = Guid.NewGuid(); var o = Guid.NewGuid(); return new() { Phase = "Playing", Match = new() { X = x, O = o, Active = x, Started = true, DeadlineUtc = Now.AddSeconds(30), Answers = Enumerable.Range(0, 9).Select(_ => new Dictionary<long, string> { { 1, "Alex Player" }, { 2, "Jamie Player" } }).ToList() } }; }
    [Fact] public void Correct_answer_claims_only_selected_cell_and_changes_turn() { var s = State(); var m = s.Match!; DuelRules.Answer(s, m.X, 1, 4, 1, Now); Assert.Equal("X", m.Cells[4].Sign); Assert.Single(m.Cells.Where(c => c.Sign != null)); Assert.Equal(m.O, m.Active); Assert.Equal(2, m.Turn); }
    [Fact] public void Same_player_can_be_reused_by_both_players_on_multiple_cells() { var s = State(); var m = s.Match!; DuelRules.Answer(s, m.X, 1, 0, 1, Now); DuelRules.Answer(s, m.O, 2, 1, 1, Now); DuelRules.Answer(s, m.X, 3, 2, 1, Now); Assert.Equal(3, m.Cells.Count(c => c.PlayerName == "Alex Player")); }
    [Fact] public void Wrong_answer_loses_turn_and_resets_timeout_streak_without_revealing() { var s = State(); var m = s.Match!; m.Timeouts[m.X] = 2; DuelRules.Answer(s, m.X, 1, 0, 999, Now); Assert.All(m.Cells, c => Assert.Null(c.PlayerName)); Assert.Equal(0, m.Timeouts[m.X]); Assert.Equal(m.O, m.Active); }
    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(3, 4, 5)]
    [InlineData(6, 7, 8)]
    [InlineData(0, 3, 6)]
    [InlineData(1, 4, 7)]
    [InlineData(2, 5, 8)]
    [InlineData(0, 4, 8)]
    [InlineData(2, 4, 6)]
    public void Every_winning_line_is_detected(int a, int b, int c) { var s = State(); var m = s.Match!; m.Cells[a] = new(a, "X", "A"); m.Cells[b] = new(b, "X", "A"); DuelRules.Answer(s, m.X, 1, c, 1, Now); Assert.Equal("Finished", s.Phase); Assert.Equal(m.X, m.WinnerId); }
    [Fact] public void Full_board_without_winning_line_is_draw() { var s = State(); var m = s.Match!; string[] signs = ["X", "O", "X", "X", "O", "O", "O", "X", ""]; for (var i = 0; i < 8; i++) m.Cells[i] = new(i, signs[i], "A"); DuelRules.Answer(s, m.X, 1, 8, 1, Now); Assert.Equal("Draw", m.Outcome); Assert.Null(m.WinnerId); }
    [Fact] public void Invalid_or_stale_commands_never_reset_inactivity() { var s = State(); var m = s.Match!; m.Timeouts[m.X] = 2; Assert.Throws<ArgumentException>(() => DuelRules.Answer(s, m.X, 99, 0, 1, Now)); Assert.Throws<ArgumentException>(() => DuelRules.Answer(s, m.O, 1, 0, 1, Now)); Assert.Throws<ArgumentException>(() => DuelRules.Answer(s, m.X, 1, 9, 1, Now)); Assert.Equal(2, m.Timeouts[m.X]); Assert.Equal(1, m.Turn); }
    [Fact] public void Deadline_is_exclusive_for_answers() { var s = State(); var m = s.Match!; Assert.Throws<ArgumentException>(() => DuelRules.Answer(s, m.X, 1, 0, 1, Now.AddSeconds(30))); DuelRules.Tick(s, Now.AddMinutes(10), Now.AddSeconds(30)); Assert.Equal(m.O, m.Active); Assert.Empty(m.Cells.Where(c => c.Sign != null)); }
    [Fact] public void Three_consecutive_own_timeouts_forfeit() { var s = State(); var m = s.Match!; for (var i = 0; i < 5; i++) DuelRules.Tick(s, Now.AddHours(1), Now.AddSeconds((i + 1) * 30)); Assert.Equal("Finished", s.Phase); Assert.Equal("Inactivity", m.Outcome); Assert.Equal(m.O, m.WinnerId); }
    [Fact] public void Pause_preserves_remaining_turn_and_total_recovery_budget() { var s = State(); var m = s.Match!; DuelRules.Presence(s, m.X, false, Now.AddSeconds(7)); Assert.Equal("Paused", s.Phase); Assert.Equal(23, m.RemainingSeconds); DuelRules.Presence(s, m.X, true, Now.AddSeconds(17)); Assert.Equal(Now.AddSeconds(40), m.DeadlineUtc); DuelRules.Presence(s, m.X, false, Now.AddSeconds(20)); DuelRules.Tick(s, Now.AddHours(1), Now.AddSeconds(39)); Assert.Equal("Paused", s.Phase); DuelRules.Tick(s, Now.AddHours(1), Now.AddSeconds(40)); Assert.Equal("Disconnect", m.Outcome); Assert.Equal(m.O, m.WinnerId); }
    [Fact] public void Both_absent_at_recovery_deadline_is_interruption() { var s = State(); var m = s.Match!; DuelRules.Presence(s, m.X, false, Now); DuelRules.Presence(s, m.O, false, Now.AddSeconds(5)); DuelRules.Tick(s, Now.AddHours(1), Now.AddSeconds(30)); Assert.Equal("Interrupted", s.Phase); Assert.Null(m.WinnerId); }
    [Fact] public void Returning_before_other_deadline_does_not_create_draw() { var s = State(); var m = s.Match!; DuelRules.Presence(s, m.X, false, Now); DuelRules.Presence(s, m.O, false, Now); DuelRules.Presence(s, m.X, true, Now.AddSeconds(20)); DuelRules.Tick(s, Now.AddHours(1), Now.AddSeconds(30)); Assert.Equal(m.X, m.WinnerId); Assert.Equal("Disconnect", m.Outcome); }
    [Fact] public void Repeated_disconnect_does_not_refill_budget() { var s = State(); var m = s.Match!; DuelRules.Presence(s, m.X, false, Now); DuelRules.Presence(s, m.X, false, Now.AddSeconds(5)); DuelRules.Presence(s, m.X, true, Now.AddSeconds(20)); Assert.Equal(20, m.RecoveryUsed[m.X]); DuelRules.Presence(s, m.X, false, Now.AddSeconds(21)); DuelRules.Tick(s, Now.AddHours(1), Now.AddSeconds(31)); Assert.Equal("Disconnect", m.Outcome); }
    [Fact] public void Initial_lobby_expires_without_winner() { var s = new DuelState(); DuelRules.Tick(s, Now, Now); Assert.Equal("Expired", s.Phase); Assert.Null(s.Match); }
    [Fact] public void Countdown_starts_a_full_turn_without_sleeps() { var s = State(); s.Phase = "Countdown"; s.Match!.Started = false; s.Match.DeadlineUtc = Now; DuelRules.Tick(s, Now.AddHours(1), Now); Assert.Equal("Playing", s.Phase); Assert.Equal(Now.AddSeconds(30), s.Match.DeadlineUtc); }
    [Fact] public void Terminal_state_cannot_be_changed_by_late_timeout() { var s = State(); DuelRules.Finish(s, "Surrender", s.Match!.O); Assert.False(DuelRules.Tick(s, Now, Now.AddDays(1))); Assert.Equal("Surrender", s.Match.Outcome); }
    [Fact] public void Saved_match_roundtrips_private_answer_catalog() { var s = State(); var copy = JsonSerializer.Deserialize<DuelState>(JsonSerializer.Serialize(s))!; Assert.Equal("Alex Player", copy.Match!.Answers[4][1]); Assert.Equal(DateTimeKind.Utc, copy.Match.DeadlineUtc!.Value.Kind); }
}
