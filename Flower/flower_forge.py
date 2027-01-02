"""FlowerForge — low-poly цветы под траву + импостеры. Blender 4.5: Scripting -> Run,
или: blender -b -P flower_forge.py -- --out ./out --render --anim"""
import bpy, math, random, sys, os
import numpy as np
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = os.path.abspath(ARGS[ARGS.index("--out") + 1] if "--out" in ARGS
                      else os.path.expanduser("~/FlowerForge_out"))
SEED = 5
Z = Vector((0, 0, 1))
STEM0, STEM1 = (70, 112, 36), (122, 166, 56)
LEAF0, LEAF1 = (66, 116, 38), (136, 184, 62)
TAU = math.tau

NAMES = dict(Daisy="Ромашка", Poppy="Мак", Cornflower="Василёк", Buttercup="Лютик",
             Tulip="Тюльпан", Bluebell="Колокольчик", Lavender="Лаванда", Dandelion="Одуванчик")


def mix(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


class Geo:
    def __init__(self):
        self.v, self.c, self.f = [], [], []

    def add(self, pts, cols, tris):
        n = len(self.v)
        self.v += [Vector(p) for p in pts]
        self.c += cols
        self.f += [tuple(n + i for i in t) for t in tris]

    def obj(self, name, material, coll):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        ca = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
        flat = []
        for p, c in zip(self.v, self.c):  # rgb — цвет, alpha — вес ветра по высоте
            flat += [(x / 255) ** 2.2 for x in c] + [min(1.0, max(0.0, p.z / .42))]
        ca.data.foreach_set("color", flat)
        me.color_attributes.render_color_index = 0
        me.materials.append(material)
        o = bpy.data.objects.new(name, me)
        coll.objects.link(o)
        return o


# ---------- детали ----------
def stem(g, pts, r, lod):
    n = len(pts) - 1
    cols = [mix(STEM0, STEM1, i / n) for i in range(n + 1)]
    if lod:  # лента
        v, c = [], []
        for p, col in zip(pts, cols):
            v += [p - Vector((r, 0, 0)), p + Vector((r, 0, 0))]
            c += [col, col]
        g.add(v, c, [t for i in range(n) for t in ((2*i, 2*i+1, 2*i+3), (2*i, 2*i+3, 2*i+2))])
        return
    v, c, t = [], [], []
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, n)] - pts[max(i - 1, 0)]).normalized()
        u = d.cross(Vector((0, 1, 0))).normalized()
        w = d.cross(u)
        for k in range(3):
            v.append(p + (u * math.cos(k * TAU / 3) + w * math.sin(k * TAU / 3)) * r * (1 - .35 * i / n))
            c.append(cols[i])
    for i in range(n):
        for k in range(3):
            a, b = i * 3 + k, i * 3 + (k + 1) % 3
            t += [(a, b, b + 3), (a, b + 3, a + 3)]
    g.add(v, c, t)


def leaf(g, base, yaw, length, width, lod):
    d = Vector((math.cos(yaw), math.sin(yaw), 0))
    s = Vector((-d.y, d.x, 0))
    mid = base + d * length * .45 + Z * length * .6
    tip = base + d * length + Z * length * .48
    l, r = mid - s * width / 2, mid + s * width / 2
    mc = mix(LEAF0, LEAF1, .55)
    if lod:
        g.add([base, l, r, tip], [LEAF0, mc, mc, LEAF1], [(0, 1, 2), (1, 3, 2)])
    else:
        g.add([base, l, mid + Z * width * .22, r, tip], [LEAF0, mc, LEAF1, mc, LEAF1],
              [(0, 1, 2), (0, 2, 3), (1, 4, 2), (2, 4, 3)])


def frame(axis):
    u = axis.orthogonal().normalized()
    return u, axis.cross(u)


