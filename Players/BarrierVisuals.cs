using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;

namespace KillYou3000.Players
{
    /// <summary>
    /// 屏障用到的三张运行时生成贴图（不依赖任何外部素材，也不依赖灾厄）。
    /// <para />
    /// 观感参考灾厄"钨钢屏障生成仪"(RoverDrive) 的能量罩：科技噪点 + 发光 + 呼吸脉动 + 循环变色亮边。
    /// <list type="bullet">
    /// <item>Disc —— 内部柔和辉光（让罩子是"实心"的而不是空壳）</item>
    /// <item>Shell —— 等离子外壳，越靠边缘越亮（fresnel）</item>
    /// <item>Ring —— 细亮边 + 轻微分段，避免死板的霓虹圆</item>
    /// </list>
    /// <para />
    /// <b>线程约束（很重要）</b>：FNA 规定 <c>Texture2D</c> 的创建/释放只能在主线程。
    /// 所以这里<b>只能</b>在绘制或 <c>PostUpdateEverything</c>（主线程）时生成，
    /// 绝不能放到 <c>ModPlayer.Load/Unload</c> 里——那跑在内容加载线程上，会抛
    /// <c>ThreadStateException: most FNA3D audio/graphics functions must be called on the main thread</c>，
    /// 卸载时还会被判为"模组无法正常卸载"从而要求重启游戏。
    /// </summary>
    internal static class BarrierVisuals
    {
        private const int DiscSize = 160;
        private const int ShellSize = 192;
        private const int RingSize = 256;

        private static Texture2D disc;
        private static Texture2D shell;
        private static Texture2D ring;

        public static Texture2D GetDisc() => IsUsable(disc) ? disc : disc = BuildDisc(DiscSize);

        public static Texture2D GetShell() => IsUsable(shell) ? shell : shell = BuildShell(ShellSize);

        public static Texture2D GetRing() => IsUsable(ring) ? ring : ring = BuildRing(RingSize);

        /// <summary>
        /// 在主线程提前把贴图备好，避免第一次受伤/绘制时才现场生成造成一帧卡顿。
        /// 只能由 <see cref="BarrierPreloadSystem"/>（PostUpdateEverything，主线程）调用。
        /// </summary>
        public static void Preload()
        {
            if (Main.dedServ) return;
            if (Main.instance?.GraphicsDevice == null) return;

            _ = GetDisc();
            _ = GetShell();
            _ = GetRing();
        }

        /// <summary>内层主色，与灾厄 RoverDrive 一致。</summary>
        public static readonly Color InnerColor = new(51, 102, 255);

        /// <summary>亮边循环配色，与灾厄 RoverDrive 一致。</summary>
        private static readonly Color[] EdgePalette =
        {
            new(51, 102, 255),
            new(71, 202, 255),
            new(194, 255, 67)
        };

        /// <summary>当前时刻的亮边颜色（在原色之间循环）。</summary>
        public static Color GetEdgeColor(float time)
        {
            return MulticolorLerp(time * 0.2f, EdgePalette);
        }

        /// <summary>在多个颜色之间循环插值（对应灾厄的 MulticolorLerp）。</summary>
        public static Color MulticolorLerp(float t, Color[] colors)
        {
            if (colors == null || colors.Length == 0) return Color.White;

            t -= MathF.Floor(t);

            float scaled = t * colors.Length;
            int index = (int)scaled;
            float fraction = scaled - index;

            return Color.Lerp(colors[index % colors.Length], colors[(index + 1) % colors.Length], fraction);
        }

        // ===================== 贴图生成 =====================

        private static Texture2D BuildDisc(int size)
        {
            Color[] data = new Color[size * size];
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = MathF.Sqrt(dx * dx + dy * dy);

                    if (r >= 1f)
                    {
                        data[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float haze = MathF.Pow(1f - r, 1.5f) * 0.95f;
                    float cloud = Fbm(x / (float)size, y / (float)size, 11, 3, 3) * 0.30f;

                    data[y * size + x] = Premultiplied(haze * (0.75f + cloud));
                }
            }

            return CreateTexture(size, data);
        }

