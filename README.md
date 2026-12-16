# Towers of Babble: Detailed Stats

Hold **Ctrl** while pointing at a tower, and its hover box shows where its damage came from in the last wave.
It also shows what burn, heal and armor auras really do.

![A burn tower's hover box with Ctrl held](images/burn.png)

## Damage breakdown

| Line | Meaning |
|---|---|
| DAMAGE | Health it actually took off enemies, and its share of all your towers |
| FROM | Main shot, multishot, pierce, chain, splash, burn, poison, thorns or relics |
| CRITS | How often it crit, and how much of the damage that added |
| OVERKILL | Damage beyond the health an enemy had left, which is wasted |

"Killing hits do 2.3x what's needed" compares the hits that killed with the health those enemies had left.
The closer to 1x, the less you're overkilling. Burn and poison kills aren't part of that figure.

During a wave it shows that wave so far. It only reads what happens: damage and saves aren't changed.

![A crit tower wasting most of its damage](images/crit.png)

Its numbers can differ from the game's own Damage list, which counts overkill from hits, and gives each burn tick to
one tower when auras overlap. Here the burn is split by how much each tower added.

## Aura numbers

Always shown, no key needed, including in the detailed preview of a word you haven't built. Relics are counted.

| Aura | Shows | When several overlap |
|---|---|---|
| Burn Aura | Damage per second to each enemy in range (DPS) | They add up |
| Heal Aura | Health per second to each building in range (HPS), 10x that between waves | They add up |
| Armor Aura | Armor given to each building in range | They add up |
| Slow Aura | Slow % (the game already shows this one) | The strongest one wins |

![A burn aura, a heal aura and an armor aura](images/auras.png)

## Install

**1. Open the game folder.** In Steam, right-click **Towers of Babble** > **Manage** > **Browse local files**.
It's usually here:

```
C:\Program Files (x86)\Steam\steamapps\common\Towers of Babble
```

**2. Add BepInEx** (the mod loader), unless you already have it. Download
[BepInEx_win_x64_5.4.23.6.zip](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip),
open it, and copy everything inside into the game folder.

**3. Start the game from Steam, then close it.** This creates the `plugins` folder.

**4. Add the plugin.** Download
[DamageStats.dll](https://github.com/TheRealGuru/tower-of-babble-detailed-stats/releases/latest/download/DamageStats.dll)
and put it in `BepInEx\plugins`. You should end up with this:

```
Towers of Babble\
├── TowersOfBabble.exe
├── winhttp.dll
├── doorstop_config.ini
└── BepInEx\
    └── plugins\
        └── DamageStats.dll
```

**5. Play as normal from Steam.** There are no launch options to set.

Nothing when you hold Ctrl? Check that `winhttp.dll` is right next to `TowersOfBabble.exe`, not inside another folder.

To update, replace `DamageStats.dll` with the new one. To uninstall, delete it.

It works alongside the [Meta-word Planner](https://github.com/TheRealGuru/towers-of-babble-metaword-planner).

---

Unofficial fan-made plugin, not affiliated with the game's developer. Every release is
[built by GitHub](.github/workflows/build.yml) from the code in this repo. [MIT licence](LICENSE).
