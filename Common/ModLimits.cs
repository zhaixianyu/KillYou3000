namespace KillYou3000.Common
{
    /// <summary>
    /// 所有可配置数值的合法区间。UI 输入、存档读取、网络校验三处共用同一套常量，
    /// 避免出现「界面能填但服务端拒绝」或「存档里是脏数据导致整数溢出」的情况。
    /// </summary>
    public static class ModLimits
    {
        // ---- 噬命魔符 ----
        public const int MinKillThreshold = 1;
        public const int MaxKillThreshold = 100_000;

        public const double MinDamagePercentage = 0d;
        public const double MaxDamagePercentage = 100d;

        public const double MinRevertPercentage = 0d;
        public const double MaxRevertPercentage = 100d;

        public const int MaxKillCounter = 1_000_000;

        /// <summary>饰品累计的最大生命加成上限，防止 statLifeMax2 溢出。</summary>
        public const int MaxLifeBonus = 100_000;

        /// <summary>饰品由生命加成提供的仆从栏上限。</summary>
        public const int MaxMinionsFromAccessory = 20;

        /// <summary>屏障护盾占最大生命值的比例。</summary>
        public const float BarrierMaxLifePercent = 0.2f;

        /// <summary>屏障每秒回复其上限的百分比。</summary>
        public const float BarrierRegenPerSecond = 0.05f;

        // ---- 湮灭棱晶 ----
        public const double MinGrowthPercentage = -100d;
        public const double MaxGrowthPercentage = 1000d;

        public const float MinExplosionRadius = 16f;
        public const float MaxExplosionRadius = 2000f;

        public const int MaxBonusDamage = 1_000_000;

        // ---- 钓竿 ----
        public const int MaxFishingLinesCap = 1000;
        public const int MaxFishingPowerCap = 10_000;

        /// <summary>把 NaN / Infinity 夹成合法值。</summary>
        public static double ClampFinite(double value, double min, double max)
            => double.IsFinite(value) ? System.Math.Clamp(value, min, max) : min;

        /// <summary>把 NaN / Infinity 夹成合法值。</summary>
        public static float ClampFinite(float value, float min, float max)
            => float.IsFinite(value) ? System.Math.Clamp(value, min, max) : min;
    }
}
