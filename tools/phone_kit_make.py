# The placeholder handset (tools/phone-kit.ps1 -Make): about 10,000 triangles in named parts, one map set baked from the full model.
# No name plate and no screen picture is read; the plates left blank get the color of the housing. Blender 4.1:
#   blender -b --factory-startup --disable-autoexec --python phone_kit_make.py -- <model.fbx> <textures folder> <out folder> <map size>
import bpy, sys, math, mathutils, os, time
import numpy as np
src, tex, out, res = sys.argv[sys.argv.index("--")+1:][:4]; RES=int(res)
T0=time.time()
def log(*a): print("LOG %5.0f"%(time.time()-T0),*a,flush=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src, use_anim=False)
sc=bpy.context.scene
S=0.113/2.7829
ms=[o for o in bpy.data.objects if o.type=='MESH']
# into the game's place: foot at the origin, front (keys) toward +Y here = -Z in Unity
M=mathutils.Matrix.Rotation(math.pi,4,'Z') @ mathutils.Matrix.Diagonal((S,S,S,1)) @ mathutils.Matrix.Translation((0,-0.139,-0.0976))
for o in ms: o.matrix_world=M@o.matrix_world
bpy.context.view_layer.update()
for o in ms:
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active=o
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    if o.data.uv_layers.get('UVMap.001'): o['lab']='UVMap.001'
    o['mat']=o.data.materials[0].name.split('.')[0]
    if o.data.attributes.get('custom_normal'): pass
hi=[]
for o in ms:
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active=o
    mat=o['mat']; lab=o.get('lab')
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
    for p in bpy.context.selected_objects:
        p['mat']=mat
        if len(p.data.vertices)<20: bpy.data.objects.remove(p); continue
        hi.append(p)
log("parts",len(hi))
def box(o):
    v=np.empty(len(o.data.vertices)*3,dtype=np.float32); o.data.vertices.foreach_get('co',v); v=v.reshape(-1,3); return v.min(0),v.max(0)
def tris(o): return sum(len(p.vertices)-2 for p in o.data.polygons)
# ---- names ----
cols=[]  # keys: x is mirrored by the turn, seen from the front the left key has +x
name={}
keyrows=[['1','2','3'],['4','5','6'],['7','8','9'],['Star','0','Pound']]
for o in hi:
    a,b=box(o); c=(a+b)/2/S; n=len(o.data.vertices); z=c[2]+0.0976; x=-c[0]; m=o['mat']
    if m=='plastic_2' and n==1373:
        r=int(round((1.02-z)/0.2)); r=min(3,max(0,r)); k=0 if x<-.15 else 2 if x>.15 else 1
        name[o]=('Key_'+keyrows[r][k],170)
    elif m=='plastic_2' and n==569: name[o]=('Key_Talk',220)
    elif m=='plastic_2' and n==345: name[o]=('Key_End',180)
    elif m=='plastic_2' and n==413: name[o]=('Key_Up',200)
    elif m=='light_1': name[o]=('Lamp',40)
    elif m=='screen': name[o]=('Screen',160)
    elif m=='plastic_1': name[o]=('Body',2700 if n>40000 else 800 if n>4000 else 60)
    elif m=='plastic_occluded': name[o]=('Body',450 if n>5000 else 450 if n>3000 else 260 if n>2000 else 140 if n>900 else 56 if n>480 else 30 if n>400 else 24)
    elif m=='plastic_2': name[o]=('Body',300 if n>11000 else 700 if n>5000 else 150 if n>1700 else 80 if n>900 else 40)
    elif m=='badge_1': name[o]=('Body',90)
    else: name[o]=('Body',90)
print("LOG names",sorted(v[0] for v in name.values() if v[0]!='Body'))
# ---- the light copies ----
lo=[]
for i,o in enumerate(hi):
    d=o.copy(); d.data=o.data.copy(); sc.collection.objects.link(d); d.name='lo_%02d'%i
    while d.data.uv_layers: d.data.uv_layers.remove(d.data.uv_layers[0])
    d.data.materials.clear(); mm=bpy.data.materials.new('part_%02d'%i); d.data.materials.append(mm)
    bpy.ops.object.select_all(action='DESELECT'); d.select_set(True); bpy.context.view_layer.objects.active=d
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.remove_doubles(threshold=2e-6)
    try: bpy.ops.mesh.customdata_custom_splitnormals_clear()
    except Exception: pass
    bpy.ops.object.mode_set(mode='OBJECT')
    t=tris(d); want=name[o][1]
    if t>want:
        q=d.modifiers.new('d','DECIMATE'); q.ratio=want/t; bpy.ops.object.modifier_apply(modifier='d')
    for p in d.data.polygons: p.use_smooth=True
    d['part']=name[o][0]; d['hi']=i; lo.append(d)
