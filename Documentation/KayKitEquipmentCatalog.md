# KAVS — KayKit Equipment & Animation Binding Catalog

Source: KayKit Adventurers 2.0 FREE, Unity-ready FBX export. Original archives under `ASSETS FROM ITCH IO` remain unchanged.

## ID rules

IDs identify an individual model asset, not a gameplay class. Color variants and open/closed variants receive separate IDs. Any of the six characters may use any item; the current Mage is only the first test character. No weapon is attached by default.

Machine-readable catalog: `Assets/Game/Characters/KayKit/Resources/KayKitEquipmentCatalog.json`.

## Imported models

There are **31 item models** in `Assets/Game/Characters/KayKit/Equipment/`. The five texture atlases in the original Unity-ready export are character textures and are not equipment props.

| ID | Model | Type | Animation profile |
|---|---|---|---|
| `KAV-WPN-0001` | `axe_1handed.fbx` | weapon (one-handed) | `melee_1h` |
| `KAV-WPN-0002` | `axe_2handed.fbx` | weapon (two-handed) | `melee_2h` |
| `KAV-WPN-0003` | `dagger.fbx` | weapon (one-handed / dual-wield) | `melee_1h_dual` |
| `KAV-WPN-0004` | `sword_1handed.fbx` | weapon (one-handed) | `melee_1h` |
| `KAV-WPN-0005` | `sword_2handed.fbx` | weapon (two-handed) | `melee_2h` |
| `KAV-WPN-0006` | `sword_2handed_color.fbx` | weapon (two-handed) | `melee_2h` |
| `KAV-WPN-0007` | `bow.fbx` | weapon (two-handed) | `bow` |
| `KAV-WPN-0008` | `bow_withString.fbx` | weapon (two-handed) | `bow` |
| `KAV-WPN-0009` | `crossbow_1handed.fbx` | weapon (one-handed) | `ranged_1h` |
| `KAV-WPN-0010` | `crossbow_2handed.fbx` | weapon (two-handed) | `ranged_2h` |
| `KAV-WPN-0011` | `staff.fbx` | weapon (two-handed) | `magic` |
| `KAV-WPN-0012` | `wand.fbx` | weapon (one-handed) | `magic` |
| `KAV-FCS-0001` | `spellbook_closed.fbx` | focus (one- or two-handed presentation) | `spellbook_generic` |
| `KAV-FCS-0002` | `spellbook_open.fbx` | focus (one- or two-handed presentation) | `spellbook_generic` |
| `KAV-SHD-0001` | `shield_badge.fbx` | shield (left hand) | `shield_block` |
| `KAV-SHD-0002` | `shield_badge_color.fbx` | shield (left hand) | `shield_block` |
| `KAV-SHD-0003` | `shield_round.fbx` | shield (left hand) | `shield_block` |
| `KAV-SHD-0004` | `shield_round_barbarian.fbx` | shield (left hand) | `shield_block` |
| `KAV-SHD-0005` | `shield_round_color.fbx` | shield (left hand) | `shield_block` |
| `KAV-SHD-0006` | `shield_spikes.fbx` | shield (left hand) | `shield_block` |
| `KAV-SHD-0007` | `shield_spikes_color.fbx` | shield (left hand) | `shield_block` |
| `KAV-SHD-0008` | `shield_square.fbx` | shield (left hand) | `shield_block` |
| `KAV-SHD-0009` | `shield_square_color.fbx` | shield (left hand) | `shield_block` |
| `KAV-AMM-0001` | `arrow_bow.fbx` | ammunition (bow / hand) | `bow_ammunition` |
| `KAV-AMM-0002` | `arrow_bow_bundle.fbx` | ammunition (inventory prop) | `bow_ammunition` |
| `KAV-AMM-0003` | `arrow_crossbow.fbx` | ammunition (hand / crossbow) | `crossbow_ammunition` |
| `KAV-AMM-0004` | `arrow_crossbow_bundle.fbx` | ammunition (inventory prop) | `crossbow_ammunition` |
| `KAV-AMM-0005` | `quiver.fbx` | ammunition (back attachment) | `quiver` |
| `KAV-CNS-0001` | `smokebomb.fbx` | consumable (one hand) | `throwable` |
| `KAV-PRP-0001` | `mug_empty.fbx` | prop (one hand) | `mug_generic` |
| `KAV-PRP-0002` | `mug_full.fbx` | prop (one hand) | `mug_generic` |

### Animation bindings

