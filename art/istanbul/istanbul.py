"""Bosphorus, last light. Blender 5.3. One scene unit = 100 mm in the virtual window.
Run blender -b --factory-startup -P istanbul.py -- final
"""
import bpy as b, random, math, sys
from pathlib import Path
from mathutils import Vector as V, Matrix
from math import sin,cos,pi,radians,exp,sqrt
out=Path(__file__).resolve().parent
random.seed(462)
R=random.uniform
pick=random.choice
b.ops.wm.read_factory_settings(use_empty=True)
s=b.context.scene
s.render.engine='CYCLES'
try:
    pref=b.context.preferences.addons['cycles'].preferences
    pref.compute_device_type='OPTIX'
    for dev in pref.get_devices_for_type('OPTIX'):
        dev.use=dev.type=='OPTIX'
    s.cycles.device='GPU' if any(d.use for d in pref.devices if d.type=='OPTIX') else 'CPU'
except Exception:
    s.cycles.device='CPU'
s.cycles.max_bounces=7
s.cycles.transmission_bounces=6
s.cycles.use_denoising=True
s.view_settings.look='AgX - Medium High Contrast'
s.render.fps=30
s.frame_start=1
s.frame_end=721
s.render.resolution_percentage=100
s.render.use_persistent_data=True
s.render.image_settings.file_format='PNG'
s.world=b.data.worlds.new('Amber haze')
s.world.use_nodes=True
s.world.node_tree.nodes['Background'].inputs[0].default_value=(.47,.59,.91,1)
X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
O=V((0,0,0))
def rgb(code):
    return tuple((v/255)**2.2 for v in bytes.fromhex(code))
def mat(name,color,metal=0,rough=.58,glow=0,bump=0):
    c=rgb(color)
    m=b.data.materials.new(name)
    m.use_nodes=True
    m.diffuse_color=(*c,1)
    t=m.node_tree
    bs=t.nodes['Principled BSDF']
    bs.inputs['Base Color'].default_value=m.diffuse_color
    bs.inputs['Metallic'].default_value=metal
    bs.inputs['Roughness'].default_value=rough
    if glow:
        bs.inputs['Emission Color'].default_value=m.diffuse_color
        bs.inputs['Emission Strength'].default_value=glow
    if bump:
        n=t.nodes.new('ShaderNodeTexNoise')
        n.location=(-670,-170)
        n.inputs['Scale'].default_value=bump
        n.inputs['Detail'].default_value=5
        n.inputs['Roughness'].default_value=.66
        height=t.nodes.new('ShaderNodeBump')
        height.location=(-390,-220)
        height.inputs['Strength'].default_value=.28
        height.inputs['Distance'].default_value=.009
        t.links.new(n.outputs[0],height.inputs['Height'])
        t.links.new(height.outputs[0],bs.inputs['Normal'])
    return m
ivory=mat('Warm limewash','F8DFB9',bump=74)
stone=mat('Sandstone','B99576',bump=48)
masonry=[mat('Breakwater '+str(i),c,bump=34) for i,c in enumerate(['7C6B61','968174','594C48','B09B85'])]
dark=mat('Window recess','172536')
lead=mat('Aged lead','415366',.46,.45,0,47)
patina=mat('Verdigris domes','316671',.41,.47,0,65)
steel=mat("Nickel","A4B8CF",.83,.21)
timber=mat('Oak beams','633722',0,.58,0,26)
tile=mat('Tile','9F4930')
gold=mat('Brass','DC9B41',.75,.28)
iron=mat('Balcony iron','253343',.68,.38)
red=mat('Vermilion','DE182F',.02,.45,.17)
white=mat('Porcelain','FFF6DF',0,.24,.09)
lamps=mat('Lanterns','FFAE46',0,.29,3.1)
hull=mat('Ferry navy','0C2133',.18)
ochre=mat('Funnel yellow','F7A130')
foam=mat('Wake','C0E4E0',0,.39,.25)
def group(n):
    global col
    col=b.data.collections.new(n)
    s.collection.children.link(col)
def obj(n,d,p=O,parent=None):
    o=b.data.objects.new(n,d)
    col.objects.link(o)
    o.parent=parent
    o.location=p
    return o
# Mesh batches keep moving elements separate, with shared materials per draw group.
class Batch:
    def __init__(self):
        self.v,self.f,self.materials,self.ids,self.smooth=[],[],[],[],[]
    def poly(self,vs,faces,m,smooth=False):
        k=len(self.v)
        self.v.extend(vs)
        if m not in self.materials: self.materials.append(m)
        mid=self.materials.index(m)
        for face in faces:
            self.f.append(tuple(i+k for i in face))
            self.ids.append(mid)
            self.smooth.append(smooth)
    def finish(self,n,p=O,parent=None,bevel=0):
        d=b.data.meshes.new(n)
        d.from_pydata(self.v,[],self.f)
        for m in self.materials: d.materials.append(m)
        d.polygons.foreach_set('material_index',self.ids)
        d.polygons.foreach_set('use_smooth',self.smooth)
        d.update()
        o=obj(n,d,p,parent)
        if bevel:
            mod=o.modifiers.new('Soft edges','BEVEL')
            mod.width=bevel
            mod.segments=2
            mod.harden_normals=True
        self.__init__()
        return o
