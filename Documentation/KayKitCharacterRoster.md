# KAVS — KayKit Character Roster

The six imported Adventurers are visual character choices, not fixed gameplay classes:

- Barbarian
- Knight
- Mage
- Ranger
- Rogue
- Rogue_Hooded

All six models use the same `Rig_Medium` joint layout and can share the same animation library. Any character may use any weapon or tool. No weapon is permanently attached to a character and no item is class-locked.

## Current test character

**Mage** is selected as the first Unity integration target because it exercises the magic animation family. This is only the current test model; it does not define the character's allowed equipment.

## Unity source location

`Assets/Game/Characters/KayKit/Source/`

The original package archive remains under `ASSETS FROM ITCH IO/KayKit_Adventurers_2.0_FREE/`. There is no "Barbarian Large" model in this roster.

## Animation compatibility

The full KayKit Character Animations 1.1 pack is stored under `ASSETS FROM ITCH IO/KayKit_Character_Animations_1.1/`. Its eight `Rig_Medium` animation sets are mirrored into the Unity Assets folder by the project changes. All six character skeletons were checked against the animation rig's 23 joint names; they match.

## Source and license

KayKit Adventurers Character Pack 2.0 and KayKit Character Animations 1.1. Both archive `License.txt` files declare CC0.