- **One-handed melee:** `Melee_1H_Attack_Chop`, `Melee_1H_Attack_Jump_Chop`, `Melee_1H_Attack_Slice_Diagonal`, `Melee_1H_Attack_Slice_Horizontal`, `Melee_1H_Attack_Stab`.
- **Two-handed melee:** `Melee_2H_Attack_Chop`, `Melee_2H_Attack_Slice`, `Melee_2H_Attack_Spin`, `Melee_2H_Attack_Spinning`, `Melee_2H_Attack_Stab`.
- **Dual wield:** `Melee_Dualwield_Attack_Chop`, `Melee_Dualwield_Attack_Slice`, `Melee_Dualwield_Attack_Stab`.
- **Shield:** `Melee_Block`, `Melee_Blocking`, `Melee_Block_Hit`, `Melee_Block_Attack`.
- **Bow:** aim with `Ranged_Bow_Aiming_Idle` / `Ranged_Bow_Idle`, draw with `Ranged_Bow_Draw` / `Ranged_Bow_Draw_Up`, fire with `Ranged_Bow_Release` / `Ranged_Bow_Release_Up`. The draw and fire stages are separate catalog actions.
- **Crossbow / generic 1H ranged:** `Ranged_1H_Aiming`, `Ranged_1H_Reload`, `Ranged_1H_Shoot`, `Ranged_1H_Shooting`.
- **Generic 2H ranged:** `Ranged_2H_Aiming`, `Ranged_2H_Reload`, `Ranged_2H_Shoot`, `Ranged_2H_Shooting`.
- **Magic:** `Ranged_Magic_Raise`, `Ranged_Magic_Shoot`, `Ranged_Magic_Spellcasting`, `Ranged_Magic_Spellcasting_Long`, `Ranged_Magic_Summon`.
- **Throwables:** `Throw`. **General interaction:** `Use_Item`, `Interact`.
- **Chopping tools:** `Chop`, `Chopping`.
- **Ammunition models:** arrow/bolt/quiver objects are projectile or carrying props; their actions are driven by the bow/crossbow ID, not by the projectile ID.

The catalog stores these clip names per item ID. Runtime lookup is exposed through `KayKitEquipmentCatalog`; `KayKitAnimationDriver.PlayItemAction(itemId, action)` resolves the selected clip and plays its state in the generated controller.

## Missing prop models

The animation pack has actions for these tools, but the currently imported Adventurers equipment pack has no corresponding prop model:

| Missing model | Available animation clips |
|---|---|
| Pickaxe | `Pickaxe`, `Pickaxing` |
| Hammer | `Hammer`, `Hammering` |
| Saw | `Saw`, `Sawing` |
| Fishing rod | `Fishing_Cast`, `Fishing_Idle`, `Fishing_Reeling`, `Fishing_Catch` and related fishing clips |
| Lockpick | `Lockpick`, `Lockpicking` |
| Shovel / digging tool | `Dig`, `Digging` |

There is also no rifle/firearm model, although the animation pack contains generic 1H/2H ranged actions and `Running_HoldingRifle`. There is no separate fragmentation-grenade model: `smokebomb.fbx` is a smoke bomb. No spear, mace or polearm model is present in this imported set.

## Missing or non-specific animations for existing props

The pack has broad combat coverage, but animation naming is mostly by grip/weapon family rather than by individual model:

- No axe-specific or sword-specific clips; one-handed and two-handed families are reused by the corresponding weapon IDs.
- Crossbows use generic `Ranged_1H_*` / `Ranged_2H_*` clips; there are no clips explicitly named for crossbows.
- No dedicated shield bash animation; blocking and block-hit clips exist.
- No dedicated spellbook opening/closing or book-holding sequence. Generic item interaction and magic casts are mapped.
- No dedicated smoke-bomb pin-pull/arming sequence; only generic `Throw` / `Use_Item`.
- No drinking/sipping animation for either mug.
- No explicit quiver equip/stow or arrow retrieval animation; bow draw/release is available.
- No general weapon draw/sheath/equip animation.

These are coverage gaps, not broken bindings. The current profiles deliberately reuse the closest available clips.

## Character and crouch setup

The first test character is **Mage**, selected because the pack includes the full magic set and it is a convenient universal rig test. This is not a class restriction. The six character models share the `Rig_Medium` joint layout.

The current player controller did not previously expose crouch input or reduce the CharacterController capsule. This change adds keyboard **C**, gamepad **B / East button**, and a **CROUCH** button to the existing UI Toolkit touch-control prefab. It adds a crouch speed, gradual capsule-height adjustment, a stand-up clearance check and camera lowering. The generated Animator uses `Crouching` while stationary and `Sneaking` while moving. The touch-control prefab auto-resolves the object tagged `Player`; it still needs to be placed in the active mobile scene to appear on screen.

## Unity setup

After the project syncs and Git LFS has checked out the FBX binaries, open `SampleScene` and run:

`KAVS → Characters → Build and bind KayKit Mage`

The editor tool configures the Mage Humanoid Avatar, imports the eight Rig_Medium animation FBXs against that Avatar, generates the Animator Controller and Mage prefab, then replaces the current Starter Assets visual under the existing Player controller. It preserves the CharacterController, input, and Cinemachine camera target. It does not attach any equipment.

The scene/prefab/controller assets are generated by Unity Editor when this command runs; they are not claimed as generated or play-tested in this repository commit.
