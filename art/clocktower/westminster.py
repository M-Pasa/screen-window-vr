"""Clock Tower | run Blender --background --factory-startup -P westminster.py -- draft, final, bell or bell final"""
import bpy as b, math, random, sys
from math import sin, cos, pi, radians, sqrt
from mathutils import Vector as V, Matrix as M
from pathlib import Path
out=Path(__file__).resolve().parent
belfry='bell' in sys.argv
random.seed(462)
rand=random.uniform
b.ops.wm.read_factory_settings(use_empty=True)
s=b.context.scene
s.render.engine='CYCLES'
try:
    pref=b.context.preferences.addons['cycles'].preferences
    pref.compute_device_type='OPTIX'
    for device in pref.get_devices_for_type('OPTIX'):
        device.use=device.type=='OPTIX'
    s.cycles.device='GPU'
except Exception:
    s.cycles.device='CPU'
s.cycles.use_denoising=True
s.cycles.max_bounces=5
s.view_settings.look='AgX - Medium High Contrast'
s.world=b.data.worlds.new('Sky')
s.world.use_nodes=True
s.world.node_tree.nodes['Background'].inputs[0].default_value=(.055,.063,.087,1)
X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
def group(n):
    global col
    col=b.data.collections.new(n)
    s.collection.children.link(col)
def obj(n,d,p):
    o=b.data.objects.new(n,d)
    col.objects.link(o)
    o.location=p
    return o
def mat(n,c,metal=0,rough=.48,scale=5,grain=(1,1,1),glow=0):
    m=b.data.materials.new(n)
    m.diffuse_color=(*c,1)
    m.use_nodes=True
    nodes=m.node_tree.nodes
    link=m.node_tree.links.new
    bs=nodes['Principled BSDF']
    bs.inputs['Metallic'].default_value=metal
    bs.inputs['Roughness'].default_value=rough
    def node(t,x,y):
        a=nodes.new('ShaderNode'+t)
        a.location=(x,y)
        return a
    tex=node('TexCoord',-1250,100)
    mul=node('VectorMath',-1040,100)
    mul.operation='MULTIPLY'
    mul.inputs[1].default_value=grain
    link(tex.outputs['Object'],mul.inputs[0])
    noise=node('TexNoise',-800,100)
    link(mul.outputs[0],noise.inputs[0])
    noise.inputs['Scale'].default_value=scale
    noise.inputs['Detail'].default_value=6
    noise.inputs['Roughness'].default_value=.68
    ramp=node('ValToRGB',-520,240)
    for e,k,v in zip(ramp.color_ramp.elements,(.34,.66),((.40,1.13) if metal or glow else (.23,1.32))):
        e.position=k
        e.color=(*(a*v for a in c),1)
    link(noise.outputs[0],ramp.inputs[0])
    link(ramp.outputs[0],bs.inputs['Base Color'])
    if glow:
        link(ramp.outputs[0],bs.inputs['Emission Color'])
        bs.inputs['Emission Strength'].default_value=glow
    bump=node('Bump',-450,-90)
    bump.inputs['Strength'].default_value=.32
    bump.inputs['Distance'].default_value=.0015 if metal else .009
    link(noise.outputs[0],bump.inputs['Height'])
    link(bump.outputs[0],bs.inputs['Normal'])
    return m
gold=mat('Hammered brass',(.52,.296,.108),.84,.405,32)
edge=mat('Turned edges',(.82,.49,.18),.88,.265,40)
bronze=mat('Oxidised bronze',(.31,.105,.035),.8,.4,17)
iron=mat('Cast gunmetal',(.055,.062,.069),.72,.39,28)
green=mat('Brunswick enamel',(.026,.089,.07),.52,.34,17)
steel=mat('Steel',(.24,.22,.19),.9,.29,40)
dark=mat('Wrought iron',(.022,.015,.012),.42,.42,11)
oak=mat('Quarter sawn oak',(.27,.129,.054),0,.48,3,(16,.75,12))
beam=mat('Chestnut',(.114,.049,.022),0,.52,3,(9,9,.55))
mortar=mat('Lime mortar',(.11,.084,.062))
brick=[mat('Kiln %d'%i,(v,.46*v,.25*v),0,.8,9) for i,v in enumerate([.19,.25,.14,.165])]
glass=mat('Opal dial',(.8,.76,.68),0,.45,2,(2,2,.35),2.5)
def mesh(n,vs,fs,p,m,bevel=0):
    d=b.data.meshes.new(n)
    d.from_pydata(vs,[],fs)
    d.update()
    o=obj(n,d,p)
    d.materials.append(m)
    if bevel:
        mod=o.modifiers.new('Edge glints','BEVEL')
        mod.width=bevel
        mod.segments=2
        mod.harden_normals=True
    return o
