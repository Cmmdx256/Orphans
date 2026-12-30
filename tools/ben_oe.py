"""Build ben OE from rigid, solid-colour parts. Run with Blender 5.2 in background mode."""
from pathlib import Path
import math as m
import random
import struct
import sys
import bpy
import bmesh
from mathutils import Vector

out = Path(__file__).resolve().parents[1] / 'Models'
fbx = out/'BenOE.fbx'
bpy.ops.wm.read_factory_settings(use_empty=True)
rng = random.Random(902)
parts = {}
materials = []
for name, rgb in [('Soot','090810'),('Velvet','16131e'),('Moon','fff7ff'),('Cocoa','723a24'),
                  ('Copper','c68561'),('Skirt','201b28'),('Bone','ecd1a5'),('Tongue','8a1322')]:
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = tuple((int(rgb[i:i+2],16)/255)**2.2 for i in (0,2,4))+(1,)
    shader = mat.node_tree.nodes['Principled BSDF']
    shader.inputs['Base Color'].default_value = mat.diffuse_color
    shader.inputs['Roughness'].default_value = .84
    shader.inputs['Specular IOR Level'].default_value = .09
    if name=='Moon':
        shader.inputs['Emission Color'].default_value = (.95,.84,1,1)
        shader.inputs['Emission Strength'].default_value = 6
    materials.append(mat)

def rings(joint, dye, loops):
    v, f = parts.setdefault((joint,dye),([],[]))
    base = len(v)
    n = len(loops[0])
    for k,loop in enumerate(loops):
        v.extend(loop)
        if k:
            for i in range(n):
                a = base + (k-1)*n+i
                b = base + (k-1)*n+(i+1)%n
                f.append((a,b,b+n,a+n))
    f.append(tuple(reversed(range(base,base+n))))
    base += (len(loops)-1)*n
    f.append(tuple(range(base,base+n)))

def tube(joint, dye, points, n=12):
    axis = (Vector(points[-1][:3])-Vector(points[0][:3])).normalized()
    u = axis.orthogonal().normalized()
    w = axis.cross(u)
    angles = [i*m.tau/n for i in range(n)]
    rings(joint,dye,[[Vector(p[:3])+p[3]*(m.cos(a)*u+m.sin(a)*w) for a in angles] for p in points])

def oval(joint,dye,x,y,rows,n=16):
    rings(joint,dye,[[(x+w*m.sin(i*m.tau/n),y-d*m.cos(i*m.tau/n),h) for i in range(n)] for h,w,d in rows])

# Short boots, flared coat, seam, turned collar and little clasp.
for leg,s in enumerate((-1,1),3):
    oval(leg,0,.105*s,0,[(.05,.048,.051),(.23,.069,.064)])
    oval(leg,1,.118*s,-.039,[(0,.075,.104),(.025,.084,.122),(.067,.073,.111),(.10,.054,.060)],10)
oval(0,0,0,0,[(.132,.24,.162),(.174,.263,.178),(.29,.175,.14),(.47,.162,.127),(.514,.108,.097)],12)
oval(0,5,0,0,[(.149,.252,.173),(.17,.267,.18),(.185,.261,.177)],12)
oval(0,1,0,0,[(.267,.19,.147),(.304,.184,.147),(.446,.189,.145),(.50,.107,.122)])
oval(0,5,0,0,[(.419,.19,.149),(.466,.21,.165),(.517,.154,.128),(.556,.135,.122)])
tube(0,4,[(0,-.137,.458,.038),(0,-.169,.455,.038),(0,-.18,.455,.03)])
tube(0,6,[(0,-.173,.455,.021),(0,-.187,.455,.018)])
tube(0,0,[(.136,0,.41,.067),(.22,-.021,.317,.056),(.265,-.079,.216,.036)])
tube(2,0,[(-.136,0,.41,.067),(-.22,-.097,.335,.057),(-.205,-.204,.374,.05)])
# Short-handled forging hammer. Keep the entire prop on the striking joint.
tube(2,3,[(-.206,-.112,.33,.027),(-.228,-.27,.364,.027),(-.29,-.644,.445,.023)],10)
tube(2,4,[(-.206,-.103,.328,.034),(-.21,-.132,.335,.035)],10)
tube(2,4,[(-.265,-.493,.412,.031),(-.281,-.574,.43,.03)],10)
oval(2,1,-.224,-.237,[(.3,.037,.042),(.326,.057,.065),(.382,.057,.067),(.407,.033,.04)],10)
# Bevelled iron cheeks and bright copper wedges. The striking face points down.
oval(2,5,-.288,-.602,[(.29,.068,.069),(.318,.082,.078),(.355,.071,.067),
    (.39,.061,.056),(.402,.075,.069),(.487,.076,.07),(.555,.046,.05)],8)
oval(2,4,-.288,-.602,[(.29,.069,.071),(.31,.082,.079)],8)
oval(2,4,-.288,-.602,[(.49,.074,.068),(.506,.069,.064)],8)
tube(2,3,[(-.358,-.604,.45,.017),(-.217,-.604,.45,.017)],8)

# Oversized head and two irregular crowns of swept, individually bent spikes.
rx, ry, rz, mid = .329,.278,.275,.765
oval(1,0,0,0,[(mid+rz*m.sin(a),rx*m.cos(a),ry*m.cos(a))
              for a in [m.radians(-87+i*174/24) for i in range(25)]],40)
