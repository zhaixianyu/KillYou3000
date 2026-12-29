using System;
using KillYou3000.Buffs;
using KillYou3000.Common;
using KillYou3000.Common.Summoning;
using KillYou3000.Items.weapon;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace KillYou3000.Projectiles;

public class BlinkBladeMinion : ModProjectile
{
    // ============ 可调参数 ============
    /// <summary>索敌范围：1000 像素 = 62.5 格（与泰拉棱镜一致）。</summary>
    private const float AttackRange = 1000f;

    /// <summary>贴身优先半径：300 像素 = 18.75 格。这个范围内最近的敌人会抢在普通索敌之前被攻击。</summary>
    private const float CloseRange = 300f;

    /// <summary>两次攻击之间的间隔（tick）。10 tick ≈ 0.17 秒；想降低攻速把它调大即可。</summary>
    private const int AttackCooldown = 10;

    private const float HoverHeight = 90f;  // 悬浮高度（玩家头顶上方像素）
    private const float HoverSpread = 26f;  // 多把剑之间的水平间距
    // ===================================

    /// <summary>爆炸半径，由武器通过 ai[2] 传入（BlinkBlade.Shoot），默认 130f ≈ 8 格。</summary>
    private float ExplosionRadius
    {
        get
        {
            if (Projectile.ai[2] > 0f)
                return ModLimits.ClampFinite(Projectile.ai[2], ModLimits.MinExplosionRadius, ModLimits.MaxExplosionRadius);

            if (SummonProvenance.TryGet(Projectile, out SummonProvenance provenance)
                && provenance.TryGetBlinkBlade(out BlinkBlade blade))
                return ModLimits.ClampFinite(blade.explosionRadius, ModLimits.MinExplosionRadius, ModLimits.MaxExplosionRadius);

            return 130f;
        }
    }

    /// <summary>召唤瞬间写入 ai[0] 的成长加成快照，仅在找不到武器时作兜底。</summary>
    private float BonusDamage => Projectile.ai[0];

    /// <summary>当前锁定的目标（ai[1]）。-1 表示还没有目标。</summary>
    private ref float TargetIndex => ref Projectile.ai[1];

    private ref float Cooldown => ref Projectile.localAI[0];    // 攻击冷却倒计时
    private ref float Initialized => ref Projectile.localAI[1]; // 初始化标志（用于设置错峰冷却）

    public override void SetStaticDefaults()
    {
        ProjectileID.Sets.MinionTargettingFeature[Type] = true; // 支持右键锁定

        // 必须登记为"宠物/仆从"，否则 Player.ItemCheck 里那层判断
        //   (ProjectileID.Sets.LightPet[item.shoot] || Main.projPet[item.shoot])
        // 不成立，Player.FreeUpPetsAndMinions() 根本不会被调用 ——
        // 表现就是拿着这把武器召唤时顶不掉雀杖/史莱姆法杖。
        Main.projPet[Type] = true;

        // 允许被别的召唤法杖替换。
        // 注意不要加 ProjectileID.Sets.MinionCannotBeFreed：
        // 一旦加上，FreeUpPetsAndMinions 的释放循环会跳过棱晶、腾不出位置，
        // 结果是别的法杖召唤失败（它的 buff 闪一下就消失），
        // 反过来也说明"棱晶不可释放"和"棱晶能被替换"无法同时成立。
        ProjectileID.Sets.MinionSacrificable[Type] = true;
    }

    public override bool MinionContactDamage() => true;

    public override void SetDefaults()
    {
        Projectile.width = 32;
        Projectile.height = 32;
        Projectile.friendly = true;
        Projectile.minion = true;
        Projectile.minionSlots = 1f;
        Projectile.DamageType = DamageClass.Summon;
        Projectile.penetrate = -1;
        Projectile.tileCollide = false;      // 传送攻击无视方块
        Projectile.ignoreWater = true;
        Projectile.netImportant = true;
        Projectile.timeLeft = 18000;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
    }

