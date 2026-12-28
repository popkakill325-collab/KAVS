// Leaf cards of a toon tree: alpha-masked quads that
//   - turn to face the camera around their own centre (billboard_blend),
//   - shade as one soft volume: their normals are those of an ellipsoid
//     wrapping the canopy (or their own clump of it) instead of the quad's,
//     so the crown reads as a painted ball, lit side and shade side, and not
//     as a mosaic of bright and black cards,
//   - take a base -> top colour gradient over the canopy's height: the masks
//     are white, each material colours them,
//   - catch the sun: the cards facing it most turn a tone brighter and
//     warmer with a crisp edge that runs round leaves, never across them,
//     and the crown's outline takes a thin rim of light, stronger on the
//     sun's side, so it never reads as a dull flat ball,
//   - let a little tinted light through when the sun is behind them,
//   - sway in the shared wind (ToonWind): the crown leans downwind as a gust
//     front reaches it, the top more than the bottom, and every card shivers
//     on its own.
//
// What each card needs is baked in the mesh, so one material serves every
// tree of a species:
//   CUSTOM0.xyz  the card's centre (object space); on a core, its puff's
//   CUSTOM0.w,   the vertex's offset from it in metres, along the texture's
//   CUSTOM1.x    U and V; on a core, the size of the puff's cards
//   CUSTOM1.y    1 on a card, -1 on a core (the solid under a puff's cards),
//                0 = nothing turns (grass, a trunk)
//   CUSTOM1.zw   where the colour gradient starts and how tall it is
//   CUSTOM2.xyz  centre of the ellipsoid the card shades as part of
//   CUSTOM2.w,   its horizontal and vertical radius (0 = the gradient's
//   CUSTOM3.x    whole crown's)
//   CUSTOM3.y    how much the other clumps hide the card from each side,
//                four bits a side (on a core, its cards' and a little more):
//                hidden from the eye, it goes down the steps
// ToonTreeBuilder (in the full pack) writes all of them.
shader_type spatial;
render_mode cull_disabled, depth_draw_opaque;

#include "res://addons/toon_trees_lite/shaders/toon_foliage.gdshaderinc"
