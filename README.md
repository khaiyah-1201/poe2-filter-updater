# POE2 Filter Updater

A Windows tray app that keeps a Path of Exile 2 loot filter in step with market prices.

Every hour it reads the prices of uniques, currency, runes, gems, omens and other tradeable
items in your league, sorts them into value tiers, and writes `MarketFilter.filter` to your
POE2 folder. Its rules sit on top of a filter you already use, so everything it has no price
for keeps your normal styling.

## Use

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) (7 or later) and run
   `dotnet run --project src/App -c Release`.
2. Choose your league and the filter to build on, then press **Update now**.
3. In game, open Options > Game > Item Filter and select **MarketFilter**.
4. After later updates press the reload button there. The game does not reload filters by itself,
   and tools are not allowed to press it for you.

Closing the window keeps the app running next to the clock. Right-click its icon to quit.
`Poe2FilterUpdater.exe --once` does one update without a window.

| Tier | Worth at least (Divine Orbs) |
|------|------|
| S | 5 |
| A | 1 |
| B | 0.2 |
| C | 0.03 |

Settings and the log are in `Documents\Poe2FilterUpdater`. Tier limits can be changed in `settings.json`.

## Limits

- **Rares have no market price here.** A rare's value comes from its mods, and filters cannot see
  the mods of unidentified items. The optional rare highlighting uses signs of quality
  (unidentified tier, item level), not prices.
- **Unidentified uniques only show their base type.** When a valuable and a cheap unique share a
  base, the base is shown one tier lower than the valuable one.
- Prices with fewer than 5 listings are capped at tier B.
- Items worth less than tier C are left to the base filter.

## Data

Prices come from the public [poe2scout](https://poe2scout.com) API and item names from
[RePoE](https://repoe-fork.github.io/poe2/). The app does not use the trade site's internal API,
which GGG does not allow, and never touches the game itself.

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.
