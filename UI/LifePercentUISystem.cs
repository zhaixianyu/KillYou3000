using System.Collections.Generic;
using KillYou3000.Common.Config;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace KillYou3000.UI
{
    /// <summary>
    /// 物品配置界面的挂载点。
    /// </summary>
    public class LifePercentUISystem : ModSystem
    {
        private static UserInterface configInterface;
        private static LifePercentConfigUi configUi;

        /// <summary>UI 动画需要真实的 GameTime，这里缓存 UpdateUI 传入的那一份。</summary>
        private static GameTime lastGameTime;

        public override void Load()
        {
            if (Main.dedServ) return;

            configInterface = new UserInterface();
            configUi = new LifePercentConfigUi();
            configUi.Activate();
            configInterface.SetState(null);
        }

        public override void Unload()
        {
            // 静态引用不清空的话，热重载后仍持有已卸载程序集里的对象
            configInterface = null;
            configUi = null;
            lastGameTime = null;
        }

        public override void UpdateUI(GameTime gameTime)
        {
            lastGameTime = gameTime;

            if (configInterface?.CurrentState != null)
                configInterface.Update(gameTime);
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            if (Main.dedServ) return;

            int mouseIndex = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
            if (mouseIndex == -1) return;

            layers.Insert(mouseIndex, new LegacyGameInterfaceLayer(
                "KillYou3000: Item Config",
                delegate
                {
                    if (configInterface?.CurrentState != null)
                        configInterface.Draw(Main.spriteBatch, lastGameTime ?? new GameTime());

                    return true;
                },
                InterfaceScaleType.UI));
        }

        public static void ShowUI(IConfigurableItem item)
        {
            if (Main.dedServ || configInterface == null || configUi == null || item == null) return;

            configUi.SetItem(item);
            configInterface.SetState(configUi);
            Main.playerInventory = false;
            SoundEngine.PlaySound(SoundID.MenuOpen);
        }

        public static void HideUI()
        {
            if (Main.dedServ || configInterface == null) return;

            configInterface.SetState(null);

            // 修复"保存并关闭后游戏键盘输入无效"：补回缺失的输入状态恢复步骤
            // 1) 所有输入框失焦（同时恢复它们激活时设置的 Main.blockInput / mouseInterface）
            configUi?.DeactivateAllInputs();
            // 2) 兜底恢复所有被 UI 修改的全局输入状态
            Main.blockInput = false;
            Main.player[Main.myPlayer].mouseInterface = false;
            PlayerInput.WritingText = false;
            if (Main.instance != null) Main.instance.HandleIME();
            // 3) 关闭 UI 后不再强制打开背包：原代码 playerInventory=true 会直接打开背包界面，
            //    游戏按键会被背包界面拦截，表现为"键盘输入无效"；若玩家需要背包，按 B 即可打开
            Main.playerInventory = false;
        }
    }
}
