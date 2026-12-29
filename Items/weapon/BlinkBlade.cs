using System;
using System.Collections.Generic;
using KillYou3000.Buffs;
using KillYou3000.Common;
using KillYou3000.Common.Config;
using KillYou3000.Common.IO;
using KillYou3000.Common.Net;
using KillYou3000.Common.Summoning;
using KillYou3000.MyInterface.MyItem;
using KillYou3000.Projectiles;
using KillYou3000.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace KillYou3000.Items.weapon;

public class BlinkBlade : ModItem, IConfigurableItem, IMiddleClickToInteractWithItems
{
    // ===== 存档字段 =====
    public int killCounter;
    /// <summary>成长累计增加的伤害。独立于 Item.damage，重铸不会丢失。</summary>
    public int bonusDamage;
    public int maxKillCount = 100;
    public double growthPercentage = 1.0d;
    public float explosionRadius = 130f;

    // ===== 非存档字段：同步快照 =====
    internal int syncedKillCounter;
    internal int syncedBonusDamage;

    private const int baseDamage = 1;

    public override void SetStaticDefaults()
    {
        ItemID.Sets.GamepadWholeScreenUseRange[Type] = true;
        ItemID.Sets.LockOnIgnoresCollision[Type] = true;
        ItemID.Sets.StaffMinionSlotsRequired[Type] = 1f;
    }

    public override void SetDefaults()
    {
        Item.damage = baseDamage;
        Item.knockBack = 4f;
        Item.mana = 10;
        Item.width = 32;
        Item.height = 32;
        Item.useTime = 36;
        Item.useAnimation = 36;
        Item.useStyle = ItemUseStyleID.Swing;
        Item.value = Item.sellPrice(0, 20, 0, 0);
        Item.rare = ItemRarityID.Yellow;
        Item.UseSound = SoundID.Item44;
        Item.noMelee = true;
        Item.DamageType = DamageClass.Summon;
        Item.buffType = ModContent.BuffType<BlinkBladeBuff>();
        Item.shoot = ModContent.ProjectileType<BlinkBladeMinion>();
    }

    public override void SaveData(TagCompound tag)
    {
        tag["killCounter"] = killCounter;
        tag["bonusDamage"] = bonusDamage;
        tag["maxKillCount"] = maxKillCount;
        tag["growthPercentage"] = growthPercentage;
        tag["explosionRadius"] = explosionRadius;
    }

    public override void LoadData(TagCompound tag)
    {
        // 旧存档缺键时 GetInt 返回 0 → maxKillCount 变 0、growthPercentage 变 0（不再成长）。
        // 必须给默认值并夹取。
        killCounter = Math.Clamp(TagSafe.GetInt(tag, "killCounter", 0), 0, ModLimits.MaxKillCounter);
        bonusDamage = Math.Clamp(TagSafe.GetInt(tag, "bonusDamage", 0), 0, ModLimits.MaxBonusDamage);

        maxKillCount = Math.Clamp(
            TagSafe.GetInt(tag, "maxKillCount", 100), ModLimits.MinKillThreshold, ModLimits.MaxKillThreshold);
        growthPercentage = ModLimits.ClampFinite(
            TagSafe.GetDouble(tag, "growthPercentage", 1d), ModLimits.MinGrowthPercentage, ModLimits.MaxGrowthPercentage);
        explosionRadius = ModLimits.ClampFinite(
            TagSafe.GetFloat(tag, "explosionRadius", 130f), ModLimits.MinExplosionRadius, ModLimits.MaxExplosionRadius);
    }

    public override void ModifyTooltips(List<TooltipLine> tooltips)
    {
        foreach (TooltipLine line in tooltips)
        {
            if (line.Text.Contains("{kill}"))
                line.Text = line.Text.Replace("{kill}", killCounter.ToString());
            if (line.Text.Contains("{maxKill}"))
                line.Text = line.Text.Replace("{maxKill}", maxKillCount.ToString());
            if (line.Text.Contains("{rate}"))
                line.Text = line.Text.Replace("{rate}", growthPercentage.ToString("0.##"));
            if (line.Text.Contains("{radius}"))
                line.Text = line.Text.Replace("{radius}", (explosionRadius / 16f).ToString("0.#"));
            if (line.Text.Contains("{bonus}"))
                line.Text = line.Text.Replace("{bonus}", bonusDamage.ToString());
        }
    }

    /// <summary>
    /// 增加一次击杀计数，返回本次成长量（0 表示没成长）。
    /// <para />
    /// 归属判定在 <see cref="KillYou3000.GlobalNPCs.LifePercentGlobalNPC.OnKill"/> 里做：
    /// 只有被棱晶命中过的目标才算，不再"手持着就算"。
    /// </summary>
    public int AddKill(Player player) => AddKill(SummonWielder.FromPlayer(player));

