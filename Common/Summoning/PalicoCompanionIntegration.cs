using System;
using System.Reflection;
using Terraria;
using Terraria.ModLoader;

namespace KillYou3000.Common.Summoning;

/// <summary>
/// 可选的 Palico Companion（呆猫）软兼容：不对该 mod 建立编译期引用。
/// 它的弹幕用 GlobalProjectile 标签保存独立的 Player Actor；联机同步后
/// KillYou3000 自己的来源链拿不到 Actor 时，通过反射读取这个标签恢复持有者。
/// </summary>
internal static class PalicoCompanionIntegration
{
    private static SummonWielderAdapter adapter;

    public static void Load()
    {
        if (adapter != null || !ModLoader.TryGetMod("PalicoCompanion", out Mod palicoMod)) return;
        if (palicoMod.Code == null) return;

        try
        {
            Type ownedShotType = palicoMod.Code.GetType("PalicoCompanion.Systems.CompanionOwnedShot");
            MethodInfo ofMethod = ownedShotType?.GetMethod(
                "Of",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(Projectile) },
                null);
            FieldInfo actorField = ofMethod?.ReturnType.GetField("Actor", BindingFlags.Public | BindingFlags.Instance);
            if (ofMethod == null || actorField == null) return;

            adapter = new PalicoAdapter(ofMethod, actorField);
            SummonWielderRegistry.Register(adapter);
        }
        catch (Exception)
        {
            adapter = null;
        }
    }

    public static void Unload()
    {
        if (adapter != null)
        {
            SummonWielderRegistry.Unregister(adapter);
            adapter = null;
        }
    }

    private sealed class PalicoAdapter : SummonWielderAdapter
    {
        private readonly MethodInfo ofMethod;
        private readonly FieldInfo actorField;

        public PalicoAdapter(MethodInfo ofMethod, FieldInfo actorField)
        {
            this.ofMethod = ofMethod;
            this.actorField = actorField;
        }

        public override bool TryResolveProjectile(Projectile projectile, out SummonWielder wielder)
        {
            wielder = null;
            if (projectile == null) return false;

            try
            {
                object context = ofMethod.Invoke(null, new object[] { projectile });
                if (context == null || !(actorField.GetValue(context) is Player actor)) return false;

                wielder = SummonWielder.FromPlayer(actor);
                return wielder != null;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
