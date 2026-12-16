# KAVS — KayKit Character Animations 1.1

The complete animation pack is already stored at `ASSETS FROM ITCH IO/KayKit_Character_Animations_1.1/`. The game uses `Rig_Medium`, because all six imported Adventurers characters use the same 23-joint Medium skeleton layout.

## Rig_Medium inventory

| FBX set | Clip records in file |
|---|---:|
| CombatMelee | 22 |
| CombatRanged | 20 |
| General | 15 |
| MovementAdvanced | 13 |
| MovementBasic | 11 |
| Simulation | 14 |
| Special | 15 |
| Tools | 29 |
| **Raw records** | **139** |

Eight records are the same technical `T-Pose` bind pose (one embedded in each FBX set). Excluding those repeated entries leaves **131 named gameplay / pose clips** plus one shared T-Pose. There are 132 unique clip names in Rig_Medium including T-Pose.

## What is covered

- Melee: one-handed, two-handed, dual wield, unarmed attacks and blocking.
- Ranged: generic one-/two-handed aim, reload and shoot; dedicated bow draw/release.
- Magic: raise, spellcast, long spellcast, shoot and summon.
- Movement: walk, run, jumps, landing, strafe, back-walk, dodge, crouch, sneak and crawl.
- Tools: chop, dig, fish, hammer, lockpick, pickaxe, saw and work variants.
- General/simulation: idle, hit, death, spawn, pickup, interact, throw, use item, sit, lie down, cheer and wave.
- Special: skeleton awakening, death, resurrection, idle, taunt and walking.

## Not player actions

`T-Pose` is a static bind pose, not an action. `Skeletons_*` clips are intended for animated skeleton enemies. `EXPERIMENTAL_Medium_Transform` is excluded from the normal player controller.

## Rig_Large

The same archive also contains six Rig_Large FBX sets with 34 raw clip records (28 named clips plus one shared T-Pose across the six files). They are not imported into the playable-character controller because the current six characters use Rig_Medium.

## Import target

The eight Rig_Medium FBX files are mirrored into:

`Assets/Game/Characters/KayKit/Animations/Rig_Medium/`

The Unity editor setup command imports them as Humanoid clips using the Mage Avatar and creates the playable controller. The archived source files remain untouched.
