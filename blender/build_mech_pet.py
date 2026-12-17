import bpy as b,bmesh
from math import *
from mathutils import Vector as V
from pathlib import Path
base=Path(__file__).resolve().parents[1]
b.ops.wm.read_factory_settings(use_empty=True)
sc=b.context.scene
sc.view_settings.view_transform='Standard'
def paint(name,h,k=.25):
 m=b.data.materials.new(name);m.use_nodes=True;m.use_backface_culling=True
 c=tuple((i/255)**2.2 for i in bytes.fromhex(h))+(1,)
 m.diffuse_color=c
 t=m.node_tree;n=t.nodes.new;link=t.links.new
 g=n('ShaderNodeNewGeometry')
 d=n('ShaderNodeVectorMath');d.operation='DOT_PRODUCT';d.inputs[1].default_value=(-.32,-.52,.79)
 link(g.outputs['Normal'],d.inputs[0])
 r=n('ShaderNodeValToRGB');e=r.color_ramp.elements
 e[0].position=.03;e[0].color=tuple(x*(1-k) for x in c)
 e[1].color=c;e.new(.16).color=tuple(x*(1-k*.35) for x in c)
 link(d.outputs[1],r.inputs[0])
 a=n('ShaderNodeEmission');link(r.outputs[0],a.inputs[0])
 f=n('ShaderNodeMixShader');link(g.outputs['Backfacing'],f.inputs[0]);link(a.outputs[0],f.inputs[1]);link(n('ShaderNodeBsdfTransparent').outputs[0],f.inputs[2])
 link(f.outputs[0],t.nodes['Material Output'].inputs[0])
 return m
ink=paint('Ink','152440',0);white=paint('Porcelain','fffaf1',.22);steel=paint('Titanium','d4e7f3');blue=paint('Azure','60bcf7',.45);dark=paint('Armor','354e71',.56);ice=paint('Liner','95e8fa');cyan=paint('Ion','54fbff',0);navy=paint('Joint','223858',.5);glass=paint('Screen','304f78',.65)
def obj(name,p=None,loc=(0,0,0),data=None):
 o=b.data.objects.new(name,data);sc.collection.objects.link(o);o.parent=p;o.location=V(loc)/100;return o
body=obj('BodyPivot',obj('PetRoot'))
def mesh(name,p,v,faces,m,w=4,smooth=False):
 q=b.data.meshes.new(name);q.from_pydata([V(x)/100 for x in v],[],faces)
 bm=bmesh.new();bm.from_mesh(q);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(q);bm.free()
 o=obj(name,p,data=q);q.materials.append(m)
 for face in q.polygons:face.use_smooth=smooth
 if w:
  q.materials.append(ink);a=o.modifiers.new('Outline','SOLIDIFY');a.thickness=w/100;a.offset=1;a.use_even_offset=True;a.thickness_clamp=0;a.use_flip_normals=True;a.material_offset=1;a.use_rim=False
 return o
def loft(name,p,rows,m,w=4,sm=True):
 N=len(rows[0]);L=(len(rows)-1)*N
 return mesh(name,p,sum(rows,[]),[list(range(N)),list(range(L,L+N))]+[(i+j,i+(j+1)%N,i+N+(j+1)%N,i+N+j) for i in range(0,L,N) for j in range(N)],m,w,sm)
def angles(n):return [2*pi*i/n for i in range(n)]
def ball(name,p,x,y,z,a,d,h,m,w=4):
 return loft(name,p,[[(x+a*cos(u)*cos(t),y+d*cos(u)*sin(t),z+h*sin(u)) for t in angles(80)] for u in [-1.5707+i*3.1414/48 for i in range(49)]],m,w)
shell=ball('Shell',body,0,0,0,334,310,338,white,6)
def depth(x,z):return -310*sqrt(max(.015,1-(x/334)**2-(z/338)**2))
def patch(name,p,path,m,off,w=0,fn=depth):
 x=sum(i for i,j in path)/len(path);z=sum(j for i,j in path)/len(path)
 return loft(name,p,[[(X,fn(X,Z)-o,Z) for i,j in path for X,Z in [(x+(i-x)*r,z+(j-z)*r)]] for r,o in [(.01,off-6),(1,off-6)]+[(i/20,off) for i in range(20,0,-1)]],m,w)
