using System.Collections.Generic;
using KillYou3000.Items.Accessories;
using KillYou3000.Items.weapon;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace KillYou3000.Common.Summoning;

public enum SummonWielderKind : byte
{
    None = 0,
    Player = 1,
    Npc = 2,
    Custom = 3
}

/// <summary>
/// 对“谁拿着这件武器/谁召唤了这个弹幕”的抽象。
/// 不强制要求持有者是 Player：玩家、NPC、以及第三方 mod 的代理对象都可以被包装。
/// 真正的装备栏/生命值/治疗入口由 <see cref="SummonWielderAdapter"/> 提供。
/// </summary>
public sealed class SummonWielder
{
    public SummonWielderKind Kind { get; }
    public object Entity { get; }
    public int Index { get; }

    private SummonWielder(SummonWielderKind kind, object entity, int index)
    {
        Kind = kind;
        Entity = entity;
        Index = index;
    }

    public static SummonWielder FromPlayer(Player player)
        => player == null ? null : new SummonWielder(SummonWielderKind.Player, player, player.whoAmI);

    public static SummonWielder FromNpc(NPC npc)
        => npc == null ? null : new SummonWielder(SummonWielderKind.Npc, npc, npc.whoAmI);

    public static SummonWielder FromEntity(object entity)
    {
        if (entity is Player player) return FromPlayer(player);
        if (entity is NPC npc) return FromNpc(npc);
        if (entity == null) return null;
        return new SummonWielder(SummonWielderKind.Custom, entity, -1);
    }

    public bool IsValid
    {
        get
        {
            if (Entity is Player player)
            {
                // 网络玩家按 active/dead 判断；独立的 Player 代理（例如借用 Player
                // 执行原生装备流程的伙伴 mod）在作用域外 active 为 false，不能因此判死。
                if (IsNetworkPlayer(out Player networkPlayer))
                    return networkPlayer.active && !networkPlayer.dead;

                if (SummonWielderRegistry.IsValid(this)) return true;
                return !player.dead && (player.active || player.statLife > 0);
            }

            if (Entity is NPC npc) return npc.active && npc.life > 0;
            return SummonWielderRegistry.IsValid(this);
        }
    }

    public Vector2 Center
    {
        get
        {
            if (Entity is Player player) return player.Center;
            if (Entity is NPC npc) return npc.Center;
            return SummonWielderRegistry.TryGetCenter(this, out Vector2 center) ? center : Vector2.Zero;
        }
    }

    public bool TryGetPlayer(out Player player)
    {
        player = Entity as Player;
        return player != null;
    }

    public bool TryGetNpc(out NPC npc)
    {
        npc = Entity as NPC;
        return npc != null;
    }

    public bool TryGetAccessories(out IReadOnlyList<LifePercentAccessory> accessories)
    {
        if (Entity is Player player)
        {
            var modPlayer = player.GetModPlayer<Players.LifePercentPlayer>();
            if (modPlayer.equippedAccessories.Count > 0)
            {
                accessories = modPlayer.equippedAccessories;
                return true;
            }
        }

        return SummonWielderRegistry.TryGetAccessories(this, out accessories);
    }

    public bool TryFindItem(int itemType, int prefix, out Item item)
    {
        item = null;
        if (itemType <= 0) return false;

        if (Entity is Player player)
        {
            for (int i = 0; i < player.inventory.Length; i++)
            {
                Item candidate = player.inventory[i];
                if (candidate == null || candidate.IsAir || candidate.type != itemType) continue;
                if (prefix > 0 && candidate.prefix != prefix) continue;
                item = candidate;
                return true;
            }
        }

        return SummonWielderRegistry.TryFindItem(this, itemType, prefix, out item);
    }

    public bool TryFindBlinkBlade(out BlinkBlade blade)
    {
        blade = null;
        int itemType = ModContent.ItemType<BlinkBlade>();
        return TryFindItem(itemType, 0, out Item item) && (blade = item.ModItem as BlinkBlade) != null;
    }

    public bool TryGetMaxLife(out int maxLife)
    {
        if (Entity is Player player)
        {
            maxLife = player.statLifeMax2;
            return maxLife > 0;
        }

        if (Entity is NPC npc && npc.lifeMax > 0)
        {
            maxLife = npc.lifeMax;
            return true;
        }

        return SummonWielderRegistry.TryGetMaxLife(this, out maxLife);
    }

    public bool TryHealFraction(float fractionOfMissing, out int healed)
    {
        healed = 0;
        if (Entity is Player) return false;
        return SummonWielderRegistry.TryHealFraction(this, fractionOfMissing, out healed);
    }

    public bool SameEntity(SummonWielder other)
    {
        if (other == null) return false;
        if (ReferenceEquals(Entity, other.Entity)) return true;
        if (Kind != other.Kind || Kind == SummonWielderKind.Custom || Index < 0 || Index != other.Index) return false;

        // 只有注册在网络实体表中的 Player/NPC 才能仅凭索引认同一个实体。
        // 伙伴 mod 的代理 Player 可能共用哨兵索引 255，必须按对象引用区分。
        if (Kind == SummonWielderKind.Player)
            return Index < Main.maxPlayers
                   && ReferenceEquals(Main.player[Index], Entity)
                   && ReferenceEquals(Main.player[Index], other.Entity);

        if (Kind == SummonWielderKind.Npc)
            return Index < Main.maxNPCs
                   && ReferenceEquals(Main.npc[Index], Entity)
                   && ReferenceEquals(Main.npc[Index], other.Entity);

        return false;
    }

    public bool IsNetworkPlayer(out Player player)
    {
        player = Entity as Player;
        if (player == null) return false;
        int whoAmI = player.whoAmI;
        return whoAmI >= 0 && whoAmI < Main.maxPlayers
               && ReferenceEquals(Main.player[whoAmI], player);
    }
}
