# Using the Autosorter's chests from another mod

Your mod can read what is in the chests that Autosorters link, and pay with it: for one Autosorter, or for all of them that cover a point together.

| To | Call |
|---|---|
| Find Autosorters, all of them or those that cover a point | `API.GetAutosorters()`, `API.GetAutosorters(point)` |
| Get the chests of one Autosorter | `API.GetChests(autosorter)` |
| Get the chests of all Autosorters that cover a point | `API.GetChests(point)` |
| Count what they hold | `API.GetResources(autosorter)`, `API.GetResources(point)`, `API.GetResources(chests)` |
| Pay with it | `API.Prepare(chests, items)`, then `API.Take(chests, items)` |
| Show the button that turns crafting from storage on and off | `API.AddSwitch(window)` |

Valheim Armory Evolution feeds its stations this way, in [LinkedChests.cs](https://github.com/MidnightsFX/Valheim_Armory_Evolution/blob/master/ValheimArmoryEvolution/modules/Forging/LinkedChests.cs).

## Getting started

Copy [API.cs](API.cs) into your mod as it is. You need no reference to this mod's dll, and without this mod every call does nothing: lists come back empty, `Prepare` says `Short` and `Take` returns false.

Calls made while a world is loaded need nothing more. If you ask `API.IsAvailable` from your plugin's `Awake`, name this mod as a soft dependency, so that yours starts after it:

```csharp
[BepInDependency(DvergerAutomation.API.PluginGUID, BepInDependency.DependencyFlags.SoftDependency)]
```

## What counts

- Items go by their shared name, such as `$item_bronze`, as `Inventory.CountItems` takes it.
- Everything is as the local player has it: only chests they may open, and none on a dedicated server.
- There are no chests while the server has the Autosorter turned off or the player has switched crafting from storage off.
- An Autosorter covers a point within its range, which its Surtling Cores extend. One that needs a core and has none covers nothing.
- A chest that several Autosorters link is there once. At a crafting station's position, `GetChests` gives the chests that station crafts from.
- Enchanted gear is never counted or taken.

## Paying

Vanilla crafting and building are taken care of. This is for a mod that charges for something itself.

```csharp
List<Container> chests = API.GetChests(station.transform.position);
Dictionary<string, int> lacking = new Dictionary<string, int> { { "$item_bronze", 9 - player.GetInventory().CountItems("$item_bronze") } };

switch (API.Prepare(chests, lacking)) {
    case API.Supply.Ready:
        API.Take(chests, lacking);
        // Take the rest from the player, and hand over what they paid for.
        break;
    case API.Supply.Waiting:
        // Ask again next frame, and give up after a few seconds.
        break;
}
```

- **Prepare** has to come first in multiplayer. A chest may be run by another player's game, which hands it or the materials over within moments. Only what is here can be spent.
- **Take** takes everything or nothing, so hand nothing over when it returns false.
- What was sent for and never taken goes back to its chest by itself.
- Never remove items from a linked chest yourself. When another player's game runs it, your change is lost or undoes theirs.
- When you take the rest with `Player.ConsumeResources`, leave out what the chests have paid, or this mod takes it from them again.

## Texts

Two texts of this mod, in the player's language, are yours to use: `$DA_storage_count`, "$1 in linked chests", and `$DA_storage_waiting`, for when you give up waiting.

## Versions

The API is in Dvergr Automation from version 0.14.0 on. `API.ApiVersion` is the version of the file you copied, and `API.InstalledApiVersion` that of the mod the player has, or 0 without it or with one from before the API. You need to compare them only for a call that a later version added.
