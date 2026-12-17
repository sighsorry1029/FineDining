"""Hollow I8-C chest, hinged lid and a collision-only convex envelope."""
import re
import bpy
import bmesh
import numpy as np
from Artwork import SIZE, Atlas, Shape, mix, noise, saturate


def metal(tile, bright, seed):
    u, v = tile.u, tile.v
    strokes = noise(u*20 + v*9, v*9, seed)
    strokes += .52*noise(u*55 - v*35, v*21, seed+1)
    strokes += .25*noise(u*107, v*109, seed+2)
    if bright:
        return (np.array([181, 184, 192]) + 23*strokes[..., None]
                + (20*np.sin((u-.65*v)*14) + 9*np.sin(v*21))[..., None])
    return np.array([51, 57, 69]) + 10*strokes[..., None] + 9*noise(u*4, v*4, seed+3)[..., None]


def rime(tile, plate, seed, frame=False, lid=False):
    """Bake a translucent blue film, broken white crystals and a comb of ice below the lid."""
    u, v = tile.u, tile.v
    w, h = tile.rect[2:]
    x, y = u*w, v*h
    side, top, foot = np.minimum(x, w-x), h-y, y
    # Drift deeper into the corners, leaving a large area of exposed dark metal.
    rim = np.minimum(side, np.minimum(top, foot))
    if not frame:
        rim = np.minimum(side*.98, np.minimum(top*(.95 if lid else .67), foot*1.2))
    wind = noise(x/36, y/31, seed)
    grains = noise(x/3, y/3, seed+1)
    shards = noise((x+.64*y)/3, y/13, seed+2) + noise((x-.52*y)/5, y/17, seed+3)
    crystals = .48*shards + .36*grains + .25*noise(x, y, seed+4)
    depth = 7 if frame else 21
    ice = 1 - rim/depth + .39*wind + .16*noise(x/11, y/12, seed+5)
    if not frame:
        ice += .54*saturate(1-side/47)*saturate(1-np.minimum(foot, top)/39)
    plate = mix(plate, [123,180,209], (.54*ice+.12*crystals)*(.42 if frame else 1))
    plate = mix(plate, [185,222,242], (ice+.39*crystals-.48)*1.37)
    plate = mix(plate, [237,251,255], (ice+.58*crystals-.87)*1.88)
    if not (frame or lid):
        fringe = noise(u*105, v*3, seed)+.48*noise(u*206, v*6, seed)
        plate = mix(plate, [223,242,255], (v-.96+fringe*.026)*113)
    return plate


def panel(tile, paths, seed, flow, lid=False):
    u, v = tile.u, tile.v
    plate = metal(tile, False, seed)
    border = np.minimum(np.minimum(u, 1-u), np.minimum(v, 1-v)*.55)
    plate *= (.64+.36*saturate(border*19))[..., None]
    width, height = tile.rect[2:]
    x, y = u*width, v*height
    y += noise(x*.13, y*.1, seed)*.66
    x += noise(x*.14, y*.17, seed+2)*.55
    energy = np.zeros_like(x)
    travel = np.zeros_like(x)
    depth = np.zeros_like(x)
    phase = np.zeros_like(x)
    for strand, (radius, path) in enumerate(paths):
        # A fork grows from its parent, including forks on other branches.
        # The trunk carries the travelling crest but never retracts.
        root = round(3+path[0][1]*(height-7)), round(3+path[0][0]*(width-7))
        start = travel[root]
        reach = depth[root]
        delay = phase[root] if reach > 0 else (strand*.382 + seed*.17) % 1
        for index, ((u1,v1),(u2,v2)) in enumerate(zip(path,path[1:])):
            dx, dy = width*(u2-u1), height*(v2-v1)
            px, py = x-width*u1, y-height*v1
            t = saturate((px*dx+py*dy)/(dx*dx+dy*dy))
            distance = np.sqrt((px-dx*t)**2+(py-dy*t)**2)
            taper = (index+t)/(len(path)-1)
            r = radius*(1-.81*taper) if radius<1.4 else radius*(.26+.74*np.sin(taper*np.pi))
            power = .81*saturate(r+.65-distance) + .24*np.exp(-distance/(2.5*r+.1))
            length = np.hypot(dx, dy)
            strongest = power > energy
            travel = np.where(strongest, start + length*t, travel)
            if strand:
                depth = np.where(strongest, reach + length*t, depth)
                phase = np.where(strongest, delay, phase)
                reach += length
            start += length
            energy = np.maximum(energy, power)
    left, bottom = tile.rect[:2]
    field = flow[bottom:bottom+height, left:left+width]
    field[:] = np.rint(255*saturate(np.stack((energy, travel/SIZE, depth/128, phase), axis=-1)))
    plate = rime(tile, plate, seed, lid=lid)
    tile.paint(plate, 1-energy)


