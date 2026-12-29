using System.IO;
using KillYou3000.Items.weapon;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace KillYou3000.Common.Summoning;

/// <summary>
/// 挂在每个弹幕上的来源链：
/// 物品使用来源 → 直接持有者 + 物品；父弹幕 → 继承父弹幕的持有者 + 物品。
/// 这样召唤物、子追踪弹、爆炸等后续弹幕都能追到原召唤者和原武器。
/// </summary>
public sealed class SummonProvenance : GlobalProjectile
{
    public override bool InstancePerEntity => true;

    public SummonWielder Wielder { get; private set; }
    public Item Weapon { get; private set; }
    public int WeaponType { get; private set; }
    public int WeaponPrefix { get; private set; }

    public override void OnSpawn(Projectile projectile, IEntitySource source)
    {
        Capture(source);
    }

    private void Capture(IEntitySource source)
    {
        if (source is EntitySource_ItemUse itemUse && itemUse.Item != null)
        {
            Set(SummonWielder.FromEntity(itemUse.Entity), itemUse.Item);
            return;
        }

        if (source is EntitySource_Parent parent)
        {
            if (parent.Entity is Projectile parentProjectile
                && TryGet(parentProjectile, out SummonProvenance parentProvenance))
            {
                CopyFrom(parentProvenance);
                if (Wielder != null || Weapon != null) return;
            }
        }

        if (SummonWielderRegistry.TryCaptureSource(source, out SummonWielder customWielder, out Item customItem))
        {
            Set(customWielder, customItem);
            return;
        }

        if (source is EntitySource_Parent fallbackParent && fallbackParent.Entity != null)
        {
            SummonWielder entityWielder = SummonWielder.FromEntity(fallbackParent.Entity);
            if (entityWielder != null) Set(entityWielder, null);
        }
    }

    private void Set(SummonWielder wielder, Item item)
    {
        Wielder = wielder;
        if (item == null || item.IsAir) return;
        Weapon = item;
        WeaponType = item.type;
        WeaponPrefix = item.prefix;
    }

    private void CopyFrom(SummonProvenance other)
    {
        Wielder = other.Wielder;
        Weapon = other.Weapon;
        WeaponType = other.WeaponType;
        WeaponPrefix = other.WeaponPrefix;
    }

    public static bool TryGet(Projectile projectile, out SummonProvenance provenance)
    {
        if (projectile != null && projectile.TryGetGlobalProjectile(out provenance))
            return provenance != null;
        provenance = null;
        return false;
    }

    public static SummonWielder GetWielder(Projectile projectile)
    {
        if (TryGet(projectile, out SummonProvenance provenance) && provenance.Wielder != null
            && provenance.Wielder.IsValid)
            return provenance.Wielder;

        if (SummonWielderRegistry.TryResolveProjectile(projectile, out SummonWielder resolved)
            && resolved != null && resolved.IsValid)
        {
            if (provenance != null) provenance.Wielder = resolved;
            return resolved;
        }

        // 来源链已经明确记录了持有者、但它当前无效（例如伙伴已倒下）时，
        // 不要错误退回到 projectile.owner 的真人玩家。
        if (provenance != null && provenance.Wielder != null) return null;

        int owner = projectile?.owner ?? -1;
        if (owner >= 0 && owner < Main.maxPlayers)
        {
            Player player = Main.player[owner];
            if (player != null && player.active && !player.dead)
                return SummonWielder.FromPlayer(player);
        }

        return null;
    }

    /// <summary>解析当前持有者手里的物品实例；找不到时返回 false。</summary>
    public bool TryResolveWeapon(out Item item)
    {
        if (Weapon != null && !Weapon.IsAir)
        {
            item = Weapon;
            return true;
        }

        if (WeaponType > 0 && Wielder != null
            && Wielder.TryFindItem(WeaponType, WeaponPrefix, out item))
        {
            Weapon = item;
            return true;
        }

        item = null;
        return false;
    }

    public bool TryGetBlinkBlade(out BlinkBlade blade)
    {
        blade = null;
        return TryResolveWeapon(out Item item) && (blade = item.ModItem as BlinkBlade) != null;
    }

    public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter binaryWriter)
    {
        binaryWriter.Write((byte)(Wielder?.Kind ?? SummonWielderKind.None));
        binaryWriter.Write((short)(Wielder?.Index ?? -1));
        binaryWriter.Write(WeaponType);
        binaryWriter.Write((short)WeaponPrefix);
    }

    public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader binaryReader)
    {
        var kind = (SummonWielderKind)binaryReader.ReadByte();
        short index = binaryReader.ReadInt16();
        int weaponType = binaryReader.ReadInt32();
        short weaponPrefix = binaryReader.ReadInt16();

        if (kind == SummonWielderKind.Player && index >= 0 && index < Main.maxPlayers)
            Wielder = SummonWielder.FromPlayer(Main.player[index]);
        else if (kind == SummonWielderKind.Npc && index >= 0 && index < Main.maxNPCs)
            Wielder = SummonWielder.FromNpc(Main.npc[index]);

        if (weaponType > 0)
        {
            if (WeaponType != weaponType)
                Weapon = null;
            WeaponType = weaponType;
            WeaponPrefix = weaponPrefix;
        }
    }
}
