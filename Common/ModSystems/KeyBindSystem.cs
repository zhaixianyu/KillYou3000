using Terraria.ModLoader;

namespace KillYou3000.Common.ModSystems;

public class KeyBindSystem : ModSystem
{
    /// <summary>物品交互键（默认鼠标中键）。与 Ctrl/Shift 组合使用。</summary>
    public static ModKeybind ItemInteractions { get; private set; }

    public override void Load()
    {
        ItemInteractions = KeybindLoader.RegisterKeybind(Mod, "ItemInteractions", "Mouse3");
    }

    public override void Unload()
    {
        ItemInteractions = null;
    }
}
