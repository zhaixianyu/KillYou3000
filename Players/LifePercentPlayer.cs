using System;
using System.Collections.Generic;
using KillYou3000.Common;
using KillYou3000.Items.Accessories;
using KillYou3000.MyInterface.MyItem;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace KillYou3000.Players
{
    public class LifePercentPlayer : ModPlayer
    {
        /// <summary>本帧装备中的噬命魔符（由 UpdateAccessory 每帧填充，ResetEffects 清空）。</summary>
        public readonly List<LifePercentAccessory> equippedAccessories = new();

        /// <summary>装备了"仆从发光"的饰品。给 GlobalProjectile 做 O(1) 判断，避免每帧 LINQ。</summary>
        public bool hasGlowAccessory;

        /// <summary>命中回复的累计小数部分。</summary>
        public double recoveryHP;

        /// <summary>复活保护剩余帧数。-1 表示未激活。</summary>
        public int godTime = -1;

        // ===== 屏障 =====
        public bool hasBarrierAccessory;
        public float barrierLife;
        public float barrierMaxLife;
        public float barrierTempLife;

        /// <summary>屏障受击闪光强度（1 → 0 衰减），供绘制层使用。</summary>
        public float barrierHitFlash;

        public override void ResetEffects()
        {
            equippedAccessories.Clear();
            hasGlowAccessory = false;
            hasBarrierAccessory = false;
            barrierMaxLife = 0f;

            if (godTime > 0) godTime--;
        }

        public override void Load()
        {
            On_Player.KillMe += my_killMe;
        }

        public override void Unload()
        {
            On_Player.KillMe -= my_killMe;

            // 注意：这里不能碰 Texture2D。ModType.Unload 跑在内容加载线程上，
            // 而 FNA 规定纹理的创建/释放只能在主线程，否则会抛 ThreadStateException
            // 并被判定为"模组无法正常卸载"而强制重启游戏。
            // 屏障贴图由 BarrierVisuals 在主线程懒加载，进程退出时随图形设备一起销毁。
        }

        /// <summary>
        /// 「被秒杀改为扣除 1000 生命值」。
        /// <para />
        /// 注意：这里不是通用做法，但确实有效——原版流程是
        /// <c>Player.Hurt → PlayerLoader.OnHurt → statLife -= damage → KillMe</c>，
        /// 我们在 KillMe 阶段把血补回去并给无敌帧，就不会进入死亡结算。
        /// 副作用：不调用 orig，本 hook 之后注册的其他 mod 死亡处理不会执行。
        /// </summary>
        private static void my_killMe(On_Player.orig_KillMe orig, Player player, PlayerDeathReason damageSource,
            double dmg, int hitDirection, bool pvp)
        {
            LifePercentPlayer modPlayer = player.GetModPlayer<LifePercentPlayer>();

            if (modPlayer.equippedAccessories.Count > 0 && player.statLife > 1000)
            {
                player.statLife -= 1000;
                player.dead = false;
                modPlayer.godTime = 180;
                return;
            }

            orig(player, damageSource, dmg, hitDirection, pvp);
        }

        public override bool HoverSlot(Item[] inventory, int context, int slot)
        {
            if (inventory == null || slot < 0 || slot >= inventory.Length) return false;

            // 之前这里调用了两次 OverrideHover（判空一次、赋值一次），交互会重复触发；
            // 并且每帧对全背包槽位做 LINQ 遍历所有 GlobalItem，开销很大。
            return inventory[slot]?.ModItem is IItemOverrideHover hover
                   && hover.OverrideHover(inventory, context, slot);
        }

        public override bool ImmuneTo(PlayerDeathReason damageSource, int cooldownCounter, bool dodgeable)
        {
            if (godTime > 0) return true;
            return base.ImmuneTo(damageSource, cooldownCounter, dodgeable);
        }

        public override void ModifyHurt(ref Player.HurtModifiers modifiers)
        {
            if (equippedAccessories.Count > 0)
                modifiers.SetMaxDamage(1000);
        }

        /// <summary>
        /// 屏障吸收伤害。
        /// <para />
        /// 原版 <c>Player.Hurt</c> 的顺序是：<c>PlayerLoader.OnHurt(...)</c> → <c>statLife -= damage</c>，
        /// 所以这里「先回血」正好抵消紧接着的扣血，净伤害 = damage - 吸收量。
        /// 不要把它改成「在 ModifyHurt 里减伤」，也不要挪到 OnHurt 之后——那样会失效。
        /// </summary>
        public override void OnHurt(Player.HurtInfo info)
        {
            if (!hasBarrierAccessory || barrierLife <= 0f || barrierMaxLife <= 0f) return;

            float absorbed = Math.Min(info.Damage, barrierLife);
            if (absorbed <= 0f) return;

            Player.statLife += (int)absorbed;
            barrierLife = Math.Max(0f, barrierLife - absorbed);

            // 受击闪光：吸收得越多闪得越亮
            barrierHitFlash = Math.Min(1f, barrierHitFlash + absorbed / Math.Max(1f, barrierMaxLife));

            if (Main.netMode != NetmodeID.Server)
                SpawnBarrierHitEffect();
        }

        public override void PostUpdate()
        {
            // 闪光衰减（约 22 帧）
            if (barrierHitFlash > 0f)
                barrierHitFlash = Math.Max(0f, barrierHitFlash - 0.045f);

            // 上限每帧由 UpdateAccessory 重新设置，这里统一夹取，卸下饰品后屏障会自然归零
            if (barrierMaxLife <= 0f)
            {
                barrierLife = 0f;
                barrierTempLife = 0f;
                barrierHitFlash = 0f;
                return;
            }

            barrierLife = Math.Min(barrierLife, barrierMaxLife);

            if (!hasBarrierAccessory || barrierLife >= barrierMaxLife) return;

            // 每秒回复上限的 5%
            float regenPerFrame = barrierMaxLife * ModLimits.BarrierRegenPerSecond / 60f;
            barrierTempLife += regenPerFrame;
            if (barrierTempLife < 1f) return;

            barrierLife = Math.Min(barrierMaxLife, barrierLife + barrierTempLife);
            barrierTempLife %= 1f;
        }

        /// <summary>
        /// 只有手持那把钓竿时才不消耗鱼饵。
        /// <para />
        /// 之前无条件 return false，导致整个 mod 期间任何钓竿、任何玩家都不消耗鱼饵，
        /// 并且会往聊天栏刷鱼饵名（调试输出）。
        /// </summary>
        public override bool? CanConsumeBait(Item bait)
        {
            if (Player.HeldItem?.ModItem is ProgressiveFishingRod) return false;
            return null;
        }

        /// <summary>屏障受击时在玩家周围生成粒子特效</summary>
        private void SpawnBarrierHitEffect()
        {
            for (int i = 0; i < 3; i++)
            {
                Dust dust = Dust.NewDustPerfect(
                    Player.Center + Main.rand.NextVector2Circular(Player.width * 0.6f, Player.height * 0.6f),
                    DustID.BlueTorch,
                    Main.rand.NextVector2Circular(2f, 2f),
                    100,
                    new Color(100, 180, 255),
                    1.2f);

                dust.noGravity = true;
            }
        }
    }

    /// <summary>
    /// 屏障绘制层：仿灾厄「钨钢屏障生成仪」的能量罩观感。
    /// <para />
    /// 原版灾厄用的是 <c>TechyNoise</c> 贴图 + 自定义 shader + <c>BlendState.Additive</c>：
    /// <c>shieldOpacity = (0.9 + 0.1·sin(2t)) · (0.5 + 0.5·charge)</c>，
    /// 内色 (51,102,255)，边缘色在 (51,102,255) → (71,202,255) → (194,255,67) 之间循环。
    /// <para />
    /// 我们保持同样的配色、脉动和层次，但用<b>运行时生成的贴图</b>代替 shader，
    /// 并且只能走普通 AlphaBlend（玩家绘制批次固定是 AlphaBlend，无法在这里切换加色混合），
    /// 所以用"多层低透明度叠加"来逼近加色的发光感。
    /// </summary>
    public class BarrierDrawLayer : PlayerDrawLayer
    {
        /// <summary>
        /// 屏障半径 = max(玩家宽, 高) × 本系数。
        /// 0.80 时直径约 67px（约 4 格），比之前 1.55 的 130px 收了一大圈；想再调就改这一个数。
        /// </summary>
        private const float RadiusScale = 0.80f;

        public override Position GetDefaultPosition() => new BeforeParent(PlayerDrawLayers.Skin);

        protected override void Draw(ref PlayerDrawSet drawInfo)
        {
            Player player = drawInfo.drawPlayer;
            LifePercentPlayer modPlayer = player.GetModPlayer<LifePercentPlayer>();

            if (!modPlayer.hasBarrierAccessory || modPlayer.barrierMaxLife <= 0f || modPlayer.barrierLife <= 0f)
                return;

            Texture2D disc = BarrierVisuals.GetDisc();
            Texture2D shell = BarrierVisuals.GetShell();
            Texture2D ring = BarrierVisuals.GetRing();

            if (disc == null || shell == null || ring == null) return;

            float charge = Math.Clamp(modPlayer.barrierLife / modPlayer.barrierMaxLife, 0f, 1f);
            float time = Main.GlobalTimeWrappedHourly;

            // 呼吸脉动 + 电量越高越亮（与灾厄一致）
            float opacity = (0.90f + 0.10f * MathF.Sin(time * 2f)) * (0.45f + 0.55f * charge);

            // 屏障快没了的时候闪烁，给玩家一个提示
            if (charge < 0.35f)
                opacity *= 0.55f + 0.45f * (0.5f + 0.5f * MathF.Sin(time * 26f));

            if (opacity <= 0.01f) return;

            Vector2 center = player.MountedCenter + new Vector2(0f, player.gfxOffY) - Main.screenPosition;

            // 半径 + 轻微的"呼吸"缩放，避免完全静止
            float radius = Math.Max(player.width, player.height) * RadiusScale;
            radius *= 1f + 0.015f * MathF.Sin(time * 1.6f);

            Color inner = BarrierVisuals.InnerColor;
            Color edge = BarrierVisuals.GetEdgeColor(time);

            // 1) 内部柔光——让罩子看起来是"实心"的，而不是空壳
            AddQuad(drawInfo, disc, center, radius, 0f, inner * (0.55f * opacity));

            // 2) 等离子外壳（正转）
            AddQuad(drawInfo, shell, center, radius, time * 0.18f, inner * (1.05f * opacity));

            // 3) 第二层外壳（反转、略大、偏边缘色）—— 叠出厚度与色彩层次
            AddQuad(drawInfo, shell, center, radius * 1.03f, -time * 0.15f, edge * (0.60f * opacity));

            // 4) 主亮边
            AddQuad(drawInfo, ring, center, radius * 1.02f, 0f, edge * (0.95f * opacity));

            // 5) 外层辉光（用外壳贴图而不是硬边环，避免出现"重影圆环"）
            AddQuad(drawInfo, shell, center, radius * 1.18f, time * 0.03f, edge * (0.16f * opacity));

            // 6) 受击闪光：向外扩散的一圈白光
            float flash = Math.Clamp(modPlayer.barrierHitFlash, 0f, 1f);
            if (flash > 0.01f)
            {
                float expand = 1f + (1f - flash) * 0.35f;
                AddQuad(drawInfo, ring, center, radius * 1.02f * expand, 0f, Color.White * (0.85f * flash));
            }
        }

        /// <summary>把一张贴图以"直径 = radius * 2"的尺寸居中画到玩家身上。</summary>
        private static void AddQuad(PlayerDrawSet drawInfo, Texture2D texture, Vector2 center,
            float radius, float rotation, Color color)
        {
            Vector2 origin = texture.Size() * 0.5f;
            float scale = radius * 2f / texture.Width;

            drawInfo.DrawDataCache.Add(
                new DrawData(texture, center, null, color, rotation, origin, scale, SpriteEffects.None, 0));
        }
    }
}