def petal(g, c, axis, ang, length, width, lift, curl, cb, ct, shape, lod):
    u, v = frame(axis)
    radial = u * math.cos(ang) + v * math.sin(ang)
    side = axis.cross(radial)
    d = radial * math.cos(lift) + axis * math.sin(lift)
    base = c + radial * .004
    mid = base + d * length * .55
    ml, mr = mid - side * width / 2 + axis * width * .16, mid + side * width / 2 + axis * width * .16
    tip = base + d * length + axis * length * curl
    cm = mix(cb, ct, .65)
    if lod:
        g.add([base, ml, tip, mr], [cb, cm, ct, cm], [(0, 1, 2), (0, 2, 3)])
    elif shape == "point":
        g.add([base, ml, mid, mr, tip], [cb, cm, cm, cm, ct], [(0, 1, 2), (0, 2, 3), (1, 4, 2), (2, 4, 3)])
    else:  # "round" — широкий край, "fork" — зубчатый
        tl, tr = tip - side * width * .32, tip + side * width * .32
        tris = [(0, 1, 2), (0, 2, 3), (1, 4, 2), (2, 5, 3)] + ([(2, 4, 5)] if shape == "round" else [])
        g.add([base, ml, mid, mr, tl, tr], [cb, cm, cm, cm, ct, ct], tris)


def dome(g, c, axis, r, h, col_edge, col_top, sides):
    u, v = frame(axis)
    ring = [c + (u * math.cos(i * TAU / sides) + v * math.sin(i * TAU / sides)) * r for i in range(sides)]
    g.add(ring + [c + axis * h], [col_edge] * sides + [col_top],
          [(i, (i + 1) % sides, sides) for i in range(sides)])


def bell(g, top, r, length, c0, c1, sides):
    ring = lambda h, k, scal: [top + Vector((math.cos(i * TAU / sides) * r * k,
                                              math.sin(i * TAU / sides) * r * k,
                                              -length * h - (i % 2) * length * scal)) for i in range(sides)]
    pts = [top] + ring(.4, .82, 0) + ring(.95, 1.15, .22)
    cols = [c0] + [mix(c0, c1, .5)] * sides + [c1] * sides
    t = []
    for i in range(sides):
        a, b = 1 + i, 1 + (i + 1) % sides
        t += [(0, a, b), (a, a + sides, b + sides), (a, b + sides, b)]
    g.add(pts, cols, t)


