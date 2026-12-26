# POE2-Multitool

A Windows tray app for Path of Exile 2. It keeps your loot filter in step with market prices, and
shows which Ritual rewards are worth deferring. It used to be called POE2 Filter Updater.

Every hour it reads the prices of uniques, currency, runes, gems, omens and other tradeable
items in your league, sorts them into value tiers, and writes `MarketFilter.filter` to your
POE2 folder. Its rules sit on top of a filter you already use, so everything it has no price
for keeps your normal styling.

## Use

1. Download `POE2-Multitool-win-x64.zip` from the
   [latest release](https://github.com/khaiyah-1201/POE2-Multitool/releases/latest), unzip it and
   run `POE2-Multitool.exe`. Nothing else needs installing. The app is not signed, so Windows may
   warn that the publisher is unknown.
2. Choose your league and the filter to build on, then press **Update now**.
3. In game, open Options > Game > Item Filter and select **MarketFilter**.
4. After later updates press the reload button there. The game does not reload filters by itself,
   and tools are not allowed to press it for you.

The sidebar has three pages: **Filter**, **Ritual overlay** and **Prices**. The price list is split into categories,
and the search box looks in the open one.
The list beside the search box switches prices between Exalted and Chaos Orbs; the filter itself is not affected.
**Supply** is how many are listed, or how many were traded for things sold in bulk such as currency.
Closing the window keeps the app running next to the clock. Right-click its icon to quit.
`POE2-Multitool.exe --once` does one update without a window.

| Tier | Worth at least (Divine Orbs) |
|------|------|
| S | 5 |
| A | 1 |
| B | 0.2 |
| C | 0.03 |

Settings and the log are in `Documents\POE2-Multitool`. Tier limits can be changed in `settings.json`.

## Rare strictness

Rares cannot be priced, so they are ranked the way NeverSink's filter does it: by base type,
unidentified tier and item level. **Rare strictness** picks one of NeverSink's seven levels, from
Soft (most rares) to Uber plus strict (fewest), for:

- rare gear found in maps
- magic gear with an unidentified tier of 2 or higher

The level is applied to the filter you build on, so its base ranks, styles and special cases stay.
Everything else keeps your filter's own strictness. "Same as my filter" changes nothing. The setting
needs a filter made by NeverSink or FilterBlade; without a filter of your own, the app downloads
NeverSink's official semi-strict one.

## Build from source

Install the [.NET SDK](https://dotnet.microsoft.com/download) (7 or later) and run
`dotnet run --project src/App -c Release`.

## Edit the filter

**Filter > Editor** changes the filter you build on, laid out like FilterBlade. Open a category or search for an item, then:

- click the checkmark to show or hide a rule
- click a row to see its items, and drag them to another tier; right-click one to move or remove it
- click the palette to change colours, text size, sound, beam, map icon and limits such as stack size or item level
- press **Add rule** to make a rule of your own for items you choose; it goes before all others

Changes are saved as you make them and written with the next update. They are kept apart from the filter,
so they stay when prices or the filter itself change. A rule whose look or visibility you edited goes before price highlights
for the items it lists. **Reset this rule** and **Reset all** undo your changes. It needs a filter made by NeverSink or FilterBlade.

To set one priced item by hand, right-click it on the **Prices** page and choose a tier or **Hide**.
A unique is chosen by its base, because that is all the game shows before it is identified.

## Highlight style

**Match my filter** copies the colours, sounds, beams and icons your NeverSink or FilterBlade filter uses
for its own value tiers, so the market highlights blend in with any style, dark mode included. **Dark** puts
every tier on a dark background. **Bright** uses filled, high-contrast labels.

**Edit styles...** changes the colours, text size, sound, beam and map icon of each value tier, with a live
preview. Labels you edit keep your look; the others keep following the chosen style.

## Ritual overlay

Turn on **Show what to defer** and open the Ritual window with its in-game key (usually V).
Uniques, omens and other Ritual items get a price, and those worth deferring a green frame. You choose from
what value. Press the rescan key (F9) after a reroll, or if you opened the window with the mouse.
With **Rescan when I click reroll** on, your click on the reroll button scans the new items by itself. If it reads them before they have all appeared, raise **Wait after reroll**.
When it cannot name an item, it keeps that part of the picture as `ritual-unread.png` in `Documents\POE2-Multitool`. Nothing is uploaded.

The app finds the window by its grid, at any resolution, and compares the item pictures with the game's own.
It takes one picture of the game window per key press or reroll click, keeps it only in memory, and never sends anything to
the game. An item it does not recognise shows **?**. Prices ignore what an item costs in Tribute.
The game must run windowed or borderless. The first time, about 10 MB of item pictures are downloaded.

## Limits

- **Rares have no market price here.** A rare's value comes from its mods, and filters cannot see
  the mods of unidentified items. See Rare strictness above.
- **Unidentified uniques only show their base type.** When a valuable and a cheap unique share a
  base, the base is shown one tier lower than the valuable one.
- Prices with fewer than 5 listings (or units traded, for things sold in bulk) are capped at tier B.
- Items worth less than tier C are left to the base filter.

## Data

Prices come from the economy API of [poe.ninja](https://poe.ninja/poe2/economy), which updates them about
once an hour. Item names and omen pictures come from [RePoE](https://repoe-fork.github.io/poe2/). The app does not use the trade site's internal API,
which GGG does not allow, and never touches the game itself.

Rare rules are based on [NeverSink's filter](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2)
(MIT licence, see `THIRD-PARTY-NOTICES.md`).

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.
