using System;
using GeminiPet.Core;
using Xunit;

namespace GeminiPet.Tests
{
    public class PetStateMachineTests
    {
        [Fact]
        public void Dragging_Overrides_All_Other_States()
        {
            var sm = new PetStateMachine();
            var rng = new Random(42);
            sm.TriggerHappy(1.0, 5.0);

            sm.Update(new StateResolutionInput
            {
                Time = 2.0,
                LastInteractTime = 2.0,
                IsDragging = true,
                AiBusy = true,
                PeekEdge = 1,
                IsDocked = true,
                PerfRadarEnabled = true,
                IsHighLoad = true,
                AudioReactEnabled = true,
                IsMusicPlaying = true
            }, rng);

            Assert.Equal("drag", sm.CurrentState);
        }

        [Fact]
        public void Priority_Order_Respects_AiBusy_Happy_Docked_Perf_Music()
        {
            var sm = new PetStateMachine();
            var rng = new Random(1);

            sm.Update(new StateResolutionInput
            {
                Time = 10,
                LastInteractTime = 10,
                AiBusy = true,
                IsDocked = true,
                PerfRadarEnabled = true,
                IsHighLoad = true
            }, rng);
            Assert.Equal("think_ai", sm.CurrentState);

            sm.Update(new StateResolutionInput
            {
                Time = 11,
                LastInteractTime = 11,
                IsDocked = true,
                PerfRadarEnabled = true,
                IsHighLoad = true
            }, rng);
            Assert.Equal("sit_edge", sm.CurrentState);

            sm.Update(new StateResolutionInput
            {
                Time = 12,
                LastInteractTime = 12,
                PerfRadarEnabled = true,
                IsHighLoad = true,
                AudioReactEnabled = true,
                IsMusicPlaying = true
            }, rng);
            Assert.Equal("work_hard", sm.CurrentState);

            sm.Update(new StateResolutionInput
            {
                Time = 13,
                LastInteractTime = 13,
                PerfRadarEnabled = true,
                IsHighLoad = false,
                AudioReactEnabled = true,
                IsMusicPlaying = true
            }, rng);
            Assert.Equal("music_vibe", sm.CurrentState);
        }

        [Fact]
        public void Idle_For_Over_180_Seconds_Triggers_Sleep_And_Event()
        {
            var sm = new PetStateMachine();
            var rng = new Random(7);
            bool slept = false;
            sm.FellAsleep += () => slept = true;

            sm.Update(new StateResolutionInput
            {
                Time = 200.0,
                LastInteractTime = 0.0
            }, rng);

            Assert.Equal("sleep", sm.CurrentState);
            Assert.True(slept);
        }
    }
}
