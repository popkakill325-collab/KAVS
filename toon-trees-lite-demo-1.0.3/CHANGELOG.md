# Changelog

## 1.0.3

- The README names the seller KyrusGames, like every other file.

## 1.0.2

- `addons/toon_wind` is now the same folder in every Toon pack, version 1.1.0 (`ToonWind.VERSION`).
  It has `toon_paint.gdshaderinc`, which other packs of ours need, so installing this pack
  next to them no longer breaks their shaders. Keep the higher version when two packs bring it.
- The licences and the plugin's author now say KyrusGames.

## 1.0.1

After 1.0.0 came out, the pack was tested again on Godot 4.4 to 4.7 and under Forward+, Mobile
and Compatibility. To update, replace the `addons/toon_trees_lite` and `addons/toon_wind` folders
with the new ones.

- Turning the plugin on with a scene open compiles the shaders again: no restart.
- The leaves' shadow pass costs less: a card the other clumps hide from the sun casts nothing.
- The wind's flow texture is kept in exported games.
- A script that sets the wind's strength past 2.5 is held there, as the inspector is.
  Above 2.5 the trees were drawn badly distorted.
- `sway_height` on the bark materials: the trunk's foot stays still and the sway grows with
  height up to it.
- The read-me says which download holds the demo and which Godot versions were checked.

## 1.0.0

First release.

- An oak and a sakura, each as a scene with a trunk collider and as a mesh on its own.
- The leaf and bark shaders of Toon Trees, their materials and leaf masks. The colours of the
  leaves and the bark are plain material settings.
- **ToonWind**: crowns lean into the gusts and every card shivers on its own. Scripts read the
  same gusts with `ToonWind.current().gust_at(xz)` and `velocity_at(xz)`.
- The leaves and the bark soak under the **ToonRain** of Toon Trees or Toon Grass, and dry back
  after.
- The demo scene.
