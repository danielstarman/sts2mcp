using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace Sts2McpBridge;

[ModInitializer("Initialize")]
public static class ModEntry
{
    public static void Initialize()
    {
        var harmony = new Harmony("com.sts2mcp.bridge");
        harmony.PatchAll();

        BridgeLifecycle.Instance.Start();
    }
}
