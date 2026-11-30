# Gathering potion icons

Generated with the built-in `image_gen` tool on 2026-11-11. Final assets are in `Client/Assets/Resources/Icons`, with separate Unity GUIDs and the same import settings as StrengthPotion: maximum 256 pixels, bilinear filtering, alpha transparency, no mipmaps and no CPU readability. The generated PNG masters retain their original resolution and transparency.

Prompt set: square RPG inventory icon, one painterly faceted fantasy potion, chunky square clear glass bottle with rounded shoulders and a large tan cork, three-quarter view, centered complete bottle with padding, warm highlights and hand-painted shaded glass, crisp silhouette readable at 64 pixels, no text/border/ground/outside shadow, truly transparent background.

| Asset | Liquid | Gold embossed emblem |
| --- | --- | --- |
| FishingPotion.png | Cyan blue | Fish |
| HerbalismPotion.png | Emerald green | Pair of herb leaves |
| LumberjackPotion.png | Ruby red | Axe |
| MiningPotion.png | Violet purple | Pickaxe |

Visual inspection confirmed the requested subjects and distinct colors; PNG corner alpha is zero for all four images. Runtime textures are loaded by the item enum name, like existing potion icons.
