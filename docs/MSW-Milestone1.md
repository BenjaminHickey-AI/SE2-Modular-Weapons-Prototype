# Milestone 1 — map a weapon

Design sources are MSW-Design.docx and MSW-Implementation.md. The existing
ModularShipWeaponsPlugin remains the only plugin. No simulation code runs in SE2.
The resolver is a separate .NET 8 library. This lets xUnit run without proprietary
assemblies and keeps the existing .NET 9 starter deployment unchanged.

## Contract

Use a Network per authoritative snapshot. Load immutable definitions once.
Put each observed part using a globally unique instance ID and grid identity.
Update with Put for repair, rotation or a grid change. Remove by ID on deletion.
On a split or merge, update every moved part before calling Flush once. For load,
construct a new network and flush after the last placement. Use one thread.
Do not consume retained snapshots during an edit batch. Wait until Pending is false.

Occupancy covers all cells. A face index compares exact neighboring cells and
opposing normals within one grid. Roles, connector families and transformed
tangent keys must match. The input defines local zero, not the model pivot.
The samples use single-cell anchors. Multi-cell socket footprints need a separate
patch representation and tests before use. Empty optional outputs are legal.
A completely detached part need not be attributable to any head.

Walks follow typed outputs, never vanilla supply, and stop at nonfunctional or
incompatible parts. Overlap, repeat visits and shared claims fail closed. Unsafe
graphs retain paths for inspection. Never consume their counts for simulation.
Reverse dependencies include encountered obstacles. Edits invalidate affected
snapshots and Flush reconciles old and new claimants. Idle Flush does no traversal.
The supplied set passed to Ready is an external eligibility snapshot, independent
of geometry. No inventory reads, persistence, heat, aiming, damage or firing.

## Requirements and proposals

Straight runs, no secondary forks, direct ring upgrades, local magazine ownership,
a stable configured gauge and one head health pool are design constraints.
The 25 cm convention and G01 coordinates define these tests. Housing dimensions,
ring placement, example 100/200 mm classes, model keys, key tangents and the
one-cell upgrade are fixtures. No production balance, RPM, ammunition costs,
armor bonuses or gauge curves have been adopted. Base stats are empty.
The synthetic head adds a single ring socket for G09. H-P, P-S, S-L, L-M and
P-C remain the five baseline edges. G04 checks the vanilla-facing geometry only.

## SE2 4.1.1.97 evidence and next checks

Local assembly metadata, shipped XML and the official skill informed this review.
No game code or binaries are included. No game was launched.

- [Keen's editor overview](https://2.spaceengineersgame.com/mareks-dev-diary-june-26-2025/)
  describes adding blocks through data mods. Definition lookup and loading metadata
  do not establish safe runtime plugin registration. First prove one authored
  block can be recognized by stable definition and instance identity after reload.
- Orientation, cell bounds, occupied groups and grid enumeration are exposed.
  Map the pivot, local zero and signed axes against an asymmetric block through
  all 24 rotations. Verify split, merge, repair and deletion signals before caching.
- Mount checks and conveyor reachability are separate capabilities. Neither proves
  an MSW socket or a compatible vanilla port size. Compare aligned and one-cell
  offset builds, then cut and restore the branch in a disposable world.
- [Conditional SubParts](https://2.spaceengineersgame.com/wp-content/uploads/2025/07/SE2_Conditional-SubParts.pdf)
  and installed metadata support functional-state visuals. Gauge-driven swapping,
  animation pivots, collision, detail levels and replication need live proof.
  Prefer authored variants or a shared shroud if switching fails.
- Normalized integrity is observable. Parent routing for barrel hits, safe capacity
  changes, and directional resistance on a rotating head remain unverified.
  Preserve a single pool. Test hit routing and health fraction before implementing
  reinforcement. Avoid a separate barrel health system.

Next gate is a read-only adapter in a disposable world. Compare live component
counts with G01 and G03 before adding any simulation. No in-game counts are
claimed. No large-ship or multiplayer performance measurements have been made.
