using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace KillYou3000.Config;

public class ClientConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ClientSide;

    /// <summary>-1 时禁用自动钓鱼；其它值表示咬钩后收杆的延迟（秒）。</summary>
    [Range(-1f, 1.5f)]
    [Increment(.1f)]
    [DefaultValue(.5f)]
    public float PullingDelay;
}

public class ServerConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ServerSide;

    [Range(0, 1000)]
    [Increment(1)]
    [DefaultValue(10)]
    public int MaximumNumberOfFishingLines;

    [Range(0, 10000)]
    [Increment(1)]
    [DefaultValue(100)]
    public int MaximumFishingCapacity;
}
