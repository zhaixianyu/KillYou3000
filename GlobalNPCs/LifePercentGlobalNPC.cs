using System;
using System.Collections.Generic;
using KillYou3000.Common;
using KillYou3000.Common.Net;
using KillYou3000.Common.Summoning;
using KillYou3000.DamageClasses;
using KillYou3000.Items.Accessories;
using KillYou3000.Items.weapon;
using KillYou3000.Players;
using KillYou3000.Projectiles;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace KillYou3000.GlobalNPCs
{
    /// <summary>
    /// 噬命魔符的命中/击杀结算，以及湮灭棱晶的成长计数归属判定。
    /// </summary>
    public class LifePercentGlobalNPC : GlobalNPC
    {
        private struct PendingHit
        {
            public SummonWielder wielder;
            public int damage;
            public int attributionPlayer;
        }

        private const int BlinkBladeHitMemory = 300; // 5 秒内被棱晶命中过的敌人才算棱晶击杀

        private static bool[] combatTextSnapshot;

        /// <summary>
        /// 结算"真实伤害"期间置位，防止 <c>ApplyDamageToNPC</c> 触发的命中钩子又入队一次，
        /// 造成每帧自我叠加的无限增长。
        /// </summary>
        private static bool applyingLifePercentDamage;

        private readonly List<PendingHit> pendingHits = new();

        /// <summary>最近一次被棱晶命中后剩余的帧数，用于把击杀正确归给棱晶。</summary>
        public int blinkBladeHitTimer;

        private BlinkBlade creditedBlade;
        private SummonWielder creditedBladeWielder;

        private readonly List<LifePercentAccessory> creditedAccessories = new();
        private SummonWielder creditedAccessoryWielder;

        // 需要按实体保存命中 credit / pendingHits，因此必须逐实例
        public override bool InstancePerEntity => true;

        public override void OnSpawn(NPC npc, IEntitySource source)
        {
            pendingHits.Clear();
            creditedAccessories.Clear();
            creditedBlade = null;
            creditedBladeWielder = null;
            creditedAccessoryWielder = null;
            blinkBladeHitTimer = 0;
        }

        // ===================== 命中：入队 =====================
        public override void ModifyHitByProjectile(NPC npc, Projectile projectile, ref NPC.HitModifiers modifiers)
        {
            if (projectile == null) return;

            SummonProvenance.TryGet(projectile, out SummonProvenance provenance);
            SummonWielder wielder = provenance?.Wielder;

            if (wielder == null)
                wielder = SummonProvenance.GetWielder(projectile);

            BlinkBlade hitBlade = null;
            if (provenance?.Weapon?.ModItem is BlinkBlade directBlade)
                hitBlade = directBlade;
            else if (IsBlinkBladeProjectile(projectile.type) && provenance != null
                     && provenance.TryGetBlinkBlade(out BlinkBlade resolvedBlade))
                hitBlade = resolvedBlade;

            if (hitBlade != null)
                MarkBladeCredit(hitBlade, wielder);
            else if (IsBlinkBladeProjectile(projectile.type) && wielder != null)
                MarkBladeCredit(null, wielder);

            if (wielder != null)
            {
                if (hitBlade == null && creditedBladeWielder != null
                    && !creditedBladeWielder.SameEntity(wielder))
                    ClearBladeCredit();

                HandleWielderHit(npc, wielder, projectile.owner);
            }
        }

        /// <summary>近战/直接命中的分支。原实现只有弹幕版本，导致拿剑砍完全吃不到真实伤害。</summary>
        public override void ModifyHitByItem(NPC npc, Player player, Item item, ref NPC.HitModifiers modifiers)
        {
            if (player == null) return;

            SummonWielder wielder = SummonWielder.FromPlayer(player);
            BlinkBlade directBlade = item?.ModItem as BlinkBlade;
            if (directBlade != null)
                MarkBladeCredit(directBlade, wielder);
            else if (creditedBladeWielder != null && !creditedBladeWielder.SameEntity(wielder))
                ClearBladeCredit();

            HandleWielderHit(npc, wielder, player.whoAmI);
        }

        private void HandleWielderHit(NPC npc, SummonWielder wielder, int attributionPlayer)
        {
            if (wielder == null || !wielder.IsValid) return;

            creditedAccessories.Clear();
            creditedAccessoryWielder = wielder;

            if (!wielder.TryGetAccessories(out IReadOnlyList<LifePercentAccessory> accessories)
                || accessories == null || accessories.Count == 0)
                return;

            foreach (LifePercentAccessory accessory in accessories)
            {
                if (accessory != null && !creditedAccessories.Contains(accessory))
                    creditedAccessories.Add(accessory);
            }

            HandleLifePercentHit(npc, wielder, accessories, attributionPlayer);
        }

        private void MarkBladeCredit(BlinkBlade blade, SummonWielder wielder)
        {
            blinkBladeHitTimer = BlinkBladeHitMemory;
            creditedBlade = blade;
            creditedBladeWielder = wielder;
        }

        private void ClearBladeCredit()
        {
            blinkBladeHitTimer = 0;
            creditedBlade = null;
            creditedBladeWielder = null;
        }

        private static bool TryGetActivePlayer(int index, out Player player)
        {
            player = null;
            if (index < 0 || index >= Main.maxPlayers) return false;
            player = Main.player[index];
            return player != null && player.active && !player.dead;
        }

        /// <summary>
        /// 记录一次"生命百分比真实伤害"。
        /// <para />
        /// 这里只入队不结算：原版是在 <c>NPC.StrikeNPC</c> 内部调用命中钩子的，
        /// 如果在钩子里再调一次 <c>ApplyDamageToNPC</c>，就是嵌套结算——额外伤害把 NPC 打死时，
        /// 外层这次命中会继续作用在已失效的 NPC 上，容易出现掉落/死亡处理异常。
        /// 统一延迟到 <see cref="PostAI"/> 结算。
        /// </summary>
        private void HandleLifePercentHit(NPC npc, SummonWielder wielder,
            IReadOnlyList<LifePercentAccessory> accessories, int attributionPlayer)
        {
            if (applyingLifePercentDamage) return;
            if (npc == null || !npc.active || npc.friendly || npc.lifeMax <= 0) return;
            if (wielder == null || accessories == null || accessories.Count == 0) return;

            foreach (LifePercentAccessory accessory in accessories)
            {
                if (accessory == null) continue;

                if (Main.netMode != NetmodeID.MultiplayerClient)
                    ApplyHealingEffect(wielder, accessory);

                if (accessory.damagePercentage <= 0d) continue;

                double multiplier = accessory.damagePercentage / 100d;
                if (npc.boss) multiplier /= 10d;

                int extraDamage = (int)(npc.lifeMax * multiplier);
                if (extraDamage < 1) extraDamage = 1;

                pendingHits.Add(new PendingHit
                {
                    wielder = wielder,
                    damage = extraDamage,
                    attributionPlayer = attributionPlayer
                });
            }
        }

        // ===================== 每帧结算 =====================
        public override void PostAI(NPC npc)
        {
            if (blinkBladeHitTimer > 0) blinkBladeHitTimer--;

            if (pendingHits.Count == 0) return;

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                // 客户端不做结算，只补一个白色伤害数字（服务器生成的伤害数字不会在这里绘制）
                foreach (PendingHit pending in pendingHits)
                    CombatText.NewText(npc.getRect(), Color.White, pending.damage.ToString(), true);
            }
            else
            {
                SnapshotCombatText();

                applyingLifePercentDamage = true;

                try
                {
                    foreach (PendingHit pending in pendingHits)
                    {
                        if (!npc.active || npc.life <= 0) break;

                        ApplyPendingDamage(npc, pending);
                        RecolorNewCombatText();
                    }
                }
                finally
                {
                    applyingLifePercentDamage = false;
                }

                if (Main.netMode != NetmodeID.Server)
                    ShowHitEffect(npc);
            }

            pendingHits.Clear();
        }

        /// <summary>记录当前存活中的战斗文字，用于把新增的那一条改色。</summary>
        private static void SnapshotCombatText()
        {
            if (Main.netMode == NetmodeID.Server) return;

            if (combatTextSnapshot == null || combatTextSnapshot.Length != Main.combatText.Length)
                combatTextSnapshot = new bool[Main.combatText.Length];

            for (int i = 0; i < Main.combatText.Length; i++)
                combatTextSnapshot[i] = Main.combatText[i]?.active ?? false;
        }

        private static void RecolorNewCombatText()
        {
            if (Main.netMode == NetmodeID.Server || combatTextSnapshot == null) return;

            for (int i = 0; i < Main.combatText.Length && i < combatTextSnapshot.Length; i++)
            {
                if (combatTextSnapshot[i] || Main.combatText[i]?.active != true) continue;

                Main.combatText[i].color = Color.White;
                combatTextSnapshot[i] = true; // 只改一次
                return;
            }
        }

        private static void ApplyPendingDamage(NPC npc, PendingHit pending)
        {
            Player attacker = null;
            if (pending.attributionPlayer >= 0 && pending.attributionPlayer < Main.maxPlayers)
            {
                Player candidate = Main.player[pending.attributionPlayer];
                if (candidate != null && candidate.active && !candidate.dead)
                    attacker = candidate;
            }

            if (attacker == null && pending.wielder != null
                && pending.wielder.IsNetworkPlayer(out Player registered)
                && registered.active && !registered.dead)
            {
                attacker = registered;
            }

            // 真实伤害必须跳过防御/减伤。ApplyDamageToNPC 和 CalculateHitInfo 都会走
            // HitModifiers.GetDamage：先按防御减伤，再 Math.Max(..., 1f)，所以高防御的
            // 敌人会把百分比伤害全部压成 1。HitInfo 的 Damage 是最终生命扣除值，
            // 直接用构造好的 HitInfo 调用 StrikeNPC 才能得到真正的百分比伤害。
            NPC.HitInfo hit = new NPC.HitInfo
            {
                Damage = pending.damage,
                SourceDamage = pending.damage,
                Knockback = 0f,
                HitDirection = 0,
                Crit = false,
                DamageType = ModContent.GetInstance<LifePercentDamage>()
            };

            if (attacker != null)
            {
                // 仍然走玩家命中链路，保留击杀/统计/网络同步，但不经过防御计算。
                attacker.StrikeNPCDirect(npc, hit);
                return;
            }

            // NPC / 第三方持有者没有对应 Player：直接结算并同步。
            npc.StrikeNPC(hit);
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendStrikeNPC(npc, in hit);
        }

        // ===================== 命中回复 =====================
        private static void ApplyHealingEffect(SummonWielder wielder, LifePercentAccessory accessory)
        {
            if (wielder == null || accessory == null) return;

            if (wielder.TryGetPlayer(out Player player) && player != null)
            {
                if (!wielder.IsValid) return;

                LifePercentPlayer modPlayer = player.GetModPlayer<LifePercentPlayer>();
                int missingHealth = player.statLifeMax2 - player.statLife;
                if (missingHealth <= 0) return;

                modPlayer.recoveryHP += missingHealth * (accessory.revertPercentage / 100d);
                if (modPlayer.recoveryHP < 1d) return;

                int healAmount = (int)modPlayer.recoveryHP;
                modPlayer.recoveryHP -= healAmount;

                player.statLife = Math.Min(player.statLife + healAmount, player.statLifeMax2);

                if (Main.netMode != NetmodeID.Server)
                {
                    player.HealEffect(healAmount);

                    for (int i = 0; i < 10; i++)
                    {
                        Dust dust = Dust.NewDustDirect(
                            player.position,
                            player.width,
                            player.height,
                            DustID.GreenTorch,
                            Main.rand.NextFloat(-2f, 2f),
                            Main.rand.NextFloat(-3f, -1f));

                        dust.noGravity = true;
                        dust.scale = 1.2f;
                    }
                }

                if (Main.netMode != NetmodeID.Server) return;

                if (wielder.IsNetworkPlayer(out Player networkPlayer))
                {
                    // SpiritHeal：客户端播放绿色治疗特效；PlayerLifeMana：同步实际生命值
                    NetMessage.SendData(MessageID.SpiritHeal, -1, -1, null, networkPlayer.whoAmI, healAmount);
                    NetMessage.SendData(MessageID.PlayerLifeMana, -1, -1, null, networkPlayer.whoAmI);
                }
                return;
            }

            wielder.TryHealFraction((float)(accessory.revertPercentage / 100d), out _);
        }

        // ===================== 击杀 =====================
        public override void OnKill(NPC npc)
        {
            // 击杀计数与生命加成由服务器/单机权威结算；客户端模拟死亡时也会触发 OnKill，
            // 若客户端也累加，会造成双端数据漂移。
            if (Main.netMode == NetmodeID.MultiplayerClient) return;

            if (npc.friendly || npc.lifeMax <= 5 || npc.SpawnedFromStatue) return;

            int killValue = npc.boss ? 5 : (IsEventEnemy(npc) ? 2 : 1);

            SummonWielder accessoryWielder = creditedAccessoryWielder;
            if (accessoryWielder != null && accessoryWielder.IsValid && creditedAccessories.Count > 0)
            {
                int maxLife = accessoryWielder.TryGetMaxLife(out int resolvedMaxLife) ? resolvedMaxLife : 100;
                foreach (LifePercentAccessory accessory in creditedAccessories)
                {
                    if (accessory == null || !accessory.isStateActive) continue;

                    accessory.killCounter = Math.Min(accessory.killCounter + killValue, ModLimits.MaxKillCounter);
                    if (accessory.killCounter < accessory.maxKillCount) continue;

                    int gained = Math.Max(1, (int)(maxLife * 0.01f));
                    accessory.lifeBonus = Math.Min(accessory.lifeBonus + gained, ModLimits.MaxLifeBonus);
                    accessory.killCounter = 0;

                    ShowLifeBonusEffect(accessoryWielder, gained);
                    if (accessoryWielder.IsNetworkPlayer(out Player networkPlayer))
                        ModNetwork.SendAccessoryState(networkPlayer, accessory);
                    SummonWielderRegistry.NotifyAccessoryChanged(accessoryWielder, accessory);
                }
            }

            // 只有被棱晶命中过（5 秒内）的目标，才把击杀计入武器成长。
            // 原先是"只要手持或带着 buff 就算"，用别的武器杀怪也会涨成长。
            if (blinkBladeHitTimer <= 0) return;

            BlinkBlade blade = creditedBlade;
            if (blade == null && creditedBladeWielder != null)
                creditedBladeWielder.TryFindBlinkBlade(out blade);
            blade?.AddKill(creditedBladeWielder);
        }

        private static void ShowLifeBonusEffect(SummonWielder wielder, int amount)
        {
            if (wielder == null) return;

            if (wielder.TryGetPlayer(out Player player) && player != null)
            {
                if (Main.netMode == NetmodeID.Server)
                {
                    if (wielder.IsNetworkPlayer(out Player networkPlayer))
                        ModNetwork.SendLifeBonusEffect(networkPlayer, amount);
                    else
                        SummonWielderRegistry.NotifyLifeBonus(wielder, amount);
                    return;
                }

                CombatText.NewText(
                    player.getRect(),
                    new Color(0, 200, 255),
                    Language.GetTextValue("Mods.KillYou3000.UI.LifeBonusGained", amount),
                    true);

                SoundEngine.PlaySound(SoundID.Item29 with { Pitch = 0.5f }, player.Center);
                return;
            }

            SummonWielderRegistry.NotifyLifeBonus(wielder, amount);
        }

        // ===================== 工具 =====================
        private static bool IsBlinkBladeProjectile(int projectileType)
        {
            return projectileType == ModContent.ProjectileType<BlinkBladeMinion>()
                   || projectileType == ModContent.ProjectileType<BlinkBladeExplosion>();
        }

        // 判断是否为事件敌人（可按需扩充）
        private static bool IsEventEnemy(NPC npc)
        {
            return npc.type == NPCID.PirateDeckhand
                   || npc.type == NPCID.PirateCorsair
                   || npc.type == NPCID.MartianWalker
                   || npc.type == NPCID.MartianEngineer
                   || npc.type == NPCID.DD2DarkMageT1;
        }

        // 显示命中粒子特效（仅在单机/客户端调用；服务器无 UI）
        private static void ShowHitEffect(NPC target)
        {
            Vector2 hitPosition = target.Center + new Vector2(0f, -target.height * 0.25f);
            bool isBoss = target.boss;

            int dustType = isBoss ? DustID.Shadowflame : DustID.Blood;
            int dustAmount = isBoss ? 12 : 8;
            float dustScale = isBoss ? 2f : 1.8f;
            float dustVelocityY = isBoss ? -3f : -2f;

            for (int i = 0; i < dustAmount; i++)
            {
                Dust dust = Dust.NewDustPerfect(
                    hitPosition,
                    dustType,
                    new Vector2(Main.rand.NextFloat(-3f, 3f), Main.rand.NextFloat(-5f, -1f)),
                    0,
                    default,
                    dustScale);

                dust.noGravity = true;
                dust.velocity = new Vector2(0f, dustVelocityY);
            }

            if (!isBoss) return;

            for (int i = 0; i < 4; i++)
            {
                Dust dust = Dust.NewDustPerfect(
                    hitPosition,
                    DustID.PurpleTorch,
                    new Vector2(Main.rand.NextFloat(-5f, 5f), Main.rand.NextFloat(-3f, -1f)),
                    0,
                    new Color(180, 50, 230),
                    2f);

                dust.noGravity = true;
            }

            Lighting.AddLight(hitPosition, new Vector3(0.7f, 0.2f, 0.8f));
        }
    }
}
