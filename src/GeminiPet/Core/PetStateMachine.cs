using System;

namespace GeminiPet.Core
{
    public readonly struct StateResolutionInput
    {
        public double Time { get; init; }
        public double LastInteractTime { get; init; }
        public bool IsDragging { get; init; }
        public bool AiBusy { get; init; }
        public int PeekEdge { get; init; }
        public bool IsDocked { get; init; }
        public bool PerfRadarEnabled { get; init; }
        public bool IsHighLoad { get; init; }
        public bool AudioReactEnabled { get; init; }
        public bool IsMusicPlaying { get; init; }
        public bool AutoWalkEnabled { get; init; }
    }

    /// <summary>
    /// Pure, unit-testable state machine governing pet pose transitions and priorities.
    /// Priority: dragging > aiBusy > happy > peek_side > sit_edge > work_hard > music_vibe > sleep > autoWalk > back_view > idle.
    /// </summary>
    public class PetStateMachine
    {
        public string CurrentState { get; private set; } = "idle";
        public double HappyUntil { get; private set; }
        public double BackViewUntil { get; private set; }
        public double NextBackViewTime { get; private set; } = 42.0;

        public event Action<string>? StateChanged;
        public event Action? FellAsleep;

        public void ForceState(string newState)
        {
            if (string.IsNullOrEmpty(newState) || CurrentState == newState) return;
            CurrentState = newState;
            StateChanged?.Invoke(newState);
        }

        public void TriggerHappy(double now, double durationSeconds)
        {
            HappyUntil = Math.Max(HappyUntil, now + durationSeconds);
            ForceState("happy");
        }

        public void WakeUpIfSleeping()
        {
            if (CurrentState == "sleep")
            {
                ForceState("idle");
            }
        }

        public void Update(in StateResolutionInput input, Random rng)
        {
            if (input.IsDragging)
            {
                ForceState("drag");
                return;
            }
            if (input.AiBusy)
            {
                ForceState("think_ai");
                return;
            }

            if (CurrentState == "happy" && input.Time < HappyUntil)
            {
                return;
            }

            if (input.PeekEdge != 0)
            {
                ForceState("peek_side");
                return;
            }

            if (input.IsDocked)
            {
                ForceState("sit_edge");
                return;
            }

            if (input.PerfRadarEnabled && input.IsHighLoad)
            {
                ForceState("work_hard");
                return;
            }

            if (input.AudioReactEnabled && input.IsMusicPlaying)
            {
                ForceState("music_vibe");
                return;
            }

            if (CurrentState == "sleep")
            {
                return;
            }

            if (input.AutoWalkEnabled)
            {
                int frame = ((int)(input.Time * 4.5)) % 2;
                ForceState(frame == 0 ? "walk_1" : "walk_2");
                return;
            }

            if (input.Time < BackViewUntil)
            {
                ForceState("back_view");
                return;
            }

            if ((input.Time - input.LastInteractTime) > 180.0)
            {
                ForceState("sleep");
                FellAsleep?.Invoke();
                return;
            }

            if (input.Time >= NextBackViewTime && CurrentState == "idle")
            {
                BackViewUntil = input.Time + 5.0;
                NextBackViewTime = input.Time + 36.0 + rng.NextDouble() * 30.0;
                ForceState("back_view");
                return;
            }

            ForceState("idle");
        }
    }
}
