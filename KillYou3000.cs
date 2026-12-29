using System.IO;
using KillYou3000.Common.Net;
using KillYou3000.Common.Summoning;
using Terraria.ModLoader;

namespace KillYou3000
{
    // https://github.com/tModLoader/tModLoader/wiki/Basic-tModLoader-Modding-Guide#mod-skeleton-contents
    public class KillYou3000 : Mod
    {
        public static KillYou3000 Instance { get; private set; }

        public override void Load()
        {
            Instance = this;
            Logger.Info("要你命3000 Mod已加载！");
        }

        public override void Unload()
        {
            // 静态引用必须清空，否则热重载后会指向已卸载的程序集
            Instance = null;
            PalicoCompanionIntegration.Unload();
            SummonWielderRegistry.Unload();
            Logger.Info("要你命3000 Mod已卸载！");
        }

        public override void PostSetupContent()
        {
            // 可选软兼容：Palico Companion 存在时注册一个反射适配器，不建立编译期依赖。
            PalicoCompanionIntegration.Load();
            Logger.Info("Mod内容加载完成！");
        }

        public override void HandlePacket(BinaryReader reader, int whoAmI)
        {
            // 协议定义与全部合法性校验都在 ModNetwork 中
            ModNetwork.HandlePacket(reader, whoAmI);
        }
    }
}
