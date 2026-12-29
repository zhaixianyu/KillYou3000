using Terraria.ModLoader.IO;

namespace KillYou3000.Common.IO
{
    /// <summary>
    /// TagCompound 的安全读取。
    /// <para />
    /// 直接用 tag.GetInt("x") 读取「旧版本存档里不存在的键」会返回 0，
    /// 对于 maxKillCount 这类阈值字段会导致 0 阈值（每杀一只怪就触发一次成长），
    /// 对于 damagePercentage 会导致增益直接失效。所有字段读取都必须给出默认值。
    /// </summary>
    public static class TagSafe
    {
        public static int GetInt(TagCompound tag, string key, int fallback)
            => tag.ContainsKey(key) ? tag.GetInt(key) : fallback;

        public static long GetLong(TagCompound tag, string key, long fallback)
            => tag.ContainsKey(key) ? tag.GetLong(key) : fallback;

        public static bool GetBool(TagCompound tag, string key, bool fallback)
            => tag.ContainsKey(key) ? tag.GetBool(key) : fallback;

        public static float GetFloat(TagCompound tag, string key, float fallback)
            => tag.ContainsKey(key) ? tag.GetFloat(key) : fallback;

        public static double GetDouble(TagCompound tag, string key, double fallback)
            => tag.ContainsKey(key) ? tag.GetDouble(key) : fallback;
    }
}
