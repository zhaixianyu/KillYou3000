using System.Collections.Generic;
using KillYou3000.Items.Accessories;
using KillYou3000.Items.weapon;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;

namespace KillYou3000.Common.Summoning;

/// <summary>
/// 第三方 NPC/召唤系统接入接口。实现本类并调用
/// <see cref="SummonWielderRegistry.Register"/>，即可让自定义持有者
/// 使用来源捕获、装备读取、击杀 credit 和武器成长。
/// </summary>
public abstract class SummonWielderAdapter
{
    /// <summary>从自定义 IEntitySource 中识别持有者和物品。</summary>
    public virtual bool TryCaptureSource(IEntitySource source, out SummonWielder wielder, out Item item)
    {
        wielder = null;
        item = null;
        return false;
    }

    /// <summary>
    /// 从已经生成的弹幕反查真实持有者。用于来源无法随网络包传递、
    /// 或同步到客户端后需要由对方 mod 自己的 per-projectile 标签恢复持有者的场景。
    /// </summary>
    public virtual bool TryResolveProjectile(Projectile projectile, out SummonWielder wielder)
    {
        wielder = null;
        return false;
    }

    public virtual bool TryGetAccessories(SummonWielder wielder, out IReadOnlyList<LifePercentAccessory> accessories)
    {
        accessories = null;
        return false;
    }

    public virtual bool TryFindItem(SummonWielder wielder, int itemType, int prefix, out Item item)
    {
        item = null;
        return false;
    }

    public virtual bool TryGetMaxLife(SummonWielder wielder, out int maxLife)
    {
        maxLife = 0;
        return false;
    }

    public virtual bool TryHealFraction(SummonWielder wielder, float fractionOfMissing, out int healed)
    {
        healed = 0;
        return false;
    }

    public virtual bool IsValid(SummonWielder wielder) => false;

    public virtual bool TryGetCenter(SummonWielder wielder, out Vector2 center)
    {
        center = Vector2.Zero;
        return false;
    }

    public virtual void NotifyLifeBonus(SummonWielder wielder, int amount)
    {
    }

    public virtual void NotifyBladeGrowth(SummonWielder wielder, int amount)
    {
    }

    public virtual void NotifyAccessoryChanged(SummonWielder wielder, LifePercentAccessory accessory)
    {
    }
}

public static class SummonWielderRegistry
{
    private static readonly List<SummonWielderAdapter> Adapters = new();

    public static void Register(SummonWielderAdapter adapter)
    {
        if (adapter == null || Adapters.Contains(adapter)) return;
        Adapters.Add(adapter);
    }

    public static void Unregister(SummonWielderAdapter adapter)
    {
        if (adapter != null) Adapters.Remove(adapter);
    }

    public static void Unload()
    {
        Adapters.Clear();
    }

    public static bool TryCaptureSource(IEntitySource source, out SummonWielder wielder, out Item item)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
        {
            if (Adapters[i].TryCaptureSource(source, out wielder, out item)) return true;
        }

        wielder = null;
        item = null;
        return false;
    }

    public static bool TryResolveProjectile(Projectile projectile, out SummonWielder wielder)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
        {
            if (Adapters[i].TryResolveProjectile(projectile, out wielder) && wielder != null)
                return true;
        }

        wielder = null;
        return false;
    }

    public static bool TryGetAccessories(SummonWielder wielder, out IReadOnlyList<LifePercentAccessory> accessories)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
        {
            if (Adapters[i].TryGetAccessories(wielder, out accessories) && accessories != null)
                return true;
        }

        accessories = null;
        return false;
    }

    public static bool TryFindItem(SummonWielder wielder, int itemType, int prefix, out Item item)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
        {
            if (Adapters[i].TryFindItem(wielder, itemType, prefix, out item) && item != null)
                return true;
        }

        item = null;
        return false;
    }

    public static bool TryGetMaxLife(SummonWielder wielder, out int maxLife)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
        {
            if (Adapters[i].TryGetMaxLife(wielder, out maxLife) && maxLife > 0)
                return true;
        }

        maxLife = 0;
        return false;
    }

    public static bool TryHealFraction(SummonWielder wielder, float fractionOfMissing, out int healed)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
        {
            if (Adapters[i].TryHealFraction(wielder, fractionOfMissing, out healed))
                return true;
        }

        healed = 0;
        return false;
    }

    public static bool IsValid(SummonWielder wielder)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
        {
            if (Adapters[i].IsValid(wielder)) return true;
        }

        return false;
    }

    public static bool TryGetCenter(SummonWielder wielder, out Vector2 center)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
        {
            if (Adapters[i].TryGetCenter(wielder, out center)) return true;
        }

        center = Vector2.Zero;
        return false;
    }

    public static void NotifyLifeBonus(SummonWielder wielder, int amount)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
            Adapters[i].NotifyLifeBonus(wielder, amount);
    }

    public static void NotifyBladeGrowth(SummonWielder wielder, int amount)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
            Adapters[i].NotifyBladeGrowth(wielder, amount);
    }

    public static void NotifyAccessoryChanged(SummonWielder wielder, LifePercentAccessory accessory)
    {
        for (int i = Adapters.Count - 1; i >= 0; i--)
            Adapters[i].NotifyAccessoryChanged(wielder, accessory);
    }

    public static bool TryGetBlinkBladeFromWielder(SummonWielder wielder, out BlinkBlade blade)
    {
        blade = null;
        if (wielder == null) return false;
        if (wielder.TryFindBlinkBlade(out blade)) return true;
        return false;
    }
}