    public int AddKill(SummonWielder wielder)
    {
        if (growthPercentage == 0d) return 0;

        killCounter = Math.Min(killCounter + 1, ModLimits.MaxKillCounter);
        if (killCounter < maxKillCount) return 0;

        int totalDamage = Math.Max(1, Item.damage + bonusDamage);
        int growthAmount = (int)(totalDamage * growthPercentage / 100d);

        if (growthAmount == 0) growthAmount = growthPercentage >= 0d ? 1 : -1;

        bonusDamage = Math.Clamp(bonusDamage + growthAmount, 0, ModLimits.MaxBonusDamage);
        killCounter = 0;

        ShowGrowthFeedback(wielder, growthAmount);
        return growthAmount;
    }

    internal static void ShowGrowthFeedback(Player player, int amount)
    {
        if (player == null) return;
        ShowGrowthFeedback(SummonWielder.FromPlayer(player), amount);
    }

    internal static void ShowGrowthFeedback(SummonWielder wielder, int amount)
    {
        if (wielder == null) return;

        if (wielder.TryGetPlayer(out Player player) && player != null)
        {
            if (Main.netMode == NetmodeID.Server)
            {
                if (wielder.IsNetworkPlayer(out Player networkPlayer))
                    ModNetwork.SendBladeGrowEffect(networkPlayer, amount);
                else
                    SummonWielderRegistry.NotifyBladeGrowth(wielder, amount);
                return;
            }

            ShowGrowthFeedbackLocal(player, amount);
            return;
        }

        SummonWielderRegistry.NotifyBladeGrowth(wielder, amount);
    }

    private static void ShowGrowthFeedbackLocal(Player player, int amount)
    {
        CombatText.NewText(
            player.getRect(),
            new Color(255, 200, 0),
            Language.GetTextValue("Mods.KillYou3000.UI.BladeGrew", amount),
            true,
            false);

        SoundEngine.PlaySound(SoundID.Item29 with { Pitch = 0.8f }, player.Center);
    }

    public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position,
        Vector2 velocity, int type, int damage, float knockback)
    {
        player.AddBuff(Item.buffType, 2);

        // ai[0]=成长加成，ai[2]=爆炸半径。
        // 必须通过 NewProjectile 的参数传入：创建之后再写 Main.projectile[i].ai 的话，
        // 初始同步包已经发出去了，客户端拿到的是 0（半径回落默认值、加成丢失）。
        Projectile.NewProjectile(source, position, velocity, type, damage, knockback, player.whoAmI,
            ai0: bonusDamage, ai2: explosionRadius);

        return false;
    }

    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient(ItemID.LifeCrystal, 5)
            .AddIngredient(ItemID.FallenStar, 5)
            .Register();
    }

    // ===================== IConfigurableItem =====================

    public string ConfigTitle => Language.GetTextValue("Mods.KillYou3000.UI.ItemConfigTitles.BlinkBlade");

    public List<ConfigField> GetConfigFields()
    {
        return new List<ConfigField>
        {
            new ConfigField
            {
                Label = Language.GetTextValue("Mods.KillYou3000.UI.Labels.GrowthPercentage"),
                Key = "growthPercentage",
                FieldType = ConfigFieldType.Double,
                Value = growthPercentage,
                Min = ModLimits.MinGrowthPercentage,
                Max = ModLimits.MaxGrowthPercentage,
                Step = 0.1d,
                OnChange = v => growthPercentage = (double)v
            },
            new ConfigField
            {
                Label = Language.GetTextValue("Mods.KillYou3000.UI.Labels.GrowthThreshold"),
                Key = "maxKillCount",
                FieldType = ConfigFieldType.Int,
                Value = maxKillCount,
                Min = ModLimits.MinKillThreshold,
                Max = ModLimits.MaxKillThreshold,
                Step = 10d,
                OnChange = v => maxKillCount = (int)v
            },
            new ConfigField
            {
                Label = Language.GetTextValue("Mods.KillYou3000.UI.Labels.ExplosionRadius"),
                Key = "explosionRadius",
                FieldType = ConfigFieldType.Double,
                Value = (double)explosionRadius,
                Min = ModLimits.MinExplosionRadius,
                Max = ModLimits.MaxExplosionRadius,
                Step = 16d,
                OnChange = v => explosionRadius = (float)(double)v
            }
        };
    }

    public void OnConfigChanged()
    {
        ModNetwork.SendBladeConfig(Main.LocalPlayer, this);
    }

    // ===================== 中键交互 =====================

    public void Interaction()
    {
        if (Main.keyState.IsKeyDown(Keys.LeftControl))
            LifePercentUISystem.ShowUI(this);
    }
}
