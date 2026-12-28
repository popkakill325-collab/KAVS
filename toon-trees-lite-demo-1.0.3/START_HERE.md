# Start here

Two ready-made anime trees, an oak and a sakura, with their wind. Here's the short version.
Everything else is in [README.md](README.md).

There are two downloads. They hold the same trees:

- **toon-trees-lite-demo**: a whole Godot project with a demo scene. Open it to see the trees.
- **toon-trees-lite**: only the `addons/` folder, to copy into your own project.

## Just look at it (demo download)

Open the folder that holds `project.godot` in Godot 4.4 or later (4.7 is what it's made on) and
press F5. Drag with the left mouse button to look round, scroll to come closer.

## Put it in your game (either download)

1. Copy `addons/toon_trees_lite/` and `addons/toon_wind/` into your project's `addons/` folder.
2. Project > Project Settings > Plugins: turn **Toon Trees Lite** on. Do it once even if you
   never touch the editor side, it sets up the wind values the shaders read.
3. Drag `addons/toon_trees_lite/trees/oak.tscn` or `sakura.tscn` into your scene. Move, turn and
   scale it however you like.
4. Add a **ToonWind** node for real gusts. Without one the trees only sway in a light breeze.

## Things you'll probably want next

- **Other colours**: duplicate `leaves_oak.tres` (or `leaves_sakura.tres`), change `color_base`
  and `color_top`, and put it in the tree's `Model` node, Surface Material Override slot 1.
  Slot 0 is the bark (`bark_brown.tres`, `bark_color`).
- **Lots of trees**: hand `oak_mesh.res` or `sakura_mesh.res` to a MultiMeshInstance3D or your
  scatter tool. Turn each copy and change its scale a little, and a few of them read as a wood.
  Those meshes have no collider, add a cylinder per trunk if you need one.

## If something looks off

- **Red errors about missing `toon_wind_*` globals, or no trees at all**: the plugin isn't on
  (step 2). Godot prints them while it scans the folders you just copied. Turn it on: they stop,
  no restart needed.
- **Walking into the crown**: on purpose, only the trunk collides (layer 1).

## What was checked

- Godot 4.4.1, 4.5.2, 4.6.3, 4.7.1 and 4.7.2, each with the Forward+, Mobile and Compatibility
  renderers, on Windows.
- The demo on each, with a scene reload: no error and no node left behind.
- A new empty project with only the addons: the plugin turned on from the editor with a scene
  open, then the two trees and a bare mesh in a gale, without wind, and after a reload.
- An exported Windows game.
