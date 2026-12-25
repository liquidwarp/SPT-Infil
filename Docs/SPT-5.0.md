# Infil on SPT 5.0

This branch targets EFT 48982 and DynamicMaps 1.4.0 or later. The port started from Infil 2.3.0 (`586234c`). The test installation used SPT server `6f2bddd`, client modules `4b9b046` and DynamicMaps `9a036ea`.

## Build and test

Set `SPTPath` in `SPT.5.0.local.props` above the checkout or pass `-SPTPath` to the build script. The selected installation needs generated interop assemblies and DynamicMaps. Use PowerShell on Windows with the .NET 10 SDK.

- `./build.ps1` builds the client plugin and checks that optional dependencies stay out of class layouts.
- `./build.ps1 -Test` also runs offline tests for server data, clustering, choice tracking and patch signatures.
- `./build.ps1 -TestClient` runs both suites. It starts a hidden copy of the Unity client under `obj` with synthetic scene objects. It copies no server profiles. Successful runs remove the copy. Failed runs retain `infil-tests.txt`, the logs and the test client locally for diagnosis.
- `./build.ps1 -InstallMod` installs the plugin into the selected game. No server component is required.

The disposable client has no server or full set of graphics resources. SPT can log bundle manifest requests without a backend URL, and Unity can report missing cloud resources. Inspect any Infil initialization, native callback or test failure. The tests exercise the installed interop methods and synthetic input events. They cannot establish how the picker looks on screen.

## Where to intercept the game

| Purpose | Target on EFT 48982 | Evidence and action |
| --- | --- | --- |
| Next | `MatchMakerSelectionLocationScreen._Awake_b__33_0()` | The accept button listener at RVA `0x1817820` invokes the controller delegate directly. |
| Ready | `MatchMakerSelectionLocationScreen._Awake_b__33_2()` | The ready button listener at RVA `0x18178D0` invokes a different delegate directly. |
| Confirmation | `MatchMakerAcceptScreen.Show(IEftSession, RaidSettings, RaidSettings)` | The three-argument overload still exposes `raidSettings` and the screen has `_locationName`. |
| PMC and Fika | `SpawnSystem` implementation of `ISpawnSystem.SelectSpawnPoint` | Local player creation calls interface slot 1 at RVA `0x2D81E02` with the profile side and ID. |
| Solo Scav | `SpawnSystem` implementation of `ISpawnSystem.SelectPlayerSavageSpawn` | The Savage branch calls slot 2 at RVA `0x2D81EF4`. It supplies the profile ID and omits the side argument. Pass `EPlayerSide.Savage` to the shared selection logic. |
| Clear choice | `GameWorld.OnGameStarted()` | The virtual method resolves. Check that it fires after selection, including when the picker is skipped. |

The old `ShowNextScreen` and `ShowReadyScreen` targets have shared native bodies. Both button listeners bypass them. The `ModulePatch` prefixes on the concrete listeners read `ScreenController` and resume through `OnShowNextScreenField` or `OnShowReadyScreenField` once. Check the listener assignments in `Awake` again after an EFT update. The generated names can change.

Infil resolves both spawn targets with `GetInterfaceMap` on `SpawnSystem`. Keep the player category, local profile, location and side guards. Compare live objects by native identity when excluding the player and retaining EFT's pick. Convert candidate points and other players to native lists before using EFT's distance and random selection helpers.

## Implementation notes

- Keep the fresh `/client/locations` request. The server keys the response by each location’s `_Id`. Infil reads the selected map with managed JSON on a worker, then resumes on Unity’s main thread. The game’s cached location supplies the displayed name.
- Each request has its own loading cover. A late reply after unload or a newer request cannot open a picker or close the newer cover. Unloading also releases the generated marker sprites and textures.
- DynamicMaps 1.4 creates SVG child images during `LateUpdate`. A `CanvasGroup` on each non-default layer applies the same transparency to those children and to raster maps.

## Fika 5.0

Checked the `dev-5.0` sources for Fika.Core `53b92bb4`, Headless `8dea496` and Server `ca15322`.

- Fika disables Ready on the location screen. Use Next to open the picker. Fika attaches its lobby controls on the subsequent confirmation screen.
- A human host uses `SelectSpawnPoint` for both PMCs and Scavs. Joining players receive the host’s group setting. A matching personal choice makes `ClientGameController.CheckSpawnTogether()` return false so Fika runs the local selector. Without a matching choice, Fika keeps its own decision, including the Labyrinth exception.
- The headless host supplies a null profile ID for its group spawn. Infil ignores this call. Install Infil and DynamicMaps on the players’ clients. The headless host needs neither for spawn selection. If the server enforces a mod list, allow both client plugins.
- A separate disposable test loaded the controller compiled from Fika.Core source with a test plugin standing in for Fika startup. The real group check passed seven cases with `IsHeadlessGame` both false and true. The normal `-TestClient` suite uses a stand-in controller and needs no Fika installation.

## Checks before release

1. In a rendered client, exercise Next and Ready, Back, Escape, default spawn, reopening, confirmation text and a failed location fetch. Verify each advance happens once. Test a PMC and a Scav on Factory, then a second raid, a transit and a hideout visit.
2. Check map selection against the actual raid ID. All three stock `Terminal_ui` PMC points lie outside the Terminal bounds, while all five `Terminal` points fall inside. Verify which location reaches the picker before mapping IDs. Icebreaker’s two PMC points form one area at the current spread. Missing maps such as `laboratory_dark` and `Sandbox_start` should keep default spawns.
3. In a networked Fika raid, verify a human host and a joining player with and without a personal choice. Repeat with a headless host. Recheck prompt order with a compatible MapVariants build.