def curve(name,p,pts,m,r):
 rows=[]
 for i,v in enumerate(pts):
  a=(V(pts[min(i+1,len(pts)-1)])-V(pts[max(0,i-1)])).normalized();u=a.cross(V((0,1,0))).normalized();h=a.cross(u)
  rows.append([V(v)+r*(u*cos(t)+h*sin(t)) for t in angles(10)])
 return loft(name,p,rows,m,0)
def screen(x,z):return -335+.00113*x*x+.0016*(z+66)**2
def bez(start,*segments):
 path=[start]
 for a,c,d in segments:
  v=path[-1]
  for i in range(1,17):
   t=i/16;u=1-t
   path.append(tuple(u**3*x+3*u*u*t*y+3*u*t*t*z+t**3*w for x,y,z,w in zip(v,a,c,d)))
 return path
half=bez((0,-54),((120,-54),(181,-62),(211,-55)),((230,-54),(244,-75),(244,-99)),((244,-166),(216,-229),(173,-245)),((131,-259),(126,-261),(91,-295)),((78,-309),(26,-309),(0,-309)))
face=half+[(-x,z) for x,z in half[-2:0:-1]]
def bezel(a,h):
 return [(a*x,-54+(z+54)*h) for x,z in face]
visor=patch('Visor',body,bezel(1.065,1.104),steel,0,4,screen)
patch('Gasket',visor,bezel(1.022,1.057),ink,4,0,screen)
patch('Lip',visor,bezel(1.012,1.043),paint('Brushed','90abc4'),6,0,screen)
patch('Display',visor,face,glass,10,0,screen)
eye=bez((59,-204),((67,-192),(132,-164),(171,-154)),((187,-149),(187,-179),(172,-186)),((143,-199),(102,-212),(68,-212)),((60,-212),(56,-209),(59,-204)))[:-1]
for s in [-1,1]:
 for x,z,X,Z in [(48,-307,50,-321),(86,-299,94,-313),(120,-268,132,-282)]:
  curve('JawSeam',visor,[(s*i,screen(i,j)-7,j) for i,j in [(x,z),(X,Z)]],ink,1.5)
 patch('Eye',visor,[(s*x,z) for x,z in eye],cyan,19,0,screen)
patch('Smile',visor,[(49*cos(t),-255+7*cos(t)**2+5*sin(t)) for t in angles(64)],cyan,19,0,screen)
# Pilot goggles. Sections follow the ceramic ellipsoid in body coordinates.
pilot=paint('PilotSlate','405675',.56)
trim=paint('PilotTrim','b5cde4',.42)
lens=paint('PilotGlass','62e9ff')
def rounded(t):
 return copysign(abs(cos(t))**.68,cos(t)),copysign(abs(sin(t))**.68,sin(t))
# Continuous brow and nose arch, mirrored about the sagittal plane.
outline=bez((0,216),((76,216),(150,209),(201,193)),
 ((243,180),(261,136),(261,83)),((261,23),(230,1),(179,1)),
 ((110,1),(68,22),(36,59)),((24,73),(14,79),(0,79)))
mask=outline+[(-x,z) for x,z in outline[-2:0:-1]]
def surface(x,z):
 return .76*depth(x,z)+.24*(-310+.00138*x*x+.00132*z*z)
def shell_ring(r,d):
 return [(x,surface(x,z)-d,z) for a,b in mask for x,z in [(r*a,132+r*(b-132))]]
profile=[(i/24,5) for i in range(1,24)]+[(1,12),(1,32),(.988,40),(.96,44)]
profile+=[(.96*i/24,45) for i in range(23,0,-1)]
loft('GoggleChassis',body,[shell_ring(r,d) for r,d in profile],pilot,4)
patch('GoggleBridge',body,[(23*u,165+13*v) for u,v in map(rounded,angles(48))],trim,50,2,surface)
# Swept upper corners and a tapered inner lower quadrant.
aviator=bez((74,187),((114,187),(163,180),(192,168)),
 ((220,157),(231,128),(231,90)),((231,48),(208,35),(174,35)),
 ((114,35),(74,54),(54,89)),((39,115),(35,147),(43,170)),
 ((47,182),(57,187),(74,187)))[:-1]
