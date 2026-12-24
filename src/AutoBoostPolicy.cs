using System;

namespace PCBoost
{
    /// <summary>
    /// Decides when the background guard should run a safe boost.  It triggers only
    /// after several consecutive high-memory samples, then enforces a cooldown so a
    /// repeated boost cannot hammer the machine.
    /// </summary>
    public sealed class AutoBoostPolicy
    {
        private readonly int _thresholdPercent;
        private readonly int _requiredConsecutive;
        private readonly TimeSpan _cooldown;
        private int _consecutiveHigh;
        private bool _hasTriggered;
        private DateTime _lastTriggerUtc;

        public AutoBoostPolicy(int thresholdPercent, int requiredConsecutive, TimeSpan cooldown)
        {
            if (thresholdPercent < 1 || thresholdPercent > 100)
                throw new ArgumentOutOfRangeException("thresholdPercent", "阈值必须在 1 到 100 之间");
            if (requiredConsecutive < 1)
                throw new ArgumentOutOfRangeException("requiredConsecutive", "连续采样次数必须至少为 1");
            if (cooldown < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException("cooldown", "冷却时间不能为负数");
            _thresholdPercent = thresholdPercent;
            _requiredConsecutive = requiredConsecutive;
            _cooldown = cooldown;
        }

        public int ThresholdPercent { get { return _thresholdPercent; } }
        public int RequiredConsecutive { get { return _requiredConsecutive; } }
        public TimeSpan Cooldown { get { return _cooldown; } }
        public int ConsecutiveHigh { get { return _consecutiveHigh; } }
        public bool HasTriggered { get { return _hasTriggered; } }
        public DateTime LastTriggerUtc { get { return _lastTriggerUtc; } }

        /// <summary>
        /// Feed one memory-usage sample.  Returns true only on the sample that should
        /// start an automatic boost.  While the cooldown is active, samples are
        /// ignored and the streak is reset so a new full streak is required later.
        /// </summary>
        public bool Observe(int usedPercent, DateTime utcNow)
        {
            if (_hasTriggered)
            {
                TimeSpan sinceLast = utcNow - _lastTriggerUtc;
                if (sinceLast < _cooldown)
                {
                    _consecutiveHigh = 0;
                    return false;
                }
            }

            if (usedPercent >= _thresholdPercent) _consecutiveHigh++;
            else _consecutiveHigh = 0;

            if (_consecutiveHigh < _requiredConsecutive) return false;

            _consecutiveHigh = 0;
            _lastTriggerUtc = utcNow;
            _hasTriggered = true;
            return true;
        }
    }
}