def paint(atlas, out):
    flow = np.zeros_like(atlas.pixels, dtype=np.uint8)
    front = atlas.tile(0, 0, 332, 150)
    top = atlas.tile(0, 150, 332, 172)
    back = atlas.tile(0, 322, 332, 150)
    end = atlas.tile(332, 0, 180, 163)
    inner = atlas.tile(332, 163, 180, 149)
    silver = atlas.tile(332, 312, 180, 200)
    edge = atlas.tile(0, 472, 332, 40)
    silver.paint(rime(silver, metal(silver, True, 2), 2, frame=True))
    edge.paint(rime(edge, metal(edge, True, 14)*1.08, 14, frame=True))
    inner.paint(metal(inner, False, 11)*np.array([.72,1.,1.17])*(.57+.47*inner.v[...,None]))
    panel(front, [
        (2.1, [(0,.73),(.09,.68),(.18,.59),(.28,.58),(.34,.49),(.46,.48),(.55,.40),
               (.63,.41),(.70,.35),(.79,.25),(.88,.19),(1,.12)]),
        (1.05, [(.12,.65),(.074,.77),(.032,1)]),
        (1.25, [(.28,.58),(.32,.69),(.35,.71),(.42,.9)]),
        (1.31, [(.36,.49),(.27,.40),(.20,.24),(.16,.2),(.11,0)]),
        (.86, [(.20,.24),(.13,.23),(.055,.17)]),
        (.73, [(.3,.41),(.22,.44),(.17,.39)]),
        (1.31, [(.63,.41),(.68,.54),(.76,.59),(.82,.78),(.93,.95)]),
        (.82, [(.68,.54),(.715,.73),(.75,.77)]),
        (.96, [(.82,.78),(.89,.8),(.975,.88)]),
        (1.06, [(.79,.25),(.814,.14),(.875,0)]),
        (.7, [(.845,.214),(.915,.26),(.98,.224)])], 1, flow)
    panel(top, [
        (2.35, [(0,.8),(.12,.77),(.22,.64),(.4,.6),(.49,.44),(.605,.5),(.71,.54),(.82,.77),(1,.96)]),
        (1.22, [(.49,.44),(.44,.17),(.43,0)]),
        (1.22, [(.71,.54),(.69,.37),(.61,.24),(.56,0)]),
        (1, [(.81,.76),(.89,.73),(1,.66)]),
        (.82, [(.17,.68),(.15,.81),(.09,1)]),
        (.79, [(.39,.6),(.34,.73),(.37,.88)])], 8, flow, lid=True)
    panel(back, [
        (1.76, [(0,.12),(.16,.29),(.25,.41),(.38,.42),(.51,.64),(.66,.7),(.79,.58),(1,.73)]),
        (1.05, [(.25,.41),(.28,.61),(.38,.83),(.41,1)]),
        (1.26, [(.51,.64),(.54,.4),(.61,.23),(.62,.14),(.74,0)]),
        (.68, [(.79,.58),(.86,.43),(.88,.23)]),
        (.88, [(.66,.7),(.7,.81),(.8,.92)])], 9, flow)
    panel(end, [
        (1.94, [(.18,0),(.25,.22),(.49,.44),(.49,.61),(.6,.83),(.64,1)]),
        (1.24, [(.49,.44),(.68,.5),(.86,.72),(1,.73)]),
        (.93, [(.49,.61),(.33,.74),(.23,.92)]),
        (1.02, [(.25,.22),(.11,.21),(0,.12)])], 16, flow)
    (out / 'Icebox-Flow.rgba').write_bytes(flow.tobytes())
    return front, top, back, end, inner, silver, edge


