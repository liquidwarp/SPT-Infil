using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Liquidwarp.Infil.Compat;
using Liquidwarp.Infil.Patches;
using Liquidwarp.Infil.UI;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;

namespace Liquidwarp.Infil;

// Keep optional dependencies out of class layouts, including compiler-generated
// closures and async state. check-load-safety.ps1 checks the compiled assembly.
[BepInPlugin(MyModInfo.MOD_GUID, MyModInfo.MOD_NAME, MyModInfo.MOD_VERSION)]
[BepInDependency("com.sptushonka.custom", MyModInfo.CLIENT_SPT_VERSION)]
[BepInDependency(FikaCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.lennoxp90.mapvariants", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.mpstark.dynamicmaps", ">=" + MyModInfo.DYNAMIC_MAPS_VERSION)]
public class Plugin : BasePlugin
{
    public static ManualLogSource LogSource;
    private PatchManager _patches;
    private ModulePatch _fika;

    public override void Load()
    {
        LogSource = Log;
        MainThread.Install(this);
        _patches = new PatchManager(this, autoPatch: true);
        _patches.EnablePatches();

        try
        {
            if (FikaClientSpawnPatch.Create() is { } patch)
            {
                _patches.EnablePatch(patch);
                _fika = patch;
                FikaClientSpawnPatch.Enabled = true;
            }
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Could not enable Fika group spawn support: {ex}");
        }
    }

    public override bool Unload()
    {
        if (_fika != null)
        {
            _patches.DisablePatch(_fika);
            FikaClientSpawnPatch.Enabled = false;
        }
        _patches.DisablePatches();
        SpawnPickerWindow.CloseOpen();
        SpawnPickerWindow.CloseCover();
        ConfirmationScreenPatch.RemoveText();
        Spawn.SpawnChoiceStore.Clear();
        return true;
    }
}
