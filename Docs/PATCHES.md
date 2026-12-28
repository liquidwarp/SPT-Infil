# Infil patches

[Infil](../Plugin.cs) enables **six EFT patches** and **one optional Fika patch**. Install Infil and DynamicMaps 1.4.0 or later on player clients. Neither plugin is required on a headless host for spawn selection. Allow both if the server enforces a mod list.

## Patch targets

| Target | Hook | Purpose |
| --- | --- | --- |
| [`MatchMakerSelectionLocationScreen._Awake_b__33_0`](../Patches/AdvanceScreenPatches.cs) | Prefix | Offer the picker on **Next**. Fika uses this path before showing its lobby controls. |
| [`MatchMakerSelectionLocationScreen._Awake_b__33_2`](../Patches/AdvanceScreenPatches.cs) | Prefix | Offer the picker on **Ready**. Fika disables this button. |
| [`MatchMakerAcceptScreen.Show(IEftSession, RaidSettings, RaidSettings)`](../Patches/ConfirmationScreenPatch.cs) | Postfix | Show the chosen area below the location name only for the matching map and side. |
| [`ISpawnSystem.SelectSpawnPoint`](../Patches/SelectSpawnPointPatch.cs) | Postfix | Apply the area for a solo PMC or either side in Fika. Ignore the headless group spawn, which has no profile ID. |
| [`ISpawnSystem.SelectPlayerSavageSpawn`](../Patches/SelectSpawnPointPatch.cs) | Postfix | Pass `EPlayerSide.Savage` to the same selector for a solo Scav. |
| [`GameWorld.OnGameStarted`](../Patches/RaidStartedPatch.cs) | Postfix | Report an unused choice and clear it for the next raid. |
| [`ClientGameController.CheckSpawnTogether`](../Compat/FikaClientSpawnPatch.cs) (Fika) | Postfix | Let a joining player with a matching choice spawn separately. Otherwise preserve Fika’s decision. |

On EFT 48982, both button listeners call controller delegates directly, bypassing `ShowNextScreen` and `ShowReadyScreen`. Recheck the listener assignments in `Awake` after updates. Resolve both spawn methods through the interface map on `SpawnSystem`.

## Picker and spawn selection

- [Fetch fresh locations](../Spawn/ServerLocations.cs) by `_Id` because a map variant can change after login. Each request owns its loading cover. A stale reply must never advance the screen or close a newer cover. If data, map or spawn points are unavailable, continue once with EFT’s default spawn.
- [Match the choice](../Spawn/SpawnChoiceStore.cs) to the raid location and side. Only change player spawns for the local profile. Keep EFT’s pick if it falls in the chosen area or none of the chosen points exist. Otherwise prefer unblocked points for that side and use EFT’s distance and random selection helpers. If none qualify, use the whole area.
- [Picker lifetime](../UI/SpawnPickerWindow.cs). Interop retains injected `InputNode` subclasses. Reuse one input node for the picker and one for the loading cover across scene changes. Each request still creates its own cover canvas so late replies can identify their owner. Closing the picker clears callbacks, location, controls and markers immediately. Canvas destruction detaches and deactivates its input node after dispatch, unless a replacement already owns it. Plugin unload detaches the nodes and destroys their GameObjects.
- [MarkerPixels](../UI/MarkerPixels.cs) fills native buffers for the two cached sprites. Unload releases the sprites and textures. A `CanvasGroup` on each non-default layer also dims SVG children that DynamicMaps creates during `LateUpdate`.

## Verification

Run [`./build.ps1 -Test`](../build.ps1) for offline checks followed by a [disposable Unity client](../Tests/Invoke-ClientTests.ps1) that checks native calls, texture uploads and picker lifetime. It uses a stand-in Fika controller.

- **Menus and raids.** Manually check Next, Ready, Back, Escape, reopening, confirmation text and failed requests. Verify one advance per choice and no stale selection across PMC and Scav raids, transits or hideout visits. After both overlays have appeared, repeated openings should leave two `ModalInput` instances in HitchScope across menu snapshots. Check that closed picker and cover components disappear after collections.
- **Maps.** Verify the actual raid ID before aliasing Terminal. The three stock `Terminal_ui` PMC points fall outside the map bounds and the five `Terminal` points fall inside. Check default spawns on missing maps and prompt order with MapVariants.
- **Fika.** Test joining human and headless hosts with and without a personal choice. Verify that an unmatched choice preserves the host’s group setting and Fika’s Labyrinth exception.
