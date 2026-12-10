# Product Context

## Purpose
ChillDuck (repository name: ProjectX) is intended as a relaxed MMORPG with grinding, professions and farming. The current persistent multiplayer RPG loop includes authentication, character control, combat and interaction, equipment and inventory, quests, crafting, social features, parties and trading. Its story and setting are not yet defined.

## Player Experience
- Gamepad/controller input (including Xbox-style pads) is currently unsupported. Existing Starter Assets gamepad bindings do not imply supported gameplay; do not treat gamepad-only regressions as defects in the current scope. Revisit this when controller support is explicitly introduced.
- Inventory supports exact-position drag/drop, swapping, merging, stable empty slots, loot pickup, merchant transactions, and Inventory/Gear transfers with visible drag-source placeholders.
- A stack holds at most `1024`; additions fill partial stacks then free slots, and any transaction that cannot fully fit fails atomically with visible feedback.
- Gear exposes helmet, chest, boots, weapon, and ammo slots. Weapon/ammo compatibility is Arrow/Bow, Rune/Wand, Feather+Oil/Sword; whole stacks and bonuses survive equip, merge, swap, and unequip transitions.
- Health potions heal up to 20 without consumption at full health. Strength and Speed potions grant refreshable, non-stacking runtime `+20` buffs for 60 seconds and expose timers/previews.
- Parties are ephemeral server state with invitations, leadership, membership, live health/level updates, and shared enemy rewards. Eligible nearby members split Main EXP and independently receive loot and Kill-quest credit.
- Friends are persistent character relationships with invitations, online state, removal, and exact-name private whispers.
- Confirmed quest acceptances and turn-ins queue bundled Polish or English narration in the selected character language. The HUD shows one timed passage at a time above the casting and action bars, with pause and resume, a help tooltip, and a close button that skips the current narration. Closing the NPC dialog leaves playback running while the player continues playing.
- Player trade shows bilateral offers, per-side lock, and two-party confirmation. It either atomically commits both inventories or cancels/fails without transferring anything; max-stack and capacity rules remain authoritative.

## Trade UI Contract
- Invitations are compact. Incoming invitations show Accept/Decline; outgoing waiting shows only Cancel.
- Active offers start empty and accept a complete clicked stack by right-click or drag/drop. Offered quantities disappear visually from their source inventory slot, including while awaiting acknowledgement, and return on withdrawal, rejection, cancellation, or closure.
- Own offer items can be returned to inventory by click/right-click or drag/drop. Offer fields align with their labels; items render left-to-right in exactly four columns with equal horizontal and vertical content padding plus a small inset around each icon. Incomplete rows stay left-aligned and content scrolls vertically.
- Trade remains separate from Inventory, Loot, and complete wrapping LogUI messages. Opening trade hides Crafting, Quest, Merchant, Gear, and Character; opening one of those cancels negotiation and opens it only after authoritative trade closure. An in-flight commit must finish definitively.

## Product Direction And Open Questions
- Prioritize systems/mechanics over new art. Defer price, recipe, and drop-rate balancing until systems can be exercised together.
- Do not add a real character selector until the user reintroduces that scope; keep temporary first-character selection isolated.
- QuickAccess previews show the active shortcuts. Escape closes one open window per press in this order: Merchant, Gear, Trade, Inventory, Crafting, Quest, Character, Friends, Journal. Chat, Loot, Damage Meter and Party can remain open when Escape shows the game menu. The menu blocks gameplay input and provides Settings, Log out and Exit game. The QuickAccess cog opens Settings directly. Settings dims the game while allowing movement and camera control. Per-character preferences include Polish or English under Interface, keyboard and mouse shortcuts, movement, camera buttons, ten Action Bar slots, camera sensitivity and vertical inversion, Master, Music, Effects and Quest Narration volume, VSync and the frame rate limit. Desktop resolution and display mode are stored locally.
- The platform/session/release model and base-stat-versus-gear-stat model remain undecided.
- Combat behavior beyond current weapon stat selection and ammo bonuses remains open.
- Planned systems include visible quest rewards, Gear Score, Guilds, and an Auction House.
- Client and API localization resources provide Polish and English text. Item and quest descriptions use understated everyday humour about work, supplies, meals and breaks, with clear gameplay requirements. Avoid invented named locations, NPCs, institutions and supernatural backstory; the story is not yet defined. Functional UI, errors and help remain direct.
