#if !QUIET
using System;
using System.Collections.Generic;
using Game;
using Game.Simulation;
using UnityEngine;

namespace TaxiStandFix
{
    // Frame times between two lines of the log. Paused and background frames are left out.
    public partial class FpsSystem : GameSystemBase
    {
        private SimulationSystem m_Simulation;
        private readonly List<float> m_Times = new List<float>();

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Simulation = World.GetOrCreateSystemManaged<SimulationSystem>();
        }

        protected override void OnUpdate()
        {
            float time = UnityEngine.Time.unscaledDeltaTime;
            // Longer than a second is loading, not a frame.
            if (m_Simulation.selectedSpeed > 0f && Application.isFocused && time < 1f)
            {
                m_Times.Add(time);
            }
        }

        // "low1Fps": the frame rate over the slowest hundredth of the frames.
        public string Take()
        {
            if (m_Times.Count == 0)
            {
                return "avgFps=- low1Fps=-";
            }
            var sorted = m_Times.ToArray();
            m_Times.Clear();
            Array.Sort(sorted);
            float total = 0f;
            foreach (float time in sorted)
            {
                total += time;
            }
            int slow = Math.Max(1, sorted.Length / 100);
            float sum = 0f;
            for (int i = sorted.Length - slow; i < sorted.Length; i++)
            {
                sum += sorted[i];
            }
            return $"avgFps={sorted.Length / total:F1} low1Fps={slow / sum:F1} speed={m_Simulation.selectedSpeed:F0}";
        }
    }
}
#endif