def block(shape, center, size, bevel, tile, outside=None):
    """Bevelled plate with independently mapped outside, edge and lining."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for vert in bm.verts:
        vert.co = [a*b for a,b in zip(vert.co,size)]
    bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES')
    bm.normal_update()
    ids = {v:shape.vertex([a+b for a,b in zip(center,v.co)]) for v in bm.verts}
    for f in bm.faces:
        n = f.normal
        patch = tile
        axes = (0,2) if abs(n.y)>.6 else (1,2) if abs(n.x)>.6 else (0,1)
        direction = 1
        if outside:
            axis, sign, patchfront = outside
            if n[axis]*sign>.995:
                patch = patchfront
                direction = -sign if axis==1 else sign
        a,b = axes
        if tile.rect[2] > 4*tile.rect[3] and size[a] < size[b]:
            a,b = b,a
        shape.face([ids[v] for v in f.verts], patch,
                   [(.5+direction*v.co[a]/size[a],.5+v.co[b]/size[b]) for v in f.verts])
    bm.free()


def hull(mesh_path):
    # Only the convex boundary of the old physics volume is needed. No game
    # triangles, UVs, textures, renderer or script data enter the new mesh.
    text = mesh_path.read_text()
    raw = bytes.fromhex(re.search(r'_typelessdata: (\w+)', text)[1])
    positions = np.frombuffer(raw, dtype='<f4').reshape((-1,12))[:,:3]
    if len(positions)!=390 or not np.allclose(np.ptp(positions, axis=0), [2.04115,1.18810,1.058], atol=.001):
        raise ValueError('Recheck piece_chest collision hull against this game version')
    bm = bmesh.new()
    for x,y,z in positions:
        bm.verts.new((x*.9,z*.9,y*.9))
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=.00001)
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    mesh = bpy.data.meshes.new('Envelope')
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj = bpy.data.objects.new('Envelope', mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def build(out, mesh_path):
    atlas = Atlas()
    front, top, back, end, inner, silver, edge = paint(atlas, out)
    metal_mat = atlas.material('Icebox', out, True)
    body, lid = Shape(), Shape()
    block(body, (0,0,.05), (1.818,.937,.1), .019, edge)
    block(body, (0,0,.104), (1.665,.788,.034), .008, inner)
    for sign in [-1,1]:
        block(body, (0,sign*.417,.461), (1.691,.066,.777), .008, inner,
              (1,sign,front if sign<0 else back))
        block(body, (sign*.835,0,.461), (.07,.789,.777), .008, inner,(0,sign,end))
        block(body, (0,sign*.422,.85), (1.735,.084,.034), .006, edge)
        block(body, (sign*.835,0,.85), (.081,.775,.034), .006, edge)
        block(lid, (0,sign*.423,.957), (1.762,.086,.159), .018, edge)
        block(lid, (sign*.851,0,.957), (.088,.782,.159), .018, silver)
        # A pair of rear hinge knuckles on the base.
        block(body, (sign*.48,.448,.837), (.151,.055,.084), .012, silver)
        for sy in [-1,1]:
            block(body, (sign*.851,sy*.413,.465), (.102,.11,.822), .015, edge)
            # The diagonal corner cuts catch a highlight regardless of orientation.
            cross = [(-.15,.018),(.018,-.154),(.062,-.154),(.062,.039),(.04,.062),(-.15,.062)]
            rings = [[(sign*(.839+x*s),sy*(.411+y*s),z) for x,y in cross]
                     for s,z in [(.78,.878),(1,.904),(1,1.011),(.93,1.044)]]
            rows = lid.rings(rings, silver, cap=False)
            lid.face(rows[0][::-1], silver, [(.3,.33)]*len(cross))
            peak = lid.vertex((sign*.841,sy*.411,1.063))
            for i in range(len(cross)):
                k = (i+1)%len(cross)
                lid.face([rows[-1][i],rows[-1][k],peak], silver,
                         [(.16,.18),(.74,.13),(.47,.88)])
    block(lid, (0,0,.954), (1.636,.783,.149), .012, inner, (2,1,top))
    def surface(shape, name):
        obj = shape.object(name, metal_mat)
        # Auxiliary UVs isolate the animated field from the metal and liner.
        # Derive the extents from Tile.uv so packing changes also move the limits.
        layers = obj.data.uv_layers
        layers.new(name='Panel', do_init=False)
        layers.new(name='Span', do_init=False)
        for tile in (front, top, back, end):
            lo = np.array(tile.uv(0,0))
            span = np.array(tile.uv(1,1)) - lo
            for i, loop in enumerate(layers[0].data):
                local = (np.array(loop.uv) - lo)/span
                if np.all((local >= 0) & (local <= 1)):
                    layers['Panel'].data[i].uv = local
                    layers['Span'].data[i].uv = span
        layers.active_index = 0
        return obj

    return [surface(body,'Body'), surface(lid,'Lid'), hull(mesh_path)]
