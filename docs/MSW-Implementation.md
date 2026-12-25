# Modular Ship Weapons | Implementation brief for local Codex

Use alongside MSW-Design.docx. Work in the existing Windows plugin repository. Preserve its working startup path, SDK, solution conventions and local changes. Read AGENTS.md and Keen’s PrototypeEngineers instructions first. Follow their restrictions on game code. Keep proprietary material out of commits and reports. Do not publish.

## First task to give Codex

> Implement milestone 1 only. Inspect the existing plugin, identify its entry point and record a clean build or baseline failure. Add the pure C# port resolver and automated fixtures below using the repository’s test framework. Run them, then show the resolved component counts in a read-only debug log if a verified game adapter exists. Keep a synthetic fixture if it does not. Report changed files, test counts, the game build if known and the first unverified integration point. Do not create a second plugin, introduce damage or change existing worlds.

## 1  Resolve a weapon without SE2 dependencies

The suggested names below belong to our code. They make no assumptions about Keen’s API. Keep the core in a separate library or an isolated namespace. Ensure the plugin project does not compile test files through default wildcards.

| Type | Contract |
|---|---|
| PartDef | Stable type key, occupied local cells, typed ports, allowed gauge class, base stats and display model key. Validate definitions on load. |
| PortDef | Local integer cell, outward unit normal, role, connector family and optional key direction for asymmetric sockets. |
| PlacedPart | Grid identity, unique instance ID, definition key, transform, functional state. Inventory stays outside geometry. |
| WeaponGraph | Immutable root, active IDs, ordered spine runs, linked magazines per loader, upgrades and diagnostics containing part ID and port ID. |
| WeaponState | Version, head ID, gauge, selected ammo, heat, cycle progress, aim and magazine-owned typed remainders. Persist state separately from the graph. |
| WeaponStats | Pure calculation from graph, definitions, supply and power snapshot. Include limiting reason and rejected part IDs. |
| Game adapters | Translate observed blocks, time, inventory, impacts, aim and saves into core inputs. Return commands through a single authoritative simulation owner. |

### Coordinates

Use one 25 cm cell per integer step. Local +X is right, +Y up, +Z rear. The fixed weapon fires along −Z. The example definitions use one anchor cell per port. A public model can span more cells. Index every occupied cell for overlap checks. For a centered socket on an even-width face use a full patch or doubled center coordinates in production. The fixture deliberately uses the lower central cell. For larger sockets check the transformed footprint and key direction as well.

For cell c, orientation R and translated local zero t, compute world cell R*c+t and normal R*n. Use signed axis permutations with determinant +1. Two ports match only on the same grid when B.cell equals A.cell + A.normal and B.normal equals −A.normal. Require complementary roles and compatible connector families. No proximity tolerance. For asymmetric ports require compatible key directions. Treat the adapter’s pivot conversion as a separately tested step.

### Canonical test assembly

Boxes use origin plus size, upper bound exclusive. All coordinates below are **world cell coordinates**, identity rotation. Subtract the origin to get local port cells. The head stands in for a mount, without a barrel collider. This layout is a test proposal.

| ID | Origin | Size XYZ | Port cells and normals |
|---|---|---|---|
| H | 0,0,−4 | 4,4,4 | MainOut (1,1,−1) +Z |
| P | 0,0,0 | 4,4,4 | MainIn (1,1,0) −Z, MainOut (1,1,3) +Z, BranchStart (3,1,1) +X, MachineOut (1,0,1) −Y |
| S | 4,0,0 | 4,4,4 | BranchIn (4,1,1) −X, BranchContinue (7,1,1) +X, MachineOut (5,1,3) +Z |
| L | 4,0,4 | 4,4,8 | MachineIn (5,1,4) −Z, FeedOut (5,1,11) +Z |
| M | 4,0,12 | 4,4,4 | FeedIn (5,1,12) −Z, vanilla supply (5,1,15) +Z |
| C | 0,−2,0 | 4,2,4 | MachineIn (1,−1,1) +Y |

Expected edges are H–P, P–S, S–L, L–M and P–C. The low cooler uses an offset top port. Replace M with a flat magazine at (4,1,12), size (6,2,4), feed (5,1,12) −Z and supply (9,1,13) +X. This preserves loading and changes the required conveyor route. Check actual vanilla port sizes in the installed build before modeling.

