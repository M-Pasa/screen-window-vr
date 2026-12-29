"""Run through westminster.py -- bell [final]. Geometry in metres."""
import json
group('09 | Great Bell')
P=H+Z*5.10
right=V((.70710678,-.70710678,0))
axis=Z.cross(right)
bellmat=mat('Patinated bell metal',(.285,.188,.094),.78,.365,13)
verd=mat('Verdigris',(.043,.112,.094),.62,.41,21)
# Closed radial section, including the inside of the sound bow.
profile=[(1.455,0),(1.48,.025),(1.475,.071),(1.425,.097),(1.38,.177),
 (1.33,.305),(1.25,.399),(1.14,.479),(1.055,.57),(.995,.69),(.945,.87),
 (.915,1.1),(.88,1.46),(.855,1.87),(.847,2.005),(.84,2.12),(.82,2.19),
 (.776,2.258),(.696,2.315),(.56,2.36),(.33,2.403),(.12,2.415),(.12,2.248),
 (.38,2.237),(.60,2.19),(.688,2.146),(.725,2.09),(.74,1.96),(.79,1.39),
 (.845,.932),(.89,.687),(.947,.497),(1.024,.35),(1.117,.204),(1.255,.042),(1.305,0)]
N=128
vs=[(r*cos(i*2*pi/N),r*sin(i*2*pi/N),z) for r,z in profile for i in range(N)]
fs=[]
for j in range(len(profile)):
    for i in range(N):
        a=j*N
        c=((j+1)%len(profile))*N
        k=(i+1)%N
        fs.append((a+i,a+k,c+k,c+i))
body=mesh('Great Bell | cast shell',vs,fs,P,bellmat)
for face in body.data.polygons:
    face.use_smooth=face.index//N not in [0,1,21,35]
for r,z,h,m in [(1.46,.065,.035,bronze),(1.405,.155,.026,edge),(1.19,.465,.037,bronze),
 (1.13,.516,.02,gold),(1.074,.575,.026,edge),(1.011,.693,.024,bronze),
 (.88,1.81,.024,bronze),(.875,1.86,.015,gold),(.865,2.023,.018,gold),
 (.867,2.07,.04,bronze),(.822,2.218,.023,edge)]:
    ring(P+Z*z,Z,r,h,m,r-.055,.005,112,'Moulding')
for i in range(48):
    v=right*cos(i*pi/24)+axis*sin(i*pi/24)
    ring(P+v*.85+Z*1.945,v,.036,.033,gold,N=6,n='Foundry stud')
for z,r,d,m in [(2.32,.19,.38,iron),(2.416,.393,.095,bronze),(2.51,.263,.128,green),(2.605,.225,.097,edge)]:
    ring(P+Z*z,Z,r,d,m,bv=.013)
# Headstock spans the diagonal and bears on the hip rafters.
def stock(x,y,z,d,m):
    return box(P+right*x+axis*y+Z*z,d,m,.016,'Belfry headstock',right,axis,Z)
stock(0,0,2.84,(10.13,.38,.4),beam)
for x in [-4.96,-3.1,-1.22,-.36,.36,1.22,3.1,4.96]:
    stock(x,0,2.84,(.14,.44,.46),iron)
    nut(P+right*x+Z*2.84-axis*.22,-axis,.067)
for sign in [-1,1]:
    bar(P+right*sign*3+Z*3,P+right*sign*3+Z*4.92,.11,.145,iron)
    bar(P+right*sign*2.2+Z*3,P+right*sign*3.12+Z*4.77,.11,.12,green)
bar((-1.09,1.48,6.18),(2.71,1.48,6.18),.13,.155,green,'Chain header')
bar((-1.04,1.48,6.18),(-1.04,1.48,10.01),.105,.105,iron,'Chain hanger')
bar((.3,1.48,6.18),(.3,1.48,10.01),.105,.105,iron,'Chain hanger')
for x,y,h in weights:
    ring((x,y,6.13),Z,.087,.11,gold)
