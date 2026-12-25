# Modular Ship Weapons

- Game — Space Engineers 2
- Development language — C#
- Development framework — Official PrototypeEngineers skill

These instructions apply throughout the repository.

## Game integration

- Always consult the official PrototypeEngineers skill before implementing game-specific functionality. Follow Keen's restrictions on accessing, reading, and transmitting game code.
- Never invent game API methods, classes, or properties. Verify every game-specific interface against permitted information for the installed game version. If verification is unavailable, document the gap and leave the integration unimplemented.
- Reference the retail Steam installation in place. Never modify game files or content.
- Keep game integration in each plugin project's Game/ directory. Keep gameplay calculations independent of game APIs wherever practical so they can be tested in isolation.

## Architecture and performance

- Prefer modular, maintainable, extensible components with clear responsibilities. Avoid unnecessary dependencies.
- Preserve multiplayer compatibility wherever practical. Keep authoritative simulation on the server and presentation on the client. Guard against running simulation twice in single player.
- Design for ships with hundreds or thousands of blocks. Avoid unnecessary per-frame allocations and grid scans. Prefer incremental updates and spread expensive work over multiple ticks.

## Documentation and verification

- Maintain README.md with prerequisites, build commands, and testing instructions.
- Maintain CHANGELOG.md and record relevant changes under an Unreleased heading.
- Document important architectural decisions, their rationale, and tradeoffs in the repository.
- After implementation, build the affected projects and run relevant tests. Verify game integration against the installed version using a new, disposable test world. Report what passed, what failed, and what remains unverified.

## Safeguards

- Never commit proprietary game assemblies or game source, including decompiled code or excerpts. Review staged changes for these materials before committing.
- Never modify existing save games.
- Never publish the project or any release without explicit permission.
