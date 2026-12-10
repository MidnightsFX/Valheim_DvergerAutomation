# Vendored: Item Favorite Framework API

Do not edit `ItemFavorites.cs`. It is a verbatim copy of the upstream Item Favorite Framework
shim, kept here so DvergerAutomation can read the player's favorites and trash flags without a
hard assembly reference. Every call is safe without the framework installed: queries answer
false, so nothing is protected and nothing is singled out as trash.

| | |
|---|---|
| Upstream | `MidnightsFX/ValheimItemFavoriteFramework` -> `ItemFavoriteFrameworkAPI/src/ItemFavorites.cs` |
| Commit    | `9f5880e` (2026-10-20) |
| Local checkout | `Valheim_Stuff/Item_Favorite_Framework` |

The full API is documented upstream in `docs/API.md`. DvergerAutomation only uses a small part of
it - see `modules/AutoStore/DepositAll.cs` and `DepositFilterPanel.cs`.

## Refreshing

Recopy `ItemFavoriteFrameworkAPI/src/ItemFavorites.cs` over this folder's copy and rebuild.