for s,l in [(-1,'L'),(1,'R')]:
 def section(r,d):
  return [(s*x,surface(x,z)-d,z) for a,b in aviator
          for x,z in [(134+r*(a-134),114+r*(b-114))]]
 # Nested rolled rims and domed glass. Subdivide both surfaces to avoid chords through shell.
 def pad(name,m,profile,w=0):
  radius,back=profile[0]
  end,front=profile[-1]
  rings=[(radius*i/12,back) for i in range(1,12)]+profile+[(end*i/12,front) for i in range(11,0,-1)]
  loft('Goggle'+name+'_'+l,body,[section(r,d) for r,d in rings],m,w)
 pad('Socket',navy,[(1.06,42),(1.08,47),(1.04,52)])
 pad('Trim',trim,[(1,50),(1.01,54),(.98,58),(.92,59)])
 pad('Seal',ink,[(.92,57),(.935,60),(.90,62)])
 loft('GoggleLens_'+l,body,[section(.89*i/16,60) for i in range(1,17)]+
      [section(.89*i/20,63+11*(1-(i/20)**2)) for i in range(20,0,-1)],lens,0)
 def band(name,start,end,h,d,breadth,m,w):
  rows=[]
  for i in range(41):
   t=start+(end-start)*i/40
   row=[]
   for u,v in map(rounded,angles(32)):
    z=92-13*sin(t-.71)+h*v
    r=sqrt(1-(z/338)**2)
    off=d+breadth*u
    row.append((s*(334*r+off)*sin(t),-(310*r+off)*cos(t),z))
   rows.append(row)
  loft('Goggle'+name+'_'+l,body,rows,m,w)
 band('Strap',.73,pi,30,9,8,navy,2)
 band('Clasp',.81,.98,40,22,14,pilot,3)
 band('Latch',.855,.92,28,36,3,trim,0)

for s,l in [(-1,'L'),(1,'R')]:
 def mirror(path):return [(s*x,z) for x,z in path]
 for back in [False,True]:
  line=[]
  for x,z in [(177,246),(221,77),(157,-132),(144,-279)]:
   if line:
    X,Z=line[-1]
    line.extend([(X+(x-X)*i/24,Z+(z-Z)*i/24) for i in range(1,25)])
   else:line.append((x,z))
  curve('Channel',shell,[(s*x,(1 if not back else -1)*(depth(x,z)-1),z) for x,z in line],dark,9)
 patch('Inset',shell,mirror([(243,68),(276,50),(247,-63),(215,-48)]),blue,6,3)
 j=obj('HornJoint_'+l,body,(s*223,-43,235))
 # Crown, rolled outer corner and concave seat in shell coordinates.
 hood=bez((132,277),((158,319),(257,351),(302,320)),
          ((351,287),(343,181),(309,106)),
          ((297,89),(287,132),(260,167)),
          ((230,207),(188,235),(146,246)),
          ((134,250),(125,265),(132,277)))[:-1]
 def ring(r,y):
  return [(s*(32+r*(x-255)),y+.12*r*(x+z-500),
           10+r*(z-245)) for x,z in hood]
 loft('EarShell_'+l,j,[ring(r,y) for r,y in
      [(.04,81),(.45,73),(.8,50),(.96,22),(1,0),(.98,-22),(.9,-41),(.79,-51),(.70,-49),(.64,-32),(.04,-22)]],white,4)
 loft('EarFrame_'+l,j,[ring(r,y) for r,y in
      [(.04,-25),(.65,-36),(.75,-51),(.74,-55),(.66,-58),(.56,-55),(.48,-47),(.04,-35)]],navy,0)
 loft('EarLight_'+l,j,[ring(r,y) for r,y in
      [(.04,-39),(.43,-45),(.49,-49),(.44,-53),(.28,-56),(.02,-57)]],cyan,0)
 pod=obj('Emitter_'+l,body,(s*321,-25,-53))
 ball('BearingCap',pod,0,0,0,33,87,64,navy,3)
 ball('Halo',pod,s*19,0,0,23,77,52,blue,2)
 ball('Cover',pod,s*27,0,0,24,73,45,dark,2)
 ball('Pulse',pod,s*46,-5,0,8,55,12,cyan,1)
