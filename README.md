# Trash barrels for ModernUO

Public trash barrels beside the banks, as on the official shards. One command, `[TrashBarrels`, puts 26 of them in the world
and takes them out again. On any other map, a custom one included, it can [find the banks by itself](#finding-the-banks-of-any-map).

The trash barrel players place in their houses ("I wish to place a trash barrel") is ModernUO's own. This module doesn't
change it: it adds a separate barrel for the towns, where ModernUO has none. It changes none of ModernUO's own code.

## The barrel

- It looks like the house barrel. Nobody can move it, and an axe does nothing to it.
- What a player drops onto it, or into its open window, is **deleted at once and can't be brought back**. The barrel answers
  with a line overhead.
- It takes any weight and any number of items, also a bag that holds 125. The house barrel refuses such a bag, because the
  bag itself counts as the 126th item.
- With a [delay](#settings) it works like the house barrel instead: it empties some time after the last item went in, and
  at once when it holds 50 items. **Until it empties, anyone can open it and take things out.**

Staff can put one anywhere with `[add PublicTrashBarrel`.

## What it needs

- ModernUO. It was tested on a clean copy of commit `ad44b97a5`: installed as below, with ModernUO's own decoration and
  spawners in the world.
- The client's usual maps, for the 26 spots. On a map you have changed, look at the "blocked" lines of the report, and at
  the places themselves, or let the command [find the banks](#finding-the-banks-of-any-map).

## Install

Stop the server first. Run every command from the ModernUO folder, the one that holds `ModernUO.slnx`.

1. Put this repository in `Projects/UOContent/Custom/TrashBarrels`:
   ```sh
   git clone https://github.com/Kol-ri/modernuo-trash-barrels Projects/UOContent/Custom/TrashBarrels
   ```
2. Copy its data file and its serialization file to where ModernUO looks for them:
   ```sh
   cp Projects/UOContent/Custom/TrashBarrels/data/TrashBarrels.json Distribution/Data/
   cp Projects/UOContent/Custom/TrashBarrels/Migrations/*.json Projects/UOContent/Migrations/
   ```
3. Keep the module's tests out of the server. In `Projects/UOContent/UOContent.csproj`, add this above the last line,
   `</Project>`. Without it the build fails.
   ```xml
       <ItemGroup>
           <Compile Remove="Custom/TrashBarrels/tests/**" />
       </ItemGroup>
   ```
4. Build as you always do, for example:
   ```sh
   dotnet build Projects/Application/Application.csproj -c Release
   ```
5. Start the server. As an administrator, type `[TrashBarrels` to see what is missing, `[TrashBarrels confirm` to place it,
   and `[save`.

## Commands

For administrators:

| Command | What it does |
|---|---|
| `[TrashBarrels` | Only reports: per facet, how many barrels are planned, present, missing and blocked, and why a spot is blocked |
| `[TrashBarrels confirm` | Places what is missing. Running it again adds nothing |
| `[TrashBarrels remove` | Removes the barrels the command placed, on every facet, with anything still in them. Also those `find` placed |
| `[TrashBarrels find <facet>` | Only reports: the banks on that facet, and a spot for a barrel at each, or why there is none |
| `[TrashBarrels find <facet> confirm` | Places those barrels |

- Type `[save` afterwards.
- The command knows its own barrels, also after a restart, and also when you have moved one. One you deleted comes back with
  the next `confirm`.
- A barrel you added by hand is never counted or removed.
- A spot is blocked if another trash barrel, a spawner or a teleporter is on the tile, a house covers it, or there is no
  room. A blocked spot is skipped.

## Finding the banks of any map

`[TrashBarrels find Felucca` looks for the banks itself, so it works on every facet the server has, also on a custom map. The
setting `trashBarrels.facets` doesn't matter to it.

**Look at each spot before you `[save`.** The command knows walls, doors and roofs, but not what a place looks like or what
you use it for. `[go <x> <y> <z>` takes you to a spot from the report once you are on that facet. Delete a barrel you don't
like, and put one where you want it with `[add PublicTrashBarrel`: the bank then counts as having one.

How it chooses:

1. **The banks.** It takes the bankers and minters who are in the world at that moment, so load the spawners first. Bankers
   within 16 tiles of each other are one bank. Bankers in a player's house or a travelling camp, and gypsy bankers, don't
   count.
2. **Banks that have a barrel** close by are skipped, also if you added it by hand. So a second `confirm` adds nothing, and
   on the ordinary maps `find` only fills gaps. There, run `[TrashBarrels confirm` first.
3. **The way out.** It walks from the banker, or from the customers' side of the counter, to the nearest place under the open
   sky. Closed doors are no obstacle, locked ones are. A courtyard, a balcony or a hall without a roof doesn't count as
   outside. If a bank has more than one door, the one with a bank sign by it comes first.
4. **The spot.** From there it walks on, 3 to 12 steps, and keeps to the outside or right under the eaves. A tile must pass the
   same rules as the 26 spots: room for the barrel, not beside a door or teleporter, not on stairs, nothing else on the tile,
   no house, and no way past it that becomes one tile wide. Of the tiles that pass it prefers one close to the door, with a
   wall behind it, where no building hides it from view.

If no tile passes, the bank is left out, and the report says why. This also happens to a banker who is walled in on all sides.

- Bankers walk about, and the best tile can change with them. `confirm` places the spots the last report gave, as long as they
  are still good.
- The server stands still while it searches: less than a second the first time, about a tenth of a second after that.
- These barrels keep an id of their own, such as `found:Felucca:1000,2000,0`. They never count as one of the 26 planned spots:
  the ordinary report gives their number in a line of its own.

Tried on the 26 banks below as if they had no barrel, it finds a spot at 25. The one it leaves out is the south bank in Ver Lor
Reg, where the bankers are walled in.

## Settings

All optional. Add them under `settings` in `Distribution/Configuration/modernuo.json`, with the value in quotes. They are read
at start-up, and the server doesn't write them there itself.

| Setting | Default | Meaning |
|---|---|---|
| `trashBarrels.emptyAfterSeconds` | `0` | How long a barrel keeps things after the last one went in. `0` deletes at once; `180` is what the house barrel does. At most a day (`86400`) |
| `trashBarrels.facets` | `Trammel, Ilshenar, Malas, Tokuno, TerMur` | The facets to place barrels on, separated by commas |

For example, barrels that empty three minutes after the last item went in, on Trammel and Malas only. Add the two lines to
the `settings` that are already there, and restart the server:

```json
  "settings": {
    "trashBarrels.emptyAfterSeconds": "180",
    "trashBarrels.facets": "Trammel, Malas",
```

- The delay applies to every public barrel, those added by hand included. The countdown starts again after a restart if
  something is inside.
- Only these five facets have spots. Any other name gives one warning in the log and is skipped. For other facets, use
  [`find`](#finding-the-banks-of-any-map).
- Taking a facet out of the list doesn't remove what is already there. `[TrashBarrels remove` does, on every facet; then
  `confirm` places the rest again.

## The spots

One per bank building, outside and a few steps from the entrance. Each was checked on the maps of a current client: there is
room, it is not beside a door or on stairs, and no way past it becomes one tile wide.

Each was also checked in a world with ModernUO's own decoration and spawners (`[Decorate`, `[DecorateMag`, `[SignGen` and
the rest). Nothing stands on a spot, and every barrel can be reached.

| Facet | Bank | Spot |
|---|---|---|
| Trammel | Britain, First Bank | 1435 1693 0 |
| Trammel | Britain, east bank | 1656 1614 20 |
| Trammel | Buccaneer's Den | 2726 2191 0 |
| Trammel | Delucia | 5275 3988 37 |
| Trammel | Floating Emporium | 4557 2324 -2 |
| Trammel | Jhelom | 1326 3776 0 |
| Trammel | Magincia (the bankers stand in the open) | 3731 2150 20 |
| Trammel | Minoc | 2501 560 0 |
| Trammel | Moonglow | 4474 1176 0 |
| Trammel | New Haven | 3484 2580 15 |
| Trammel | Nujel'm | 3768 1317 0 |
| Trammel | Papua | 5680 3144 -6 |
| Trammel | Serpent's Hold | 2890 3478 15 |
| Trammel | Skara Brae | 599 2152 0 |
| Trammel | Trinsic, branch bank | 1819 2824 0 |
| Trammel | Trinsic, Royal Bank | 1904 2694 0 |
| Trammel | Vesper, the Mint | 2896 678 0 |
| Trammel | Wind | 5340 88 15 |
| Trammel | Yew (at the abbey's door; the bank is deep inside) | 637 856 0 |
| Ilshenar | Gypsy camp with a bank building | 1613 553 -19 |
| Ilshenar | Ver Lor Reg, north bank | 848 607 -40 |
| Ilshenar | Ver Lor Reg, south bank | 848 678 -40 |
| Malas | Luna (east stairs) | 1013 524 -70 |
| Malas | Umbra | 2053 1336 -85 |
| Tokuno | Zento | 724 1252 25 |
| Ter Mur | Royal City | 851 3447 -20 |

Which banks have a banker depends on the expansion: ModernUO's own spawners put bankers in Ver Lor Reg only before Stygian
Abyss, and in New Haven, the Floating Emporium and Royal City only from Stygian Abyss on. The command places every barrel it
has room for, banker or not.

Royal City stays without bankers if you load the spawners with the button in `[admin`: that skips Ter Mur. Load them with
`[GenerateSpawners Data/Spawns/post-uoml/termur/**.json`.

Left out:

- **Felucca** is not in the list: no spots were checked there. `[TrashBarrels find Felucca` finds its banks and proposes a
  spot at each: see [Finding the banks of any map](#finding-the-banks-of-any-map).
- **Old Haven** (Trammel): on the maps of a current client its bank is a ruin. ModernUO puts bankers there only before
  Stygian Abyss.
- **Gypsy wagons and travelling bankers' camps** (Ilshenar): no bank building.

To add or move a spot, edit `Distribution/Data/TrashBarrels.json`. The barrel in the world keeps the `id` of its spot, so
never change or reuse one. A barrel that is already there doesn't move with its spot: `remove`, then `confirm`.

## The tests (optional)

In `Projects/UOContent.Tests/UOContent.Tests.csproj`, add this above the last line, `</Project>`:

```xml
    <ItemGroup>
        <Compile Include="../UOContent/Custom/TrashBarrels/tests/**/*.cs" LinkBase="Tests/TrashBarrels" />
    </ItemGroup>
```

Then:

```sh
dotnet test Projects/UOContent.Tests/UOContent.Tests.csproj "-p:SolutionDir=$PWD/" --filter "FullyQualifiedName~TrashBarrel"
```

One test checks every spot on the client's maps, by the same rules `find` uses. It finds the client files through the
server's own `modernuo.json`, or in the folder named by the environment variable `MODERNUO_CLIENT_FILES`, and is skipped
without them.

## Removing it

1. In game: `[TrashBarrels remove`. Barrels you added by hand go with `[global delete where PublicTrashBarrel`. Then
   `[save`, and stop the server.
2. Delete `Projects/UOContent/Custom/TrashBarrels`, `Distribution/Data/TrashBarrels.json` and
   `Projects/UOContent/Migrations/Server.Items.PublicTrashBarrel.v0.json`.
3. Take the lines you added out of the two project files, and any `trashBarrels.` lines out of `modernuo.json`. Build.
4. Start the server once in a terminal, where you can type. It asks:
   `Type 'Server.Items.PublicTrashBarrel' was not found. Delete all of those types? (y/n)`. Answer `y`, and `[save` when it
   is up. It doesn't ask again.

It asks even when no barrel is left, because a ModernUO save remembers every kind of item it has ever held. After step 1
nothing is lost by the `y`. Without step 1, it deletes the barrels that are still there. Any other answer stops the server,
and so does a start without a terminal, such as a service or a container in the background.

## Licence

GPL 3, as [ModernUO](https://github.com/modernuo/ModernUO), on which this is built: see [LICENSE](LICENSE). This is not an
official ModernUO project.