    public override void AI()
    {
        SummonWielder wielder = SummonProvenance.GetWielder(Projectile);
        if (wielder == null || !wielder.IsValid)
        {
            if (Projectile.owner >= 0 && Projectile.owner < Main.maxPlayers)
            {
                Player ownerPlayer = Main.player[Projectile.owner];
                if (ownerPlayer != null)
                    ownerPlayer.ClearBuff(ModContent.BuffType<BlinkBladeBuff>());
            }
            return;
        }

        // 成长加成必须是"实时"的：优先从来源链里的武器实例读取；
        // 找不到时再向持有者要它的棱刃，最后才退回召唤快照 ai[0]。
        // 引擎每帧都会用 originalDamage 重算 Projectile.damage，所以这里加一次不会累积。
        int bonusDamage = GetLiveBonusDamage(wielder);
        if (bonusDamage > 0)
            Projectile.damage += bonusDamage;

        if (wielder.TryGetPlayer(out Player buffPlayer) && buffPlayer.HasBuff<BlinkBladeBuff>())
            Projectile.timeLeft = 2;
        else if (!wielder.IsNetworkPlayer(out _))
            Projectile.timeLeft = 2; // 非 Player 持有者（NPC/代理）没有玩家 buff，随持有者存活而存在

        // 统计同类仆从数量，确定本剑在剑阵中的序号（用于环阵排列与错峰攻击）
        int index = 0, count = 0;
        for (int i = 0; i < Main.maxProjectiles; i++)
        {
            Projectile other = Main.projectile[i];
            if (!other.active || other.type != Projectile.type) continue;

            SummonWielder otherWielder = SummonProvenance.GetWielder(other);
            if (otherWielder == null || !wielder.SameEntity(otherWielder)) continue;

            if (i < Projectile.whoAmI) index++;
            count++;
        }

        // 首次运行：按序号设置错峰冷却（多把剑轮流出击）
        if (Initialized == 0f)
        {
            Initialized = 1f;
            TargetIndex = -1f;
            Cooldown = index * (AttackCooldown / Math.Max(count, 1));
        }

        Cooldown -= 1f;

        // ===== 攻击冷却结束：重新判定目标 =====
        // 优先级：右键标记 → 300 像素内最近的敌人 → 保持当前目标 → 索敌范围内最近的敌人。
        // 也就是说 300 像素外一旦咬住，就会一直打它，直到目标死亡/跑出索敌范围、
        // 有敌人进入 300 像素、或者玩家改锁其他目标。
        if (Cooldown <= 0f)
        {
            NPC target = FindTarget(wielder);
            if (target != null)
            {
                TargetIndex = target.whoAmI;
                TeleportAttack(target);
                return;
            }
        }

        IdleHoverAboveWielder(wielder, index, count);
    }

    /// <summary>星辰细胞式待机：悬浮在持有者上方，多把剑水平排开，轻微上下浮动。</summary>
    private void IdleHoverAboveWielder(SummonWielder wielder, int index, int count)
    {
        float spread = (index - (count - 1) * 0.5f) * HoverSpread;
        float bob = (float)Math.Sin(Main.GlobalTimeWrappedHourly * 1.3f + index * 1.1f) * 8f;
        float sway = (float)Math.Sin(Main.GlobalTimeWrappedHourly * 0.9f + index * 2.3f) * 6f;
        Vector2 desiredCenter = wielder.Center + new Vector2(spread + sway, -HoverHeight + bob);

        // 连续比例速度追赶：距离越近速度越小，自然减速归位，无阈值跳变
        Vector2 toDesired = desiredCenter - Projectile.Center;
        float distance = toDesired.Length();
        float speed = Math.Min(distance * 0.2f, 24f);

        Projectile.velocity = toDesired.SafeNormalize(Vector2.Zero) * speed;
        if (distance < 1f) Projectile.velocity = Vector2.Zero;
        Projectile.Center += Projectile.velocity;

        // 悬浮时剑尖朝上竖直，水平移动时轻微倾斜
        float targetRotation = Projectile.velocity.X * 0.004f;
        Projectile.rotation = MathHelper.Lerp(Projectile.rotation, targetRotation, 0.06f);

        // 彩虹尘埃拖尾 + 光照（棱镜主题）
        if (Main.rand.NextBool(3))
        {
            Color color = Main.hslToRgb((Main.GlobalTimeWrappedHourly * 0.15f + index * 0.1f) % 1f, 1f, 0.6f);
            Dust dust = Dust.NewDustDirect(Projectile.position, Projectile.width, Projectile.height, DustID.RainbowRod);
            dust.velocity = Projectile.velocity * 0.3f;
            dust.noGravity = true;
            dust.color = color;
        }

        Lighting.AddLight(Projectile.Center, new Vector3(0.6f, 0.4f, 0.8f));
    }

    /// <summary>
    /// 索敌优先级：右键标记的目标 → 持有者 300 像素内的敌人（取最近）→ 保持当前目标 → 索敌范围内最近的敌人。
    /// </summary>
    private NPC FindTarget(SummonWielder wielder)
    {
        // 1) 玩家右键标记的目标最优先（非 Player 持有者没有这个交互）
        if (wielder.TryGetPlayer(out Player player) && player.HasMinionAttackTargetNPC)
        {
            NPC locked = Main.npc[player.MinionAttackTargetNPC];
            if (locked.active && locked.CanBeChasedBy(this) && locked.Distance(wielder.Center) <= AttackRange)
                return locked;
        }

        Vector2 center = wielder.Center;

        NPC closest = null;          // 2) 贴身（300 像素内）最近的一只
        float closestDistance = CloseRange;

        NPC nearest = null;          // 4) 兜底：索敌范围内最近的一只
        float nearestDistance = AttackRange;

        for (int i = 0; i < Main.maxNPCs; i++)
        {
            NPC npc = Main.npc[i];
            if (!npc.active || !npc.CanBeChasedBy(this)) continue;

            float distance = npc.Distance(center);

            if (distance <= closestDistance)
            {
                closestDistance = distance;
                closest = npc;
            }

            if (distance <= nearestDistance)
            {
                nearestDistance = distance;
                nearest = npc;
            }
        }

        if (closest != null) return closest;

        // 3) 300 像素外：保持当前目标，不会因为旁边出现别的敌人就换
        NPC current = GetLockedTarget(wielder);
        if (current != null) return current;

        return nearest;
    }

