using KillYou3000.Items.Accessories;
using KillYou3000.Items.weapon;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace KillYou3000.Common.Net
{
    /// <summary>
    /// 定时把服务器权威的成长进度下发给客户端。
    /// <para />
    /// 之前只在「跨过阈值」时同步一次，客户端 tooltip 上的击杀进度会长期停在旧值。
    /// 这里每隔 <see cref="SyncInterval"/> tick 检查一次，只有真的变了才发包，避免刷屏。
    /// </summary>
    public class ItemProgressSyncSystem : ModSystem
    {
        private const int SyncInterval = 30;

        private int timer;

        public override void PostUpdateEverything()
        {
            if (Main.netMode != NetmodeID.Server) return;

            if (++timer < SyncInterval) return;
            timer = 0;

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player player = Main.player[i];
                if (player == null || !player.active) continue;

                SyncAccessories(player);
                SyncBlades(player);
            }
        }

        private static void SyncAccessories(Player player)
        {
            for (int i = 0; i < player.armor.Length; i++)
            {
                if (player.armor[i]?.ModItem is not LifePercentAccessory accessory) continue;

                if (accessory.killCounter == accessory.syncedKillCounter
                    && accessory.lifeBonus == accessory.syncedLifeBonus) continue;

                accessory.syncedKillCounter = accessory.killCounter;
                accessory.syncedLifeBonus = accessory.lifeBonus;

                ModNetwork.SendAccessoryState(player, accessory);
            }
        }

        private static void SyncBlades(Player player)
        {
            for (int i = 0; i < player.inventory.Length; i++)
            {
                if (player.inventory[i]?.ModItem is not BlinkBlade blade) continue;

                if (blade.killCounter == blade.syncedKillCounter
                    && blade.bonusDamage == blade.syncedBonusDamage) continue;

                blade.syncedKillCounter = blade.killCounter;
                blade.syncedBonusDamage = blade.bonusDamage;

                ModNetwork.SendBladeState(player, blade);
            }
        }
    }
}
