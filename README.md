# POE2-Multitool

A Windows tray app for Path of Exile 2. It keeps your loot filter in step with market prices, and
shows which Ritual rewards are worth deferring. It used to be called POE2 Filter Updater.

Every hour it reads the prices of uniques, currency, runes, gems, omens and other tradeable
items in your league, sorts them into the tiers of the filter you already use, and writes the
result to your POE2 folder as `MarketFilter.filter`. Everything it has no price for stays as it is.

## Use

1. Download `POE2-Multitool-win-x64.zip` from the
   [latest release](https://github.com/khaiyah-1201/POE2-Multitool/releases/latest), unzip it and
   run `POE2-Multitool.exe`. Nothing else needs installing. The app is not signed, so Windows may
   warn that the publisher is unknown.
2. Choose your league and the filter to build on, then press **Update now**.
3. In game, open Options > Game > Item Filter and select **MarketFilter**.
4. After later updates press the reload button there. The game does not reload filters by itself,
   and tools are not allowed to press it for you.

The sidebar has four pages: **Filter**, **Ritual overlay**, **Price check** and **Prices**. The price list is split into categories,
and the search box looks in the open one.
**Value** is in Divine Orbs, in Chaos Orbs below 1 Divine, and in Exalted Orbs below 1 Chaos (the other way round while Exalted is worth more). The column beside it is all in Exalted or
all in Chaos Orbs, which the list beside the search box chooses.
**Supply** is how many are listed, or how many were traded for things sold in bulk such as currency.
Closing the window keeps the app running next to the clock. Right-click its icon to quit.
`POE2-Multitool.exe --once` does one update without a window.

Settings and the log are in `Documents\POE2-Multitool`.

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

**Filter > Editor** changes the filter you build on. Pick a category on the left or search for an item, then:

- flip the switch of a rule to show or hide it
- click a row to see its items, and drag them to another tier; right-click one to move or remove it
- click its label to change colours, text size, sound, beam, map icon and limits such as stack size or item level
- press **Add rule** to make a rule of your own for items you choose; it goes before all others
- turn on **Advanced** for the rules few people change, such as extra looks and salvage

Changes are saved as you make them and written with the next update. They are kept apart from the filter,
so they stay when prices or the filter itself change. A dot marks what you changed. **Reset this rule**, **Reset** and **Reset all** undo your changes. It needs a filter made by NeverSink or FilterBlade.

## Auto adjust

Every category with price tiers has an **Auto adjust** switch, on by default. It moves items to the tier of your filter that
their current price asks for, at every update:

| Tier | Worth from | Uniques |
|---|---|---|
| S | 1 Divine | Tier 1 |
| A | 1 Chaos | Tier 2 |
| B | 3 Exalted | Tier 3 |
| C | 1 Exalted | Low value |
| D | less | Low value |

Chaos and Exalted swap places while an Exalted Orb is worth more than a Chaos Orb, as early in a league.
The tiers keep the look, sound and visibility they have in your filter, so an item that drops to a hidden tier is hidden.
Items without a price stay where they are. Drag an item to another tier and it stays there; right-click it and
choose **Let its price decide** to undo that. You can also right-click an item on the **Prices** page to choose its tier or hide it.
A unique is chosen by its base, because that is all the game shows before it is identified. The values are `TierSDivine` to `TierCThird`
in `settings.json`. It needs a filter made by NeverSink or FilterBlade.

## Price check

Turn on **Check items I copy**, point at an item in the game and press Ctrl+C. Its price appears beside it. The app reads the
clipboard once per copy and uses the prices it already has, so checking sends nothing.

Copy a rare and a panel opens beside your inventory instead. Tick the stats that matter, change their limits and press **Search**:
the trade site's own page loads below them. It asks you to sign in there once; the app does not see your password. Each press loads
the page once, and you are warned before you search so fast that the site locks you out. No tool like this is approved by GGG.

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
  base, it goes to the filter's tier for shared bases.
- A unique with fewer than 5 listings is not moved to tier 1 or to a lower tier.
- Crafting bases, waystones and gold have no tiers by name, so they follow your filter. Uncut gems do too, except that levels worth something always show, even low ones.

## Data

Prices come from the economy API of [poe.ninja](https://poe.ninja/poe2/economy), which updates them about
once an hour. Item names and omen pictures come from [RePoE](https://repoe-fork.github.io/poe2/). The app does not use the trade site's internal API,
which GGG does not allow, and never touches the game itself.

Rare rules are based on [NeverSink's filter](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2)
(MIT licence, see `THIRD-PARTY-NOTICES.md`).

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.