def flower_head(g, kind, pts, axis, rng, lod):
    top = pts[-1]
    a0 = rng.uniform(0, TAU)
    s = rng.uniform(.9, 1.12)

    def ring(n, length, width, lift, curl, cb, ct, shape, off=0.0):
        m = max(4, (n * 3) // 5) if lod and n > 6 else n
        for i in range(m):
            petal(g, top, axis, a0 + off + i * TAU / m, length * s, width * s * (n / m),
                  lift + rng.uniform(-.1, .1), curl, cb, ct, shape, lod)

    sides = 4 if lod else 7
    if kind == "Daisy":
        ring(13, .056, .019, .12, -.12, (232, 228, 208), (255, 255, 250), "point")
        dome(g, top, axis, .019 * s, .016, (236, 150, 16), (255, 216, 52), sides)
    elif kind == "Poppy":
        ring(5, .066, .082, .62, .2, (132, 14, 26), (244, 60, 32), "round")
        dome(g, top, axis, .018 * s, .018, (28, 22, 30), (96, 80, 70), sides)
    elif kind == "Cornflower":
        ring(9, .052, .025, .42, .08, (44, 46, 158), (96, 148, 255), "fork")
        dome(g, top, axis, .014 * s, .022, (58, 36, 120), (136, 84, 180), sides)
    elif kind == "Buttercup":
        ring(5, .034, .038, .5, .1, (238, 154, 8), (255, 232, 46), "round")
        dome(g, top, axis, .009, .012, (170, 170, 34), (226, 220, 70), sides)
    elif kind == "Tulip":
        ring(3, .09, .056, 1.2, .14, (248, 182, 110), (236, 58, 128), "round")
        ring(3, .082, .05, 1.33, .12, (248, 190, 120), (250, 110, 164), "round", TAU / 6)
    elif kind == "Bluebell":
        side = Vector((math.cos(a0), math.sin(a0), 0))
        arc = [top, top + side * .035 + Z * .022, top + side * .08 + Z * .012, top + side * .115 - Z * .024]
        stem(g, arc, .0035, lod)
        for i, p in enumerate(arc[1:], 1):
            bell(g, p - Z * .004, .022 * s * (1.1 - i * .08), .042, (66, 60, 172), (148, 134, 252), 4 if lod else 6)
    elif kind == "Lavender":
        tiers, around = (4, 2) if lod else (7, 3)
        for t in range(tiers):
            f = t / (tiers - 1)
            c = pts[-2].lerp(top, f * 1.15 - .1)
            for k in range(around):
                a = a0 + k * TAU / around + t * 1.1
                o = Vector((math.cos(a), math.sin(a), 0))
                p = c + o * .012 * (1.15 - f * .6)
                r, h = .0095 * (1.25 - f * .5) * (1.5 if lod else 1), .03 if lod else .022
                col = mix((94, 56, 164), (184, 142, 244), f)
                q = [p, p + o * r + Z * h * .5, p + Vector((-o.y, o.x, 0)) * r + Z * h * .5,
                     p - Vector((-o.y, o.x, 0)) * r + Z * h * .5, p + o * r * .5 + Z * h]
                g.add(q, [mix(col, (50, 40, 90), .4), col, col, col, mix(col, (230, 214, 255), .4)],
                      [(0, 1, 2), (0, 3, 1), (4, 2, 1), (4, 1, 3)])
    else:  # Dandelion: пушинка из «зонтиков»
        n = 16 if lod else 46
        c = top + Z * .014
        dome(g, top, Z, .01, .02, (112, 134, 60), (150, 128, 90), sides)
        for i in range(n):
            y = 1 - 2 * (i + .5) / n
            rad = math.sqrt(1 - y * y)
            d = Vector((math.cos(i * 2.39996) * rad, math.sin(i * 2.39996) * rad, y))
            u, v = frame(d)
            end = c + d * .046 * s
            w = .0125 if lod else .0078
            g.add([c, end - u * .0016, end + u * .0016], [(128, 122, 100), (200, 198, 184), (200, 198, 184)], [(0, 1, 2)])
            g.add([end + u * w, end - u * w * .5 + v * w * .87, end - u * w * .5 - v * w * .87],
                  [(236, 238, 232)] * 3, [(0, 1, 2)])


# высота, цветков в кустике, радиус куста
SPEC = dict(Daisy=(.30, 4), Poppy=(.35, 3), Cornflower=(.34, 4), Buttercup=(.24, 5),
            Tulip=(.28, 3), Bluebell=(.31, 3), Lavender=(.40, 6), Dandelion=(.31, 3))


def clump(kind, variant, lod):
    g = Geo()
    rng = random.Random(f"{SEED}{kind}{variant}")
    height, count = SPEC[kind]
    a0 = rng.uniform(0, TAU)
    for i in range(count + variant % 2):
        a = a0 + i * 2.39996
        out = Vector((math.cos(a), math.sin(a), 0))
        base = out * rng.uniform(.012, .055) * (i > 0)
        h = height * (1.08 if i == 0 else rng.uniform(.68, 1.0))
        lean = out * rng.uniform(.035, .1) * (h / height)
        p1, p2 = base + Z * h * .62, base + lean + Z * h
        steps = 2 if lod else 3
        pts = [base * (1 - t) ** 2 + p1 * 2 * t * (1 - t) + p2 * t * t for t in (j / steps for j in range(steps + 1))]
        stem(g, pts, .0048, lod)
        axis = (Z + out * rng.uniform(.3, .7)).normalized()
        if kind == "Lavender":
            axis = (pts[-1] - pts[-2]).normalized()
        flower_head(g, kind, pts, axis, random.Random(f"{kind}{variant}{i}"), lod)
    leaves = [(rng.uniform(0, TAU), rng.uniform(.075, .15), rng.uniform(.022, .036)) for _ in range(7)]
    for yaw, length, width in leaves[:4 if lod else 7]:
        leaf(g, Vector(), yaw, length, width * (1.3 if lod else 1), lod)
    return g


# ---------- материалы ----------
def material(name, image=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    b.inputs["Roughness"].default_value = .85
    b.inputs["Specular IOR Level"].default_value = .15
    if image:
        src = nt.nodes.new("ShaderNodeTexImage")
        src.image = image
        nt.links.new(src.outputs["Alpha"], b.inputs["Alpha"])
    else:
        src = nt.nodes.new("ShaderNodeAttribute")
        src.attribute_name = "Col"
    nt.links.new(src.outputs["Color"], b.inputs["Base Color"])
    nt.links.new(src.outputs["Color"], b.inputs["Emission Color"])
    b.inputs["Emission Strength"].default_value = .16
    return m


def flat_material():
    m = bpy.data.materials.new("FF_Bake")
    m.use_nodes = True
    nt = m.node_tree
    src = nt.nodes.new("ShaderNodeAttribute")
    src.attribute_name = "Col"
    em = nt.nodes.new("ShaderNodeEmission")
    nt.links.new(src.outputs["Color"], em.inputs["Color"])
    nt.links.new(em.outputs[0], nt.nodes["Material Output"].inputs["Surface"])
    return m


# ---------- атлас импостеров 4x4 ----------
def bake_atlas(sc, keys):
    coll = bpy.data.collections.new("FF_Atlas")
    sc.collection.children.link(coll)
    mat, cards, temps = flat_material(), {}, []
    tilt = math.radians(24)  # лёгкий наклон к камере, чтобы головки не были «ребром»
    for i, key in enumerate(keys):
        o = clump(*key, 0).obj(f"bake{i}", mat, coll)
        pts = [Matrix.Rotation(tilt, 3, "X") @ v.co for v in o.data.vertices]
        hw = max(abs(p.x) for p in pts)
        z0, z1 = min(p.z for p in pts), max(p.z for p in pts)
        k = 1 / (max(2 * hw, z1 - z0) * 1.08)
        col, row = i % 4, i // 4
        o.scale, o.rotation_euler.x = (k,) * 3, tilt
        o.location = (col - 1.5, 0, row + .02 - z0 * k)
        uv = ((col + .5 - hw * k) / 4, (col + .5 + hw * k) / 4, (row + .02) / 4, (row + .02 + (z1 - z0) * k) / 4)
        cards[key] = (hw, z0, z1, uv)
        temps.append(o)
    cam = bpy.data.objects.new("bakecam", bpy.data.cameras.new("bakecam"))
    cam.data.type, cam.data.ortho_scale = "ORTHO", 4
    cam.location, cam.rotation_euler = (0, -10, 2), (math.pi / 2, 0, 0)
    coll.objects.link(cam)
    sc.camera = cam
    sc.render.film_transparent = True
    sc.cycles.use_denoising = False
    path = OUT + "/Flowers/flower_atlas.png"
    render(sc, path, 1024, 1024, 24)
    for o in temps + [cam]:
        bpy.data.objects.remove(o)
    sc.render.film_transparent = False
    sc.cycles.use_denoising = True
    return path, cards


def dilate(path):
    """Растягиваем цвет в прозрачные пиксели, чтобы вдали не было тёмной каймы."""
    img = bpy.data.images.load(path, check_existing=False)
    w, h = img.size
    a = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    a = a.reshape(h, w, 4)
    rgb, known = a[..., :3].copy(), a[..., 3] > .02
    rgb[~known] = 0
    for _ in range(12):
        acc, cnt = np.zeros_like(rgb), np.zeros((h, w), np.float32)
        for shift, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1)):
            m = np.roll(known, shift, ax)
            acc += np.roll(rgb, shift, ax) * m[..., None]
            cnt += m
        grow = ~known & (cnt > 0)
        rgb[grow] = acc[grow] / cnt[grow][:, None]
        known = known | grow
    a[..., :3] = rgb
    img.pixels.foreach_set(a.ravel())
    img.filepath_raw, img.file_format = path, "PNG"
    img.save()
    return img