def orient(o,u,v,w):
    o.rotation_euler=M((u,v,w)).transposed().to_euler()
    return o
def box(p,d,m,bv=.003,n='Joinery',u=X,v=Y,w=Z):
    x,y,z=[a/2 for a in d]
    vs=[(i*x,j*y,k*z) for k in [-1,1] for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
    return orient(mesh(n,vs,[(3,2,1,0),(4,5,6,7)]+[(i,(i+1)%4,4+(i+1)%4,i+4) for i in range(4)],p,m,bv),u,v,w)
def basis(a):
    a=V(a).normalized()
    u=(Z if abs(a.z)<.98 else X).cross(a).normalized()
    return u,a.cross(u),a
def bar(a,b,w,h,m,n='Strut'):
    a,b=V(a),V(b)
    return box((a+b)/2,(w,h,(b-a).length),m,.005,n,*basis(b-a))
def ring(p,a,r,h,m,inner=0,bv=.002,N=48,n='Collar',profile=None):
    path=profile or [(2*pi*i/N,r) for i in range(N)]
    N=len(path)
    vs=[(cos(t)*rad,sin(t)*rad,z) for z in (-h/2,h/2) for t,rad in path]
    fs=[]
    if inner:
        vs.extend([(cos(t)*inner,sin(t)*inner,z) for z in (-h/2,h/2) for t,_ in path])
    else:
        fs=[tuple(reversed(range(N))),tuple(range(N,2*N))]
    for i in range(N):
        j=(i+1)%N
        fs.append((i,j,j+N,i+N))
        if inner:
            fs.extend([(2*N+j,2*N+i,3*N+i,3*N+j),(j,i,i+2*N,j+2*N),(i+N,j+N,j+3*N,i+3*N)])
    return orient(mesh(n,vs,fs,p,m,bv),*basis(a))
def rod(a,b,r,m,n='Spindle'):
    a,b=V(a),V(b)
    return ring((a+b)/2,b-a,r,(a-b).length,m,N=32,n=n)
def nut(p,a,r):
    ring(p,a,r*1.25,r*.22,steel,N=24)
    ring(p+a*r*.52,a,r,r*.83,iron,N=6,bv=.003,n='Hex nut')
    ring(p+a*r,a,r*.51,r*.25,steel,N=20)
font=b.data.fonts.load('C:/Windows/Fonts/timesbd.ttf')
def letters(txt,p,u,v,w,h,m):
    d=b.data.curves.new(txt,'FONT')
    d.body=txt
    d.align_x=d.align_y='CENTER'
    d.size=h
    d.font=font
    d.extrude=.004
    d.bevel_depth=.001
    d.materials.append(m)
    return orient(obj(txt,d,p),u,v,w)
group('01 | Observatory')
cam=obj('Main | service walkway',b.data.cameras.new('30 mm'),(0,0,1.60))
cam.rotation_euler=(pi/2,0,0)
cam.data.lens=30
cam.data.shift_y=.022
s.camera=cam
group('02 | Oak gallery')
H=V((-1.43,3.45,0))
R=4.50
height=2.94
B=H+Z*height
C=B+Y*R
for i in range(-22,23):
    box(H+X*i*.212+Z*.30,(.209,9.55,.12),oak,.004,'Plank')
    for y in (-3.6,-1.8,0,1.8,3.6):
        ring(H+X*(i*.212+.064)+Y*y+Z*.36,Z,.009,.003,iron,N=8,bv=0)
for y in [.2,1.3,2.6,3.9,5.2,6.28]:
    p=V((-1.16,y,.36))
    rod(p,p+Z*1.05,.028,iron)
    for h in (.04,.13,.57,1.04):
        ring(p+Z*h,Z,.048,.05,bronze)
for h in (.57,1.05):
    rod((-1.16,.2,h+.36),(-1.16,6.28,h+.36),.029,steel)

for y in [.2,1.3,2.6,3.9,5.2,6.28]:
    ring((-1.16,y,.378),Z,.085,.041,iron)
# Keep all four fronts linked, including numeral meshes.
blue=mat('Prussian blue enamel',(.014,.062,.14),.47,.33,15)
stone=mat('Carved limestone',(.39,.27,.145),0,.76,5)
slate=mat('Midnight blue slate',(.036,.073,.114),.2,.49,8)
amber=mat('Gaslight',(.94,.425,.085),0,.32,3,glow=8)
# Compass rose in the open half of the gallery
D=H-X*2.18+Z*.361
for r,w,m in [(1.49,.055,bronze),(1.414,.019,gold),(1.30,.025,iron),(.47,.042,gold),(.18,.17,bronze)]:
    ring(D,Z,r,.003,m,r-w,0,128,'Marquetry')
for i in range(16):
    a=i*pi/8
    v=X*cos(a)+Y*sin(a)
    u=Z.cross(v)
    tip=1.29 if i%4==0 else (.99 if i%2==0 else .73)
    for side,material in [(1,gold),(-1,iron)]:
        vs=[v*.185,v*tip,v*.446+u*side*.129]
        mesh('Compass inlay',vs,[(0,1,2) if side>0 else (2,1,0)],D+Z*.004,material)
for i in range(64):
    v=X*cos(i*pi/32)+Y*sin(i*pi/32)
    box(D+v*1.358,(.065,.018,.003),bronze,0,'Division',v,Z.cross(v),Z)
for i in range(4):
    v=[Y,X,-Y,-X][i]
    for j in [3.93,4.04]:
        box(H+v*j+Z*.361,(2*j,.036,.003),bronze,0,'Inlay',v.cross(Z),v,Z)
group('03 N | Westminster dial')
north=col
box(C+Y*.47+Z*.19,(9.92,.41,6.3),mortar)
for i in range(22):
    for j in range(-8,9):
        p=V((j*.57+(i%2)*.285,.21,i*.274+.13-height))
        if p.length>2.06:
            box(C+p,(.56,.18,.267),random.choice(brick),.008,'Brick')
ring(C+Y*.10,Y,2.47,.045,glass,N=160,n='Frosted dial')
for r,w,m in [(2.51,.11,iron),(2.38,.028,bronze),(2.17,.041,dark),(1.71,.052,dark),(.65,.024,iron),(1.36,.032,blue),(2.445,.024,edge),(1.678,.015,gold)]:
    ring(C,Y,r,.11,m,r-w,.005,160,'Chapter ring')
for i in range(60):
    t=-i*pi/30
    v=X*sin(t)+Z*cos(t)
    u=X*cos(t)-Z*sin(t)
    box(C+v*2.28,(.042 if i%5 else .073,.085,.24),dark,.003,'Minute',u,Y,v)
    if i%5==0:
        box(C+v*.88,(.035,.044,1.68),iron,.002,'Glazing bar',u,Y,v)
        txt=['XII','I','II','III','IV','V','VI','VII','VIII','IX','X','XI'][i//5]
        letters(txt,C+v*1.917,-u,v,Y,.45,blue)
    if i%2==0:
        box(C+Y*.08+v*2.655,(.549,.24,.31),stone,.011,'Arch stone',u,Y,v)
for r,d,m in [(.33,.05,dark),(.235,.14,bronze),(.168,.21,iron),(.092,.29,gold)]:
    ring(C-Y*d,Y,r,d,m)

# Gothic iron tracery, gilded quatrefoils, radial rosettes
for i in range(12):
    a=2*pi*(i+.5)/12
    v=X*sin(a)+Z*cos(a)
    u=X*cos(a)-Z*sin(a)
    ring(C+v*1.04,Y,.265,.034,blue,.246,.0015,40,'Tracery')
    ring(C+v*1.52,Y,.14,.04,blue,.121,.0015,32,'Tracery')
    for j in range(4):
        ring(C+v*1.04+(v*cos(j*pi/2)+u*sin(j*pi/2))*.121,Y,.119,.032,bronze,.106,.001,24,'Quatrefoil')
    ring(C+v*1.04-Y*.028,Y,.045,.035,edge,N=12)
    p=C+(v*cos(pi/12)+u*sin(pi/12))*2.314
    ring(p-Y*.06,Y,.048,.054,edge,N=8)
for o in list(north.objects):
    if not o.name.startswith('Brick') and not o.name.startswith('Joinery'):
        o.scale*=.927
        o.location=C+(o.location-C)*.927
for sign in (-1,1):
    for x in (2.77,4.16):
        p=C+X*x*sign
        box(p,(.245,.32,5.65),beam,.014,'Pier')
        for z in [-2.39,-1.87,1.77,2.34,2.65]:
            box(p+Z*z,(.33,.4,.095),gold if z==2.34 else iron,.01,'Capital')
    p=C+X*3.46*sign
    box(p,(1.09,.21,4.72),blue,.015,'Spandrel')
    for k in range(-2,3):
        box(p+X*k*.2-Y*.14,(.035,.046,4.56),bronze,.004,'Fluting')
    for a in [-1.43,1.43]:
        for i in range(4):
            ring(p+Z*a+(X*sin(i*pi/2)+Z*cos(i*pi/2))*.191-Y*.19,Y,.189,.052,gold,.153,.004,32,'Pier rosette')
    box(p-Y*.33,(.28,.275,.65),amber,.032,'Gas lantern')
    for z in [-.34,.34]:
        ring(p-Y*.33+Z*z,Z,.277,.074,iron,N=8)
    for dx in (-.143,.143):
        for dy in (-.143,.143):
            rod(p+X*dx+Y*(dy-.33)-Z*.31,p+X*dx+Y*(dy-.33)+Z*.31,.017,iron)
for z in (.51,5.53,5.84,6.05):
    box(C+Z*(z-height),(9.4,.36,.19),beam,.012,'Wall plate')
    box(C+Z*(z-height)-Y*.19,(9.12,.04,.032),edge,.002,'Gilt line')
rod(C,B,.046,steel)
for k in (.4,1.4,2.35,3.6):
    ring(C-Y*k,Y,.084,.09,bronze)
group('03 | Crossing')
box(B,(.4,.4,.4),green,.025,'Four-way transfer')
for axis in (X,-X,Y,-Y,Z,-Z):
    ring(B+axis*.211,axis,.152,.09,gold)
    ring(B+axis*.275,axis,.088,.056,iron)
rod(B,B+Z*(1.84 if belfry else 3.28),.042,iron)
for z in ([3.3,4.7] if belfry else [3.3,4.7,5.9]):
    ring(H+Z*z,Z,.086,.13,bronze)
group('07 | Steeple')
peak=H+Z*13.6
for j in range(4):
    v=[Y,X,-Y,-X][j]
    u=v.cross(Z)
    left=H+v*4.8-u*4.8+Z*6
    right=left+9.6*u
    panel=mesh('Slate roof',[left,right,peak],[(0,1,2)],(0,0,0),slate)
    panel.modifiers.new('Boarding','SOLIDIFY').thickness=.075
    for k in range(-4,4):
        start=H+v*4.61+u*k*1.15+Z*5.92
        bar(start,peak-Z*.29,.165,.20,beam,'Hip rafter')
        rod(start-v*.12,peak-Z*.47,.021,bronze)
    for f in [.03,.21,.39,.57,.75,.91]:
        a=4.56*(1-f)
        p=H+v*a+Z*(5.93+7.39*f)
        bar(p-u*a,p+u*a,.15,.15,green,'Purlin')
        rod(p-u*a-v*.085,p+u*a-v*.085,.026,gold)
    for sign in (-1,1):
        bar(H+v*4.23+u*sign*4.14+Z*4.64,H+v*4.23+u*sign*2.78+Z*5.93,.185,.19,beam)
    if belfry:
        continue
    bar(H+v*4.3+Z*5.94,H+Z*6.19,.138,.183,iron,'Tie')
    for k in range(1,6):
        rod(H+v*k*.69+Z*6.1,H+v*k*.69+Z*(13.25-k*1.11),.019,bronze)
for z,r in [(8.44,2.94),(13.04,.25)]+([] if belfry else [(6.15,.43)]):
    ring(H+Z*z,Z,r,.172,bronze,r*.92,.014,64,'Crown')
    ring(H+Z*(z-.09),Z,r,.032,edge,r*.92,.004,64,'Crown fillet')
rod(peak-Z*.67,peak+Z*.77,.055,gold)
for z,r in [(0,.21),(.21,.15),(.63,.10)]:
    ring(peak+Z*z,Z,r,.13,edge)
# Chain hangers
weights=[(-.64,1.48,1.39),(-.945,1.48,1.22)] if belfry else [(-.80,1.57,1.39),(-1.36,2.45,1.22)]
for x,y,h in weights:
    q=V((x,y,h+4.43))
    ring(q,Y,.137,.066,bronze,.081)
    rod(q,V((q.x,q.y,6.2)) if belfry else H+Z*6.15,.044,iron)
group('04 | Great train')
U=V((.51,-.86,0)).normalized()
A=Z.cross(U)
O=V((.68,2.73,1.56))
def pt(x,y,z):
    return O+U*x+A*y+Z*z
def block(x,y,z,d,m,bv=.006,n='Bed casting'):
    return box(pt(x,y,z),d,m,bv,n,U,A,Z)
def wheel(p,r,T,phase=0,m=gold,h=.082):
    base=obj('Wheel | %dT'%T,None,p)
    base.empty_display_size=.08
    base['teeth']=T
    base['pitch_radius_m']=r
    parts=[]
    step=2*pi/T
    mod=2*r/T
    path=[(pi-phase+(i+a)*step,r+v*mod) for i in range(T) for a,v in
          [(-.5,-1.18),(-.32,-1.18),(-.23,.12),(-.14,1),(.14,1),(.23,.12),(.32,-1.18)]]
    parts.append(ring(p,A,r,h,m,r*.80,.0025,n='Cut wheel',profile=path))
    for sign in [-1,1]:
        parts.append(ring(p+A*sign*h*.49,A,r*.825,h*.14,edge,r*.793,.0015,96,'Rolled lip'))
    spokes=6 if T>=44 else 5
    for i in range(spokes):
        t=phase+2*pi*i/spokes+.21
        v=U*cos(t)+Z*sin(t)
        u=Z*cos(t)-U*sin(t)
        vs=[(x*w,y*h*.37,z*r) for z,w in [(.09,r*.077),(.23,r*.045),(.69,r*.037),(.805,r*.078)] for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]]
        fs=[(3,2,1,0),(12,13,14,15)]+[(k+i,k+(i+1)%4,k+4+(i+1)%4,k+4+i) for k in (0,4,8) for i in range(4)]
        parts.append(orient(mesh('Flared spoke',vs,fs,p,m,.005),u,A,v))
    for radius,d,ma in [(max(.061,.177*r),1.22,m),(max(.052,.145*r),1.4,edge),(max(.044,.116*r),1.75,bronze)]:
        parts.append(ring(p,A,radius,h*d,ma,bv=.004))
    for part in parts:
        part.parent=base
        part.location-=p
    return base
def journal(x,z,y0,y1):
    rod(pt(x,y0,z),pt(x,y1,z),.037,steel)
    for y in [y0+.09,y1-.09]:
        for off,r,w,m in [(0,.085,.106,iron),(-.058,.062,.022,bronze),(.058,.062,.022,gold)]:
            ring(pt(x,y+off,z),A,r,w,m)
    nut(pt(x,y0,z),-A,.045)
for y in [.21,1.16]:
    for z,w,h,m in [(-.89,.14,.18,green),(-.785,.19,.037,iron),(-.991,.17,.045,iron)]:
        block(-.97,y,z,(3.68,w,h),m)
    for x in [-2.62,-1.18,.62]:
        block(x,y,-1.32,(.16,.155,.69),iron)
        block(x,y,-1.60,(.23,.22,.13),green)
        block(x,y,.096,(.109,.12,1.73),iron)
        block(x,y,-.72,(.28,.22,.089),green)
        for dx in [-.10,.10]:
            nut(pt(x+dx,y,-.674),Z,.031)
        for z in [-.58,.77]:
            nut(pt(x,y-.06,z),-A,.038)
    block(-1,y,.96,(3.58,.125,.12),green)
    block(-1,y,.018,(3.58,.113,.079),iron)
for x in [-2.62,-1.18,.62]:
    block(x,.68,-.89,(.18,1.15,.17),green)
    block(x,.68,.96,(.09,1.1,.085),iron)
# pitch centres in each plane, gear angles measured in local U,Z
drives=[]
def train(y,items):
    speeds=[]
    data=[]
    for T,parent,angle,m in items:
        r=T*.01
        if parent is None:
            x,z,phase=angle
        else:
            px,pz,pr,ph,teeth=data[parent]
            a=radians(angle)
            x,z=px+(pr+r)*cos(a),pz+(pr+r)*sin(a)
            phase=a+pi-((pi-(a-ph)*teeth)%(2*pi))/T
        data.append((x,z,r,phase,T))
        pivot=wheel(pt(x,y,z),r,T,phase,m,.09 if r>.36 else .065)
        speed=(12 if y==0 else -15) if parent is None else -speeds[parent]*teeth/T
        speeds.append(speed)
        drives.append((pivot,speed))
        journal(x,z,y-.17, .42 if y==0 else 1.36)
        if abs(z)>.09 and y==0:
            block(x,.21,(z-.77)/2,(.083,.09,z+.77),iron)
            block(x,.21,z,(.15,.13,.14),green)
            ring(pt(x,.135,z),A,.066,.045,gold)
        if y>0:
            block(x,1.16,(z-.77)/2,(.098,.115,z+.77),green)
            block(x,1.16,z,(.175,.16,.14),iron)
        if r>.25 and y==0:
            block(x,.21,-.73,(.216,.22,.068),iron)
            for dx in (-.078,.078):
                nut(pt(x+dx,.21,-.696),Z,.026)
train(0,[(67,None,(0,0,.01),gold),(19,0,151,gold),(33,1,205,gold),(18,0,211,bronze),(27,3,175,gold),(40,2,174,gold)])
train(.76,[(51,None,(-.41,.24,0),gold),(26,0,203,bronze),(44,1,174,gold),(20,0,306,gold)])
end=C-Y*2.4
rod(end,pt(-1.5,.27,.96),.046,steel)
rod(end,end+Z*3.16,.035,iron)
for z in [0,.18,1.88]:
    ring(end+Z*z,Z,.094,.11,bronze)
# Foundry plaque on the service side
block(-.94,.132,-.89,(.53,.019,.137),edge,.008,'Maker plate')
block(-.94,.121,-.89,(.484,.006,.106),bronze,.002)
letters('CSE-462',pt(-.94,.115,-.89),U,Z,-A,.107,edge)
for x in (-1.158,-.722):
    ring(pt(x,.113,-.89),A,.011,.013,edge,N=16)
for x in [-2.45,-1.83,-1.36,-.55,-.04,.33]:
    nut(pt(x,.207,-.763),Z,.034)
for z in (1.08,1.13):
    rod(pt(-2.65,.21,z),pt(.76,.21,z),.018,bronze)
for x in (-2.62,-1.18,.62):
    rod(pt(x,.21,.96),pt(x,.21,1.16),.029,iron)
group('05 | Weight drive')
for x,y,h in weights:
    p=V((x,y,h))
    for i in range(40):
        d=b.data.curves.new('Link','CURVE')
        d.dimensions='3D'
        d.bevel_depth=.011
        d.bevel_resolution=2
        sp=d.splines.new('POLY')
        sp.points.add(23)
        for j,point in enumerate(sp.points):
            t=2*pi*j/24
            point.co=(.033*cos(t),0,.069*sin(t),1)
        sp.use_cyclic_u=True
        d.materials.append(iron)
        link=obj('Forged chain',d,p+Z*(i*.112+.051))
        link.rotation_euler.z=.68+(i%2)*pi/2
    for z,r,l,m in [(-.065,.062,.10,bronze),(-.42,.122,.66,iron),(-.12,.13,.036,bronze),(-.72,.13,.036,bronze)]:
        ring(p+Z*z,Z,r,l,m,bv=.007)
group('06 | Light')
def light(n,p,target,power,c,size,kind='AREA'):
    d=b.data.lights.new(n,kind)
    d.energy=power
    d.color=c
    if kind=='AREA':
        d.shape='DISK'
        d.size=size
    else:
        d.angle=.047
    o=obj(n,d,p)
    o.rotation_euler=(V(target)-V(p)).to_track_quat('-Z','Y').to_euler()
light('High window',(-2.3,3.7,3.5),(1,2,1),68,(1,.63,.32),1.25)
light('Bounce off stone',(-.5,.1,3.2),(1,3,1.3),23,(1,.82,.61),2.5)
light('Skylight',(2.9,4.8,4.7),(0,3,1),90,(.62,.75,1),2.1)
light('Dial light',(-1,7.5,3),(0,2,1),95,(1,.84,.60),3.5)

light('Western slit',(-3.4,4,2.25),(-1,2.8,1),130,(1,.68,.36),.62)
light('Weight edge',(-1.9,1.95,2.2),(-.8,1.57,1.2),48,(1,.69,.38),.62)
light('Cool fill',(2.7,.25,2.1),(0,2.6,1),55,(.58,.74,1),2.2)

for j,v in enumerate([Y,X,-Y,-X]):
    u=v.cross(Z)
    light('Dial wash',B+v*3.92,B-Z*1.2,110,(.56,.72,1) if j%2 else (1,.72,.4),3)
    for sign in [-1,1]:
        light('Gas sconce',B+v*3.87+sign*u*3.46,B+v*4.5+sign*u*3.46,52,(1,.42,.125),.56)
    light('Steeple uplight',H+v*2.76+Z*6.4,H+v*3.2+Z*8,135,(.43,.64,1),1.8)
light('Finial uplight',H+Z*9,peak,105,(1,.56,.21),1.4)
light('Truss wash',H+Z*4.5,H+Z*6,(18 if belfry else 215),(1,.59,.28),2)
# Convert type to editable mesh lettering
for o in list(s.objects):
    if o.type=='FONT':
        data=b.data.meshes.new_from_object(o.evaluated_get(b.context.evaluated_depsgraph_get()))
        col=o.users_collection[0]
        dest=obj('Cast lettering '+o.name,data,o.location)
        dest.matrix_world=o.matrix_world
        b.data.objects.remove(o,do_unlink=True)
b.data.fonts.remove(font)

for j,name in enumerate(['East','South','West'],1):
    group('03 | '+name+' dial')
    transform=M.Translation(H)@M.Rotation(-pi*j/2,4,'Z')@M.Translation(-H)
    for o in north.objects:
        dup=o.copy()
        col.objects.link(dup)
        dup.matrix_world=transform@o.matrix_world
group('08 | Views')
def view(n,p,target,lens):
    camera=obj(n,b.data.cameras.new(n),p)
    camera.data.lens=lens
    camera.rotation_euler=(V(target)-V(p)).to_track_quat('-Z','Y').to_euler()
    return camera
wide=view('Gallery | NE',(-5.22,-.38,1.58),(-.45,4.15,3.28),15)
up=view('Steeple | inside',H-X*1.92-Y*1.78+Z*1.2,H+Z*7.7,12)
overview=view('Clock room | plan',H+Z*11.9,H,27)
for screen in b.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            space=area.spaces.active
            space.overlay.show_overlays=False
            space.shading.color_type='MATERIAL'
            space.region_3d.view_perspective='CAMERA'
            space.region_3d.view_camera_zoom=12
s.render.resolution_x=1600
s.render.resolution_y=900
s.render.resolution_percentage=100
s.cycles.samples=48
s.render.filepath='//Westminster.png'
s.render.image_settings.file_format='PNG'
s.render.use_persistent_data=True
b.ops.file.pack_all()
s.render.film_transparent=False
s.render.use_file_extension=True
b.context.preferences.filepaths.save_version=0
def render(name,width,samples):
    s.render.resolution_x=width
    s.render.resolution_y=width if s.camera==overview else width*9//16
    s.cycles.samples=samples
    s.render.filepath=str(out/(name+'.png'))
    b.ops.render.render(write_still=True)

if belfry:
    from runpy import run_path
    run_path(str(out/'belfry.py'), init_globals=globals())
else:
    final='final' in sys.argv
    s.camera=wide
    assert sum(o.name.startswith('Cast lettering CSE') for o in s.objects)==1
    if final:
        b.ops.wm.save_as_mainfile(filepath=str(out/'Westminster.blend'))
    for name,c in [('Gallery',wide),('Steeple',up),('Mechanism',cam),('Plan',overview)]:
        s.camera=c
        if c==overview:
            b.data.collections['07 | Steeple'].hide_render=True
        render(name if final else 'check'+name,(1248 if c==overview else 1536) if final else 704,12 if final else 5)
