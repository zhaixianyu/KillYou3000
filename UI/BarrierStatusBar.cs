using System;
using System.Collections.Generic;
using KillYou3000.Players;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using Terraria.UI;

namespace KillYou3000.UI
{
    /// <summary>
    /// 屏障状态条：画在右上角生命条**左侧**、与血条同一行。
    /// <para />
    /// 为什么不能放在血条正下方：小地图就是那一块。原版（<c>Main.DrawMap</c>）里
    /// <code>
    /// _minimapTopRightAnchorOffsetTowardsLeft  = 52 + (int)(240f * MapScale);  // ≈ 292
    /// _minimapTopRightAnchorOffsetTowardsBottom = 90;
    /// miniMapX = screenWidth - 292;  miniMapY = 90;   // 240 × 240
    /// </code>
    /// 即地图占据 x ∈ [screenWidth-292, screenWidth-52]、y ∈ [90, 330]，
    /// 而血量心在 y ∈ [32, 84]、x ∈ [screenWidth-300, screenWidth-53] —— 上下贴死，
    /// 心下面就是地图。所以唯一既不压地图、又贴着血条的落点，是**心的左边**。
    /// <para />
    /// 横向仍沿用 <c>Main.screenWidth - N</c> 这套锚点（与 <c>ClassicPlayerResourcesDisplaySet</c> 同源），
    /// 任何 UI 缩放下都会跟血条保持相对位置。
    /// </summary>
    public class BarrierStatusBar : ModSystem
    {
        // 原版血量心从 screenWidth-300 开始往右排（Classic 样式 anchor + 500），
        // 心本身半径约 13px，所以留 18 才刚好不压到最左边那颗心。
        private const int HeartsLeftEdge = 300;
        private const int Gap = 18;
        private const int OffsetY = 34;

        // ---- 外观 ----
        private const int BarWidth = 150;
        private const int BarHeight = 17;
        private const int SegmentCount = 14;
        private const float SegmentAlpha = 0.35f;

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int mouseIndex = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
            if (mouseIndex == -1) return;

            layers.Insert(mouseIndex, new LegacyGameInterfaceLayer(
                "KillYou3000: Barrier Status Bar",
                DrawStatusBar,
                InterfaceScaleType.UI));
        }

        private static bool DrawStatusBar()
        {
            if (Main.dedServ || Main.gameMenu || Main.inFancyUI) return true;

            Player player = Main.LocalPlayer;
            if (player == null || !player.active || player.dead) return true;

            LifePercentPlayer modPlayer = player.GetModPlayer<LifePercentPlayer>();
            if (!modPlayer.hasBarrierAccessory || modPlayer.barrierMaxLife <= 0f) return true;

            int x = Main.screenWidth - HeartsLeftEdge - Gap - BarWidth;
            int y = OffsetY;

            float ratio = Math.Clamp(modPlayer.barrierLife / modPlayer.barrierMaxLife, 0f, 1f);
            float time = Main.GlobalTimeWrappedHourly;

            Color accent = BarrierVisuals.GetEdgeColor(time);

            DrawBar(x, y, ratio, time, accent);
            DrawValueText(x, y, modPlayer.barrierLife, modPlayer.barrierMaxLife);

            return true;
        }

        private static void DrawBar(int x, int y, float ratio, float time, Color accent)
        {
            Texture2D pixel = TextureAssets.MagicPixel.Value;
            if (pixel == null) return;

            Color fillColor = Color.Lerp(BarrierVisuals.InnerColor, accent, 0.75f);

            // 电量低时让外圈呼吸，提示"快碎了"
            float glowAlpha = 0.14f;
            if (ratio < 0.35f)
                glowAlpha *= 0.45f + 0.55f * (0.5f + 0.5f * MathF.Sin(time * 6f));

            // 外发光
            Fill(pixel, new Rectangle(x - 2, y - 2, BarWidth + 4, BarHeight + 4), fillColor * glowAlpha);
            // 边框
            Fill(pixel, new Rectangle(x - 1, y - 1, BarWidth + 2, BarHeight + 2), fillColor * 0.50f);
            // 底色
            Fill(pixel, new Rectangle(x, y, BarWidth, BarHeight), new Color(8, 12, 26) * 0.92f);

            int innerWidth = BarWidth - 2;
            int innerHeight = BarHeight - 2;
            int filled = (int)MathF.Round(innerWidth * ratio);

            if (filled > 0)
            {
                // 主体
                Fill(pixel, new Rectangle(x + 1, y + 1, filled, innerHeight), fillColor * 0.85f);
                // 顶部高光
                Fill(pixel, new Rectangle(x + 1, y + 1, filled, 3),
                    Color.Lerp(accent, Color.White, 0.45f) * 0.95f);
                // 底部压暗，做出一点立体感
                Fill(pixel, new Rectangle(x + 1, y + BarHeight - 3, filled, 2), Color.Black * 0.28f);
            }

            // 分段刻度（科技感）
            for (int i = 1; i < SegmentCount; i++)
            {
                int sx = x + 1 + i * innerWidth / SegmentCount;
                Fill(pixel, new Rectangle(sx, y + 1, 1, innerHeight), Color.Black * SegmentAlpha);
            }
        }

        /// <summary>数值居中画在条内，避免额外占横向空间（血条左边空间有限）。</summary>
        private static void DrawValueText(int x, int y, float life, float maxLife)
        {
            string text = $"{(int)life} / {(int)maxLife}";
            const float scale = 0.7f;

            Texture2D pixel = TextureAssets.MagicPixel.Value;
            float textWidth = FontAssets.MouseText.Value.MeasureString(text).X * scale;

            // 亮色填充上白字对比度不够，垫一条暗底
            if (pixel != null)
            {
                int backdropWidth = (int)textWidth + 8;
                int backdropX = x + (BarWidth - backdropWidth) / 2;

                Fill(pixel, new Rectangle(backdropX, y + 2, backdropWidth, BarHeight - 4), Color.Black * 0.5f);
            }

            Utils.DrawBorderString(
                Main.spriteBatch,
                text,
                new Vector2(x + BarWidth * 0.5f, y + 2f),
                new Color(235, 245, 255) * 0.95f,
                scale,
                0.5f,
                0f);
        }

        private static void Fill(Texture2D pixel, Rectangle rectangle, Color color)
            => Main.spriteBatch.Draw(pixel, rectangle, color);
    }
}