g=Batch()
def sides(n):
    return [(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
def caps(n):
    return [tuple(reversed(range(n))),tuple(range(n,2*n))]
def box(p,d,m,u=X,v=Y,w=Z):
    a,c,e=(k*.5 for k in d)
    p=V(p)
    g.poly([p+u*x+v*y+w*z for z in (-e,e) for x,y in ((-a,-c),(a,-c),(a,c),(-a,c))],caps(4)+sides(4),m)
def basis(a):
    a=V(a).normalized()
    u=(X if abs(a.z)>.99 else Z).cross(a).normalized()
    return u,a.cross(u),a
def beam(a,c,w,m,h=None):
    a,c=V(a),V(c)
    box((a+c)*.5,(w,h or w,(a-c).length),m,*basis(c-a))
def rod(a,c,r,m,n=8,r2=None):
    a,c=V(a),V(c)
    u,v,w=basis(c-a)
    g.poly([p+rad*(u*cos(2*pi*i/n)+v*sin(2*pi*i/n)) for p,rad in [(a,r),(c,r if r2==None else r2)] for i in range(n)],caps(n)+sides(n),m)
def cyl(x,y,z,r,h,m,n=16,r2=None):
    rod((x,y,z),(x,y,z+h),r,m,n,r2)
def lathe(p,profile,m,n=40,closed=False):
    p=V(p)
    vs=[p+V((r*cos(i*2*pi/n),r*sin(i*2*pi/n),z)) for r,z in profile for i in range(n)]
    end=n*(len(profile)-1)
    fs=[tuple((k*n+i)%len(vs) for i in f) for k in range(len(profile)-1+int(closed)) for f in sides(n)]
    g.poly(vs,fs,m,True)
    if not closed:
        g.poly(vs[:n]+vs[end:],caps(n),m)
def orb(p,r,m):
    lathe(p,[(r*cos(t*pi/10),r*sin(t*pi/10)) for t in range(-4,5)],m,12)
def roof(x,y,z,w,d,h,m):
    ridge=max(.005,(w-d)*.45)
    a=w/2
    c=d/2
    g.poly([(x+i,y+j,z) for i,j in [(-a,-c),(a,-c),(a,c),(-a,c)]]+[(x-ridge,y,z+h),(x+ridge,y,z+h)],[(0,1,5,4),(1,2,5),(2,3,4,5),(3,0,4),(3,2,1,0)],m)
def arc(p,r,start,end,m,thick,u=X,v=Z,n=18):
    for i in range(n):
        a=start+i*(end-start)/n
        c=a+(end-start)/n
        rod(V(p)+r*(cos(a)*u+sin(a)*v),V(p)+r*(cos(c)*u+sin(c)*v),thick,m,6)
def arch(p,w,h,m,u=X):
    r=w/2
    a=V(p)+Z*(h-r)
    g.poly([V(p)-r*u,V(p)+r*u]+[a+r*(cos(i*pi/12)*u+sin(i*pi/12)*Z) for i in range(13)],[tuple(range(15))],m)
waterZ=-1.515
group('01 | Kız Kulesi')
island=obj('Salacak islet',None,(-.78,7,waterZ))
island.rotation_euler.z=radians(-14)
box((-.12,0,.042),(2.62,1.24,.125),stone)
for i in range(62):
    t=i*pi/31
    p=V((1.42*cos(t)-.12,.76*sin(t),.019))
    box(p,(R(.125,.247),R(.115,.22),R(.065,.153)),pick(masonry),X*cos(t)+Y*sin(t),Y*cos(t)-X*sin(t))
for i in range(23):
    box((-1.38+i*.112,-.625,.089),(.109,.08,R(.091,.123)),pick(masonry))
box((-.12,0,.159),(2.62,1.26,.032),ivory)
# Guardhouse and outer walls
for x,y,w,d,h in [(-.69,.04,1.22,.87,.32),(.42,.07,1.15,.72,.24)]:
    box((x,y,.17+h*.5),(w,d,h),ivory)
    roof(x,y,.17+h,w+.09,d+.09,.132,lead)
    box((x,y,.17+h),(w+.09,d+.09,.024),timber)
    for i in range(7):
        p=(x-w*.43+w*.143*i,y-d*.51,.22)
        arch(p,.078,.18,dark)
        arch(V(p)-Y*.002+Z*.015,.054,.14,lamps if i%3==1 else timber)
        box(V(p)+Z*.085-Y*.005,(.007,.01,.16),iron)
for x in (-1.34,1.045):
    box((x,0,.247),(.101,1.1,.17),ivory)
for i in range(25):
    x=i*.104-1.37
    rod((x,-.614,.17),(x,-.614,.258),.005,iron,6)
rod((-1.38,-.614,.258),(1.14,-.614,.258),.006,iron)
g.finish('Rocks, quay and guardhouse',parent=island,bevel=.002)
# Battered square masonry tower
def taper(z0,z1,a,c,m):
    g.poly([(x*d,y*d,z) for d,z in [(a,z0),(c,z1)] for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]],caps(4)+sides(4),m)
taper(.17,1.065,.368,.271,ivory)
for z,w,h,m in [(.40,.706,.051,stone),(.506,.69,.023,lead),(.941,.584,.035,stone),(1.03,.621,.061,timber),(1.09,.756,.054,ivory),(1.124,.736,.025,dark),(1.30,.63,.34,ivory),(1.48,.728,.047,timber)]:
    box((0,0,z),(w,w,h),m)
for side in range(4):
    t=side*pi/2
    u=X*cos(t)+Y*sin(t)
    v=Z.cross(u)
    for x in (-.16,0,.16):
        p=u*x-v*.336+Z*.602
        arch(p,.086,.217,stone,u)
        arch(p-v*.002+Z*.014,.064,.181,dark,u)
        box(p-v*.006+Z*.019,(.096,.028,.016),ivory,u,v,Z)
        for z in [.67,.735]: box(p-v*.007+Z*(z-.602),(.061,.012,.009),gold,u,v,Z)
    for i in range(5):
        p=u*(i-2)*.113-v*.317+Z*1.196
        arch(p,.083,.209,dark,u)
        arch(p-v*.002+Z*.015,.063,.179,lamps if i in [1,3] else lead,u)
        box(p-v*.006+Z*.09,(.008,.01,.18),timber,u,v,Z)
    for j in range(9):
        x=(j-4)*.089
        beam(u*x-v*.362+Z*1.129,u*x-v*.362+Z*1.243,.008,iron)
    box(-v*.362+Z*1.243,(.739,.014,.013),gold,u,v,Z)
    for x in [-.224,0,.224]:
        beam(u*x-v*.278+Z*.938,u*x-v*.358+Z*1.066,.028,timber)
    for x in [-.305,.305]:
        box(u*x-v*.313+Z*1.32,(.032,.026,.35),timber,u,v,Z)
roof(0,0,1.5,.78,.78,.19,lead)
for sx in [-1,1]:
    for sy in [-1,1]:
        rod((sx*.39,sy*.39,1.5),(0,0,1.695),.006,steel,6)
    for i in range(-4,5):
        t=i*.077
        for u,v in [(X,Y),(Y,X)]:
            rod(Z*1.504+u*t+v*.39*sx,Z*(1.697-abs(t)*.499)+u*t+v*abs(t)*sx,.0038,steel,5)
for i in range(4):
    v=V((cos(i*pi/2),sin(i*pi/2),0))
    for z,r in [(.922,.295),(.566,.334)]:
        box(v*r+Z*z,(r*2,.022,.018),stone,Z.cross(v),-v,Z)
for k in range(10):
    p=(-1.323+.263*k,-.661,.18)
    cyl(*p,.013,.056,iron,8)
    orb((p[0],p[1],.241),.017,lamps)
g.finish('Lighthouse | masonry, bays and gallery',parent=island,bevel=.0024)
cyl(0,0,1.602,.186,.244,ivory,20)
cyl(0,0,1.77,.214,.035,lead,24)
cyl(0,0,1.796,.171,.186,lamps,24)
for i in range(12):
    x,y=.178*cos(i*pi/6),.178*sin(i*pi/6)
    cyl(x,y,1.795,.012,.188,iron,6)
lathe(O,[(.21,1.96),(.218,1.985),(.18,2.047),(.138,2.092),(.091,2.118),(.04,2.124),(.014,2.18)],lead)
cyl(0,0,2.105,.012,.352,gold,10)
orb((0,0,2.468),.021,gold)
g.finish('Beacon and lead cap',parent=island)
# Red swallow of fabric with an inset crescent and star.
flag=V((.009,0,2.443))
def cloth(x,z,dy=0):
    return flag+V((x,.021*sin(20*x+z*6)+dy,z-.11*x))
for i in range(22):
    a,c=i*.02,(i+1)*.02
    g.poly([cloth(a,-.274),cloth(c,-.274),cloth(c,0),cloth(a,0)],[(0,1,2,3)],red)
for sign in [-1,1]:
    def emblem(x,z): return cloth(x,z,sign*.028)
    for i in range(32):
        a,c=i/32,(i+1)/32
        def moon(t):
            ang=.84+(2*pi-1.68)*t
            inner=1.23+(2*pi-2.46)*t
            return [emblem(.149+.074*cos(ang),-.133+.074*sin(ang)),emblem(.182+.058*cos(inner),-.133+.058*sin(inner))]
        g.poly(moon(a)+moon(c)[::-1],[(0,1,2,3)],white)
    g.poly([emblem(.253+(.044 if i%2==0 else .018)*cos(i*pi/5),-.133+(.044 if i%2==0 else .018)*sin(i*pi/5)) for i in range(10)],[tuple(range(10))],white)
banner=g.finish('Crescent and star',parent=island)
for f in range(1,722,10):
    banner.rotation_euler.z=radians(9*sin(f*.157)+3*sin(f*.37))
    banner.keyframe_insert(data_path='rotation_euler',frame=f)

group('02 | Passenger steamer')
ferry=obj('Vapur | crossing',None,(0,13,waterZ))
ferry.rotation_euler.z=radians(-6)
def boat(z0,z1,length,width,m):
    path=[(-.96,-.28),(-.85,-.8),(-.54,-1),(.55,-1),(.8,-.79),(1.,0),(.8,.79),(.55,1),(-.54,1),(-.85,.8),(-.96,.28)]
    g.poly([(length*x*k,width*y*k,z) for k,z in [(.94,z0),(1,z1)] for x,y in path],caps(11)+sides(11),m)
boat(-.04,.125,1.42,.339,hull)
boat(.124,.153,1.44,.343,ochre)
boat(.15,.224,1.45,.344,white)
for z,w,y,h in [(.216,2.19,.27,.205),(.443,1.97,.231,.193),(.661,.49,.194,.168)]:
    shift=.593 if z>.64 else 0
    box((shift,0,z+h/2),(w,y*2,h),white)
    box((shift,0,z+h+.014),(w+.155,y*2+.108,.032),white)
    box((shift,0,z+h+.027),(w+.158,y*2+.112,.016),timber)
    for sign in (-1,1):
        count=18 if w>2 else 15 if w>1 else 4
        for j in range(count):
            x=shift-w*.5+(j+.5)*w/count
            box((x,sign*(y+.002),z+h*.56),(w/count*.747,.009,h*.53),dark)
            box((x,sign*(y+.008),z+h*.515),(w/count*.53,.005,h*.37),lamps if j%3 else lead)
        for j in range(5):
            box((shift+w/2*sign,.064*(j-2),z+h*.53),(.009,.05,h*.49),dark)
for sign in (-1,1):
    for j in range(23):
        box(((j-11)*.098,.299*sign,.532),(.009,.009,.151),iron)
    for z in (.505,.567): box((0,.299*sign,z),(2.184,.011,.009),timber)
    for x in [-.795,-.335,.345,.797]:
        arc((x,.31*sign,.481),.049,0,2*pi,red,.011,n=14)
    for x in [-.92,-.71,-.58,.007,.53,.67,1.02]:
        rod((x,.325*sign,.11),(x,.325*sign,.213),.026,iron,8)
for x in [-.46,-.12]:
    cyl(x,0,.686,.092,.365,ochre)
    cyl(x,0,.96,.097,.10,hull)
    cyl(x,0,.918,.094,.024,white)
for x,z in [(-.961,.685),(.706,.863)]:
    cyl(x,0,z,.012,1.19-z,timber,8)
    box((x,0,1.102),(.149,.015,.013),gold)
    orb((x,0,1.192),.021,lamps)
    rod((x,0,1.179),(x-.302,0,.69),.004,dark,5)
box((-.865,0,1.103),(.181,.009,.114),red)
arc((-.89,-.007,1.103),.026,.8,5.48,white,.006,n=12)
orb((-.848,-.011,1.103),.008,white)
g.finish('Şehir Hatları | hull, decks and stacks',parent=ferry,bevel=.002)
for i in range(106):
    x=R(-2.7,1.41)
    y=pick([-1,1])*(.096+.267*min(1,1.48-x)+max(-x-1,0)*.172+R(0,.106))
    g.poly([(x,y,.017),(x-R(.09,.32),y+.013,.019),(x-R(.04,.16),y-.012,.018)],[(0,1,2)],foam)
g.finish('Wake flecks',parent=ferry)
for f in range(1,722,10):
    t=(f-1)/30
    ferry.location=(.535*(t-12)-.694,13-.03*t,waterZ+.015*sin(t*2.7))
    ferry.rotation_euler.x=radians(1.5*sin(t*2.4))
    ferry.keyframe_insert(data_path='location',frame=f)
    ferry.keyframe_insert(data_path='rotation_euler',frame=f)
group('03 | Bosphorus bridge')
bridge=mat('Bridge steel','535470',.19,.41,.12)
wire=mat('Silver cables','EFE2D1',.36,.44,.12)
road=mat('Roadway shadow','313856',0,.53,.23)
x0,x1=2.04,8.43
def span(x,h,y=0): return V((x,18.6+.26*x+y,waterZ+h))
for x in (x0,x1):
    for y in (-.21,.21):
        beam(span(x,0,y),span(x,1.975,y),.105,bridge,.128)
        cyl(x,span(x,0,y).y,waterZ,.14,.21,road,8)
        orb(span(x,1.993,y),.028,lamps)
    for z in (.634,1.56,1.9):
        beam(span(x,z,-.237),span(x,z,.237),.086,bridge,.071)
for y in (-.2,.2):
    beam(span(-1,.72,y),span(12,.72,y),.063,road,.061)
    beam(span(-1,.769,y),span(12,.769,y),.025,wire)
    for start,end,side in [(-1,x0,-1),(x0,x1,0),(x1,12,1)]:
        def height(t):
            if side<0: return .76+1.20*t*t
            if side>0: return .76+1.20*(1-t)**2
            return .902+1.058*(2*t-1)**2
        count=40 if not side else 20
        for i in range(count):
            a,c=i/count,(i+1)/count
            x=start+(end-start)*a
            rod(span(x,height(a),y),span(start+(end-start)*c,height(c),y),.012,bridge,6)
            rod(span(x,.75,y),span(x,height(a),y),.0053,bridge,5)
            if i%2==0: orb(span(x,.786,y),.018,lamps)
g.finish('15 July Martyrs Bridge | suspension span')
group('04 | Historic peninsula')
haze=[mat('Hill '+str(i),c,0,.82,.44) for i,c in enumerate(['AD7982','85677B','615877','474764'])]
for j,y in enumerate([37,33,29,26]):
    vs=[]
    for i in range(121):
        x=i*.31-18.6
        z=waterZ+.27+(3-j)*.18+.18*sin(.85*x+j*3)+.21*cos(.45*x+j)+R(-.07,.07)
        z+=.48*exp(-.27*(x+5.1)**2)
        vs.extend([(x,y,waterZ-.18),(x,y,z)])
    g.poly(vs,[(i,i+2,i+3,i+1) for i in range(0,240,2)],haze[j])
g.finish('Four ridgelines')
walls=[mat('Yalı '+str(i),c,0,.68,.24) for i,c in enumerate(['E6AB88','FFDAA6','BD6760','CC8D76','B38A84','FFE0BB'])]
roofmat=mat('Terracotta shoreline','7B454A',0,.7,.22)
cypress=mat('Cypress','254655',0,.68,.35)
for row in range(3):
    for i in range(73):
        x=(i-36)*.343+R(-.07,.07)
        y=23.55+row*.658+R(-.19,.19)
        z=waterZ+row*.156
        w=R(.204,.38)
        h=R(.131,.357)
        box((x,y,z+h*.5),(w,.31,h),pick(walls))
        roof(x,y,z+h,w+.04,.35,R(.057,.12),roofmat)
        for k in [-1,0,1]:
            box((x+w*.276*k,y-.159,z+h*.67),(.041,.008,.063),lamps if random.random()<.31 else haze[3])
        if random.random()<.58:
            cyl(x+w*.5,y-.198,z-.047,.059,h+R(.014,.29),cypress,7,.007)
box((0,24.65,waterZ+.126),(26,2.23,.258),haze[-1])
g.finish('Waterfront houses and trees')
for k in range(73):
    x=R(-14,14)
    y=R(26,28)
    h=R(.23,.775)
    w=R(.094,.415)
    box((x,y,waterZ+.56),(w,.27,h),pick(haze[1:]))
    roof(x,y,waterZ+.56+h*.5,w+.03,.29,.077,haze[2])
g.finish('Old city rooftops')
silt=mat('Hazy sandstone','CB9682',0,.61,.25)
roofblue=mat('Distant lead','4E5873',.22,.5,.25)
def dome(x,y,z,r,m):
    lathe((x,y,z),[(r*cos(i*pi/16),r*.85*sin(i*pi/16)) for i in range(8)]+[(.007,.863*r)],m,24)
    cyl(x,y,z+r*.85,.016,r*.28,gold,8,.005)
    orb((x,y,z+r*.98),.023,gold)
def minaret(x,y,z,h):
    cyl(x,y,z,.083,h*.68,silt,12,.049)
    for i in (.408,.532,.65):
        cyl(x,y,z+h*i,.064,.059,roofblue,12,.103)
        cyl(x,y,z+h*i+.059,.103,.037,silt,12)
    cyl(x,y,z+.67*h,.047,h*.084,silt,10)
    cyl(x,y,z+.75*h,.061,h*.25,roofblue,10,.002)
    orb((x,y,z+h),.014,lamps)
for x,y,scale in [(-4.67,24.84,1),(-9,25,.71)]:
    z=waterZ+.51
    box((x,y,z), (1.72,.87,.61),silt)
    for dx,dy,r,dz in [(0,0,.57,.66),(-.54,0,.36,.43),(.54,0,.36,.43),(0,-.49,.34,.43)]:
        cyl(x+dx,y+dy,z+.19,r,dz-.19,silt)
        dome(x+dx,y+dy,z+dz,r,roofblue)
    for k in range(7):
        dome(x+.252*(k-3),y-.633,z+.286,.126,roofblue)
    for k in [-1.052,-.779,.779,1.052]:
        minaret(x+k,y+(.41 if abs(k)>.9 else -.25),z,scale*(1.54 if abs(k)>.9 else 1.77))
g.finish('Domes and minarets')

group('08 | Üsküdar balcony')
# A low rail leaves the line from the eye to the island open.
wood=mat('Polished walnut','8C4525',0,.32,0,63)
navy=mat('İznik cobalt','164689',.08,.23)
aqua=mat('İznik turquoise','18B7B7',.13,.31)
for x in [-3.02,-2.18,-1.36,-.54,.28,1.10,1.92,2.74]:
    cyl(x,1.81,-2.54,.024,1.16,iron,10)
    for z in [-1.495,-1.827]:
        cyl(x,1.81,z,.039,.042,gold,12)
    for dx in [-.185,.185]:
        arc((x+dx,1.81,-1.661),.152,0,2*pi,iron,.012,n=20)
for z in [-1.41,-1.85]: box((0,1.81,z),(7,.057,.042),iron)
box((0,1.81,-1.358),(7,.111,.076),wood)
box((0,1.746,-1.368),(7,.009,.012),gold)
for x in [-2.21,2.27]:
    cyl(x,1.81,-1.47,.059,.21,iron,12)
    cyl(x,1.81,-1.324,.075,.046,gold)
    orb((x,1.81,-1.21),.072,iron)
box((0,1.47,-1.726),(7.5,1.18,.117),stone)
box((0,1.924,-1.656),(7.5,.268,.053),ivory)
box((0,1.781,-1.662),(7.5,.034,.034),gold)
g.finish('Iron rail and brass collars',bevel=.006)
table=obj('Tea table',None,(1.875,.85,-1.155))
lathe(O,[(.182,-.89),(.067,-.738),(.073,-.508),(.126,-.426),(.082,-.363),(.083,-.254),(.299,-.168)],iron)
cyl(0,0,-.373,.10,.035,gold)
cyl(0,0,-.172,.915,.146,wood,80)
cyl(0,0,-.063,.925,.027,gold,80)
cyl(0,0,-.031,.905,.034,timber,80)
for i in range(-9,10):
    length=2*sqrt(.893**2-(abs(i)*.088+.044)**2)
    box((i*.088,0,.008),(.088,length,.012),wood if i%3 else timber)
g.finish('Café tabletop',parent=table,bevel=.003)
lathe(O,[(.17,.017),(.29,.03),(.395,.063),(.405,.077),(.39,.091),(.28,.054),(.162,.042)],white,72)
for rad,z,w,m in [(.385,.093,.013,navy),(.374,.089,.008,gold),(.238,.058,.011,red),(.209,.053,.008,navy)]:
    lathe(O,[(rad-w,z-.007),(rad,z-.007),(rad,z),(rad-w,z)],m,64,True)
for i in range(24):
    v=X*cos(i*pi/12)+Y*sin(i*pi/12)
    u=Z.cross(v)
    g.poly([v*.245+Z*.061,v*.316+u*.034+Z*.08,v*.362+Z*.09,v*.316-u*.034+Z*.08],[(3,2,1,0)],navy if i%2 else red)
    rod(v*.32+Z*.076,v*.32+Z*.082,.012,aqua,8)
g.finish('Hand painted İznik saucer',parent=table)
crystal=mat('Thin cut glass','F4FAFF',0,.064)
glassBS=crystal.node_tree.nodes['Principled BSDF']
glassBS.inputs['Transmission Weight'].default_value=1
glassBS.inputs['IOR'].default_value=1.47
tea=mat('Rize black tea','9F2709',0,.18,.083)
brew=tea.node_tree.nodes['Principled BSDF']
brew.inputs['Transmission Weight'].default_value=.32
brew.inputs['IOR'].default_value=1.332
shape=[(.154,.045),(.171,.054),(.173,.088),(.202,.144),(.215,.206),(.212,.263),(.181,.344),(.159,.419),(.152,.486),(.161,.55),(.183,.62),(.213,.691),(.219,.718)]
lathe(O,shape+[(.211,.723)]+[(r-.012,z) for r,z in shape[-2:2:-1]]+[(.14,.116)],crystal,64)
lathe(O,[(.126,.117)]+[(r-.014,z) for r,z in shape[3:11]]+[(.17,.627)],tea,56)
for z,r in [(.675,.208),(.696,.217),(.065,.174)]:
    lathe(O,[(r-.004,z),(r+.001,z),(r+.003,z+.006),(r-.004,z+.006)],gold,48,True)
g.finish('İnce belli | glass and amber tea',parent=table)
rod((-.137,-.081,.139),(-.043,.034,.766),.009,steel,10)
orb((-.043,.034,.769),.019,gold)
for p in [(-.291,.011,.111),(-.226,-.162,.112)]: box(p,(.083,.081,.084),white)
g.finish('Tea spoon and sugar',parent=table,bevel=.004)
# A small geranium in the opposite corner.
terra=mat('Clay pot','C55937',0,.56,0,45)
petal=mat('Geranium','EC3854',0,.45,.11)
leaf=mat('Glossy green leaves','28715B',0,.38)
pot=obj('Geranium',None,(-2.29,1.17,-1.275))
lathe(O,[(.182,0),(.246,.345),(.271,.35),(.271,.418),(.23,.418)],terra)
cyl(0,0,.415,.225,.014,timber)
for j in range(17):
    a=R(0,2*pi)
    p=V((R(.12,.34)*cos(a),R(.08,.26)*sin(a),R(.52,.94)))
    rod((0,0,.422),p,.008,leaf,5)
    for k in range(3):
        c=p+V((.11*cos(a+k*2.09),.11*sin(a+k*2.09),-.09*k))
        rod(p,c,.007,leaf,5)
        vs=[c+V((.111*cos(i*pi/5),.091*sin(i*pi/5),.057*sin(i*pi/5+a))) for i in range(10)]
        g.poly([c-.029*Z]+vs,[(0,i+1,(i+1)%10+1) for i in range(10)],leaf)
    if j%3==1:
        for k in range(8):
            a=k*pi/4
            start=p+V((.078*cos(a),.078*sin(a),.073+R(-.035,.03)))
            rod(p,start,.004,leaf,5)
            for l in range(5):
                u=X*cos(l*1.257)+Z*sin(l*1.257)
                v=X*sin(l*1.257)-Z*cos(l*1.257)
                g.poly([start,start+.031*u+.024*v,start+.052*u+.013*v-Y*.012,start+.052*u-.013*v-Y*.012,start+.031*u-.024*v],[(0,1,2,3,4)],petal)
            orb(start-Y*.006,.011,ochre)
box((0,0,-.037),(.67,.63,.072),wood)
for dx in [-.20,.20]:
    beam((dx,-.18,-.065),(dx,.47,-.436),.038,iron)
g.finish('Balcony flowers',parent=pot)
group('09 | Martılar')
for k,(x,y,z,size) in enumerate([(1.23,6,.89,.177),(2.46,8,.817,.137),(-2.3,5,.721,.102),(.31,4,.60,.087)]):
    bird=obj('Gull %02d'%k,None,(x,y,z))
    rod((0,-.078,0),(0,.069,0),.025,white,9,.014)
    orb((0,-.073,.011),.022,white)
    rod((0,-.082,.011),(0,-.123,.013),.009,ochre,6,.002)
    g.finish('Gull body',parent=bird)
    for sign in (-1,1):
        vs=[(0,-.016,.008),(sign*.096,-.039,.044),(sign*.195,.046,.011),(sign*.086,.031,.019),(0,.043,.001)]
        g.poly(vs,[(0,1,3,4),(1,2,3)],white)
        g.poly([vs[2],(sign*.134,.012,.031),(sign*.17,.048,.018)],[(0,1,2)],hull)
        wing=g.finish('Gull wing',parent=bird)
        wing.modifiers.new('Feather depth','SOLIDIFY').thickness=.003
        for f in range(1,722,6):
            wing.rotation_euler.y=sign*(.38*sin(f*pi/18+k)-.114)
            wing.keyframe_insert(data_path='rotation_euler',frame=f)
    bird.scale=V((1,1,1))*size/.177
    for f in range(1,722,15):
        a=(f-1)*pi/360+k
        bird.location=V((x+.87*sin(a),y+.36*cos(a),z+.09*sin(3*a)))
        bird.keyframe_insert(data_path='location',frame=f)

group('05 | Bosphorus')
sea=mat('Deep turquoise water','0D6477',.42,.158)
tree=sea.node_tree
bs=tree.nodes['Principled BSDF']
def tex(t,kind,x,y):
    a=t.nodes.new('ShaderNode'+kind)
    a.location=(x,y)
    return a
def link(t,a,c): t.links.new(a,c)
coord=tex(tree,'TexCoord',-1330,0)
mul=tex(tree,'VectorMath',-1100,0)
mul.operation='MULTIPLY'
mul.inputs[1].default_value=(17,87,1)
link(tree,coord.outputs['Generated'],mul.inputs[0])
noise=tex(tree,'TexNoise',-850,0)
noise.noise_dimensions='4D'
noise.inputs['Scale'].default_value=2.55
noise.inputs['Detail'].default_value=3.3
link(tree,mul.outputs[0],noise.inputs['Vector'])
for f,value in [(1,0),(721,4)]:
    noise.inputs['W'].default_value=value
    noise.inputs['W'].keyframe_insert(data_path='default_value',frame=f)
bump=tex(tree,'Bump',-514,-97)
link(tree,noise.outputs[0],bump.inputs['Height'])
bump.inputs['Distance'].default_value=.031
bump.inputs['Strength'].default_value=.596
link(tree,bump.outputs[0],bs.inputs['Normal'])
nx,ny=120,90
vs=[]
for j in range(ny+1):
    y=2.1+24.4*j/ny
    for i in range(nx+1):
        x=28*(i/nx-.5)
        vs.append((x,y,.009*sin(2.31*x+7*y)+.006*cos(4.1*x-5*y)+R(-.006,.006)))
g.poly(vs,[(k,k+1,k+nx+2,k+nx+1) for j in range(ny) for i in range(nx) for k in [i+j*(nx+1)]],sea,True)
water=g.finish('Bosphorus | rippled surface',(0,0,waterZ))
glints=[mat('Liquid gold '+str(i),c,0,.28,gain) for i,(c,gain) in enumerate([('FFD067',2.1),('FFF0A0',3.5),('FFAC63',.94)])]
for i in range(410):
    y=R(3,23.2)
    x=-.886+(6.38+.886)*(y+8.25)/44.4+random.gauss(0,.13+y*.028)
    z=waterZ+R(.003,.017)
    w=R(.008,.121)*(y+5)/17
    d=R(.003,.025)
    g.poly([(x-w,y,z),(x,y-d,z),(x+w,y,z),(x,y+d,z)],[(0,1,2,3)],pick(glints))
g.finish('Sun glitter')
group('06 | Last light')
# Emissive painted sky on a distant curved surround, with an actual solar disc.
sky=mat('Apricot and blue twilight','FFFFFF')
t=sky.node_tree
geo=tex(t,'NewGeometry',-1300,280)
sep=tex(t,'SeparateXYZ',-1110,346)
link(t,geo.outputs['Position'],sep.inputs[0])
levels=tex(t,'MapRange',-864,420)
levels.inputs['From Min'].default_value=-1.6
levels.inputs['From Max'].default_value=7.3
link(t,sep.outputs['Z'],levels.inputs['Value'])
palette=tex(t,'ValToRGB',-610,423)
cr=palette.color_ramp
cr.elements[0].color=(*rgb('FF8B39'),1)
cr.elements[1].color=(*rgb('284673'),1)
for pos,code in [(.128,'FFB357'),(.313,'FF9E73'),(.51,'BC86A6'),(.78,'6576A6')]:
    cr.elements.new(pos).color=(*rgb(code),1)
link(t,levels.outputs[0],palette.inputs[0])
scale=tex(t,'VectorMath',-1080,24)
scale.operation='MULTIPLY'
scale.inputs[1].default_value=(.186,.21,1.72)
link(t,geo.outputs['Position'],scale.inputs[0])
cloud=tex(t,'TexNoise',-850,0)
cloud.inputs['Scale'].default_value=1.8
cloud.inputs['Detail'].default_value=6
link(t,scale.outputs[0],cloud.inputs[0])
streak=tex(t,'ValToRGB',-630,36)
streak.color_ramp.elements[0].position=.46
streak.color_ramp.elements[1].position=.688
link(t,cloud.outputs[0],streak.inputs[0])
mix=tex(t,'MixRGB',-285,239)
mix.inputs[2].default_value=(1,.495,.338,1)
link(t,streak.outputs[0],mix.inputs[0])
link(t,palette.outputs[0],mix.inputs[1])
em=tex(t,'Emission',-39,385)
em.inputs[1].default_value=1.85
link(t,mix.outputs[0],em.inputs[0])
link(t,em.outputs[0],t.nodes['Material Output'].inputs[0])
box((0,38.4,2),(58,.12,26),sky)
g.finish('Sky surround')
solar=mat('Amber solar disc','FFDB88',0,.3,8)
rod((6.38,36.16,.19),(6.38,36.21,.19),.72,solar,80)
g.finish('Setting sun')
def light(n,p,target,power,c,size,kind='AREA'):
    d=b.data.lights.new(n,kind)
    d.energy=power
    d.color=c
    if kind=='AREA':
        d.shape='DISK'
        d.size=size
    else: d.angle=radians(size)
    o=obj(n,d,p)
    o.rotation_euler=(V(target)-V(p)).to_track_quat('-Z','Y').to_euler()
light('Evening sun',(7,12,4),(0,1,0),8,(1,.47,.195),2,'SUN')
light('West bounce',(-3,-3,5),(0,7,0),290,(1,.64,.375),6)
light('Sky fill',(1,7,6),(0,5,0),520,(.51,.69,1),7)
light('Lantern wash',(-1,5.75,-1),(0,7,-.66),4,(1,.39,.09),.9)
group('07 | Window views')
def view(name,x,y,d):
    cam=obj(name,b.data.cameras.new(name),(x,-d,y))
    cam.rotation_euler=(pi/2,0,0)
    cam.data.lens=36*d/4.76
    cam.data.shift_x=-x/4.76
    cam.data.shift_y=-y/4.76
    cam.data.clip_start=.10
    cam.data.clip_end=90
    return cam
natural=view('Natural',-.8858,1.73382,8.24603)
center=view('Center',0,0,10)
left=view('Left',-2,0,10)
rightcam=view('Right',2,0,10)
high=view('High',0,1.2,10)
close=view('Close',0,0,6.5)
s.camera=natural
s.frame_set(509)
s.render.resolution_x=1600
s.render.resolution_y=904
s.cycles.samples=36
s.render.filepath='//Istanbul.png'
def render(name,camera,frame,width,samples):
    s.frame_set(frame)
    s.camera=camera
    s.render.resolution_x=width
    s.render.resolution_y=round(width*269/476)
    s.cycles.samples=samples
    s.render.filepath=str(out/(name+'.png'))
    b.ops.render.render(write_still=True)

# Rotate the entire coast together for an elevated view across the water.
group('10 | Waterfront stage')
coast=obj('Coast | downward sightline',None)
for o in list(s.objects):
    if o.parent is None and o.type in {'MESH','EMPTY'} and o!=coast and o.users_collection[0].name[:2] in ('01','02','03','04','05','06','09'):
        o.parent=coast
coast.rotation_euler.x=radians(-4.2)

s.camera=natural
s.frame_set(509)
s.timeline_markers.new('Behind Kız Kulesi',frame=346)
s.timeline_markers.new('Open water',frame=509)
for screen in b.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            space=area.spaces.active
            space.overlay.show_overlays=False
            space.shading.color_type='MATERIAL'
            space.region_3d.view_perspective='CAMERA'
            space.region_3d.view_camera_zoom=10
b.context.preferences.filepaths.save_version=0
if 'final' in sys.argv:
    b.ops.wm.save_as_mainfile(filepath=str(out/'Istanbul.blend'))
    # Export only the model and animated pivots, retaining lights and cameras in Blender.
    s.frame_set(1)
    b.ops.export_scene.fbx(filepath=str(out/'Istanbul.fbx'),object_types={'MESH','EMPTY'},
        axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',
        add_leaf_bones=False,bake_anim=True,bake_anim_use_all_actions=False,
        bake_anim_use_nla_strips=False,bake_anim_step=2,bake_anim_simplify_factor=.035)
    render('Istanbul',natural,509,1728,30)
    render('Center',center,509,1120,16)
    render('Passing',natural,346,1120,16)
    render('Left',left,360,1024,16)
    render('Right',rightcam,360,1024,16)
else:
    render('test',natural,509,896,6)
