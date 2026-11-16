using System;

namespace Nanika.Services
{
    internal enum FocusTimerState { Idle, Running, Paused, Finished }

    internal sealed class FocusTimer
    {
        public static bool TryParseMinutes(string? text, out int minutes)
        {
            if (int.TryParse(text?.Trim(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int value) && value >= 1 && value <= 1440)
            {
                minutes = value;
                return true;
            }
            minutes = 0;
            return false;
        }

        private readonly TimeProvider clock;
        private long startedAt;
        private TimeSpan remainingAtStart;
        public FocusTimerState State { get; private set; }
        public bool IsBreak { get; private set; }
        public int FocusMinutes { get; private set; } = 25;
        public int BreakMinutes { get; private set; } = 5;

        public void StartMinutes(int minutes, bool isBreak)
        {
            if (minutes < 1 || minutes > 1440)
                throw new ArgumentOutOfRangeException(nameof(minutes));
            Start(TimeSpan.FromMinutes(minutes), isBreak);
            if (isBreak) BreakMinutes = minutes;
            else FocusMinutes = minutes;
        }

        public TimeSpan Remaining => State == FocusTimerState.Running
            ? TimeSpan.FromTicks(Math.Max(0, (remainingAtStart - clock.GetElapsedTime(startedAt)).Ticks))
            : remainingAtStart;

        public FocusTimer(TimeProvider? clock = null) => this.clock = clock ?? TimeProvider.System;

        public void Start(TimeSpan duration, bool isBreak)
        {
            if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(24))
                throw new ArgumentOutOfRangeException(nameof(duration));
            remainingAtStart = duration;
            startedAt = clock.GetTimestamp();
            IsBreak = isBreak;
            State = FocusTimerState.Running;
        }

        public void Pause()
        {
            if (State != FocusTimerState.Running) return;
            if (Remaining == TimeSpan.Zero) return; // 만료된 타이머는 다음 Tick에서 완료 처리합니다.
            remainingAtStart = Remaining;
            State = FocusTimerState.Paused;
        }

        public void Resume()
        {
            if (State != FocusTimerState.Paused) return;
            startedAt = clock.GetTimestamp();
            State = FocusTimerState.Running;
        }

        public void Stop()
        {
            remainingAtStart = TimeSpan.Zero;
            State = FocusTimerState.Idle;
        }

        public bool Tick()
        {
            if (State != FocusTimerState.Running || Remaining > TimeSpan.Zero) return false;
            remainingAtStart = TimeSpan.Zero;
            State = FocusTimerState.Finished;
            return true;
        }
    }
}
