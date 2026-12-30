# Changelog

## v1.1.0 (Unreleased)

- `[TrashBarrels find <facet>`: finds the banks of any facet by their bankers, custom maps included, and proposes a spot for a
  barrel at each. `[TrashBarrels find <facet> confirm` places them. A bank with a barrel close by is skipped, and one without a
  good tile is left out. Look at each spot before you save.
- If a bank has more than one door, `find` prefers the one with the bank sign.
- `[TrashBarrels remove` takes these barrels away too, and `[TrashBarrels` gives their number in a line of its own.
- The rules for a good spot moved from the test into the module (`SpotRules.cs`), and the test uses them there.
- No new file to copy, and no change to the world save.

## v1.0.0 (2026-12-30)

First version. Built and tested on ModernUO `ad44b97a5`.

- `PublicTrashBarrel`: a trash barrel for public places. What is dropped in is deleted at once, or after a countdown.
- `[TrashBarrels`, `[TrashBarrels confirm` and `[TrashBarrels remove`: 26 barrels beside the banks of Trammel, Ilshenar,
  Malas, Tokuno and Ter Mur.
- `trashBarrels.emptyAfterSeconds` and `trashBarrels.facets`.
- Tests, one of which checks every spot on the client's own maps.
