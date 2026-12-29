using System;
using System.Collections.Generic;
using KillYou3000.Common;
using KillYou3000.Common.Config;
using KillYou3000.Common.IO;
using KillYou3000.Common.ModSystems;
using KillYou3000.Common.Net;
using KillYou3000.MyInterface.MyItem;
using KillYou3000.Players;
using KillYou3000.UI;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace KillYou3000.Items.Accessories
{
    public class LifePercentAccessory : ModItem, IMiddleClickToInteractWithItems, IConfigurableItem
    {
        // ===== 存档字段 =====
        public int killCounter;
        public int lifeBonus;
        public int maxKillCount = 100;
        public double damagePercentage = 1d;
        public double revertPercentage = 1d;
        public bool isStateActive = true;
        public bool lighting = true;

        // ===== 非存档字段：仅用于「同步快照」判断是否需要发包 =====
        internal int syncedKillCounter;
        internal int syncedLifeBonus;

        public override void SetDefaults()
        {
            Item.width = 28;
            Item.height = 28;
            Item.accessory = true;
            Item.rare = ItemRarityID.Purple;
            Item.value = Item.sellPrice(0, 10, 0, 0);
        }

        public override void SaveData(TagCompound tag)
        {
            tag["killCounter"] = killCounter;
            tag["lifeBonus"] = lifeBonus;
            tag["isStateActive"] = isStateActive;
            tag["lighting"] = lighting;
            tag["maxKillCount"] = maxKillCount;
            tag["damagePercentage"] = damagePercentage;
            tag["revertPercentage"] = revertPercentage;
        }

        public override void LoadData(TagCompound tag)
        {
            // 旧版本存档里可能没有这些键：直接用 GetInt 会得到 0，
            // 那会让 maxKillCount 变成 0（每杀一只怪都触发成长）。必须给出默认值并夹取。
            killCounter = Math.Clamp(TagSafe.GetInt(tag, "killCounter", 0), 0, ModLimits.MaxKillCounter);
            lifeBonus = Math.Clamp(TagSafe.GetInt(tag, "lifeBonus", 0), 0, ModLimits.MaxLifeBonus);

            isStateActive = TagSafe.GetBool(tag, "isStateActive", true);
            lighting = TagSafe.GetBool(tag, "lighting", true);

            maxKillCount = Math.Clamp(
                TagSafe.GetInt(tag, "maxKillCount", 100), ModLimits.MinKillThreshold, ModLimits.MaxKillThreshold);
            damagePercentage = ModLimits.ClampFinite(
                TagSafe.GetDouble(tag, "damagePercentage", 1d), ModLimits.MinDamagePercentage, ModLimits.MaxDamagePercentage);
            revertPercentage = ModLimits.ClampFinite(
                TagSafe.GetDouble(tag, "revertPercentage", 1d), ModLimits.MinRevertPercentage, ModLimits.MaxRevertPercentage);
        }

        public override void ModifyTooltips(List<TooltipLine> tooltips)
        {
            string onOff = isStateActive
                ? Language.GetTextValue("Mods.KillYou3000.UI.ToggleOn")
                : Language.GetTextValue("Mods.KillYou3000.UI.ToggleOff");

            LifePercentPlayer modPlayer = Main.LocalPlayer.GetModPlayer<LifePercentPlayer>();

            foreach (TooltipLine line in tooltips)
            {
                if (line.Text.Contains("{0}")) line.Text = line.Text.Replace("{0}", killCounter.ToString());
                if (line.Text.Contains("{1}")) line.Text = line.Text.Replace("{1}", lifeBonus.ToString());
                if (line.Text.Contains("{2}")) line.Text = line.Text.Replace("{2}", onOff);
                if (line.Text.Contains("{3}")) line.Text = line.Text.Replace("{3}", KeyBindSystem.ItemInteractions.DisplayName.Value);
                if (line.Text.Contains("{n0}")) line.Text = line.Text.Replace("{n0}", damagePercentage.ToString("0.##"));
                if (line.Text.Contains("{n1}")) line.Text = line.Text.Replace("{n1}", (damagePercentage / 10d).ToString("0.###"));
                if (line.Text.Contains("{n2}")) line.Text = line.Text.Replace("{n2}", revertPercentage.ToString("0.##"));
                if (line.Text.Contains("{n3}")) line.Text = line.Text.Replace("{n3}", maxKillCount.ToString());
                if (line.Text.Contains("{b0}")) line.Text = line.Text.Replace("{b0}", ((int)modPlayer.barrierLife).ToString());
                if (line.Text.Contains("{b1}")) line.Text = line.Text.Replace("{b1}", ((int)modPlayer.barrierMaxLife).ToString());
            }
        }

        public override void UpdateAccessory(Player player, bool hideVisual)
        {
            LifePercentPlayer modPlayer = player.GetModPlayer<LifePercentPlayer>();

            if (!modPlayer.equippedAccessories.Contains(this))
                modPlayer.equippedAccessories.Add(this);

            if (lighting) modPlayer.hasGlowAccessory = true;

            // 生命加成：夹取上限，避免 statLifeMax2 / maxMinions 溢出
            int appliedBonus = Math.Clamp(lifeBonus, 0, ModLimits.MaxLifeBonus);
            player.statLifeMax2 += appliedBonus;
            player.maxMinions += Math.Clamp(appliedBonus / 1000, 0, ModLimits.MaxMinionsFromAccessory);

            // 屏障：上限 = 最大生命值的 20%
            modPlayer.hasBarrierAccessory = true;
            modPlayer.barrierMaxLife = Math.Max(
                modPlayer.barrierMaxLife, player.statLifeMax2 * ModLimits.BarrierMaxLifePercent);

            if (modPlayer.barrierLife >= modPlayer.barrierMaxLife * 0.5f)
                player.noKnockback = true;
        }

        public override void AddRecipes()
        {
            CreateRecipe().AddIngredient(ItemID.LifeCrystal, 5).Register();
        }

        // ===================== 中键交互 =====================

        public void Interaction()
        {
            // Ctrl + 中键：打开配置面板
            if (Main.keyState.IsKeyDown(Keys.LeftControl))
            {
                LifePercentUISystem.ShowUI(this);
                return;
            }

            // Shift + 中键：切换仆从发光
            if (Main.keyState.IsKeyDown(Keys.LeftShift))
            {
                lighting = !lighting;
                ModNetwork.SendAccessoryToggle(Main.LocalPlayer, this);
                return;
            }

            // 中键：切换最大生命值成长
            isStateActive = !isStateActive;
            ModNetwork.SendAccessoryToggle(Main.LocalPlayer, this);
        }

        // ===================== IConfigurableItem =====================

        public string ConfigTitle => Language.GetTextValue("Mods.KillYou3000.UI.ItemConfigTitles.LifePercentAccessory");

        public List<ConfigField> GetConfigFields()
        {
            return new List<ConfigField>
            {
                new ConfigField
                {
                    Label = Language.GetTextValue("Mods.KillYou3000.UI.Labels.DamagePercentage"),
                    Key = "damagePercentage",
                    FieldType = ConfigFieldType.Double,
                    Value = damagePercentage,
                    Min = ModLimits.MinDamagePercentage,
                    Max = ModLimits.MaxDamagePercentage,
                    Step = 0.1d,
                    OnChange = v => damagePercentage = (double)v
                },
                new ConfigField
                {
                    Label = Language.GetTextValue("Mods.KillYou3000.UI.Labels.RevertPercentage"),
                    Key = "revertPercentage",
                    FieldType = ConfigFieldType.Double,
                    Value = revertPercentage,
                    Min = ModLimits.MinRevertPercentage,
                    Max = ModLimits.MaxRevertPercentage,
                    Step = 0.1d,
                    OnChange = v => revertPercentage = (double)v
                },
                new ConfigField
                {
                    Label = Language.GetTextValue("Mods.KillYou3000.UI.Labels.MaxKillCount"),
                    Key = "maxKillCount",
                    FieldType = ConfigFieldType.Int,
                    Value = maxKillCount,
                    Min = ModLimits.MinKillThreshold,
                    Max = ModLimits.MaxKillThreshold,
                    Step = 10d,
                    OnChange = v => maxKillCount = (int)v
                }
            };
        }

        public void OnConfigChanged()
        {
            ModNetwork.SendAccessoryConfig(Main.LocalPlayer, this);
        }
    }
}
