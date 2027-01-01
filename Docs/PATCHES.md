# Infil patches

[Infil](../Plugin.cs) patches **six EFT targets and one optional Fika target**. Player clients need DynamicMaps 1.4.0 or later. A headless host can select the group spawn without either plugin.

| Target | Hook and source | Purpose |
| --- | --- | --- |
| `MatchMakerSelectionLocationScreen._Awake_b__33_0` | [Prefix](../Patches/AdvanceScreenPatches.cs) | Offer the picker on **Next**, before the Fika lobby. |
| `MatchMakerSelectionLocationScreen._Awake_b__33_2` | [Prefix](../Patches/AdvanceScreenPatches.cs) | Offer the picker on **Ready**. Fika disables this button. |
| `MatchMakerAcceptScreen.Show(IEftSession, RaidSettings, RaidSettings)` | [Postfix](../Patches/ConfirmationScreenPatch.cs) | Display the chosen area for the matching map and side. |
| `ISpawnSystem.SelectSpawnPoint` | [Postfix](../Patches/SelectSpawnPointPatch.cs) | Apply the area for a solo PMC or either side in Fika. |
| `ISpawnSystem.SelectPlayerSavageSpawn` | [Postfix](../Patches/SelectSpawnPointPatch.cs) | Run the same selection for a solo Scav. |
| `GameWorld.OnGameStarted` | [Postfix](../Patches/RaidStartedPatch.cs) | Report unused choices and clear the selection. |
| `ClientGameController.CheckSpawnTogether()` (Fika) | [Postfix](../Compat/FikaClientSpawnPatch.cs) | Override group spawning only for a joining player with a matching choice. |

On EFT 48982 the buttons invoke controller delegates directly. Recheck the listeners in `Awake` after updates. Both spawn hooks resolve the concrete methods through the `SpawnSystem` interface map.

## Selection rules

- **Picker.** [Fetch current locations](../Spawn/ServerLocations.cs) by `_Id` because variants can change after login. [Group player points](../Spawn/SpawnSpots.cs) by proximity for the selected side. Missing data, map or points leave spawning to EFT. Each request owns its [loading cover](../UI/SpawnPickerWindow.cs) so stale replies cannot close a newer cover or advance the screen.
- **Raid.** Match the local profile, [map and side](../Spawn/SpawnChoiceStore.cs). Only `Sandbox_high` and `Sandbox` share a map key. Ignore the headless group spawn, which has no profile ID.
- **Placement.** Keep EFT’s pick if it lies inside the area or none of its points exist. Otherwise prefer unblocked points for that side, falling back to the whole area. EFT’s distance and random selection helpers choose the final point.

## Verification

[`./build.ps1 -Test`](../build.ps1) runs [binding checks](../Tests/PatchTargetTests.cs) and [disposable client tests](../Tests/Invoke-ClientTests.ps1) with a [stand-in Fika controller](../Tests/FikaSpawnTests.cs).

- Check Next, Ready, Back, Escape, failed requests and MapVariants prompt order. Expect one advance per confirmation and no stale choice across sides, transits or hideout visits.
- Reopen both overlays. The picker and cover reuse two `ModalInput` nodes. Check that closing an overlay detaches its node without interrupting a replacement.
- Join human and headless Fika hosts with and without a matching choice. Verify group settings and the Labyrinth exception.
