"""Hollow I8-C chest, hinged lid and a collision-only convex envelope."""
import re
from math import sin
import bpy
import bmesh
import numpy as np
from Artwork import Atlas, Shape, mix, noise, saturate


def metal(tile, bright, seed):
    u, v = tile.u, tile.v
    strokes = noise(u*20 + v*9, v*9, seed)
    strokes += .52*noise(u*55 - v*35, v*21, seed+1)
    strokes += .25*noise(u*107, v*109, seed+2)
    if bright:
        return (np.array([181, 184, 192]) + 23*strokes[..., None]
                + (20*np.sin((u-.65*v)*14) + 9*np.sin(v*21))[..., None])
    return np.array([51, 57, 69]) + 10*strokes[..., None] + 9*noise(u*4, v*4, seed+3)[..., None]


def panel(tile, paths, seed, frost=False):
    # Each polyline is a hand-placed branch in panel coordinates. Keep a bright
    # narrow core even under mip filtering, with a soft blue reflection outside.
    u, v = tile.u, tile.v
    plate = metal(tile, False, seed)
    border = np.minimum(np.minimum(u, 1-u), np.minimum(v, 1-v)*.55)
    plate *= (.64+.36*saturate(border*19))[..., None]
    width, height = tile.rect[2:]
    x, y = u*width, v*height
    y += noise(x*.13, y*.1, seed)*.66
    x += noise(x*.14, y*.17, seed+2)*.55
    energy = np.zeros_like(x)
    for radius, path in paths:
        for index, ((u1,v1),(u2,v2)) in enumerate(zip(path,path[1:])):
            dx, dy = width*(u2-u1), height*(v2-v1)
            px, py = x-width*u1, y-height*v1
            t = saturate((px*dx+py*dy)/(dx*dx+dy*dy))
            distance = np.sqrt((px-dx*t)**2+(py-dy*t)**2)
            taper = (index+t)/(len(path)-1)
            r = radius*(1-.81*taper) if radius<1.4 else radius*(.26+.74*np.sin(taper*np.pi))
            power = .81*saturate(r+.65-distance) + .24*np.exp(-distance/(2.5*r+.1))
            energy = np.maximum(energy, power)
    plate = mix(plate, [0,147,218], energy*2)
    plate = mix(plate, [181,247,255], (energy-.48)*2)
    if frost:
        fringe = noise(u*105, v*3, seed)+.48*noise(u*206, v*6, seed)
        plate = mix(plate, [202,224,246], (v-.953+fringe*.026)*135)
    tile.paint(plate, 1-energy)


def paint(atlas):
    front = atlas.tile(0, 0, 332, 150)
    top = atlas.tile(0, 150, 332, 172)
    back = atlas.tile(0, 322, 332, 150)
    end = atlas.tile(332, 0, 180, 163)
    inner = atlas.tile(332, 163, 180, 149)
    silver = atlas.tile(332, 312, 180, 200)
    edge = atlas.tile(0, 472, 332, 40)
    silver.paint(metal(silver, True, 2))
    edge.paint(metal(edge, True, 14)*1.08)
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
        (.7, [(.845,.214),(.915,.26),(.98,.224)])], 1, True)
    panel(top, [
        (2.35, [(0,.8),(.12,.77),(.22,.64),(.4,.6),(.49,.44),(.605,.5),(.71,.54),(.82,.77),(1,.96)]),
        (1.22, [(.49,.44),(.44,.17),(.43,0)]),
        (1.22, [(.71,.54),(.69,.37),(.61,.24),(.56,0)]),
        (1, [(.81,.76),(.89,.73),(1,.66)]),
        (.82, [(.17,.68),(.15,.81),(.09,1)]),
        (.79, [(.39,.6),(.34,.73),(.37,.88)])], 8)
    panel(back, [
        (1.76, [(0,.12),(.16,.29),(.25,.41),(.38,.42),(.51,.64),(.66,.7),(.79,.58),(1,.73)]),
        (1.05, [(.25,.41),(.28,.61),(.38,.83),(.41,1)]),
        (1.26, [(.51,.64),(.54,.4),(.61,.23),(.62,.14),(.74,0)]),
        (.68, [(.79,.58),(.86,.43),(.88,.23)]),
        (.88, [(.66,.7),(.7,.81),(.8,.92)])], 9, True)
    panel(end, [
        (1.94, [(.18,0),(.25,.22),(.49,.44),(.49,.61),(.6,.83),(.64,1)]),
        (1.24, [(.49,.44),(.68,.5),(.86,.72),(1,.73)]),
        (.93, [(.49,.61),(.33,.74),(.23,.92)]),
        (1.02, [(.25,.22),(.11,.21),(0,.12)])], 16, True)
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
    front, top, back, end, inner, silver, edge = paint(atlas)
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
    return [body.object('Body',metal_mat),lid.object('Lid',metal_mat),hull(mesh_path)]
