# Toon Trees Lite

Two anime-style trees for Godot 4, ready to drop in a scene: an **oak** and a **sakura**, drawn by
the leaf and bark shaders of [Toon Trees](#the-full-pack). Free to use in your games.

New here? [START_HERE.md](START_HERE.md) gets you from the zip to a tree in your scene in a few
minutes. This file is the full reference.

![The oak and the sakura in the demo](docs/lite.jpg)

- **Leaf cards that read as volumes**: the cards turn to the camera, but their light comes from
  the mass of leaves they belong to, so the crown shades as soft painted balls of foliage, light
  on top and darker underneath, with a glint and a rim where the sun catches it.
- **Painted bark**: long soft strokes in two tones, darkening as the wood runs into the leaves.
- **Wind**: the crown leans downwind as a gust reaches it and every card shivers on its own; the
  limbs move with the leaves.
- **Your own colours**: a crown is two colours, the shade underneath and the light on top, and the
  bark one more. Change them in the material and every copy of the tree follows.
- **Ready to drop in**: one scene per tree with a trunk collider, plus the meshes alone for a
  MultiMesh or a foliage painter.

## What's inside

![What's in the pack](docs/whats_in_the_pack.jpg)

| Path | What it is |
|---|---|
| `addons/toon_trees_lite/trees/oak.tscn`, `sakura.tscn` | the trees, each with a cylinder collider round its trunk |
| `addons/toon_trees_lite/trees/oak_mesh.res`, `sakura_mesh.res` | the meshes on their own (bark and leaves, two surfaces) |
| `addons/toon_trees_lite/shaders/` | `toon_foliage` (leaves, and its include) and `toon_bark` (wood) |
| `addons/toon_trees_lite/materials/` | `leaves_oak`, `leaves_sakura`, `bark_brown` |
| `addons/toon_trees_lite/textures/` | the two leaf masks |
| `addons/toon_wind/` | the **ToonWind** node that drives the wind (MIT) |
| `demo/lite_demo.tscn` | the two trees on a lawn under a toon sky (demo download only) |

| Tree | Size (w x h x d) | Triangles | Vertices |
|---|---|---|---|
| Oak | 14 x 13 x 14 m | 7,304 (bark 5,140, leaves 2,164) | 6,408 |
| Sakura | 15.5 x 10.4 x 14.3 m | 9,174 (bark 6,480, leaves 2,694) | 8,090 |

The leaves carry LODs, which Godot swaps in as the tree gets farther away. The leaf cards are
alpha scissor: no sorting, and shadows like any opaque mesh.

## Requirements

Godot **4.4 or later**. Made on 4.7.1, and checked on 4.4.1, 4.5.2, 4.6.3, 4.7.1 and 4.7.2 with
the Forward+, Mobile and Compatibility renderers, on Windows.

Under Compatibility, a scene lit by a sun that casts shadows draws noticeably lighter than under
the other two. Godot does this with any material: an empty project with a plain sphere shows the
same difference. Lower the sun's energy under Compatibility if the colours must match.

Phones and the web were not checked. Under Compatibility, the renderer the web uses, the leaf
shader may need more varyings (what passes from the vertex to the pixel stage) than the smallest
OpenGL ES GPUs give, so try it on the phones you aim at. The Mobile renderer (Vulkan) has no such
limit.

## Install

1. Copy `addons/toon_trees_lite/` and `addons/toon_wind/` into your project.
2. Enable **Toon Trees Lite** under **Project > Project Settings > Plugins**.

Every Toon pack ships an `addons/toon_wind` folder, with its version in `VERSION` at the top of
`toon_wind.gd` (1.1.0 in this pack). This pack has only the wind part of it, without rain and
snow; the files it has are the same as in the other packs. If the folder is already in your project from
another Toon pack, copy this one over it without deleting it first, unless the one already
there has a higher version: then keep it as it is.

Enabling the plugin registers the global shader parameters the leaves and the bark read
(`toon_wind_*` and `toon_rain_*`, under Project Settings > Shader Globals).
Do it once, even if you never open the editor again: an exported game reads them from
`project.godot`.
Until the plugin is on, Godot prints a few red shader errors about those globals, for
instance while it scans the folders you just copied. They stop once it is on, without a restart.

## Use

**Place a tree**: drag `oak.tscn` or `sakura.tscn` from the FileSystem dock into your scene. Move,
turn and scale the root freely; the trunk collider follows. The tree's `StaticBody3D` is on
layer 1 and looks for nothing (mask 0); the crown has no collision, so characters walk under it.

**Wind**: add a **ToonWind** node to the scene and set `direction_degrees`, `strength`, `gust` and
`speed`. Without one, the trees sway in a light default breeze. Scripts read the same gusts:
`ToonWind.current().gust_at(xz)` (0 in a lull, 1 in a gust) and `velocity_at(xz)` (m/s).

**Rain**: under the **ToonRain** of Toon Trees or Toon Grass the leaves and the bark darken and
turn deeper as they soak, and dry back after; `wet_darken` and `wet_richer` on the materials say
how much.

**Many trees**: give a `MultiMeshInstance3D` the `*_mesh.res` of a tree, or hand the mesh to your
scatter tool or foliage painter. Turn each instance about Y and change its scale a little, and a
handful of copies reads as a wood. The colliders are not part of the mesh: add a cylinder per
trunk if your game needs them.

**Colours**: open `leaves_oak.tres` or `leaves_sakura.tres` and change `color_base` (the shade
under the crown) and `color_top` (the light on top); `backlight_color` is the glow of the leaves
against the sun. `bark_brown.tres` holds the wood's `bark_color`. The materials are shared by every
copy of a tree: duplicate one and put it in the `Model` node's **Surface Material Override** slot 1
(the leaves; slot 0 is the bark) for a tree of its own, an autumn oak or a white sakura.

![The oak and the sakura in other colours](docs/colours.jpg)

## The full pack

Toon Trees Lite is a sample of **Toon Trees**, the full pack, which grows every tree from a
species and a few sliders instead of shipping fixed models:

- nine tree species (oak, maple, sakura, ginkgo, giant, apple, birch, stone pine, bamboo), two bushes
  (a round one and a flowering one), and as many variants of each as you like, every one of them
  different;
- **Toon Tree Studio**, a window in the editor with a slider for every setting, which saves what
  you made as a new species or exports it as `.glb` files;
- **ToonForest**, which plants a whole wood on your ground in a few draw calls, with a draw
  distance and a collider per trunk;
- **ToonSeason**, which turns every tree through the year: leaves falling and coming back,
  blossom in spring, snow settling in winter;
- **ToonRain**, a stylised shower (thin streaks, splashes, a distant veil) that soaks the
  leaves and the bark, blows the wind harder and greys the light as it comes;
- **ToonSnow**, soft flakes that settle on the crowns while they fall and thaw after;
- felling: a tree chopped down leaves its stump and drops logs cut from its own trunk;
- baking to meshes and scenes, prefabs for every species, and an import script for leaf-card
  models made in Blender.

It is sold by **KyrusGames** on itch.io.

## License

Free to use in your own games and projects, commercial or not, but not to share or sell again as
assets: see [addons/toon_trees_lite/LICENSE.md](addons/toon_trees_lite/LICENSE.md).
`addons/toon_wind` is under the MIT licence.
