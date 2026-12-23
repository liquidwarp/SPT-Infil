using System.Reflection;
using System.Runtime.CompilerServices;
using Il2CppInterop.Common;
using Liquidwarp.Infil.Patches;
using NUnit.Framework;
using SPTushonka.Reflection.Patching;

namespace Liquidwarp.Infil.Tests;

public class PatchTargetTests
{
    [TestCase(typeof(AdvanceScreenPatch), "MatchMakerSelectionLocationScreen", "_Awake_b__33_0")]
    [TestCase(typeof(ReadyScreenPatch), "MatchMakerSelectionLocationScreen", "_Awake_b__33_2")]
    [TestCase(typeof(ConfirmationScreenPatch), "MatchMakerAcceptScreen", "Show", "IEftSession", "RaidSettings", "RaidSettings")]
    [TestCase(typeof(RaidStartedPatch), "GameWorld", "OnGameStarted")]
    [TestCase(typeof(SelectSpawnPointPatch), "SpawnSystem", "EFT.Game.Spawning.ISpawnSystem.SelectSpawnPoint",
        "ESpawnCategory", "EPlayerSide", "String", "String", "IPlayer", "String", "String")]
    [TestCase(typeof(SelectScavSpawnPatch), "SpawnSystem", "EFT.Game.Spawning.ISpawnSystem.SelectPlayerSavageSpawn",
        "ESpawnCategory", "String", "String", "IPlayer", "String", "String")]
    public void BindsNativeMethod(Type patch, string declaringType, string name, params string[] parameters)
    {
        // The base constructor initializes Harmony, which requires a live IL2CPP domain.
        var instance = RuntimeHelpers.GetUninitializedObject(patch);
        var target = (MethodInfo)patch.GetMethod("GetTargetMethod", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(instance, null);
        Assert.That(target.DeclaringType.Name, Is.EqualTo(declaringType));
        Assert.That(target.Name, Is.EqualTo(name));
        Assert.That(target.GetParameters().Select(p => p.ParameterType.Name), Is.EqualTo(parameters));
        Assert.That(target.ContainsGenericParameters, Is.False);
        Assert.That(Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(target), Is.Not.Null);
        Assert.That(patch.IsDefined(typeof(IgnoreAutoPatchAttribute)), Is.False);

        var hook = patch.GetMethod("Prefix") ?? patch.GetMethod("Postfix");
        foreach (var arg in hook.GetParameters())
        {
            var expected = arg.Name switch
            {
                "__instance" => target.DeclaringType,
                "__result" => target.ReturnType.MakeByRefType(),
                "__runOriginal" => typeof(bool),
                _ => target.GetParameters().Single(p => p.Name == arg.Name).ParameterType,
            };
            Assert.That(arg.ParameterType, Is.EqualTo(expected), arg.Name);
        }
    }

    [Test]
    public void FikaRequiresExplicitActivation() =>
        Assert.That(typeof(Compat.FikaClientSpawnPatch).IsDefined(typeof(IgnoreAutoPatchAttribute)), Is.True);
}
