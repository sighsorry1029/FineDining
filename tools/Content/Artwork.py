"""Small mesh and atlas primitives shared by the FineDining Blender generators."""
import bpy
import bmesh
import numpy as np
from mathutils import Vector

SIZE = 512


def saturate(x):
    return np.clip(x, 0, 1)


def mix(a, b, t):
    f = saturate(t)[..., None]
    return np.asarray(a) * (1 - f) + np.asarray(b) * f


def noise(x, y, seed=1):
    """Faceted value noise, repeatable at any sampling resolution."""
    i, j = np.floor(x), np.floor(y)
    u, v = x - i, y - j

    def at(a, b):
        return np.mod(np.sin((i+a)*127.1 + (j+b)*311.7 + seed*79.13) * 43758.5453, 1) * 2 - 1

    # Triangular interpolation keeps the low-poly brush edges in the atlas.
    return (at(0, 0)*(1-np.maximum(u, v)) + at(1, 1)*np.minimum(u, v)
            + at(1, 0)*np.maximum(0, u-v) + at(0, 1)*np.maximum(0, v-u))


class Tile:
    def __init__(self, pixels, x, y, w, h):
        self.rect = x, y, w, h
        self.data = pixels[y:y+h, x:x+w]
        v, u = np.mgrid[:h, :w]
        self.u = saturate((u-3)/(w-7))
        self.v = saturate((v-3)/(h-7))

    def uv(self, u, v):
        x, y, w, h = self.rect
        return ((x+3.5+u*(w-7))/SIZE, (y+3.5+v*(h-7))/SIZE)

    def paint(self, rgb, alpha=1):
        self.data[:, :, :3] = saturate(rgb / 255)
        self.data[:, :, 3] = saturate(alpha)


class Atlas:
    def __init__(self):
        self.pixels = np.ones((SIZE, SIZE, 4), dtype=np.float32)

    def tile(self, *rect):
        return Tile(self.pixels, *rect)

    def material(self, name, out, metal=False):
        image = bpy.data.images.new(name, SIZE, SIZE, alpha=True)
        image.alpha_mode = 'CHANNEL_PACKED'
        image.pixels.foreach_set(self.pixels.ravel())
        image.file_format = 'PNG'
        image.filepath_raw = str(out / (name+'.png'))
        image.save()
        image.pack()
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        tree = mat.node_tree
        bsdf = tree.nodes.get('Principled BSDF')
        bsdf.inputs['Roughness'].default_value = .48 if metal else .82
        tex = tree.nodes.new('ShaderNodeTexImage')
        tex.image = image
        tex.location = (-680, 280)
        tex.interpolation = 'Closest'
        tree.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
        if metal:
            bsdf.inputs['Metallic'].default_value = .36
            # Bright filaments use the inverse of packed alpha. The silver rails
            # and the panels are fully opaque, including in the exported icon.
            glow = tree.nodes.new('ShaderNodeMath')
            glow.operation = 'SUBTRACT'
            glow.inputs[0].default_value = 1
            glow.location = (-265, -240)
            tree.links.new(tex.outputs['Alpha'], glow.inputs[1])
            bsdf.inputs['Emission Color'].default_value = (.06, 1.65, 3.4, 1)
            tree.links.new(glow.outputs[0], bsdf.inputs['Emission Strength'])
        return mat


class Shape:
    def __init__(self):
        self.verts, self.faces, self.uvs = [], [], []

    def vertex(self, p):
        self.verts.append(Vector(p))
        return len(self.verts)-1

    def face(self, indices, tile, coords):
        self.faces.append(indices)
        self.uvs.extend(tile.uv(*p) for p in coords)

    def rings(self, rings, tile, heights=None, cap=True):
        """Closed cross sections with a UV seam at the back."""
        rows = [[self.vertex(p) for p in row] for row in rings]
        n = len(rows[0])
        if heights is None:
            heights = [i/(len(rows)-1) for i in range(len(rows))]
        for j, (lo, hi) in enumerate(zip(rows, rows[1:])):
            a, b = heights[j:j+2]
            for i in range(n):
                k = (i+1) % n
                u, v = i/n, (i+1)/n
                self.face([lo[i], lo[k], hi[k], hi[i]], tile, [(u,a), (v,a), (v,b), (u,b)])
        if cap:
            for row, h in [(rows[0][::-1], 0), (rows[-1], 1)]:
                self.face(row, tile, [(.5, h)]*n)
        return rows

    def object(self, name, material):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        uv = mesh.uv_layers.new()
        for loop, coords in zip(uv.data, self.uvs, strict=True):
            loop.uv = coords
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        if any(not e.is_manifold for e in bm.edges) or any(f.calc_area() < 1e-11 for f in bm.faces):
            raise ValueError('Non-manifold or degenerate mesh: '+name)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        print(f'{name}: {len(mesh.polygons)} triangles, {obj.dimensions[:]}')
        return obj
