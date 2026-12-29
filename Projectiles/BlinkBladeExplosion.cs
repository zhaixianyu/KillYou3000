using KillYou3000.Common;
using KillYou3000.Common.Summoning;
using KillYou3000.Items.weapon;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace KillYou3000.Projectiles;

/// <summary>
/// 范围伤害弹幕：用一个半径大小的碰撞盒，靠原版碰撞管线结算（friendly 弹幕不会伤害玩家）。
/// </summary>
public class BlinkBladeExplosion : ModProjectile
{
    private const float DefaultRadius = 130f;

    // 完全透明，不绘制
    public override string Texture => "Terraria/Images/Projectile_0";

    public override void SetStaticDefaults()
    {
        ProjectileID.Sets.MinionShot[Type] = true;
    }

    public override void SetDefaults()
    {
        // 只能设置占位尺寸：NewProjectile 是先调 SetDefaults、之后才写 ai 的，
        // 在这里读 ai[0] 永远是 0，会导致配置的爆炸半径完全失效。
        // 真正的尺寸在 OnSpawn 里算。
        Projectile.width = 32;
        Projectile.height = 32;
        Projectile.friendly = true;
        Projectile.penetrate = -1;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        Projectile.timeLeft = 3;
        Projectile.netImportant = true;
        Projectile.alpha = 255;
        Projectile.DamageType = DamageClass.Summon;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
    }

    public override void OnSpawn(IEntitySource source)
    {
        float radius = ResolveRadius();

        int size = (int)(radius * 2f);

        Vector2 center = Projectile.Center;
        Projectile.width = size;
        Projectile.height = size;
        Projectile.Center = center;
    }

    /// <summary>
    /// 取爆炸半径。
    /// <para />
    /// 优先用 ai[0]（单机 / 客户端生成的路径一定正确）。
    /// 但在专用服务器上，原版 <c>Projectile.NewProjectile</c> 只在
    /// <c>Owner == Main.myPlayer</c> 时才把 ai 参数写进弹幕——服务器替远程玩家生成弹幕时 ai 会是 0。
    /// 这种情况下退回到"查弹幕主人背包里那把棱刃的配置"，
    /// 因为配置本身已经通过 <see cref="KillYou3000.Common.Net.ModNetwork"/> 同步过，双端取值一致。
    /// </summary>
    private float ResolveRadius()
    {
        if (Projectile.ai[0] > 0f)
            return ModLimits.ClampFinite(Projectile.ai[0], ModLimits.MinExplosionRadius, ModLimits.MaxExplosionRadius);

        if (SummonProvenance.TryGet(Projectile, out SummonProvenance provenance)
            && provenance.TryGetBlinkBlade(out BlinkBlade blade))
            return ModLimits.ClampFinite(blade.explosionRadius, ModLimits.MinExplosionRadius, ModLimits.MaxExplosionRadius);

        int owner = Projectile.owner;
        if (owner >= 0 && owner < Main.maxPlayers)
        {
            Player player = Main.player[owner];
            if (player != null && player.active)
            {
                for (int i = 0; i < player.inventory.Length; i++)
                {
                    if (player.inventory[i]?.ModItem is BlinkBlade playerBlade)
                        return ModLimits.ClampFinite(playerBlade.explosionRadius, ModLimits.MinExplosionRadius, ModLimits.MaxExplosionRadius);
                }
            }
        }

        return DefaultRadius;
    }

    public override void AI()
    {
        // 给一个极小速度，让原版碰撞管线能算出正确的击退方向（从持有者指向 NPC）
        if (Projectile.velocity != Vector2.Zero) return;

        SummonWielder wielder = SummonProvenance.GetWielder(Projectile);
        if (wielder == null || !wielder.IsValid) return;

        Vector2 direction = (Projectile.Center - wielder.Center).SafeNormalize(Vector2.UnitX);
        Projectile.velocity = direction * 0.1f;
    }
}
