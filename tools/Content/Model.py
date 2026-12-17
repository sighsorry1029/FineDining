"""Blender entry point. Source geometry is in metres, Z up, front facing -Y."""
import sys
from pathlib import Path

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.dont_write_bytecode = True
import Icebox
import Provisions

out, hull_source = map(Path, sys.argv[sys.argv.index('--')+1:])
bpy.context.preferences.filepaths.save_version = 0


def light(target, scale, pos, power, size, color):
    bpy.ops.object.light_add(type='AREA', location=target+Vector(pos)*scale)
    lamp = bpy.context.object
    lamp.rotation_euler = (target-lamp.location).to_track_quat('-Z','Y').to_euler()
    lamp.data.energy = power*scale**2
    lamp.data.size = size*scale
    lamp.data.color = color


def export(name, objects, eye):
    scene = bpy.context.scene
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')), object_types={'MESH'},
        use_selection=True, apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True, bake_anim=False)
    visible = [obj for obj in objects if obj.name != 'Envelope']
    points = [v.co for obj in visible for v in obj.data.vertices]
    bounds = [Vector(minmax(c) for c in zip(*points)) for minmax in (min, max)]
    scale = max(bounds[1]-bounds[0])
    print(name, 'bounds', *bounds)
    if len(visible) < len(objects):
        objects[-1].hide_render = True
        objects[-1].hide_set(True)
    rotation = (-Vector(eye)).to_track_quat('-Z','Y')
    plane = [rotation.inverted() @ p for p in points]
    lo, hi = [Vector(minmax(c) for c in zip(*plane)) for minmax in (min,max)]
    center = rotation @ ((hi+lo)*.5)
    light(center, scale, (-1.15,-1.5,1.9), 69, 1.5, (1,.93,.78))
    light(center, scale, (1.4,-.9,.76), 27, 1.6, (.73,.84,1))
    light(center, scale, (.35,1,1.25), 56, 1.0, (.85,.91,1))
    scene.world = bpy.data.worlds.new('Daylight')
    scene.world.color = (.32,.34,.39)
    bpy.ops.object.camera_add(location=center+Vector(eye).normalized()*scale*2)
    cam = scene.camera = bpy.context.object
    cam.rotation_euler = rotation.to_euler()
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = max((hi-lo).x,(hi-lo).y)*1.12
    cam.data.clip_start = .01
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = 'Standard'
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.resolution_percentage = 100
    scene.render.resolution_x = scene.render.resolution_y = 128
    scene.render.filepath = str(out/(name+'-Icon.png'))
    bpy.ops.render.render(write_still=True)
    scene.render.resolution_x = scene.render.resolution_y = 640
    scene.render.filepath = '//'+name+'-Preview.png'
    for area in bpy.context.screen.areas:
        if area.type == 'VIEW_3D':
            area.spaces.active.region_3d.view_perspective = 'CAMERA'
            area.spaces.active.overlay.show_overlays = False
            area.spaces.active.shading.color_type = 'TEXTURE'
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.wm.save_as_mainfile(filepath=str(out/(name+'.blend')), compress=True)
    bpy.ops.render.render(write_still=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
export('Icebox', Icebox.build(out,hull_source), (.39,-1,.32))
bpy.ops.wm.read_factory_settings(use_empty=True)
export('RottenProduce', Provisions.produce(out), (.112,-1,.37))
bpy.ops.wm.read_factory_settings(use_empty=True)
export('RottenFood', Provisions.food(out), (.12,-1,.53))
