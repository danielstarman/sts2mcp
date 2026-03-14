using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace Sts2McpBridge;

[ModInitializer("Initialize")]
public static class ModEntry
{
    internal static string? HarmonyStatus;

    public static void Initialize()
    {
        var harmony = new Harmony("com.sts2mcp.bridge");

        try
        {
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            int count = 0;
            var names = new List<string>();
            foreach (var method in harmony.GetPatchedMethods())
            {
                count++;
                names.Add($"{method.DeclaringType?.Name}.{method.Name}");
            }
            HarmonyStatus = $"Patched {count}: {string.Join(", ", names)}";
        }
        catch (Exception ex)
        {
            HarmonyStatus = $"PatchAll FAILED: {ex.Message}";
        }

        BridgeLifecycle.Instance.Start();
    }
}
