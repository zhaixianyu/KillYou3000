using System;
using System.IO;
using KillYou3000.Common;
using KillYou3000.Items.Accessories;
using KillYou3000.Items.weapon;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace KillYou3000.Common.Net
{
    /// <summary>
    /// 本 mod 的全部网络包收发与校验。
    /// <para />
    /// 设计原则：
    /// <list type="bullet">
    /// <item>服务器权威：进度类数据（击杀数、生命加成）只由服务器计算并下发。</item>
    /// <item>客户端只能提交「自己的」配置：所有上行包都会校验 <c>whoAmI == 包内的玩家索引</c>，
    /// 并且数值一律夹到 <see cref="ModLimits"/> 的合法区间内，防止改包作弊。</item>
    /// <item>收发格式集中在此文件，避免「写入端多写一个字节，读取端少读一个字节」的错位。</item>
    /// </list>
    /// </summary>
    public static class ModNetwork
    {
        // ===================== 协议 =====================
        /// <summary>服务器 → 客户端：饰品进度/开关状态</summary>
        public const byte MsgAccessoryState = 1;

        /// <summary>服务器 → 客户端：生命加成特效</summary>
        public const byte MsgLifeBonusEffect = 2;

        /// <summary>客户端 → 服务器：饰品/武器配置</summary>
        public const byte MsgItemConfig = 3;

        /// <summary>客户端 → 服务器：饰品开关（成长开关 / 发光开关）</summary>
        public const byte MsgAccessoryToggle = 4;

        /// <summary>服务器 → 客户端：武器成长进度</summary>
        public const byte MsgBladeState = 5;

        /// <summary>服务器 → 客户端：武器成长特效</summary>
        public const byte MsgBladeGrowEffect = 6;

        private const byte ItemTypeAccessory = 0;
        private const byte ItemTypeBlinkBlade = 1;

        // ===================== 入口 =====================
        public static void HandlePacket(BinaryReader reader, int whoAmI)
        {
            byte messageType = reader.ReadByte();

            switch (messageType)
            {
                // 下行包：只允许客户端接收。若客户端伪造这两个包发给服务器，服务器直接忽略。
                case MsgAccessoryState:
                    if (Main.netMode != NetmodeID.MultiplayerClient) return;
                    ReceiveAccessoryState(reader);
                    break;

                case MsgLifeBonusEffect:
                    if (Main.netMode != NetmodeID.MultiplayerClient) return;
                    ReceiveLifeBonusEffect(reader);
                    break;

                case MsgBladeState:
                    if (Main.netMode != NetmodeID.MultiplayerClient) return;
                    ReceiveBladeState(reader);
                    break;

                case MsgBladeGrowEffect:
                    if (Main.netMode != NetmodeID.MultiplayerClient) return;
                    ReceiveBladeGrowEffect(reader);
                    break;

                // 上行包：只允许服务器接收，并且必须校验发送者身份。
                case MsgItemConfig:
                    if (Main.netMode != NetmodeID.Server) return;
                    ReceiveItemConfig(reader, whoAmI);
                    break;

                case MsgAccessoryToggle:
                    if (Main.netMode != NetmodeID.Server) return;
                    ReceiveAccessoryToggle(reader, whoAmI);
                    break;
            }
        }

        // ===================== 下行：接收 =====================
        private static void ReceiveAccessoryState(BinaryReader reader)
        {
            byte playerId = reader.ReadByte();
            byte slot = reader.ReadByte();
            int killCounter = reader.ReadInt32();
            int lifeBonus = reader.ReadInt32();
            bool isStateActive = reader.ReadBoolean();
            bool lighting = reader.ReadBoolean();

            if (!TryGetAccessory(playerId, slot, out LifePercentAccessory accessory)) return;

            accessory.killCounter = Math.Clamp(killCounter, 0, ModLimits.MaxKillCounter);
            accessory.lifeBonus = Math.Clamp(lifeBonus, 0, ModLimits.MaxLifeBonus);
            accessory.isStateActive = isStateActive;
            accessory.lighting = lighting;

            // 同步后刷新本地快照，避免客户端又把它当成"待上报的改动"回传
            accessory.syncedKillCounter = accessory.killCounter;
            accessory.syncedLifeBonus = accessory.lifeBonus;
        }

        private static void ReceiveLifeBonusEffect(BinaryReader reader)
        {
            byte playerId = reader.ReadByte();
            int bonus = reader.ReadInt32();

            if (playerId >= Main.maxPlayers) return;
            Player player = Main.player[playerId];
            if (player == null || !player.active) return;

            int clamped = Math.Clamp(bonus, 0, ModLimits.MaxLifeBonus);

            CombatText.NewText(
                player.getRect(),
                new Color(0, 200, 255),
                Language.GetTextValue("Mods.KillYou3000.UI.LifeBonusGained", clamped),
                true);

            SoundEngine.PlaySound(SoundID.Item29 with { Pitch = 0.5f }, player.Center);
        }

        private static void ReceiveBladeState(BinaryReader reader)
        {
            byte playerId = reader.ReadByte();
            byte slot = reader.ReadByte();
            int killCounter = reader.ReadInt32();
            int bonusDamage = reader.ReadInt32();

            if (playerId >= Main.maxPlayers) return;
            Player player = Main.player[playerId];
            if (player == null || !player.active) return;
            if (slot >= player.inventory.Length) return;
            if (player.inventory[slot]?.ModItem is not BlinkBlade blade) return;

            blade.killCounter = Math.Clamp(killCounter, 0, ModLimits.MaxKillCounter);
            blade.bonusDamage = Math.Clamp(bonusDamage, 0, ModLimits.MaxBonusDamage);

            blade.syncedKillCounter = blade.killCounter;
            blade.syncedBonusDamage = blade.bonusDamage;
        }

        private static void ReceiveBladeGrowEffect(BinaryReader reader)
        {
            byte playerId = reader.ReadByte();
            int amount = reader.ReadInt32();

            if (playerId >= Main.maxPlayers) return;
            Player player = Main.player[playerId];
            if (player == null || !player.active) return;

            BlinkBlade.ShowGrowthFeedback(player, Math.Clamp(amount, -ModLimits.MaxBonusDamage, ModLimits.MaxBonusDamage));
        }

        // ===================== 上行：接收（含校验） =====================
        private static void ReceiveItemConfig(BinaryReader reader, int whoAmI)
        {
            byte playerId = reader.ReadByte();
            byte slot = reader.ReadByte();
            byte itemType = reader.ReadByte();

            // 只能改自己的东西
            if (playerId != whoAmI) return;
            if (playerId >= Main.maxPlayers) return;

            Player player = Main.player[playerId];
            if (player == null || !player.active) return;

            if (itemType == ItemTypeAccessory)
            {
                double damagePercentage = reader.ReadDouble();
                double revertPercentage = reader.ReadDouble();
                int maxKillCount = reader.ReadInt32();

                if (!TryGetAccessory(playerId, slot, out LifePercentAccessory accessory)) return;

                accessory.damagePercentage = ModLimits.ClampFinite(
                    damagePercentage, ModLimits.MinDamagePercentage, ModLimits.MaxDamagePercentage);
                accessory.revertPercentage = ModLimits.ClampFinite(
                    revertPercentage, ModLimits.MinRevertPercentage, ModLimits.MaxRevertPercentage);
                accessory.maxKillCount = Math.Clamp(
                    maxKillCount, ModLimits.MinKillThreshold, ModLimits.MaxKillThreshold);
            }
            else if (itemType == ItemTypeBlinkBlade)
            {
                double growthPercentage = reader.ReadDouble();
                int maxKillCount = reader.ReadInt32();
                float explosionRadius = reader.ReadSingle();

                if (slot >= player.inventory.Length) return;
                if (player.inventory[slot]?.ModItem is not BlinkBlade blade) return;

                blade.growthPercentage = ModLimits.ClampFinite(
                    growthPercentage, ModLimits.MinGrowthPercentage, ModLimits.MaxGrowthPercentage);
                blade.maxKillCount = Math.Clamp(
                    maxKillCount, ModLimits.MinKillThreshold, ModLimits.MaxKillThreshold);
                blade.explosionRadius = ModLimits.ClampFinite(
                    explosionRadius, ModLimits.MinExplosionRadius, ModLimits.MaxExplosionRadius);
            }
        }

        private static void ReceiveAccessoryToggle(BinaryReader reader, int whoAmI)
        {
            byte playerId = reader.ReadByte();
            byte slot = reader.ReadByte();
            bool isStateActive = reader.ReadBoolean();
            bool lighting = reader.ReadBoolean();

            if (playerId != whoAmI) return;
            if (!TryGetAccessory(playerId, slot, out LifePercentAccessory accessory)) return;

            accessory.isStateActive = isStateActive;
            accessory.lighting = lighting;

            // 广播给其他客户端，保持所有人看到的开关状态一致
            SendAccessoryState(playerId, accessory, slot);
        }

        // ===================== 发送 =====================
        public static void SendAccessoryState(Player player, LifePercentAccessory accessory)
        {
            int slot = FindArmorSlot(player, accessory);
            if (slot < 0) return;
            SendAccessoryState((byte)player.whoAmI, accessory, slot);
        }

        private static void SendAccessoryState(byte playerId, LifePercentAccessory accessory, int slot)
        {
            ModPacket packet = NewPacket(MsgAccessoryState);
            packet.Write(playerId);
            packet.Write((byte)slot);
            packet.Write(accessory.killCounter);
            packet.Write(accessory.lifeBonus);
            packet.Write(accessory.isStateActive);
            packet.Write(accessory.lighting);
            packet.Send();
        }

        public static void SendLifeBonusEffect(Player player, int bonus)
        {
            ModPacket packet = NewPacket(MsgLifeBonusEffect);
            packet.Write((byte)player.whoAmI);
            packet.Write(bonus);
            packet.Send();
        }

        public static void SendBladeState(Player player, BlinkBlade blade)
        {
            int slot = FindInventorySlot(player, blade);
            if (slot < 0) return;

            ModPacket packet = NewPacket(MsgBladeState);
            packet.Write((byte)player.whoAmI);
            packet.Write((byte)slot);
            packet.Write(blade.killCounter);
            packet.Write(blade.bonusDamage);
            packet.Send();
        }

        public static void SendBladeGrowEffect(Player player, int amount)
        {
            ModPacket packet = NewPacket(MsgBladeGrowEffect);
            packet.Write((byte)player.whoAmI);
            packet.Write(amount);
            packet.Send();
        }

        /// <summary>客户端 → 服务器：上报饰品配置。</summary>
        public static void SendAccessoryConfig(Player player, LifePercentAccessory accessory)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            int slot = FindArmorSlot(player, accessory);
            if (slot < 0) return;

            ModPacket packet = NewPacket(MsgItemConfig);
            packet.Write((byte)player.whoAmI);
            packet.Write((byte)slot);
            packet.Write(ItemTypeAccessory);
            packet.Write(accessory.damagePercentage);
            packet.Write(accessory.revertPercentage);
            packet.Write(accessory.maxKillCount);
            packet.Send();
        }

        /// <summary>客户端 → 服务器：上报武器配置。</summary>
        public static void SendBladeConfig(Player player, BlinkBlade blade)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            int slot = FindInventorySlot(player, blade);
            if (slot < 0) return;

            ModPacket packet = NewPacket(MsgItemConfig);
            packet.Write((byte)player.whoAmI);
            packet.Write((byte)slot);
            packet.Write(ItemTypeBlinkBlade);
            packet.Write(blade.growthPercentage);
            packet.Write(blade.maxKillCount);
            packet.Write(blade.explosionRadius);
            packet.Send();
        }

        /// <summary>客户端 → 服务器：上报饰品开关状态。</summary>
        public static void SendAccessoryToggle(Player player, LifePercentAccessory accessory)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            int slot = FindArmorSlot(player, accessory);
            if (slot < 0) return;

            ModPacket packet = NewPacket(MsgAccessoryToggle);
            packet.Write((byte)player.whoAmI);
            packet.Write((byte)slot);
            packet.Write(accessory.isStateActive);
            packet.Write(accessory.lighting);
            packet.Send();
        }

        // ===================== 工具 =====================
        private static ModPacket NewPacket(byte messageType)
        {
            ModPacket packet = KillYou3000.Instance.GetPacket();
            packet.Write(messageType);
            return packet;
        }

        public static int FindArmorSlot(Player player, LifePercentAccessory accessory)
        {
            for (int i = 0; i < player.armor.Length; i++)
                if (player.armor[i]?.ModItem == accessory) return i;

            return -1;
        }

        public static int FindInventorySlot(Player player, BlinkBlade blade)
        {
            for (int i = 0; i < player.inventory.Length; i++)
                if (player.inventory[i]?.ModItem == blade) return i;

            return -1;
        }

        private static bool TryGetAccessory(int playerId, int slot, out LifePercentAccessory accessory)
        {
            accessory = null;

            if (playerId < 0 || playerId >= Main.maxPlayers) return false;

            Player player = Main.player[playerId];
            if (player == null || !player.active) return false;
            if (slot < 0 || slot >= player.armor.Length) return false;

            accessory = player.armor[slot]?.ModItem as LifePercentAccessory;
            return accessory != null;
        }
    }
}
