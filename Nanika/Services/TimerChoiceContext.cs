namespace Nanika.Services
{
    internal readonly record struct TimerChoiceContext(int Version, FocusTimerState State)
    {
        public bool Matches(int version, FocusTimerState state, bool pendingNotice) =>
            !pendingNotice && Version == version && State == state &&
            state is FocusTimerState.Running or FocusTimerState.Paused;
    }
}