# Hinged external striker
pivot=P+right*1.24+Z*2.84-axis*.355
ring(pivot+axis*.12,axis,.121,.52,steel)
nut(pivot-axis*.16,-axis,.088)
hammer=obj('HourHammer',None,pivot)
hammer.empty_display_size=.18
def attach(o):
    o.parent=hammer
    o.location-=pivot
attach(ring(pivot,axis,.174,.18,bronze,.086,.006))
prev=pivot
for x,z in [(.055,-.41),(.08,-1.20),(.152,-1.9),(.277,-2.56)]:
    q=pivot+right*x+Z*z
    attach(bar(prev,q,.093,.125,iron,'Hammer arm'))
    prev=q
attach(ring(q,right,.173,.36,iron,bv=.018,n='Hammer head'))
for sign in [-1,1]:
    attach(ring(q+sign*right*.155,right,.18,.047,bronze,bv=.008))
    attach(ring(q+sign*right*.19,right,.117,.042,steel))
# The transfer spindle ends below the mouth, supported from the clock frame.
rod(H+Z*4.72,H+Y*2.1+Z*4.72,.035,steel)
light('Bell warm edge',P-right*2.6-axis*1.75+Z*2.1,P+Z,410,(1,.58,.23),1.52)
light('Bell cool edge',P+right*1.92+axis*1.75+Z*2.11,P+Z,380,(.44,.68,1),1.37)
light('Reflected amber',P-axis*2-Z*.8,P+Z*.72,92,(1,.73,.44),2)
bellcam=view('Belfry | hammer',H-axis*5.58+Z*4.57,P+Z*1.37,29)
room=view('Belfry | chamber',(-5.28,-.4,1.36),(-.75,4.15,4.25),13.8)
s.camera=room
s.render.filepath='//Belfry.png'
s.render.fps=30
s.frame_start=1
s.frame_end=601
s.sync_mode='FRAME_DROP'
# Align each local Z to its axle, keeping the original world-space pose.
motion=[]
def rig(o,ax,keys):
    rot=M(basis(ax)).transposed().to_4x4()
    for child in o.children:
        child.matrix_parent_inverse=rot.inverted()
    o.rotation_mode='QUATERNION'
    for frame,degrees in keys:
        o.rotation_quaternion=(rot@M.Rotation(radians(degrees),4,'Z')).to_quaternion()
        if frame!=1 and prev.dot(o.rotation_quaternion)<0:
            o.rotation_quaternion.negate()
        prev=o.rotation_quaternion.copy()
        o.keyframe_insert(data_path='rotation_quaternion',frame=frame)
    action=o.animation_data.action
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for f in bag.fcurves:
                    for key in f.keyframe_points:
                        key.interpolation='LINEAR'
for i,(o,speed) in enumerate(drives):
    o.name='Cog_%02d_%dT'%(i+1,o['teeth'])
    rig(o,A,[(f,(f-1)*speed/30) for f in range(1,602,5)])
    motion.append(dict(node=o.name,teeth=o['teeth'],degreesPerSecond=speed))
strike=[(1,-5),(70,-5),(87,-8),(99,-14),(103,-14),(108,-11),(112,-5),(115,0),(118,-3.8),(122,-6),(129,-5)]
keys=[(f+150*k,d) for k in range(4) for f,d in strike]+[(601,-5)]
rig(hammer,axis,keys)
for k in range(4):
    s.timeline_markers.new('Strike %d'%(k+1),frame=115+150*k)
s.frame_set(1)
b.context.view_layer.update()
final='final' in sys.argv
if final:
    b.ops.wm.save_as_mainfile(filepath=str(out/'Belfry.blend'))
for n,camera in [('GreatBell',bellcam),('Belfry',room),('Train',cam)]:
    s.camera=camera
    render(n if final else 'test'+n,1440 if final else 736,12 if final else 4)