log("light triangles",sum(tris(o) for o in lo))
# ---- one sheet of texture coordinates for all of it ----
bpy.ops.object.select_all(action='DESELECT')
for d in lo: d.select_set(True)
bpy.context.view_layer.objects.active=lo[0]
info={ 'part_%02d'%i:(d['part'],d['hi']) for i,d in enumerate(lo)}
bpy.ops.object.join(); J=bpy.context.view_layer.objects.active
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(62),island_margin=0.0035,area_weight=0.2,correct_aspect=True,scale_to_bounds=False)
bpy.ops.mesh.separate(type='MATERIAL'); bpy.ops.object.mode_set(mode='OBJECT')
lo=[o for o in bpy.context.selected_objects]
log("unwrapped",len(lo))
# ---- the full parts' materials ----
lab=bpy.data.images.load(tex+'/detail_1.png'); lab.colorspace_settings.name='Non-Color'
LOOK={ # color (linear), metallic, smoothness
 'plastic_1':((.030,.036,.050),0,.52),'plastic_occluded':((.008,.008,.009),0,.25),'plastic_2':((.42,.43,.44),0,.50),
 'badge_1':((.030,.036,.050),0,.52),'metal_1':((.55,.50,.38),1,.6),'glass_1':((.01,.01,.012),0,.85),'light_1':((.75,.78,.60),0,.5),'screen':((.23,.30,.16),0,.80)}
def paint(o,kind):
    n=len(o.data.vertices); m=bpy.data.materials.new('bk'); m.use_nodes=True; nt=m.node_tree; nt.nodes.clear()
    c,me,sm=LOOK[o['mat']]
    if o['mat']=='plastic_2' and n>5000 and n<6000: c,me,sm=(.50,.51,.53),.85,.62      # the ring
    if o['mat']=='plastic_2' and (n>11000 or 1700<n<1800 or n==973 or n==105): c,me,sm=(.012,.012,.014),0,.3   # foot, side grips, the latch
    key=o['mat']=='plastic_2' and n in (1373,569,413,345)
    e=nt.nodes.new('ShaderNodeEmission'); q=nt.nodes.new('ShaderNodeOutputMaterial'); nt.links.new(e.outputs[0],q.inputs[0])
    a=c if kind=='color' else (me,sm,0) if kind=='mask' else ((1,1,1) if key or o['mat']=='light_1' else (0,0,0))
    if key and kind in('color','glow') and 'UVMap.001' in o.data.uv_layers:
        uv=nt.nodes.new('ShaderNodeUVMap'); uv.uv_map='UVMap.001'; t=nt.nodes.new('ShaderNodeTexImage'); t.image=lab; nt.links.new(uv.outputs[0],t.inputs[0])
        x=nt.nodes.new('ShaderNodeMixRGB'); x.inputs[1].default_value=(.012,.013,.02,1) if kind=='color' else (0,0,0,1); x.inputs[2].default_value=(*a,1)
        nt.links.new(t.outputs[0],x.inputs[0]); nt.links.new(x.outputs[0],e.inputs[0])
    else: e.inputs[0].default_value=(*a,1)
    o.data.materials.clear(); o.data.materials.append(m)
sc.render.engine='CYCLES'; sc.cycles.device='CPU'; sc.cycles.use_denoising=False; sc.render.threads_mode='FIXED'; sc.render.threads=8
w=bpy.data.worlds.new('w'); sc.world=w
imgs={k:bpy.data.images.new(k,RES,RES,alpha=True,float_buffer=True) for k in ('color','mask','glow','normal','ao')}
for k,i in imgs.items():
    i.colorspace_settings.name='Non-Color'; i.generated_color=(.5,.5,1,1) if k=='normal' else (1,1,1,1) if k=='ao' else (0,0,0,1)
for o in lo:
    m=o.data.materials[0]; m.use_nodes=True; nt=m.node_tree; t=nt.nodes.new('ShaderNodeTexImage'); t.name='T'