def plume(name,parent,radius,length,bend,color,opacity):
 rows=[]
 for j in range(33):
  u=j/32
  row=[]
  for t in angles(40):
   r=radius*(.79+.24*sin(min(1,u*4)*pi/2))*(1-u*.999)**.76
   r*=1+u*(.10*sin(5*t+6*u)+.06*cos(3*t-9*u))
   row.append((bend*u**1.6+r*cos(t),r*sin(t),-length*u))
  rows.append(row)
 m=b.data.materials.get(name)
 if not m:
  m=b.data.materials.new(name);m.use_nodes=True;m.blend_method='BLEND';m.use_backface_culling=True
  t=m.node_tree;n=t.nodes.new;link=t.links.new
  v=n('ShaderNodeVertexColor');v.layer_name='Heat'
  em=n('ShaderNodeEmission');link(v.outputs[0],em.inputs[0])
  mix=n('ShaderNodeMixShader');fade=n('ShaderNodeMath');fade.operation='MULTIPLY'
  dot=n('ShaderNodeVectorMath');dot.operation='DOT_PRODUCT'
  geo=n('ShaderNodeNewGeometry')
  link(geo.outputs['Normal'],dot.inputs[0]);link(geo.outputs['Incoming'],dot.inputs[1])
  link(dot.outputs[1],fade.inputs[0]);link(v.outputs[1],fade.inputs[1]);link(fade.outputs[0],mix.inputs[0])
  link(n('ShaderNodeBsdfTransparent').outputs[0],mix.inputs[1]);link(em.outputs[0],mix.inputs[2])
  link(mix.outputs[0],t.nodes['Material Output'].inputs[0])
 o=loft(name,parent,rows,m,0)
 q=o.data;attr=q.color_attributes.new(name='Heat',type='FLOAT_COLOR',domain='POINT')
 for i,c in enumerate(attr.data):
  u=(i//40)/32;t=i%40*pi/20
  a=opacity*(1-u**2.2)**1.4*(1+.23*sin(5*t+u*6)*u)
  c.color=(*[x*(1-u)+y*u for x,y in zip(color,(.04,.32,1))],min(1,a))
 return o
thr=obj('Thrusters',body)
for s,l in [(-1,'L'),(1,'R')]:
 for rear in [False,True]:
  o=obj(('Rear_' if rear else 'Front_')+l,thr,(s*(126 if rear else 210),149 if rear else -97,-298 if rear else -287))
  o.rotation_euler=(.18 if rear else -.45,-s*.54,0)
  if rear:o.scale=(.73,)*3
  def tube(n,p,profile,m,w=0):
   return loft(n,p,[[(r*cos(t),r*sin(t),-z) for t in angles(48)] for z,r in profile],m,w)
  tube('Motor',o,[(-69,55),(16,78),(68,65)],white,4)
  tube('Nozzle',o,[(31,77),(70,69),(82,59)],navy,4)
  tube('Core',o,[(82,57),(84,56)],cyan)
  socket=obj('FlameSocket',o,(0,0,-84))
  flame=plume('FlameMesh',socket,72,316,0,(.01,.42,1),.11)
  plume('Glow',flame,60,303,0,(.02,.72,1),.22)
  plume('Jet',flame,44,310,0,(.02,1,1),.65)
  plume('HeatCore',flame,34,216,0,(.95,1,1),1.25)
  for i in [-1,1]:
   plume('Wisp',flame,21,171,i*70,(.06,1,1),.65)
   plume('Stream',flame,15,245,i*31,(.36,1,1),.74)
cam=obj('Camera',data=b.data.cameras.new('Ortho'));sc.camera=cam
cam.data.type='ORTHO';cam.data.ortho_scale=14.88
cam.location=(0,-24,.54);cam.rotation_euler.x=pi/2
sc.render.engine='CYCLES';sc.cycles.samples=36;sc.cycles.use_denoising=True;sc.cycles.transparent_max_bounces=48
sc.render.film_transparent=True
sc.render.resolution_percentage=100
sc.render.resolution_x=1488;sc.render.resolution_y=1392
sc.render.image_settings.color_mode='RGBA'
b.context.preferences.filepaths.save_version=0

b.ops.wm.save_as_mainfile(filepath=str(base/'assets/mech_pet.blend'))
for m in b.data.materials:
 if m.use_nodes:
  t=m.node_tree
  if m.blend_method=='BLEND':
   a=t.nodes.new('ShaderNodeBackground')
   t.links.new(a.outputs[0],t.nodes['Material Output'].inputs[0])
   continue
  a=t.nodes.new('ShaderNodeEmission');a.inputs[0].default_value=m.diffuse_color
  t.links.new(a.outputs[0],t.nodes['Material Output'].inputs[0])
b.ops.export_scene.gltf(filepath=str(base/'assets/mech_pet_ribbon_base.glb'),export_apply=True)