    /// <summary>
    /// 取出当前锁定的目标。
    /// 目标死亡、不可追逐、或跑出索敌范围时返回 null（这三种情况才会放弃它）。
    /// </summary>
    private NPC GetLockedTarget(SummonWielder wielder)
    {
        int index = (int)TargetIndex;
        if (index < 0 || index >= Main.maxNPCs) return null;

        NPC npc = Main.npc[index];
        if (npc == null || !npc.active || npc.life <= 0) return null;
        if (!npc.CanBeChasedBy(this)) return null;
        if (npc.Distance(wielder.Center) > AttackRange) return null;

        return npc;
    }

    /// <summary>
    /// 读取召唤武器的**当前**成长加成。
    /// 优先用来源链里的武器实例，其次向持有者查找棱刃，最后退回召唤快照 ai[0]。
    /// </summary>
    private int GetLiveBonusDamage(SummonWielder wielder)
    {
        if (SummonProvenance.TryGet(Projectile, out SummonProvenance provenance)
            && provenance.TryGetBlinkBlade(out BlinkBlade provenanceBlade))
            return provenanceBlade.bonusDamage;

        if (wielder.TryFindBlinkBlade(out BlinkBlade wielderBlade))
            return wielderBlade.bonusDamage;

        return (int)Projectile.ai[0];
    }

    /// <summary>传送攻击：原位消散 → 瞬移到目标位置 → 范围爆炸 → 进入冷却。</summary>
    private void TeleportAttack(NPC target)
    {
        if (Main.netMode != NetmodeID.Server)
            SpawnFadeDust(Projectile.Center);

        Projectile.Center = target.Center;
        Projectile.velocity = Vector2.Zero;
        Projectile.netUpdate = true; // 同步位置到各客户端

        Explode(Projectile.Center);

        Cooldown = AttackCooldown;
    }

    /// <summary>水波扩散特效 + 范围伤害。</summary>
    private void Explode(Vector2 center)
    {
        // ===== 视觉特效：仅单机/客户端播放（服务器无 UI）=====
        if (Main.netMode != NetmodeID.Server)
            SpawnExplosionDust(center);

        // ===== 范围伤害：单机/服务器生成爆炸弹幕，客户端不生成，避免多人重复结算 =====
        if (Main.netMode == NetmodeID.MultiplayerClient) return;

        Projectile.NewProjectileDirect(
            Projectile.GetSource_FromThis(),
            center,
            Vector2.Zero,
            ModContent.ProjectileType<BlinkBladeExplosion>(),
            Projectile.damage,
            Projectile.knockBack,
            Projectile.owner,
            ai0: ExplosionRadius);
    }

    private void SpawnExplosionDust(Vector2 center)
    {
        // 从配置半径计算缩放比例（基准 130f ≈ 8 格）
        float radiusScale = ExplosionRadius / 130f;

        // 三层同心半透明水环，从内向外扩散
        for (int ring = 0; ring < 3; ring++)
        {
            float startRadius = (16f + ring * 28f) * radiusScale;
            int ringCount = 16 + ring * 4;            // 每圈尘埃数
            int ringAlpha = 60 + ring * 20;           // 半透明程度
            float ringScale = (1.1f + ring * 0.15f) * radiusScale;

            for (int i = 0; i < ringCount; i++)
            {
                float angle = MathHelper.TwoPi * i / ringCount;
                Vector2 direction = new((float)Math.Cos(angle), (float)Math.Sin(angle));

                Dust dust = Dust.NewDustPerfect(
                    center + direction * startRadius,
                    DustID.Water,
                    direction * (2f + ring * 1.6f) * radiusScale, // 径向向外扩散，形成水波感
                    ringAlpha,
                    new Color(140, 210, 255, 128),
                    ringScale);

                dust.noGravity = true;
            }
        }

        // 中心水花
        for (int i = 0; i < 8; i++)
        {
            Vector2 direction = Vector2.UnitX.RotatedByRandom(MathHelper.TwoPi);

            Dust dust = Dust.NewDustPerfect(
                center + direction * Main.rand.NextFloat(0f, 18f * radiusScale),
                DustID.Water,
                direction * Main.rand.NextFloat(2f, 6f) * radiusScale,
                100,
                new Color(180, 230, 255, 140),
                1.3f * radiusScale);

            dust.noGravity = true;
        }
    }

    /// <summary>传送前的消散尘埃</summary>
    private void SpawnFadeDust(Vector2 position)
    {
        for (int i = 0; i < 10; i++)
        {
            Vector2 direction = Vector2.UnitX.RotatedByRandom(MathHelper.TwoPi);

            Dust dust = Dust.NewDustPerfect(
                position, DustID.MagicMirror, direction * Main.rand.NextFloat(1f, 4f), 0, default, 1.2f);

            dust.noGravity = true;
        }
    }
}
