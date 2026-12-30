![T100 turret firing two rounds over a planet’s horizon](docs/media/MSW-T100.gif)

# Modular Ship Weapons

**Build the gun below deck. Take control above it.**

*Space Engineers 2 · Prototype mod · Offline single-player Creative*

Modular Ship Weapons (MSW) turns a ship’s gun into an engineering project. Mount a turret on the hull, run a weapon spine through the deck, then fit autoloaders, magazines, coolant pumps and recoil absorbers into the space below. The turret handles its own rotation and elevation. No rotor assembly required.

That last metre of space under the deck could hold more ammunition, protect a magazine with armor or make room for cooling. You’ll feel the difference when you hold the trigger.

[Build your first gun](#build-your-first-gun) · [Take control](#take-control) · [Roadmap](#roadmap) · [Build from source](#build-from-source)

> [!WARNING]
> **Use a new, disposable offline Creative world.** MSW is an experimental prototype. Keep backups of worlds and blueprints. Earlier builds included [five retired block definitions](docs/Cleanup.md). Opening old creations with those definitions missing can remove blocks and break connections.

## One turret, three builds

The **T100** supports gauges from 25 to 100 mm. Change the gauge and barrel length in the control panel and watch the model change with them.

| Try building | Start with | Watch for |
|---|---|---|
| A close-defense autocannon | 25 mm, several loaders, tracers in the rotation | How quickly a long burst empties the magazines |
| A sustained-fire deck gun | 50 mm, powered pumps, extra magazine capacity | How the rate of fire changes when the ship loses power |
| A precision cannon | 100 mm, a long barrel, a Fire Control Computer and recoil absorption | How much lead a moving target needs and whether the ship drifts after firing |

**Try this experiment.** Put two T100s on the same ship. Give them identical barrels and ammunition, then fit extra cooling to just one. Hold each trigger through a full firing cycle. Compare the time spent shooting, cooling and reloading before deciding which design deserves the deck space.

## Build your first gun

With the prototype loaded, open the **MSW** category in the G-menu. Start with a T100, a primary spine, an autoloader and a magazine. Leave a clear firing arc and room for a conveyor behind the loader.

```mermaid
flowchart TD
    Head["T100 turret"] --- Spine["Primary spine"]
    Head --- Ring["Ring upgrades"]
    Spine --- Loader["Autoloader"]
    Loader --- Mag["Side-mounted magazine"]
    Cargo["Ship conveyor"] --> Loader
    Spine --- Branch["Secondary spine"]
    Branch --- Pump["Coolant pump"]
```

*The diagram shows connections. The branch, pump and upgrades are optional for a first test.*

1. **Mount the turret.** Put the firing piece above deck and connect its underside to the primary spine.
2. **Fit the loader.** Seat its clamp on a compatible spine face. Connect the opposite end to your ship’s conveyor system.
3. **Add ammunition storage.** Fit a magazine to one of the loader’s four sides. Stack additional magazines for longer bursts. Supply MSW ammunition through the loader.
4. **Check the inspector.** Confirm that the turret recognizes the loader and magazine and that rounds are ready. If something is missing, check the mating faces and orientation. Two weapons cannot claim the same machinery.
5. **Take control.** Choose a gauge and firing mode. Aim at a disposable target clear of your ship and fire a short burst.

### Expand below deck

- **Need more room?** Extend the primary spine straight or run secondary spines out to the sides. A secondary spine can continue straight but cannot branch again.
- **Need faster fire?** Add supplied autoloaders. The first eight give full benefit, with diminishing returns up to 64. Extra magazines increase endurance.
- **Running hot?** Add powered coolant pumps directly to the spine. Watch electrical demand when several guns fire together.
- **Getting pushed off course?** Mount a passive recoil absorber across two consecutive spine segments, flat or on its narrow edge. A ring-mounted Recoil Damper reduces recoil generated per shot. Only the excess beyond available capacity reaches the ship.
- **Running out of upgrade slots?** The T100 has four. Choose between traverse, elevation, stabilization, reinforcement, recoil damping, barrel extension, thermal capacity and powered fire control.

## Take control

The gunner HUD puts heat and recoil beside the reticle. Watch the reticle open as the barrel heats up and tighten after a tracer. The ammo display shows how many shots remain and what the loaders are doing. Animated brackets identify nearby grids as you aim. You still aim and lead the target yourself.

| Mode | While firing | When the gun stops |
|---|---|---|
| **Burst** | Fires at the available mechanical rate. | After overheating, the gun cools fully before resuming. If rounds remain, it can fire again with a partial magazine. Running dry calls for a full reload while supply lasts. |
| **Sustained** | Uses the lower of the available mechanical and cooling limits. | When dry, the gun can resume as soon as one complete round is ready and the firing limits allow it. |

Two independent delays matter in combat. **Overheating delays cooling by two seconds.** Stopping fire for any reason starts a separate **two-second wait before magazine replenishment**. Normal time between scheduled shots doesn't count as a pause. If supply runs out, the gun can still use its loaded reserves.

### Choose your ammunition

| Round | What it does |
|---|---|
| **Armor Piercing** | Carries remaining damage through destroyed blocks. Aim for machinery behind the armor. |
| **High Explosive** | Detonates on impact. Intact armor can shield equipment behind it. |
| **Tracer** | Leaves a visible trail and reduces dispersion by 30% for subsequent shots from that gun for half a second. Another tracer refreshes the bonus. |

Longer barrels improve accuracy. Larger gauges hit harder but travel more slowly, so leave more lead against crossing targets. The gun will block a shot into its own grid. Loaded magazines can explode when destroyed, so consider what sits beside them.

## Roadmap

| Status | Milestone | Scope |
|---|---|---|
| Implemented | Modular construction and control | Custom blocks, independent turrets, adjustable barrels, upgrades, conveyors and inspectors |
| Implemented | 3A–3B · Combat | Ammunition, firing cycles, projectiles, damage, penetration, explosions and dispersion |
| Implemented | 3C.1 · Recoil and gunner HUD | Physical recoil, absorbers, barrel motion, animated instruments and grid identification |
| In progress | 3C.2 · Visual effects | Telescoping front barrel, thin-tube heat glow, overheat exhaust, muzzle effects and AP entry and exit effects |
| Next | 3C.3 · Weapon audio | Original gun reports, positional autoloader sounds and quieter gunner feedback. Vanilla impacts and explosions |
| Planned | 3D · Combat balance | Compare damage, endurance and resource costs against vanilla weapons |
| Planned | 4A · Fire control | Automatic targeting and target leading |
| Planned | 4B · Advanced cooling | Shared heat pipes and external radiators |

Further ideas include additional turret housings, loader sizes and behaviors, extended-range ammunition and ricochets. Roadmap priorities may change with playtesting.

## Build from source

The full prototype targets Windows with a local Steam installation of Space Engineers 2. Have the .NET 8 and 9 SDKs available. Some verification scripts require PowerShell 7.5 or newer. MSW uses the prototype workflow without a companion data mod.

Close the game and run each command separately from the solution root.

```powershell
dotnet build ModularShipWeapons.sln -c Debug
dotnet test ModularShipWeapons.sln -c Debug --no-build
```

For a development launch, use the repository’s MSW build and deployment helper with the standard gameplay flags. Check the deployed build at the main menu before creating a fresh offline Creative world. See the [verification guide](docs/Verification.md) for deployment checks and the live test sequence.

To run the independent C# tests without installing the game, use the .NET 8 SDK.

```powershell
dotnet test MSW.Tests/MSW.Tests.csproj
```

## Contributing and playtesting

Found a problem? Include your game and mod versions, the gauge and firing mode, a screenshot of the spine layout and the steps that reproduce it. For performance issues, include the grid size and number of active weapons. Remove private information from logs before sharing.

- [Adding content](docs/AddingContent.md) covers the component catalog, asset layout and registering new blocks.
- [Verification](docs/Verification.md) covers builds, regression tests, packaging and in-game checks.
- [Cleanup and compatibility](docs/Cleanup.md) lists retired blocks and their saved identities.

*MSW is an independent community project inspired by the modular weapon building in From the Depths. It is not an official Keen Software House release.*