def card_mesh(card, material_, name, coll):
    hw, z0, z1, (u0, u1, v0, v1) = card
    g = Geo()
    for ax in (Vector((1, 0, 0)), Vector((0, 1, 0))):
        g.add([ax * -hw + Z * z0, ax * hw + Z * z0, ax * hw + Z * z1, ax * -hw + Z * z1],
              [(255, 255, 255)] * 4, [(0, 1, 2), (0, 2, 3)])
    o = g.obj(name, material_, coll)
    layer = o.data.uv_layers.new(name="UVMap")
    corner = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
    for loop in o.data.loops:
        layer.data[loop.index].uv = corner[loop.vertex_index % 4]
    return o


# ---------- сцена ----------
def render(sc, path, w, h, samples):
    if "--resume" in ARGS and os.path.exists(path):  # докрутить прерванный рендер
        return
    sc.render.resolution_x, sc.render.resolution_y = w, h
    sc.cycles.samples = samples
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def aim(cam, pos, target):
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def instance(src, coll, loc, rz=0.0, scale=1.0):
    o = bpy.data.objects.new(src.name + "_i", src.data)
    o.location, o.rotation_euler.z, o.scale = loc, rz, (scale,) * 3
    coll.objects.link(o)
    return o


def grass_tuft(seed, mat, coll):
    rng, g = random.Random(seed), Geo()
    for _ in range(9):
        a = rng.uniform(0, TAU)
        d = Vector((math.cos(a), math.sin(a), 0))
        s = Vector((-d.y, d.x, 0)) * rng.uniform(.006, .01)
        b, h = d * rng.uniform(0, .045), rng.uniform(.09, .19)
        m = b + d * h * .16 + Z * h * .6
        g.add([b - s, b + s, m + s * .6, m - s * .6, b + d * h * .5 + Z * h],
              [(62, 104, 34)] * 2 + [(106, 152, 50)] * 2 + [(168, 196, 76)],
              [(0, 1, 2), (0, 2, 3), (3, 2, 4)])
    return g.obj(f"tuft{seed}", mat, coll)


