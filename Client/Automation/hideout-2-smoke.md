# Hideout 2.0

## Intended behavior

- Existing farm retains its ID, crop rules and costs. New fixed building sites: Alchemy, Blacksmithing, Cooking, Forestry, FishingPond, PurpleMine, WhiteMine, CopperMine, BlackMine and Stash.
- Crafting stations use the existing recipes and profession requirements. They and the fishing pond have no upgrades. Interaction requires a completed building in the owner's current room. The server times one four-second craft per player and validates the same station through completion.
- Forestry has 2/4/6 slots. OakSeed, BirchSeed and PineSeed are sold by the existing merchant for one coin each. One seed produces one tree; gathering grants OakWood, BirchWood or PineWood, respectively. Existing world trees and Wood remain unchanged. Tree variants reuse the existing model with different materials.
- Each ore has its own independently built and upgraded deposit, with 2/4/6 slots. No seeds are accepted. An unlocked slot grows one rock, waits for mining, and starts its next timer after a successful harvest. Offline time never accumulates extra harvests.
- New buildings take five seconds to construct. Alchemy costs two Chamomile; Blacksmithing costs two CopperOre; other new buildings cost two Wood. New upgrades cost two/four Wood and take five/ten seconds. These are temporary test values.
- Stash belongs to the character's hideout and has 24/48/72 slots. Build and upgrade controls are separate from the chest interaction. Inventory positions, stack limits and atomic transfers remain unchanged.
- PL/EN titles, descriptions and help accompany the new content. Generated icons and their prompts are recorded in `hideout-tree-icons.md`.
- Development initialization equips the basic fishing rod, sickle, axe and pickaxe. Starting inventory includes materials derived from all active building recipes and available upgrades: currently 82 Wood, 7 Chamomile, 2 CopperOre and 7 CopperBar. Together with the existing starting items this occupies 11 of 20 slots; capacity is unchanged. Restarting the Development API recreates the database and applies this seed.
- Stash uses a transparent chest sprite through the shared building icon loader. The maximum camera distance is 20.

## Migration

`20261113132854_ExpandHideoutFacilities` replaces the old CharacterStashes table with stash state in CharacterHideouts. Existing data is disposable test data, recreated at Development API startup, so the migration drops the old table without copying its contents. Startup synchronizes current catalogs from enums. New stashes start unbuilt and use 24/48/72 slots. The migration has not been applied to a running database.

## Authenticated runtime checks

These checks require rebuilt API and Unity server/client. Development API startup recreates the database; use retained SQL data for persistence/restart checks.

1. Enter two characters' hideouts and verify private building state, visible resource ownership, station selection and stash contents. No crafting, fishing or stash access before construction or from another room.
2. Build every object with insufficient and exact materials. Ensure the cost is charged once, existing inventory slots stay stable, and Collect quest progress follows the consumed inventory.
3. Craft one recipe at each station. Verify profession level/material requirements and that item and experience are awarded once after the server's four-second cast. Cancel midway by moving, closing the panel or travelling, then start again. With materials for exactly one item, delay the inventory write and the owner's subsequent inventory read. Verify the Craft button stays disabled during both delays, including after closing and reopening the panel, and shows the reduced material count before allowing another cast. Repeat with enough materials for two items and verify that a late response cannot close the next cast.
4. Buy all three seeds. Test drag/right-click planting, withdrawal, full inventory, stack overflow and locked slots. Grow and chop every tree type using an equipped axe. Verify one seed, one correct wood item and Lumberjack EXP per successful harvest.
5. Mine every ore with an equipped pickaxe and sufficient profession level. Verify one ore and Mining EXP per accepted cast, no ordinary-loot duplicate, independent upgrades, no seed controls and all six unlock positions.
6. Stand about 1 m from the bank of the completed pond, face the water and press F. Verify the bait lands in the pond and the existing bite/right-click reaction rules work. Turn away and confirm the same cast fails. Verify rod requirements and repeat a cast at world water.
7. Build stash and test deposit, withdrawal, move, swap and split. Upgrade 24 -> 48 -> 72 while keeping existing item positions. Reopen after an uncertain response and verify authoritative contents; do not replay a transfer automatically.
8. Leave/re-enter, disconnect and restart during construction, production and upgrades. At most one ready resource per slot should return. Confirm full inventory does not remove a ready resource.
9. Try operations while dead, distant, travelling or trade-reserved. Disconnect after an accepted write and verify persistence settles without a duplicate reward or lost transfer.
10. In PL and EN, check management panels, tooltips, seed drag/drop and stash scrolling at 1920x1080, 1280x720 and a narrow portrait size. Confirm all sites are reachable and large trees do not obscure adjacent interaction targets.

