# Modular Ship Weapons 0.1.5.6

Benjamin Hickey · Space Engineers 2 prototype

This unsigned plugin runs inside the game with access to your PC. Use a trusted build and back up saves. Use a new disposable, offline Creative world. Projectiles and magazine explosions can damage grids.

This catalog has 15 blocks. Fit the passive Recoil Absorber across two adjacent spines in the same run. Check both supports in the inspector. Each absorber adds 500 RU and 125 RU/s. Each ring damper reduces the remaining recoil by 10%. The turret details begin with sustained RPM, recoil, heat, loaded ammo and ready shots. Excess recoil can move and rotate dynamic grids. The test block, flat magazine, Low Cooler, Slim Cooler and Heat Sink have no definitions. Older worlds and blueprints can lose those blocks. Use the matching older build to open them.

The archive ships with gameplay flags off. Extract it into a new folder. With the game closed, open PowerShell there and run this line once to enable the T100 test configuration.

```powershell
'msw-spine.enabled','msw-modules.enabled','msw-t100.enabled','msw-ammo.enabled','msw-loader-inventory.enabled','msw-native-panel.enabled','msw-mesh.enabled','msw-preview.enabled' | ForEach-Object { New-Item -ItemType File -Name $_ }
```

Keep these files beside ModularShipWeapons.dll. Leave Stage A, cone tracing and other diagnostic switches off. Sign in to Steam, run launch.cmd and check that the MSW construction menu is present before saving. The autoloader locks to the first available ammo type until empty. Only loaders with a usable shot contribute to available RPM.

## Manual gunner

Use **Take control** on your T100, release the mouse button, aim with the mouse, scroll to zoom, hold left click to fire and press Escape to leave. The pip shows the bore at the measured range. The arcs exaggerate the heat penalty and contract while a committed tracer benefits the next shot. They do not predict impacts. The left gauge shows stored heat and the right shows buffered recoil. OVER signals actual overflow. Magazine totals exclude cargo and partial shots. READY ! means the loader has rounds but lacks replacement supply.

The sleeve stays fixed while the front tube recoils. Heat colors appear above 60%. Successive shots alternate plume shapes. In the gunner sight, gas lobes and smoke curls separate around the bore. The discharge starts at the extended muzzle, scales with gauge and drifts forward as the tube retracts. On overheat, paired steam jets leave the sleeve joint in narrow streams and widen as they slow. Gunner view reduces flash and lighting intensity. The jets use a custom steam texture. They slow and shorten over the last four glowing bands, then stop while the overheat warning continues until recovery. Exterior flashes use a short, tapered texture pulse, a faint smoke trail and forward sparks. Only the controlled gunner camera adds translucent 3D muzzle geometry. A brief ignition pulse and a translucent pressure front give way to smaller flame pockets, cooling embers and wisps of smoke. Distant flashes use 32-frame texture sheets. Native particles and a brief point light accompany the discharge. Armor hits and explosions retain their installed effects. Unverified AP exits are omitted. No additional installation is needed.

After firing stops, all loaders wait two seconds before they can resume. The bank shows the remaining delay. On overheat, striped warning lights flank OVERHEATED. One red bar stays full for two seconds, then shrinks continuously as heat dissipates. Both delays run together if the same shot triggers them.

The upper-right bank displays up to eight individual loaders. From 9 to 64 loaders the panel always shows eight rows. It balances loaders of the same ammo type across those rows. A multiplier indicates a shared row and MIXED means its loaders have different activities. The chevrons travel throughout each round as the loader works. A green flash marks completion. Shared rows follow the most advanced active loader. Gauge changes cartridge size and spacing. The spring shows remaining fill proportionally, while the numbers show exact whole shots. A mint pulse marks the contributing row and the four sight ticks kick outward on each committed shot.

Neutral brackets identify up to three visible native contacts or locally owned grids. Sight probes can miss small or distant grids. They never select a target. Set MSW_REDUCED_MOTION=1 in the game process environment to disable cosmetic motion. MSW_TRACE_GUNNER=1 logs a projection and timing sample once per second during control.

After a feature error, check the plugin log for “switched OFF”. Five cumulative guarded errors can disable a feature for the session. Exit fully and investigate the first error before restarting. Launch normally without this plugin to disable it. Never overwrite a modded save with its definitions missing.
