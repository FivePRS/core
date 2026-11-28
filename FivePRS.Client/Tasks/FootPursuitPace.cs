using System;
using CitizenFX.Core;
using CitizenFX.Core.Native;

namespace FivePRS.Client.Tasks
{
    public sealed class FootPursuitPace : IDisposable
    {
        private const int SprintDurationMs = 8_000;
        private const int FirstSurrenderCheckMs = 25_000;
        private const int SurrenderCheckIntervalMs = 10_000;
        private const double SurrenderChance = 0.5;
        private const float InitialMoveBlendRatio = 2.6f;
        private const float TiredMoveBlendRatio = 1.5f;
        private const float FullMoveBlendRatio = 3f;
        private const float MaxPaceVariation = 0.4f;

        private static readonly Random Random = new();

        private readonly Ped _suspect;
        private readonly int _startedAt;
        private readonly float _paceVariation;
        private int _nextSurrenderCheckMs = FirstSurrenderCheckMs;
        private bool _slowed;
        private bool _disposed;

        public FootPursuitPace(Ped suspect)
        {
            _suspect = suspect;
            _startedAt = API.GetGameTimer();
            // Two rolls make paces near the middle more common than either extreme.
            _paceVariation = (float)(Random.NextDouble() - Random.NextDouble()) * MaxPaceVariation;
            API.SetPedMaxMoveBlendRatio(_suspect.Handle, InitialMoveBlendRatio + _paceVariation);
        }

        public bool Update()
        {
            var elapsed = unchecked(API.GetGameTimer() - _startedAt);
            if (!_slowed && elapsed >= SprintDurationMs)
            {
                API.SetPedMaxMoveBlendRatio(_suspect.Handle, TiredMoveBlendRatio + _paceVariation);
                _slowed = true;
            }

            if (elapsed < _nextSurrenderCheckMs) return false;

            // Stay on the original schedule without rolling repeatedly after a delayed update.
            var overdueMs = elapsed - _nextSurrenderCheckMs;
            _nextSurrenderCheckMs = elapsed + SurrenderCheckIntervalMs - overdueMs % SurrenderCheckIntervalMs;
            return Random.NextDouble() < SurrenderChance;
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