bk=sc.render.bake; bk.use_selected_to_active=True; bk.use_clear=False; bk.margin=6; bk.margin_type='EXTEND'
def go(kind,samples):
    sc.cycles.samples=samples
    for o in lo:
        h=hi[info[o.data.materials[0].name][1]]
        nt=o.data.materials[0].node_tree; t=nt.nodes['T']; t.image=imgs[kind]; nt.nodes.active=t
        for x in lo: x.hide_render=x is not o
        bpy.ops.object.select_all(action='DESELECT'); h.select_set(True); o.select_set(True); bpy.context.view_layer.objects.active=o
        a,b=box(o); e=max(float((b-a).max())*0.02,0.0004)
        bk.cage_extrusion=e; bk.max_ray_distance=e*2.5
        bpy.ops.object.bake(type={'normal':'NORMAL','ao':'AO'}.get(kind,'EMIT'))
    log("baked",kind)
for kind,smp in (('color',1),('mask',1),('glow',1)):
    for o in hi: paint(o,kind)
    go(kind,smp)
go('normal',4); go('ao',24)
# ---- the maps ----
def px(k):
    a=np.empty(RES*RES*4,dtype=np.float32); imgs[k].pixels.foreach_get(a); return a.reshape(RES,RES,4)
def save(name,a,srgb):
    if srgb: a=a.copy(); c=a[...,:3]; a[...,:3]=np.where(c<=.0031308,c*12.92,1.055*np.power(np.maximum(c,1e-6),1/2.4)-.055)
    i=bpy.data.images.new('o_'+name,RES,RES,alpha=True); i.colorspace_settings.name='Non-Color'; i.alpha_mode='CHANNEL_PACKED'
    i.pixels.foreach_set(np.clip(a,0,1).astype(np.float32).ravel()); i.filepath_raw=out+'/handset_placeholder_'+name+'.png'; i.file_format='PNG'; i.save()
c=px('color').copy(); c[...,3]=1; save('color',c,True)
n=px('normal').copy(); n[...,3]=1; save('normal',n,False)
m=px('mask'); q=np.zeros_like(m); q[...,0]=m[...,0]; q[...,3]=m[...,1]; save('metalsmooth',q,False)
a=px('ao').copy(); a[...,3]=1; save('ao',a,False)
g=px('glow').copy(); g[...,3]=1; save('glow',g,False)
# ---- the parts ----
for o in hi: bpy.data.objects.remove(o)
root=bpy.data.objects.new('handset_placeholder',None); sc.collection.objects.link(root)
keys=bpy.data.objects.new('Keys',None); sc.collection.objects.link(keys); keys.parent=root
groups={}
for o in lo: groups.setdefault(info[o.data.materials[0].name][0],[]).append(o)
one=bpy.data.materials.new('Handset')
for part,os_ in groups.items():
    bpy.ops.object.select_all(action='DESELECT')
    for o in os_: o.hide_render=False; o.select_set(True)
    bpy.context.view_layer.objects.active=os_[0]
    if len(os_)>1: bpy.ops.object.join()
    o=bpy.context.view_layer.objects.active; o.name=part; o.data.name=part
    o.data.materials.clear(); o.data.materials.append(one if part!='Screen' else bpy.data.materials.new('Screen'))
    for p in o.data.polygons: p.material_index=0
    if part=='Screen':   # its own picture fills it: across the front
        a,b=box(o); uv=o.data.uv_layers[0].data
        for l in o.data.loops:
            v=o.data.vertices[l.vertex_index].co; uv[l.index].uv=((b[0]-v[0])/(b[0]-a[0]),(v[2]-a[2])/(b[2]-a[2]))
        print("LOG screen mm",(b-a)*1000)
    o.parent=keys if part.startswith('Key_') else root
    if part!='Body':
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active=o
        bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY',center='BOUNDS')
    print("LOG part",part,tris(o),[round(x*1000,1) for x in (box(o)[1]-box(o)[0])])
print("LOG total",sum(tris(o) for o in bpy.data.objects if o.type=='MESH'))
bpy.ops.wm.save_as_mainfile(filepath=out+'/handset_placeholder.blend')
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out+'/handset_placeholder.fbx',use_selection=True,object_types={'EMPTY','MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,bake_anim=False,mesh_smooth_type='OFF',use_tspace=False,path_mode='STRIP')
log("done")
