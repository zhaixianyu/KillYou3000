using System;
using System.Collections.Generic;
using KillYou3000.Common;
using KillYou3000.Config;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace KillYou3000.Items.Accessories
{
    public class ProgressiveFishingRod : ModItem
    {
        private const int BaseFishingPower = 35;

        /// <summary>检测到 Autofish 时让位给它，不再自己接管 FishingCheck。</summary>
        private static bool loadAutoFishing;

        // ===== 自动钓鱼状态（每把钓竿一份）=====
        private int AutocastDelay;
        private int PullTimer;
        private Point CastPosition;
        private bool modUpData;
        private bool AutoThrowTheRod;
        private int bobberCount;
        private int bonus;

        public override void SetStaticDefaults()
        {
            ItemID.Sets.CanFishInLava[Type] = true;
        }

        public override void SetDefaults()
        {
            Item.CloneDefaults(ItemID.GoldenFishingRod); // 继承金钓竿属性
            Item.fishingPole = BaseFishingPower;         // 基础渔力（随图鉴进度动态覆盖）
            Item.shootSpeed = 20f;                       // 抛竿速度
            Item.shoot = ProjectileID.BobberGolden;      // 浮标类型
            Item.rare = ItemRarityID.Purple;
        }

        public override void ModifyTooltips(List<TooltipLine> tooltips)
        {
            // 之前只在"左键点击"时才算，导致没点过就一直显示 0
            RefreshProgress();

            foreach (TooltipLine line in tooltips)
            {
                if (line.Text.Contains("{0}")) line.Text = line.Text.Replace("{0}", bonus.ToString());
                if (line.Text.Contains("{1}")) line.Text = line.Text.Replace("{1}", bobberCount.ToString());
            }
        }

        public override void UpdateInventory(Player player)
        {
            if (player.whoAmI != Main.myPlayer) return;

            RefreshProgress();
            Item.fishingPole = BaseFishingPower + bonus;
        }

        public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position,
            Vector2 velocity, int type, int damage, float knockback)
        {
            // 只在自己的客户端生成额外浮标：不加判定的情况下双端各跑一次会导致鱼线翻倍
            if (player.whoAmI != Main.myPlayer) return true;

            for (int i = 0; i < bobberCount; i++)
            {
                Projectile.NewProjectile(source, position,
                    velocity.RotatedByRandom(MathHelper.ToRadians(18f)),
                    type, 0, 0f, player.whoAmI, ai2: Main.rand.Next(2));
            }

            return base.Shoot(player, source, position, velocity, type, damage, knockback);
        }

        public override void HoldItem(Player player)
        {
            if (loadAutoFishing || player.whoAmI != Main.myPlayer || !AutoThrowTheRod) return;
            if (modUpData)
            {
                modUpData = false;
                return;
            }

            // 收杆
            if (PullTimer > 0)
            {
                PullTimer--;
                if (PullTimer == 0) UseItem2(player);
            }

            // 抛竿
            AutocastDelay--;
            if (AutocastDelay > 0 || CheckBobbersActive(player.whoAmI)) return;

            int mouseX = Main.mouseX;
            int mouseY = Main.mouseY;
            if (CastPosition != default)
            {
                Main.mouseX = CastPosition.X - (int)Main.screenPosition.X;
                Main.mouseY = CastPosition.Y - (int)Main.screenPosition.Y;
            }

            UseItem2(player);
            AutocastDelay = 10;

            if (CastPosition != default)
            {
                Main.mouseX = mouseX;
                Main.mouseY = mouseY;
            }
        }

        public static bool CheckBobbersActive(int whoAmI)
        {
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (projectile.active && projectile.owner == whoAmI && projectile.bobber) return true;
            }

            return false;
        }

        // ===================== 钩子注册 =====================

        public override void Load()
        {
            loadAutoFishing = ModLoader.TryGetMod("Autofish", out _);

            On_Player.ItemCheck_CheckCanUse += my_ItemCheck_CheckCanUse;
            On_Player.ItemCheck_CheckFishingBobber_PickAndConsumeBait += my_ItemCheck_CheckFishingBobber_PickAndConsumeBait;

            if (loadAutoFishing) return;
            On_Projectile.FishingCheck += my_Projectile_FishingCheck;
        }

        public override void Unload()
        {
            // 必须与 Load 严格配对。之前漏了解绑 CheckFishingBobber_PickAndConsumeBait，
            // 热重载时 tModLoader 会报"detour 未撤销"，并且重复重载会叠加多重钩子。
            On_Player.ItemCheck_CheckCanUse -= my_ItemCheck_CheckCanUse;
            On_Player.ItemCheck_CheckFishingBobber_PickAndConsumeBait -= my_ItemCheck_CheckFishingBobber_PickAndConsumeBait;

            if (!loadAutoFishing)
                On_Projectile.FishingCheck -= my_Projectile_FishingCheck;

            loadAutoFishing = false;
        }

        private static void my_ItemCheck_CheckFishingBobber_PickAndConsumeBait(
            On_Player.orig_ItemCheck_CheckFishingBobber_PickAndConsumeBait orig,
            Player self, Projectile bobber, out bool pullTheBobber, out int baitTypeUsed)
        {
            if (GetMyItem(self, out _))
            {
                pullTheBobber = false;
                baitTypeUsed = 0;

                int slot = -1;
                for (int i = 54; i < 58; i++)
                {
                    if (self.inventory[i].stack > 0 && self.inventory[i].bait > 0)
                    {
                        slot = i;
                        break;
                    }
                }

                if (slot == -1)
                {
                    for (int j = 0; j < 50; j++)
                    {
                        if (self.inventory[j].stack > 0 && self.inventory[j].bait > 0)
                        {
                            slot = j;
                            break;
                        }
                    }
                }

                if (slot <= -1) return;

                // 只取出"用了什么鱼饵"，不扣数量 —— 这就是"不会消耗鱼饵"
                baitTypeUsed = self.inventory[slot].type;
                pullTheBobber = true;
                return;
            }

            orig(self, bobber, out pullTheBobber, out baitTypeUsed);
        }

        private static void my_Projectile_FishingCheck(On_Projectile.orig_FishingCheck orig, Projectile self)
        {
            // 专用服务器上没有 ClientSide 配置，配置读取必须空安全，否则会 NRE
            ClientConfig config = ConfigHelper.GetClientConfig();

            if (config != null
                && self.owner >= 0 && self.owner < Main.maxPlayers
                && GetMyItem(Main.player[self.owner], out ProgressiveFishingRod myItem))
            {
                myItem.PullTimer = (int)(config.PullingDelay * 60f + 1f);
            }

            orig(self);
        }

        /// <summary>取玩家当前手持的这把钓竿。</summary>
        public static bool GetMyItem(Player player, out ProgressiveFishingRod myItem)
        {
            myItem = null;

            if (player == null || !player.active) return false;
            if (player.selectedItem < 0 || player.selectedItem >= player.inventory.Length) return false;

            myItem = player.inventory[player.selectedItem]?.ModItem as ProgressiveFishingRod;
            return myItem != null;
        }

        /// <summary>
        /// 左键点击：切换自动钓鱼 / 收杆，并刷新渔力与鱼线数量。
        /// <para />
        /// 这是刻意设计：抛竿和开自动钓鱼是同一次点击，再次点击则收杆并关闭自动钓鱼。
        /// </summary>
        private static bool my_ItemCheck_CheckCanUse(
            On_Player.orig_ItemCheck_CheckCanUse orig, Player self, Item item)
        {
            if (item.ModItem is ProgressiveFishingRod rod && Main.mouseLeft && Main.mouseLeftRelease)
            {
                rod.CalculateProgressBonus();
                rod.Item.fishingPole = BaseFishingPower + rod.bonus;
                rod.AutoThrowTheRod = !rod.AutoThrowTheRod;

                if (!loadAutoFishing && rod.AutoThrowTheRod)
                {
                    ClientConfig config = ConfigHelper.GetClientConfig();
                    if (config != null && config.PullingDelay <= -0.09f)
                        rod.CastPosition = Main.MouseWorld.ToPoint();
                }
            }

            return orig(self, item);
        }

        private void UseItem2(Player player)
        {
            player.controlUseItem = true;
            player.releaseUseItem = true;
            modUpData = true;
            player.ItemCheck();
        }

        private void RefreshProgress()
        {
            CalculateProgressBonus();
            Item.fishingPole = BaseFishingPower + bonus;
        }

        private void CalculateProgressBonus()
        {
            float progress = ProgressiveFishingRodSystem.GetBossProgress();

            ServerConfig config = ConfigHelper.GetServerConfig();
            int maxFishingPower = config?.MaximumFishingCapacity ?? 0;
            int maxFishingLines = config?.MaximumNumberOfFishingLines ?? 0;

            maxFishingPower = Math.Clamp(maxFishingPower, 0, ModLimits.MaxFishingPowerCap);
            maxFishingLines = Math.Clamp(maxFishingLines, 0, ModLimits.MaxFishingLinesCap);

            bonus = (int)(progress * maxFishingPower);
            bobberCount = (int)(progress * maxFishingLines);
        }

        public override void AddRecipes()
        {
            // TODO: 合成配方待定（目前是空配方，可直接合成）
            CreateRecipe().Register();
        }

        /// <summary>
        /// 已解锁 Boss 占全部 Boss 的比例（按图鉴：靠近过 或 击杀过）。
        /// <para />
        /// 用 <c>ContentSamples.NpcsByNetId</c> 的样本对象，避免每次调用都 new 几百个 NPC；
        /// 结果另有缓存（见 <see cref="ProgressiveFishingRodSystem"/>）。
        /// </summary>
        public static float GetTotalBossUnlockPercentage()
        {
            // 图鉴是客户端数据，服务器上算不出有意义的结果
            if (Main.dedServ) return 0f;

            int totalBosses = 0;
            int unlockedBosses = 0;

            foreach (KeyValuePair<int, NPC> pair in ContentSamples.NpcsByNetId)
            {
                NPC npc = pair.Value;
                if (npc == null || !npc.boss || npc.friendly) continue;

                totalBosses++;

                if (Main.BestiaryTracker.Sights.GetWasNearbyBefore(npc)
                    || Main.BestiaryTracker.Kills.GetKillCount(npc) > 0)
                {
                    unlockedBosses++;
                }
            }

            return totalBosses == 0 ? 0f : (float)unlockedBosses / totalBosses;
        }
    }

    /// <summary>
    /// 图鉴进度缓存：原实现每次左键点击都遍历上百个 NPC 类型并 new NPC()，会造成明显掉帧。
    /// </summary>
    public class ProgressiveFishingRodSystem : ModSystem
    {
        private const uint CacheTicks = 60;

        private static float cachedProgress;
        private static uint cachedAt;

        public static float GetBossProgress()
        {
            uint now = Main.GameUpdateCount;

            if (cachedAt == 0 || now - cachedAt >= CacheTicks)
            {
                cachedProgress = ProgressiveFishingRod.GetTotalBossUnlockPercentage();
                cachedAt = now;
            }

            return cachedProgress;
        }

        public override void OnWorldUnload()
        {
            cachedProgress = 0f;
            cachedAt = 0;
        }

        public override void Unload()
        {
            cachedProgress = 0f;
            cachedAt = 0;
        }
    }

    /// <summary>配置读取的空安全封装。</summary>
    internal static class ConfigHelper
    {
        public static ClientConfig GetClientConfig() => ModContent.GetInstance<ClientConfig>();

        public static ServerConfig GetServerConfig() => ModContent.GetInstance<ServerConfig>();
    }
}