### Traversal

1. Build a grid-local index keyed by cell and normal. Reject overlapping occupied cells and duplicate port claims deterministically. Retain invalid blocks in the world.
2. Starting at each head, traverse MainOut → MainIn straight along the mount axis. Visit BranchStart → BranchIn only from a primary. Continue via BranchContinue → BranchIn in the same direction. Reject secondary definitions containing BranchStart. Never follow a nearby machinery face as a branch.
3. From either spine follow MachineOut → MachineIn to a loader or cooler. From each loader follow FeedOut → FeedIn to magazines. Ring sockets accept direct upgrades only. Never traverse a conveyor to discover machinery.
4. Track visited IDs and root claims. Reject cycles and any shared claim, mark all affected heads unsafe and highlight the conflict. Sort by stable ID for deterministic diagnostics. A wrong class excludes only that loader and its feeds.
5. On placement, removal, repair, orientation change, split or merge, mark affected roots dirty using reverse ownership and adjacent cells. Coalesce changes before rebuilding. Invalidate old graphs immediately so stale machinery cannot fire. Rebuild once on load. Refresh supply independently. Avoid full-grid scans each tick.

## 2  First automated tests

Use parameterized cases. Establish each failure before implementing the matching behavior. Run from the solution root with the actual project paths. If no test runner exists, create a sibling xUnit project targeting the installed compatible SDK, reference the pure library and add the test project to the solution. Keep the game DLLs out of the test process.

| ID | Arrange and act | Required result |
|---|---|---|
| G01 | Resolve the six fixture parts in shuffled order | 5 edges, 1 root, 1 branch, 1 loader, 1 magazine, 1 cooler. |
| G02 | Rotate the entire assembly through all 24 proper cube orientations and translate to negative coordinates | The same IDs connect. Rotate the placement and port normals together. |
| G03 | Move L by +1 X while keeping its face adjacent, or reverse only its input normal | No S–L edge. Neither L nor M contributes. P–C remains. |
| G04 | Replace M with the flat variant | Same active counts. Only the side supply connects to the new conveyor path. |
| G05 | Add 20 inline secondary segments. Attempt a secondary side branch, elbow and loader-to-cooler connection | Inline run valid. Each illegal addition rejected with the offending socket identified. |
| G06 | Remove S, then restore it. Remove P separately | First retain C and lose L/M. Restore once. Removing P isolates all machinery. Gauge stays 100 mm. |
| G07 | Inject a cycle or duplicate owner into traversal input. Repeat on distinct grid IDs at identical coordinates | Conflicted graph disabled without hanging. Separate grids never link. |
| G08 | Mix one matching and one oversized loader. Empty the matching loader’s source | Active count drops from one to zero. No automatic gauge change. |
| G09 | Face a cooler toward another cooler. Put a drive on a machinery port | Neither creates an edge. Only the matching ring port accepts a drive. |

Example xUnit calculation tests for milestone 2. Implement the named methods in the pure core. The last argument for Equal is decimal precision.

~~~csharp
[Theory]
[InlineData(0, 0.0)]
[InlineData(1, 30.0)]
[InlineData(2, 52.2)]
[InlineData(4, 90.9)]
[InlineData(8, 158.3)]
public void CountsOnlyReadyLoaders(int ready, double expected)
{
    Assert.Equal(expected, WeaponMath.LoadRpm(30.0, ready), 1);
}

[Fact]
public void PackagesPreserveTheirRemainder()
{
    var source = new AmmoReserve(packages: 2, units: 0);
    for (int i = 0; i < 23; i++)
        Assert.True(source.TryConsume(861));
    Assert.False(source.TryConsume(861));
    Assert.Equal(197, source.Units);
    Assert.Equal(0, source.Packages);
}
~~~

## 3  Simulate one fixed gun

