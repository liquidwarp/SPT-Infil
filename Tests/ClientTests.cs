using BepInEx;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.Settings;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.Runtime;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using UnityEngine;

namespace Liquidwarp.Infil.Tests;

// Only loaded in the disposable client. Run synchronously on Unity's main thread.
[BepInPlugin("net.liquidwarp.infil.tests", "Infil client tests", "1.0.0")]
[BepInDependency("net.liquidwarp.infil")]
public class ClientTests : BasePlugin, ITestListener
{
    private static string Report => Path.Combine(BepInEx.Paths.GameRootPath, "infil-tests.txt");

    public override void Load()
    {
        if (!Environment.GetCommandLineArgs().Contains("-infil-tests"))
            return;

        try
        {
            // The reduced scene has no bundled TMP defaults.
            TMPro.TMP_Settings.s_Instance = ScriptableObject.CreateInstance<TMPro.TMP_Settings>();
            AppEnvironment.Config = new ApplicationConfig();
            EFTHardSettings._instance = ScriptableObject.CreateInstance<EFTHardSettings>();
            var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
            runner.Load(typeof(ClientTests).Assembly, new Dictionary<string, object>
            {
                [NUnit.FrameworkPackageSettings.NumberOfTestWorkers] = 0,
                [NUnit.FrameworkPackageSettings.SynchronousEvents] = true,
                [NUnit.FrameworkPackageSettings.RunOnMainThread] = true,
            });
            var filter = TestFilter.FromXml("<filter><cat>Client</cat></filter>");
            File.AppendAllText(Report, $"Selected {runner.CountTestCases(filter)} of {runner.LoadedTest.TestCaseCount} tests on thread {Environment.CurrentManagedThreadId}\n");
            var result = runner.Run(this, filter);
            File.AppendAllText(Report, $"{result.PassCount} passed, {result.FailCount} failed\n");
            File.AppendAllText(Report, result.PassCount > 0 && result.ResultState.Status == TestStatus.Passed ? "COMPLETE\n" : "FAILED\n");
        }
        catch (Exception ex)
        {
            File.AppendAllText(Report, $"{ex}\nFAILED\n");
        }
    }

    public void TestStarted(ITest test) => File.AppendAllText(Report, $"Starting {test.Name} on {Environment.CurrentManagedThreadId}\n");
    public void TestOutput(TestOutput output) { }
    public void SendMessage(TestMessage message) { }

    public void TestFinished(ITestResult result)
    {
        if (!result.Test.IsSuite || result.ResultState.Status != TestStatus.Passed)
            File.AppendAllText(Report, $"{result.ResultState} {result.Name}\n{result.Message}\n{result.StackTrace}\n");
    }

    internal static T Bare<T>() where T : Il2CppObjectBase =>
        Il2CppObjectPool.Get<T>(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<T>.NativeClassPtr));

    internal static T Component<T>() where T : Component
    {
        SPTushonka.Reflection.Il2Cpp.MainThread.VerifyAccess();
        var root = new GameObject("Infil test");
        root.SetActive(false);
        return root.AddComponent<T>();
    }
}
