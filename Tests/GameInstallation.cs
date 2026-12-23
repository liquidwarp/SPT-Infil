using System.Runtime.Loader;
using NUnit.Framework;

namespace Liquidwarp.Infil.Tests;

[SetUpFixture]
public sealed class GameInstallation
{
    internal static string Root => AppContext.GetData("SPTPath") as string;

    [OneTimeSetUp]
    public void ResolveGameReferences()
    {
        if (Root == null)
            return; // Running inside Unity.
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            foreach (var folder in new[] { "interop", "core", @"plugins\sptushonka" })
            {
                var path = Path.Combine(Root, "BepInEx", folder, name.Name + ".dll");
                if (File.Exists(path))
                    return context.LoadFromAssemblyPath(path);
            }
            return null;
        };
    }
}
