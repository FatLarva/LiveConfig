using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    internal sealed class SampleTargetRange
    {
        public const int FullIntegrity = 100;

        // The presentation maps the lane distance and angles onto a flat UI board.
        private const float LaneLength = 12f;
        private const float TargetRadius = 0.42f;
        private const float LaunchHeight = 0.92f;
        private const int ImpactHistoryLimit = 24;

        private static readonly Vector2 LaunchPoint = new Vector2(0, LaunchHeight);

        private readonly List<Vector2> _impacts = new List<Vector2>(ImpactHistoryLimit);
        private Vector2 _destination;
        private float _remainingFlight;
        private float _flightDuration;
        private float _recoilAtFire;
        private float _recoilDuration;
        private float _recoilRemaining;
        private float _reloadRemaining;
        private int _damageAtFire;
        private bool _shotInFlight;

        public IReadOnlyList<Vector2> Impacts => _impacts;

        public int Integrity
        {
            get;
            private set;
        } = FullIntegrity;

        public int Shots
        {
            get;
            private set;
        }

        public int Hits
        {
            get;
            private set;
        }

        public int Rounds
        {
            get;
            private set;
        }

        public int Capacity
        {
            get;
            private set;
        }

        public bool IsReloading => _reloadRemaining > 0;
        public bool IsShotInFlight => _shotInFlight;

        public bool? LastHit
        {
            get;
            private set;
        }

        public float ReloadRemaining => _reloadRemaining;
        public float Recoil => _recoilDuration > 0 ? _recoilAtFire * (_recoilRemaining / _recoilDuration) : 0;
        public Vector2? Origin => _shotInFlight ? LaunchPoint : (Vector2?)null;

        public Vector2? Projectile => _shotInFlight
            ? Vector2.Lerp(LaunchPoint, _destination, 1f - _remainingFlight / _flightDuration)
            : (Vector2?)null;

        public static float Radius(float scale)
        {
            return Mathf.Clamp(TargetRadius * scale, 0.02f, 0.9f);
        }

        public static float Spread(float degrees)
        {
            return Mathf.Clamp01(degrees * Mathf.Deg2Rad);
        }

        public void Reset(int magazineSize)
        {
            Capacity = Mathf.Max(1, magazineSize);
            Rounds = Capacity;
            Integrity = FullIntegrity;
            Shots = 0;
            Hits = 0;
            LastHit = null;
            _shotInFlight = false;
            _reloadRemaining = 0;
            _recoilRemaining = 0;
            _impacts.Clear();
        }

        public void Fire(Vector2 aim, int damage, float spread, RecoilSettings recoil, float speed)
        {
            if (IsReloading || _shotInFlight || Rounds == 0 || Integrity == 0 || speed <= 0)
            {
                return;
            }

            Rounds--;
            Shots++;
            _damageAtFire = damage;
            _destination = aim + Vector2.down * Recoil + Random.insideUnitCircle * Spread(spread);
            _flightDuration = LaneLength / speed;
            _remainingFlight = _flightDuration;
            _shotInFlight = true;
            _recoilAtFire = Spread(recoil.Kick);
            _recoilDuration = recoil.RecoverySeconds;
            _recoilRemaining = _recoilDuration;
        }

        public void Reload(float seconds)
        {
            if (IsReloading || Rounds == Capacity)
            {
                return;
            }

            _reloadRemaining = seconds;
            if (!IsReloading)
            {
                Rounds = Capacity;
            }
        }

        public void Tick(float deltaTime, int magazineSize, float targetRadius)
        {
            int capacity = Mathf.Max(1, magazineSize);
            if (capacity != Capacity)
            {
                Rounds = Mathf.Clamp(Rounds + capacity - Capacity, 0, capacity);
                Capacity = capacity;
            }

            _recoilRemaining = Mathf.Max(0, _recoilRemaining - deltaTime);
            if (IsReloading)
            {
                _reloadRemaining = Mathf.Max(0, _reloadRemaining - deltaTime);
                if (!IsReloading)
                {
                    Rounds = Capacity;
                }
            }

            if (!_shotInFlight)
            {
                return;
            }

            _remainingFlight -= deltaTime;
            if (_remainingFlight > 0)
            {
                return;
            }

            _shotInFlight = false;
            if (_impacts.Count == ImpactHistoryLimit)
            {
                _impacts.RemoveAt(0);
            }

            _impacts.Add(_destination);
            bool hit = _destination.sqrMagnitude <= targetRadius * targetRadius;
            LastHit = hit;
            if (hit)
            {
                Hits++;
                Integrity = Mathf.Max(0, Integrity - _damageAtFire);
            }
        }
    }
}