## Verification

- 2026-11-19: Hideout crafting keeps the next cast blocked until the server resolves the write and the client refreshes its inventory. Client and `UNITY_SERVER` compilation, isolated Unity import, Netcode processing and hideout layout checks passed. The authenticated delayed-write and delayed-read scenario remains pending.

- 2026-11-18: Corrected the hideout anvil to the source prefab's upright rotation and grounded all four ore types using their mesh bounds. Green plots now measure 3.4 x 3.4 (forestry 3.6 x 3.6, mines 3.6 x 3.8), with wider resource-slot and building spacing. The updated room prefab and rebaked navigation preserve existing asset identities. Isolated Unity import, all 24 ore floor-contact/footprint checks, plot non-overlap, building presentation and navigation validation passed (`Client/Logs/hideout-layout-fixes.log`). Generated client compilation passed with zero errors. Live gameplay, final visual appearance and physical scrolling remain unverified.
- 2026-11-16: Release API solution build and all 905 backend tests passed, including development gear/supplies through all constructions/upgrades and repeatable enum catalog synchronization. SQL Server-configured EF pending-model check passed; the generated expansion script now only drops the legacy table and records migration history. No running database was reset or migrated. Unity client compilation passed; the new stash sprite's transparency, GUID and resource path were checked. Unity import, live icon rendering and physical camera scrolling remain unverified.
- API solution build and NSwag generation passed with zero warnings/errors; all 901 backend tests passed. The focused hideout/stash/migration set passed 23 tests.
- SQL Server-configured EF pending-model check and transactional migration script generation passed. No database migration was applied.
- Generated Unity ToolValidation client and server compilation passed. A temporary target supplied the existing GatheringPotionUsableItem.cs omitted by those generated project files.
- Six generated icons have unique Unity GUIDs, transparent PNG corners and matching import settings. All 35 new translation keys and modified help texts are mirrored in PL/EN; existing keys keep their enum positions.
- Independent runtime/backend review found no supported regression. Asset review identified duplicate NetworkObject hashes in copied tree prefabs. Corrected prefab identities now differ from the original tree. Isolated Unity validation checks nonzero unique hashes and exactly one registration for each variant.

- Isolated Unity import/Netcode processing and 11-building unbuilt/construction/completion projections passed. Navigation checks found approach paths from the entrance, and portal separation passed. Tree variants share the original mesh, use separate opaque tinted bark materials, retain their new GUIDs and have active colliders and measured bounds. The initial leaf-cutout material hid most of the mesh; the corrected overview was visually inspected. Evidence: `Client/Logs/hideout-tree-fixed.log`, `Client/Logs/hideout-overview.png`.
- Existing merchant offers are unchanged; only the three seed offers were appended. Final `git diff --check` passed after normalizing newly authored YAML whitespace.

Authenticated gameplay, physical pointer interaction, actual tree/player collision, PL/EN management-panel rendering at landscape/narrow sizes and two-client timing remain unverified. The overview is an editor preview, not a live room. Branches overlap slightly at the current tree-slot spacing.