def meadow(sc, lib, vmat, coll):
    rng = random.Random(SEED)
    g = Geo()
    g.add([(-30, -12, -.002), (30, -12, -.002), (30, 40, -.002), (-30, 40, -.002)],
          [(84, 120, 44)] * 4, [(0, 1, 2), (0, 2, 3)])
    g.obj("ground", vmat, coll)
    hidden = bpy.data.collections.new("FF_Src")
    tufts = [grass_tuft(i, vmat, hidden) for i in range(4)]
    moving = []
    for _ in range(4200):
        p = (rng.uniform(-4.2, 4.2), rng.uniform(-2.2, 4.6), 0)
        moving.append(instance(rng.choice(tufts), coll, p, rng.uniform(0, TAU), rng.uniform(.75, 1.2)))
    centers = [((-1.0, -.5), "Daisy"), ((.0, -.1), "Poppy"), ((1.0, -.55), "Cornflower"), ((-.35, -.95), "Buttercup"),
               ((.5, .65), "Tulip"), ((-1.3, .8), "Lavender"), ((1.6, .5), "Bluebell"), ((-.3, 1.5), "Dandelion")]
    centers += [((rng.uniform(-3.2, 3.2), rng.uniform(1.6, 4.2)), rng.choice(list(SPEC))) for _ in range(16)]
    placed = []
    for (cx, cy), kind in centers:
        for _ in range(9):
            p = Vector((cx + rng.gauss(0, .27), cy + rng.gauss(0, .24), 0))
            if all((p - q).length > .15 for q in placed):
                placed.append(p)
                src = lib[(kind, rng.randrange(2))][0 if p.y < 1.6 else 2]  # дальние — импостеры
                moving.append(instance(src, coll, p, rng.uniform(0, TAU), rng.uniform(.85, 1.15)))
    return moving


