# Profession tools

Four independent equipment slots align with the first four armor rows: fishing rod, sickle, axe and pickaxe. Each has a Common `Basic*` item (+10 to its profession stat, Gear Score 10) and a Rare `Fine*` item (+30 to its profession stat, Gear Score 30). All eight are sold by the EnvironmentScene MerchantNPC for one coin each for testing. New characters start with empty tool slots.

Fishing, Herbalism, Lumberjack and Mining are separate numeric stats displayed below the combat stats in Gear. Tooltips and comparisons show the profession stat and value without a percent suffix. Tools have no combat attributes, durability, repair, loot bonuses or level requirements. Existing resource profession-level requirements remain. Gathering speed is a rate increase: duration is `baseDuration / (1 + effectiveProfessionStat / 100)`. Mining and woodcutting take approximately 2.73/2.31 seconds; herbalism 1.82/1.54 seconds. Fishing scales the bite waiting rate and maximum cast duration; the 2–5 second bite reaction window stays unchanged. Hideout farm harvesting is unchanged.

Equipment uses the existing inventory transaction, immutable receipt and equipment snapshot. The four fields are included in API persistence, receipt fingerprints and NGO character serialization. Migration `20261110120408_AddProfessionTools` adds empty-slot defaults for existing characters; it has not been applied to a running database. Rebuild client and dedicated server together because the character network payload changed. Development API startup still intentionally resets/seeds its database.

World gathering requires the matching equipped tool, with red PL/EN feedback when it is missing. The server validates the tool independently. Mining, herbalism and woodcutting use an acknowledged, single-use server timing claim bound to the resource spawn, position and equipped tool; movement, travel, despawn or a tool change invalidates it. Fishing rewards require an active server bite and matching rod.

Four profession potions each grant +5 to one stat for 60 seconds. Reusing the same potion refreshes its duration without stacking; different profession potions coexist. Each costs five coins at MerchantNPC and has a level-1 Alchemy recipe requiring two Chamomile. Migration `20261111125550_AddGatheringPotions` adds the four item/recipe rows to existing databases; it has not been applied. Buff expiry restores the tool-only value; removing a tool retains its active potion bonus but still prevents gathering. Cast speed is fixed at server acceptance so expiry does not change an in-progress cast. Icons and their generation prompts are documented in `gathering-potion-icons.md`.

## Automated checks

Gathering-stat/potion follow-up (2026-11-12): API Debug build and NSwag passed with no warnings/errors; all 815 backend tests passed. SQL Server pending-model check, generated idempotent migration SQL and scoped whitespace checks passed. Migration was not applied. Inventory regression passed four suites; normal client and non-editor UNITY_SERVER compilation passed with zero errors (10 existing warnings each). Isolated Unity import/Netcode and editor probes passed for independent +5 stats/removal, numeric PL/EN comparisons, new icon import, aligned slots, ten evenly spaced stat rows covering the equipment height and six simultaneous buff slots at 1920x1080, 1280x720 and 720x1280. These checks do not establish authenticated gameplay or physical input.

Verified on 2026-11-10: backend build (0 warnings/errors), all 783 backend tests, SQL Server pending-model check, gear regression harness, normal client and non-editor dedicated-server compilation (0 errors), isolated Unity import/Netcode and all listed editor probes passed. The final minimized scene was reloaded and revalidated. Rendered Gear layouts were inspected at 1920x1080, 1280x720 and 720x1280; probes exercise actual GearUI startup, simulated hover visibility, drag configuration, slot bounds and non-overlap. The first fresh asset import emitted existing TMP/package warnings; subsequent final asset validation passed without exceptions. These are editor checks, not an authenticated game session.

- API build, full solution tests, OpenAPI contracts and SQL Server pending-model check.
- `dotnet run --project Client/Automation/InventoryRegression/InventoryRegression.csproj`: detached gear commit, rejection, unchanged combat stats and all eight tool items.
- Compile generated Unity projects with normal client symbols and dedicated-server symbols (without `UNITY_EDITOR`).
- Isolated Unity editor: `ProfessionToolIconAuthoring.Generate`, `ProfessionToolUiAuthoring.Author`, `ProfessionToolUiAuthoring.Validate`, `ProfessionToolUiAuthoring.RenderAndValidateLayouts`, `ProjectX.Editor.GatheringToolValidation.Run`, and `ProjectX.Editor.ChatItemLinkValidation.Run`.

Authoring commands modify scene/icon assets; run on an isolated project and review the generated files. Icon authoring reuses existing held-tool meshes. Layout probes use authored slots and simulated hover events; they do not substitute for physical input or authenticated multiplayer checks.

## Manual authenticated smoke (pending)

1. Buy all eight tools. Check names, icons, rarity, descriptions, Gear Score and speed in PL/EN merchant/inventory/stash previews. Compare each Fine tool against its equipped Basic counterpart (+20 profession stat, +20 Gear Score).
2. Equip four tools simultaneously through right click, drag/drop and action bars. Reject a tool dropped on a different profession slot. Confirm armor, weapon, ammo and combat stats remain unchanged.
3. Unequip and swap tools with normal and full inventories. Verify no loss or duplication; reconnect and confirm all four slots restore.
4. Attempt each world gathering profession without its tool: show the red localized message and grant no resources/EXP. A tool for another profession must not satisfy the requirement.
5. Compare Basic/Fine gathering duration and fishing wait over several casts. Preserve existing resource-level failures and normal loot quantities.
6. Move, turn away, change/unequip the tool, travel, or disconnect during gathering. Verify interruption, no stale completion, and a clean next attempt. Two players should not harvest the same resource spawn twice.
7. Check gear, previews, drag/drop, ammo count and slot icons in landscape and portrait. Ctrl+left-click real tools into public chat/whispers and inspect the same-profession comparison.

8. Buy and craft each profession potion. Use it from inventory and an action bar; verify only its stat gains 5, its icon/timer appears, and its description includes 60 seconds. Refresh it without stacking, combine all four, replace/unequip tools, and allow expiry with Gear open. Check PL/EN and narrow screens.
9. Start gathering around potion expiry and verify no early completion/reward rejection from differing client/server timers. For fishing, verify a fixed cast rate and unchanged bite reaction window.