- Start with 100 mm, one class, Standard only. Use a data table of 50, 861 and 10,000 units per shot for 20, 100 and 400 mm test points. Reject undefined gauges until a full curve is approved. A package holds 10,000 units. Recipes use vanilla ingredients.
- Keep partial packages with the source magazine, keyed by ammunition type. Select eligible feeds in stable round-robin order. Never pool fractions from disconnected magazines. Count a loader once even with two magazines. An offline conveyor only prevents refill.
- Compute load RPM as baseRPM × readyCount^0.8. Peak = min(load, mechanical). Cooling RPM = 60 × dissipationPerSecond / heatPerShot. Sustained = min(peak, cooling, steadySupplyRPM). Treat zero heat as no cooling cap. Report unsupplied steady state separately from shots remaining.
- Advance fixed simulation steps. Accumulate fractional cycles at peak/60 per second while triggered. Start empty and cap idle progress at zero for this fixture. Cool before each shot check. If the next shot would exceed capacity, pause until it fits. Drop excess backlog while blocked. Never bank unlimited shots.
- Check trigger, power, mount health, arc, clearance from breech through muzzle and forward path, ammo and heat before firing. Reserve the exact debit. Issue a unique shot ID. Commit once on confirmed spawn. Roll back only a confirmed failure. Reconcile unknown outcomes before retrying. Effects and clients cannot debit or spawn a second shot.
- Test with a fake clock. At 30 RPM from zero, 10 s including the final tick yields five shots, one opened package and 5,695 units left if cooling permits. Compare 30 and 60 steps per second with integer time or a tested rounding tolerance. Reject duplicate shot IDs.
- Heat test with 100 capacity, 30 per shot and zero cooling. Three shots succeed. The fourth costs nothing. Resume after removing 20 heat. A blocked muzzle or failed spawn must also leave heat and ammo unchanged.
- Save after five successful shots. Restore 5,695 units exactly once. Switching to AP cannot spend Standard. Repeated reload, network rebuild and copying a blueprint cannot mint ammunition. On magazine destruction clear reserves once, suppress duplicate events and chain reactions. Test empty, half-full, full and controlled grinding.
- Reinforcement test. Preserve current/max ratio through 60/100 → 90/150 → 60/100. A destroyed head stays destroyed. If using uniform damage reduction instead, test equal damage from front and rear. Never implement a second barrel health bar.

## 4  Verify in SE2 on a disposable save

Record game build, plugin commit, test world, expected and actual result, log excerpt and screenshot for each check. Mark unverified hooks explicitly. Start with a read-only adapter and a debug command. If no custom block path is verified, use synthetic data or an opt-in test mapping in that world only.

1. Baseline. Load and exit twice. One initialization per session, no duplicate callbacks after reload. Record local game and SDK versions. Disable the plugin and verify clean launch.
2. Geometry. Recreate G01 and G03, then cut the branch and repair. Verify the graph log explains the changed count. Copy, rotate and paste. Confirm independent ownership and no inherited survival inventory.
3. First shot. Log the muzzle pose and a non-damaging trace before enabling a projectile. Verify aligned impact on a test panel with the ship stationary, moving and rotating. Check inheritance of ship velocity once. Place an obstruction between breech and muzzle. No debit or fire.
4. Turret. Check one-axis limits, then two axes. All machinery stays on the parent grid. Verify real muzzle transforms follow the visible barrel and no firing through the hull.
5. Model experiment. On the same mount compare 100 and 200 mm with the gun disabled and unloaded. Try two authored sleeve meshes under the same pivot. Verify save/load, far and near detail, muzzle flash, recoil, clearance and hit registration. Reject whole-head scaling. If runtime swapping fails, use build-time variants or a common outer shroud. Keep one shared head health pool.
6. Armor experiment. Inspect permitted definitions for directional armor. Hold impact type, range and other variables constant. Compare hull-front and hull-rear hits, then rotate the head 180 degrees and repeat. Require confirmed native support and a repeatable effect tied to head orientation. Otherwise ship uniform reinforcement.
7. Performance. Count graph rebuilds during 60 s idle for 1 and 20 weapons. Expect zero after initialization. Remove one branch and check that unrelated weapons do not rebuild. Record timings before setting a frame budget.

Run the existing build and test commands. For SDK projects the usual starting point is `dotnet build` followed by `dotnet test` with explicit solution or project paths when needed. Report core tests and live checks separately. Leave the working prototype usable after every milestone.

References: [Keen starter and setup](https://github.com/KeenSoftwareHouse/Se2PrototypeHubandSkill) · [Conditional SubParts](https://2.spaceengineersgame.com/wp-content/uploads/2025/07/SE2_Conditional-SubParts.pdf) · [Prototype Hub](https://2.spaceengineersgame.com/prototypes/)