for j,count in enumerate((27,20)):
    for i in range(count):
        angle = m.radians(-118+236*(i+rng.uniform(-.24,.24))/(count-1))
        x,z = m.sin(angle),m.cos(angle)
        reach = rng.uniform(.435,.575)-.04*j
        bend = rng.uniform(-.12,.12)
        y = (.087 if j else -.073)+.018*m.cos(4*i+j)
        def spike(r,dy,b,w):
            return (r*x+b*z,y+dy,mid+r*z-b*x,w)
        tube(8,0,[spike(.203+.009*m.cos(i*1.7),.015*m.sin(i*2.4),0,.066),spike(.337+.022*m.sin(i),.012,bend*.23,.046),
                  spike(reach*.91,.03,bend,.019),spike(reach,.05,bend*1.42,.002)],6)
for i in range(11):
    a = i*2.4+.15
    x,z = m.sin(a)*.2,m.cos(a)*.19
    tube(8,0,[(x*.65,.159+.018*m.cos(i),mid+z*.6,.066),(x,.29,mid+z,.062),
              (x*1.45,.41,mid+z*1.26+.086,.002)],6)

# Raised enamel eyes and separate tapered teeth follow the curve of the face.
def face(x,z,d):
    return (x,-ry*m.sqrt(1-(x/rx)**2-((z-mid)/rz)**2)-d,z)
# Each eye blinks and tilts by itself.
for joint,sign in ((5,-1),(6,1)):
    eye=[(.031,.79),(.057,.839),(.102,.862),(.15,.854),(.18,.819),(.19,.777),
         (.168,.78),(.12,.768),(.067,.727),(.044,.733)]
    rings(joint,2,[[face(x*sign,z,d) for x,z in eye] for d in (-.05,.014)])
# Two interlocking rows of fangs. The lower row hangs from the corners of the
# grin, so stretching joint 7 opens the mouth without pulling the corners apart.
corner = .706
def grin(x):
    return .611+.095*(x/.23)**2
def room(x):
    return 1-.86*(x/.23)**4
for i in range(12):
    x1,x2 = -.23+i*.03833+.001,-.23+(i+1)*.03833-.001
    c = (x1+x2)/2
    def at(x,k):
        return x,grin(x)+k*room(x)
    upper=[at(x1,.024),at(x2,.024),at(x2-.002,.001),at(c,-.013),at(x1+.002,.001)]
    lower=[at(x1+.002,-.002),at(c,-.016),at(x2-.002,-.002),at(x2-.004,-.032),at(x1+.004,-.032)]
    rings(1,2,[[face(x,z,d) for x,z in upper] for d in (-.026,.011)])
    rings(7,2,[[face(x,z,d) for x,z in lower] for d in (-.026,.009)])
def slab(joint,dye,span,top,bottom,front,back,n=18):
    loops=[]
    for i in range(n+1):
        x=span*(2*i/n-1)
        hi,lo=top(x),bottom(x)
        edge=[(x,hi),(x,(hi+lo)/2),(x,lo)]
        loops.append([face(x,z,front) for x,z in edge]+[face(x,z,back) for x,z in reversed(edge)])
    rings(joint,dye,loops)
# A jaw with some depth behind the lower row, then the tongue resting on it.
slab(7,0,.214,lambda x:grin(x)-.012*room(x),lambda x:grin(x)-.044*room(x),-.004,-.13)
slab(7,7,.105,lambda x:grin(x)+.004-.55*x*x,lambda x:grin(x)-.024,.002,-.1)
for (joint,dye),(verts,faces) in parts.items():
    name=f'J{joint}_M{dye}'
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],faces)
    assert not mesh.validate()
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.triangulate(bm,faces=list(bm.faces))
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    assert all(e.is_manifold for e in bm.edges)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(materials[dye])
    obj=bpy.data.objects.new(name,mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.select_set(True)
    bpy.context.view_layer.objects.active=obj
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=m.radians(55),island_margin=.002)
bpy.ops.object.mode_set(mode='OBJECT')
def bounds():
    vs=[o.matrix_world@v.co for o in bpy.context.scene.objects if o.type=='MESH' for v in o.data.vertices]
    return [f(v[i] for v in vs) for i in range(3) for f in (min,max)]
original=bounds()
print('Bounds',original)
bpy.ops.export_scene.fbx(filepath=str(fbx),object_types={'MESH'},axis_forward='-Z',axis_up='Y',
    bake_space_transform=True,apply_scale_options='FBX_SCALE_ALL',mesh_smooth_type='FACE',
    use_triangles=True,add_leaf_bones=False,bake_anim=False)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(fbx))
objects=sorted(bpy.context.scene.objects,key=lambda o:o.name)
assert len(objects)==len(parts) and max(abs(a-b) for a,b in zip(original,bounds()))<.0001
pivots=[(0,0,0),(0,0,mid),(-.136,0,.41),(-.105,0,.195),(.105,0,.195),
        (-.11,0,.8),(.11,0,.8),(0,0,corner),(0,0,mid)]
with (out/'BenOE.bin').open('wb') as stream:
    stream.write(struct.pack('<4sB',b'OE01',len(objects)))
    for o in objects:
        joint,dye=[int(t[1:]) for t in o.name.split('_')]
        mesh=o.data
        assert len(mesh.materials)==1 and len(mesh.vertices)==len(parts[joint,dye][0])
        stream.write(struct.pack('<BBHH',joint,dye,len(mesh.vertices),len(mesh.polygons)))
        for v in mesh.vertices:
            x,y,h=o.matrix_world@v.co-Vector(pivots[joint])
            stream.write(struct.pack('<fff',-2*x,2*h,-2*y))
        for p in mesh.polygons:
            stream.write(struct.pack('<HHH',*reversed(p.vertices)))
print('Ben OE verified',len(objects),'parts',sum(len(o.data.polygons) for o in objects),'triangles')
if '--' in sys.argv:
    bpy.ops.wm.save_as_mainfile(filepath=sys.argv[sys.argv.index('--')+1])
