using System;
using System.Threading.Tasks;
using CitizenFX.Core;
using CitizenFX.Core.Native;

namespace FivePRS.Client.Tasks
{
    public sealed class FootPursuitPace : IDisposable
    {
        private const int SprintDurationMs = 12_000;
        private const int SlowdownDurationMs = 4_000;
        private const int SurrenderCheckIntervalMs = 10_000;
        private const int SurrenderChanceIncreasePercent = 10;
        private const int MaxSurrenderChancePercent = 35;
        private const float SurrenderCheckRangeMeters = 15f;
        private const int SecondWindChancePercent = 10;
        private const float SecondWindRangeMeters = 15f;
        private const int MinSecondWindSeconds = 5;
        private const int MaxSecondWindSeconds = 8;
        private const float InitialMoveBlendRatio = 2.6f;
        private const float RunMoveBlendRatio = 1.6f;
        private const float SecondWindMoveBlendRatio = 2.3f;
        private const float FullMoveBlendRatio = 3f;
        private const float MaxPaceVariation = 0.4f;
        private static readonly Random Random = new();

        private readonly Ped _suspect;
        private readonly int _startedAt;
        private readonly int _motivation;
        private readonly float _paceVariation;
        private int _nextSurrenderCheckMs = SurrenderCheckIntervalMs * 2;
        private int _secondWindEndsAtMs;
        private bool _wasInSecondWindRange;
        private bool _secondWindRolled;
        private bool _disposed;

        public FootPursuitPace(Ped suspect)
        {
            _suspect = suspect;
            _startedAt = API.GetGameTimer();
            _motivation = Random.Next(1, 11);
            _paceVariation = (float)(Random.NextDouble() - Random.NextDouble()) * MaxPaceVariation;
            _wasInSecondWindRange = Vector3.Distance(Game.PlayerPed.Position, suspect.Position) <= SecondWindRangeMeters;
            _ = ApplyPaceEachFrameAsync();
        }

        private async Task ApplyPaceEachFrameAsync()
        {
            var sprintCap = InitialMoveBlendRatio + _paceVariation;
            while (!_disposed && _suspect.Exists() && !_suspect.IsDead)
            {
                var elapsed = unchecked(API.GetGameTimer() - _startedAt);
                var remaining = Math.Max(0f, Math.Min(1f,
                    (SprintDurationMs + SlowdownDurationMs - elapsed) / (float)SlowdownDurationMs));
                var secondWindActive = elapsed < _secondWindEndsAtMs;
                var maxMoveBlendRatio = secondWindActive
                    ? SecondWindMoveBlendRatio
                    : RunMoveBlendRatio + (sprintCap - RunMoveBlendRatio) * remaining;
                API.SetPedMaxMoveBlendRatio(_suspect.Handle, maxMoveBlendRatio);
                await BaseScript.Delay(0);
            }
        }

        public bool Update()
        {
            var elapsed = unchecked(API.GetGameTimer() - _startedAt);
            var distance = Vector3.Distance(Game.PlayerPed.Position, _suspect.Position);
            CheckSecondWind(elapsed, distance);
            if (elapsed < _secondWindEndsAtMs || elapsed < _nextSurrenderCheckMs ||
                distance > SurrenderCheckRangeMeters) return false;

            _nextSurrenderCheckMs = elapsed + SurrenderCheckIntervalMs;
            var completedIntervals = (elapsed - (SurrenderCheckIntervalMs * 2)) / SurrenderCheckIntervalMs;
            var surrenderChancePercent = Math.Min(MaxSurrenderChancePercent,
                SurrenderChanceIncreasePercent + (11 - _motivation) + completedIntervals * SurrenderChanceIncreasePercent);
            return Random.Next(1, 101) <= surrenderChancePercent;
        }

        private void CheckSecondWind(int elapsed, float distance)
        {
            if (_secondWindRolled) return;

            var inRange = distance <= SecondWindRangeMeters;
            var enteredRange = inRange && !_wasInSecondWindRange;
            _wasInSecondWindRange = inRange;
            if (elapsed < SprintDurationMs + SlowdownDurationMs || !enteredRange) return;

            _secondWindRolled = true;
            if (Random.Next(100) >= SecondWindChancePercent) return;

            var durationSeconds = Random.Next(MinSecondWindSeconds, MaxSecondWindSeconds + 1);
            _secondWindEndsAtMs = elapsed + durationSeconds * 1_000;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_suspect.Exists())
                API.SetPedMaxMoveBlendRatio(_suspect.Handle, FullMoveBlendRatio);
        }
    }
}