def label(text, loc, size, mat, coll):
    cu = bpy.data.curves.new("t", "FONT")
    cu.body, cu.size, cu.align_x = text, size, "CENTER"
    cu.materials.append(mat)
    for font in ("C:/Windows/Fonts/arial.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                 "/System/Library/Fonts/Supplemental/Arial.ttf"):
        if os.path.exists(font):  # у встроенного шрифта Blender рвётся часть кириллицы
            cu.font = bpy.data.fonts.load(font, check_existing=True)
            break
    o = bpy.data.objects.new("t", cu)
    o.location, o.rotation_euler = loc, (math.radians(75), 0, 0)
    coll.objects.link(o)


def catalog(sc, lib, coll):
    ink = bpy.data.materials.new("ink")
    ink.use_nodes = True
    b = ink.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (.02, .025, .02, 1)
    b.inputs["Specular IOR Level"].default_value = 0
    for i, kind in enumerate(SPEC):
        x = (i - 3.5) * .5
        for row, lod in enumerate((0, 1, 2)):
            src = lib[(kind, 0)][lod]
            z = (2 - row) * .62
            instance(src, coll, (x, 0, z))
            tris = sum(len(p.vertices) - 2 for p in src.data.polygons)
            label(f"{('LOD0', 'LOD1', 'импостер')[row]} · {tris}", (x, -.1, z - .075), .045, ink, coll)
        label(NAMES[kind], (x, -.1, 1.79), .066, ink, coll)


def export(lib):
    bpy.context.view_layer.update()  # без этого новые объекты не выделяются и FBX выходит пустым
    for (kind, var), objs in lib.items():
        base = f"Flower_{kind}_{'AB'[var]}"
        for lod, o in enumerate(objs):  # при повторном запуске имена без .001
            old = bpy.data.objects.get(f"{base}_LOD{lod}")
            if old and old != o:
                old.name = "old_" + old.name
            o.name = f"{base}_LOD{lod}"
        for o in bpy.context.view_layer.objects:
            o.select_set(o in objs)
        if len(bpy.context.selected_objects) != 3:
            raise RuntimeError(f"Экспорт {base}: выделено не 3 объекта")
        bpy.ops.export_scene.fbx(filepath=f"{OUT}/Flowers/{base}.fbx", use_selection=True,
                                 object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
                                 axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                                 colors_type="SRGB", path_mode="STRIP", bake_anim=False)


def main():
    os.makedirs(OUT + "/Flowers", exist_ok=True)
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    else:
        bpy.context.window.scene = bpy.data.scenes.new("FlowerForge")
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.view_settings.view_transform = "Standard"
    keys = [(k, v) for k in SPEC for v in (0, 1)]
    atlas_path, cards = bake_atlas(sc, keys)
    atlas = dilate(atlas_path)

    src = bpy.data.collections.new("FlowerForge_Assets")
    sc.collection.children.link(src)
    vmat, cmat = material("FF_Flower"), material("FF_Card", atlas)
    lib = {}
    for key in keys:
        name = f"Flower_{key[0]}_{'AB'[key[1]]}"
        lib[key] = [clump(*key, 0).obj(name + "_LOD0", vmat, src),
                    clump(*key, 1).obj(name + "_LOD1", vmat, src),
                    card_mesh(cards[key], cmat, name + "_LOD2", src)]
    export(lib)
    bpy.context.view_layer.layer_collection.children[src.name].exclude = True

    world = bpy.data.worlds.new("sky")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (.55, .72, .95, 1)
    bg.inputs[1].default_value = .7
    sun_data = bpy.data.lights.new("sun", "SUN")
    sun_data.energy, sun_data.color, sun_data.angle = 3.2, (1, .92, .78), .1
    sun = bpy.data.objects.new("sun", sun_data)
    sun.rotation_euler = (math.radians(44), math.radians(-20), math.radians(-25))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.camera = cam
    cat = bpy.data.collections.new("FlowerForge_Catalog")
    fields = bpy.data.collections.new("FlowerForge_Meadow")
    for c in (cat, fields):
        sc.collection.children.link(c)
        c.objects.link(sun)
        c.objects.link(cam)
    catalog(sc, lib, cat)
    moving = meadow(sc, lib, vmat, fields)
    lc = bpy.context.view_layer.layer_collection.children

    if "--render" in ARGS:
        lc[fields.name].exclude = True
        world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
        cam.data.type, cam.data.ortho_scale = "ORTHO", 4.15
        aim(cam, (0, -8, 3.0), (0, 0, .85))
        sc.render.film_transparent = False
        render(sc, OUT + "/preview_catalog.png", 1600, 850, 24)
        bg.inputs[1].default_value = .7
        lc[fields.name].exclude = False
    lc[cat.name].exclude = True
    cam.data.type, cam.data.lens = "PERSP", 52
    aim(cam, (0, -3.9, 1.75), (0, .25, .08))
    if "--render" in ARGS:
        render(sc, OUT + "/preview_meadow.png", 1400, 900, 24)
    if "--anim" in ARGS:  # зацикленный ветер
        base = [(o, o.location.x * .8 + o.location.y * .6) for o in moving]
        for f in range(14):
            path = f"{OUT}/frames/{f:03d}.png"
            if os.path.exists(path):
                continue
            t = TAU * f / 14
            for o, ph in base:
                sway = .14 * (math.sin(t - ph * 2.2) + .35 * math.sin(2 * t - ph * 5)) + .06
                o.rotation_euler.x, o.rotation_euler.y = -sway * .5, sway
            render(sc, path, 600, 386, 10)
    bpy.ops.wm.save_as_mainfile(filepath=OUT + "/FlowerForge.blend", copy=True)
    print("TRIS", {f"{k}": [sum(len(p.vertices) - 2 for p in o.data.polygons) for o in v]
                   for (k, i), v in lib.items() if i == 0})


main()
