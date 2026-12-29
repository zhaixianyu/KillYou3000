using System.Collections.Generic;
using KillYou3000.Common.Summoning;
using KillYou3000.Items.Accessories;
using KillYou3000.Players;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace KillYou3000.Content.Hook
{
    /// <summary>
    /// 让装备了「噬命魔符（发光开）」的持有者，其仆从持续发光。
    /// </summary>
    public class MinionGlowSystem : GlobalProjectile
    {
        public override void AI(Projectile projectile)
        {
            if (Main.dedServ) return;

            // 原实现用 `projectile.minionPos >= 0` 判断，但 minionPos 是普通 int 字段、
            // SetDefaults 不会重置它，默认值 0 恒满足 >= 0 —— 等于"全地图所有弹幕都发光"。
            if (!projectile.minion && !projectile.sentry) return;

            SummonWielder wielder = SummonProvenance.GetWielder(projectile);
            if (wielder == null || !wielder.IsValid) return;

            bool hasGlow = false;
            if (wielder.TryGetPlayer(out Player owner) && owner != null)
            {
                hasGlow = owner.GetModPlayer<LifePercentPlayer>().hasGlowAccessory;
            }
            else if (wielder.TryGetAccessories(out IReadOnlyList<LifePercentAccessory> accessories)
                     && accessories != null)
            {
                for (int i = 0; i < accessories.Count; i++)
                {
                    if (accessories[i] != null && accessories[i].lighting)
                    {
                        hasGlow = true;
                        break;
                    }
                }
            }

            if (!hasGlow) return;

            Lighting.AddLight(projectile.Center, new Vector3(0.9f, 0.9f, 0.9f));
        }
    }
}