        private static Texture2D BuildShell(int size)
        {
            Color[] data = new Color[size * size];
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = MathF.Sqrt(dx * dx + dy * dy);

                    if (r >= 1f)
                    {
                        data[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float u = x / (float)size;
                    float v = y / (float)size;

                    float noise = Fbm(u, v, 7, 4, 5);
                    float filament = SmoothStep(0.44f, 0.66f, noise);
                    float spark = SmoothStep(0.68f, 0.88f, Fbm(u, v, 23, 3, 11)) * 0.60f;

                    float fresnel = MathF.Pow(r, 1.2f);
                    float edgeMask = 1f - SmoothStep(0.92f, 1f, r);

                    float alpha = (filament + spark * (0.45f + 0.55f * fresnel))
                                  * (0.40f + 0.60f * fresnel)
                                  * edgeMask;

                    data[y * size + x] = Premultiplied(alpha);
                }
            }

            return CreateTexture(size, data);
        }

        private static Texture2D BuildRing(int size)
        {
            Color[] data = new Color[size * size];
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = MathF.Sqrt(dx * dx + dy * dy);

                    if (r >= 1f)
                    {
                        data[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float theta = MathF.Atan2(dy, dx);

                    float rim = SmoothStep(0.855f, 0.930f, r) * (1f - SmoothStep(0.950f, 0.998f, r));
                    float segment = 0.84f + 0.16f * (0.5f + 0.5f * MathF.Cos(theta * 22f));
                    float halo = MathF.Pow(r, 4.5f) * 0.20f;

                    float alpha = MathF.Min(1f, MathF.Max(rim * segment, halo)) * 0.92f;
                    data[y * size + x] = Premultiplied(alpha);
                }
            }

            return CreateTexture(size, data);
        }

        // ===================== 噪声 =====================

        private static float Fbm(float u, float v, int seed, int octaves, int baseFrequency)
        {
            float total = 0f;
            float amplitude = 1f;
            float normalizer = 0f;
            int frequency = baseFrequency;

            for (int octave = 0; octave < octaves; octave++)
            {
                total += amplitude * ValueNoise(u * frequency, v * frequency, seed + octave);
                normalizer += amplitude;
                amplitude *= 0.5f;
                frequency *= 2;
            }

            return normalizer <= 0f ? 0f : total / normalizer;
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int x0 = (int)MathF.Floor(x);
            int y0 = (int)MathF.Floor(y);

            float fx = x - x0;
            float fy = y - y0;

            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            float v00 = LatticeValue(x0, y0, seed);
            float v10 = LatticeValue(x0 + 1, y0, seed);
            float v01 = LatticeValue(x0, y0 + 1, seed);
            float v11 = LatticeValue(x0 + 1, y0 + 1, seed);

            float top = v00 + (v10 - v00) * ux;
            float bottom = v01 + (v11 - v01) * ux;

            return top + (bottom - top) * uy;
        }

        private static float LatticeValue(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;

                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        // ===================== 工具 =====================

        private static bool IsUsable(Texture2D texture) => texture != null && !texture.IsDisposed;

        private static Texture2D CreateTexture(int size, Color[] data)
        {
            try
            {
                GraphicsDevice device = Main.instance?.GraphicsDevice ?? Main.graphics?.GraphicsDevice;
                if (device == null) return null;

                Texture2D texture = new(device, size, size);
                texture.SetData(data);
                return texture;
            }
            catch (Exception exception)
            {
                KillYou3000.Instance?.Logger.Warn("屏障贴图生成失败，将在下一帧重试: " + exception.Message);
                return null;
            }
        }

        /// <summary>预乘 alpha：r = g = b = a，配合 Terraria 的预乘混合才显示正常。</summary>
        private static Color Premultiplied(float alpha)
        {
            byte value = (byte)(Math.Clamp(alpha, 0f, 1f) * 255f);
            return new Color(value, value, value, value);
        }

        private static float SmoothStep(float edge0, float edge1, float value)
        {
            if (edge0 == edge1) return value < edge0 ? 0f : 1f;

            float t = Math.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }

    /// <summary>
    /// 在主线程把屏障贴图提前生成好。
    /// <para />
    /// 不能放在 <c>ModType.Load</c> 里：那是内容加载线程，FNA 不允许在那里创建纹理。
    /// <c>PostUpdateEverything</c> 跑在游戏主循环里，是安全的。
    /// </summary>
    public class BarrierPreloadSystem : ModSystem
    {
        private bool done;

        public override void PostUpdateEverything()
        {
            if (done || Main.dedServ) return;

            if (Main.instance?.GraphicsDevice == null) return;

            done = true;
            BarrierVisuals.Preload();
        }

        public override void Unload()
        {
            // 纹理在卸载阶段不能释放（工作线程 + FNA 限制），这里不做任何事；
            // 进程退出时随图形设备一起销毁。
            done = false;
        }
    }
}
