"""Original 0.8.31 field equipment. Blender coordinates, metres. No stock meshes."""
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

class Shell:
    """One indexed object, UV islands per face and one material atlas per rig."""
    def __init__(self,group):
        self.bone=group
        self.v=[]; self.f=[]; self.mat=[]; self.group={}
    def add(self,verts,faces,material,group=None):
        k=len(self.v); self.v.extend(verts)
        self.group.setdefault(group or self.bone,[]).extend(range(k,len(self.v)))
        self.f.extend(tuple(k+j for j in f) for f in faces)
        self.mat.extend([material]*len(faces))
    def stack(self,layers,material,group=None,cap=True):
        count=len(layers[0]); end=(len(layers)-1)*count
        faces=[list(range(count))[::-1],list(range(end,end+count))] if cap else []
        for l in range(0,end,count):
            for i in range(count):
                n=(i+1)%count; faces.append((l+i,l+n,l+count+n,l+count+i))
        self.add([p for ring in layers for p in ring],faces,material,group)
    def plate(self,x,thick,side,material,group=None):
        self.stack([[(edge,y,z) for y,z in side] for edge in (x-thick*.5,x+thick*.5)],material,group)
    def box(self,c,size,material,group=None,bevel=0,tilt=0,twist=0):
        m=Matrix.Rotation(twist,3,'Z') @ Matrix.Rotation(tilt,3,'X')
        a,b,d=[v*.5 for v in size]; r=min(bevel,min(a,b,d)*.78)
        p=Vector(c)
        outline=((-a,-b),(a,-b),(a,b),(-a,b)) if r<=0 else ((-a+r,-b),(a-r,-b),(a,-b+r),(a,b-r),(a-r,b),(-a+r,b),(-a,b-r),(-a,-b+r))
        rings=[(1,1,-d),(1,1,d)] if r<=0 else [(1-r*.52/a,1-r*.52/b,-d),(1,1,-d+r*.60),(1,1,d-r*.60),(1-r*.52/a,1-r*.52/b,d)]
        self.stack([[p+m@Vector((x*sx,y*sy,z)) for x,y in outline] for sx,sy,z in rings],material,group)
    def tube(self,a,b,r,material,group=None,n=10,end=None):
        a,b=Vector(a),Vector(b)
        m=(b-a).to_track_quat('Z','Y')
        ring=[m@Vector((math.cos(math.tau*j/n),math.sin(math.tau*j/n),0)) for j in range(n)]
        self.stack([[base+v*radius for v in ring] for base,radius in ((a,r),(b,end or r))],material,group)
    def ring(self,x,y,z,rx,ry,h,material,group=None,n=10):
        self.stack([[(x+rx*math.cos(j*math.tau/n),y+ry*math.sin(j*math.tau/n),height) for j in range(n)] for height in (z-h*.5,z+h*.5)],material,group)
    def mesh(self,rig,name,mats):
        data=bpy.data.meshes.new(name)
        data.from_pydata(self.v,[],self.f)
        order=list(mats)
        for k in order:data.materials.append(mats[k])
        for p,m in zip(data.polygons,self.mat):p.material_index=order.index(m)
        bm=bmesh.new();bm.from_mesh(data)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(data);bm.free()
        data.update()
        uv=data.uv_layers.new(name='UVMap')
        # A constant texel density keeps the weave continuous over neighbouring panels.
        for poly in data.polygons:
            n=poly.normal;long=max(range(3),key=lambda j:abs(n[j]))
            a,b=(long+1)%3,(long+2)%3
            points=[data.vertices[data.loops[i].vertex_index].co for i in poly.loop_indices]
            low=[min(p[j] for p in points) for j in (a,b)]
            k=min(4.0,.90/max(.01,max(p[a]-low[0] for p in points),max(p[b]-low[1] for p in points)))
            for i,p in zip(poly.loop_indices,points):uv.data[i].uv=(.05+(p[a]-low[0])*k,.05+(p[b]-low[1])*k)
        obj=bpy.data.objects.new(name,data)
        bpy.context.collection.objects.link(obj)
        obj.parent=rig
        if rig.type=='ARMATURE':
            for b,indices in self.group.items():
                assert b in rig.data.bones,b
                obj.vertex_groups.new(name=b).add(indices,1,'REPLACE')
            obj.modifiers.new('Field kit rig','ARMATURE').object=rig
        return obj

def new_weapon(rig,mats,role):
    # The butt, support grip, magazine and muzzle are actual rig markers.
    s=Shell('Weapon'); t=s.tube; b=s.box; p=s.plate
    mg=role=='MachineGun'; marks=role=='Sniper'
    x=.08; z=1.28
    skin={'Rifle':'olive','Sniper':'earth','MachineGun':'slate','Manpads':'shell','AntiTank':'graphite'}[role]
    muzzle={'Sniper':1.145,'MachineGun':.91}.get(role,.817)
    def pipe(start,end,radius,m='metal',height=z,n=12,r2=None):
        t((x,start,height),(x,end,height),radius,m,n=n,end=r2)
    # Adjustable stock, cutaway cheek riser and length latch.
    p(x,.048,[(.145,1.207),(.173,1.203),(.272,1.246),(.30,1.265),(.296,1.300),(.157,1.302),(.145,1.288)],skin)
    b((x,.150,1.252),(.059,.017,.108),'rubber',bevel=.004)
    b((x,.219,1.302),(.053,.133,.018),'graphite',bevel=.006)
    p(x,.040,[(.196,1.233),(.219,1.224),(.258,1.249),(.247,1.259)],'rubber')
    pipe(.255,.340,.016,'steel')
    for sign in (-1,1):
        p(x+sign*.0245,.002,[(.168,1.225),(.179,1.224),(.229,1.250),(.195,1.255),(.166,1.247)],'rubber')
        for k in range(3):b((x+sign*.025,.198+k*.020,1.272),(.002,.011,.008),'steel')
    # Chamfered upper, lower, trigger and angled grip. The old trigger was
    # almost level with the butt so the index hand sat inside the chest.
    p(x,.059 if mg else .05,[(.296,1.248),(.301,1.298),(.322,1.310),(.514,1.310),(.525,1.286),(.502,1.245),(.477,1.217),(.427,1.218),(.397,1.24),(.321,1.231)],skin)
    b((x,.409,1.295),(.061,.208,.032),'graphite',bevel=.006)
    p(x,.036,[(.323,1.239),(.301,1.139),(.341,1.134),(.367,1.214),(.357,1.241)],'rubber')
    for k in range(4):b((x,.321+.004*k,1.148+.013*k),(.039,.039,.004),'graphite',tilt=.14)
    t((x,.352,1.195),(x,.392,1.197),.005,'graphite',n=6)
    t((x,.392,1.197),(x,.41,1.234),.005,'graphite',n=6)
    t((x,.378,1.24),(x,.37,1.213),.005,'steel',n=6)
    for sign in (-1,1):
        u=x+sign*.031
        b((u,.432,1.286),(.003,.084,.016),'rubber')
        b((u,.424,1.284),(.005,.061,.009),'steel')
        b((u+sign*.005,.37,1.27),(.017,.016,.018),'metal',bevel=.002)
        b((u,.463,1.251),(.004,.033,.011),'ink')
        for k in range(4):b((u+sign*.0022,.454+.004*k,1.25),(.001,.002,.006),'mark')
        for a in [.324,.384,.491]:
            t((x,a,1.263),(u+sign*.002,a,1.263),.0045,'steel',n=7)
    # Barrel jacket and vents. All attachment bosses have physical supports.
    end=.747 if marks else .690 if mg else .677
    pipe(.486,muzzle-.006,.012 if not mg else .015,'steel',n=14)
    pipe(.491,end,.037,skin,n=8)
    pipe(.498,.517,.040,'graphite',n=8)
    pipe(end-.016,end,.039,'graphite',n=8)
    b((x,.499,1.317),(.034,.35,.011),'graphite')
    for i in range(17):
        b((x,.325+i*.022,1.325),(.04,.012,.007),'steel' if i in (0,16) else 'metal')
    for sign in (-1,1):
        for i in range(5 if not marks else 7):
            y=.535+i*.026
            b((x+.036*sign,y,1.282),(.004,.018,.009),'rubber')
            b((x+.027*sign,y,1.300),(.008,.015,.006),'metal')
        b((x+sign*.0315,.577,1.261),(.011,.089,.014),'graphite')
    b((x,.56,1.243),(.045,.109,.016),'rubber',bevel=.003)
    pipe(muzzle-.058,muzzle-.036,.018,'graphite',n=12)
    if marks:
        pipe(.968,1.137,.024,'graphite',n=14)
        pipe(.967,.989,.025,'earth')
        for l in [.993,1.015,1.11]:pipe(l,l+.005,.025,'metal')
    else:
        pipe(muzzle-.043,muzzle-.004,.017,'graphite')
        for sign in (-1,1):
            for i in range(3):b((x+sign*.016,muzzle-.012-i*.01,z),(.004,.005,.012),'rubber')
    pipe(muzzle-.005,muzzle,.018,'steel')
    pipe(muzzle,muzzle+.0006,.010,'rubber')
    # The laser housing sits on a side rail. Retain sight clearance.
    b((x+.036,.602,1.289),(.021,.116,.031),'rubber',bevel=.004)
    b((x+.051,.614,1.289),(.027,.088,.04),'graphite',bevel=.006)
    t((x+.052,.651,1.287),(x+.052,.67,1.287),.013,'metal',n=8)
    t((x+.052,.669,1.287),(x+.052,.671,1.287),.008,'glass',n=8)
    b((x+.064,.618,1.288),(.003,.037,.012),'web')
    if not marks and not mg:
        # Compact angled grip just under the support hand.
        p(x,.033,[(.522,1.248),(.611,1.248),(.597,1.226),(.547,1.194),(.526,1.196)],'rubber')
        for k in range(4):t((x-.017,.54+k*.012,1.202+k*.007),(x+.017,.54+k*.012,1.202+k*.007),.003,'graphite',n=5)
    # Ammunition follows the magazine bone, even during a reload.
    if mg:
        b((.052,.45,1.166),(.142,.158,.136),'olive','Magazine',.012)
        for side in (-1,1):
            b((.052+side*.07,.45,1.164),(.014,.140,.096),'coyote','Magazine',.004)
            for k in range(4):b((.052+side*.076,.402+.03*k,1.164),(.007,.009,.08),'olive','Magazine')
        b((.033,.442,1.229),(.108,.109,.026),'rubber','Magazine')
        for i in range(9):
            a=math.pi*(i/8)*.83
            u=.044-.054*math.sin(a);h=1.25+.038*math.cos(a)
            t((u,.418,h),(u,.457,h),.006,'brass','Magazine',7)
            b((u,.429,h),(.013,.012,.014),'metal','Magazine')
        b((x,.43,1.325),(.077,.151,.02),'slate',bevel=.004)
        t((x-.033,.486,1.29),(x-.051,.504,1.358),.007,'steel')
        t((x-.051,.504,1.358),(x-.051,.58,1.358),.011,'rubber')
    else:
        mag=[(.417,1.244),(.489,1.244),(.485,1.202),(.493,1.151),(.513,1.11),(.437,1.096),(.423,1.154)]
        if marks:mag=[(.416,1.24),(.49,1.24),(.49,1.15),(.415,1.15)]
        p(x,.039,mag,'graphite','Magazine')
        b((x,.45 if marks else .476,1.15 if marks else 1.104),(.047,.081,.013),'rubber','Magazine',.003,tilt=0 if marks else .18)
        for sign in [-1,1]:
            for i in range(3):
                y=.427+i*.021
                t((x+sign*.019,y,1.21),(x+sign*.019,y+(.0 if marks else .014),1.165 if marks else 1.121),.0027,'steel','Magazine',6)
    if marks or mg:
        for sign in [-1,1]:
            u=x+sign*.026
            t((u,end-.036,1.262),(u+sign*.014,end-.008,1.224),.011,'steel')
            t((u+sign*.014,end-.008,1.224),(u+sign*.014,end+.124,1.218),.007,'graphite')
            b((u+sign*.014,end+.122,1.218),(.024,.022,.021),'rubber')
    # Blue-green coated glass reads separately from the receiver, even at 15 m.
    if marks:
        for mount in (.373,.481):
            b((x,mount,1.352),(.041,.032,.048),'metal',bevel=.004)
            pipe(mount-.013,mount+.013,.03,'steel',1.375)
        pipe(.247,.589,.021,'graphite',1.375)
        pipe(.250,.323,.027,'rubber',1.375)
        pipe(.501,.54,.022,'earth',1.375,16,.037)
        pipe(.54,.603,.037,'graphite',1.375,16)
        pipe(.603,.605,.031,'lens',1.375,16)
        t((x,.428,1.395),(x,.428,1.416),.018,'steel')
        t((x,.428,1.378),(x+.042,.428,1.378),.016,'metal')
    else:
        b((x,.412,1.337),(.049,.091,.022),'metal',bevel=.005)
        pipe(.375,.463,.028,'graphite',1.365,12)
        pipe(.449,.466,.030,'steel',1.365,12)
        pipe(.466,.467,.023,'lens',1.365,12)
        pipe(.374,.375,.022,'glass',1.365,12)
        t((x+.022,.416,1.365),(x+.037,.416,1.365),.010,'metal')
    return s.mesh(rig,role+' | service weapon',mats)

def new_kit(rig,mats,role):
    s=Shell('Kit'); b=s.box; t=s.tube
    color={'Rifle':'olive','Sniper':'earth','MachineGun':'slate','Manpads':'shell','AntiTank':'earth'}[role]
    # The torso kit is a single static mesh on Kit so the original and the
    # native in-game body share the vest, belt and occupational equipment.
    b((0,.130,1.235),(.277,.076,.294),'rubber',bevel=.033)
    b((0,.156,1.25),(.248,.048,.253),color,bevel=.022)
    b((0,.184,1.327),(.173,.009,.048),'velcro')
    for n in range(5):
        b((-.048+.017*n,.190,1.325),(.011,.005,.006 if n%2 else .015),'mark')
    b((.052,.19,1.325),(.033,.003,.012),'ink')
    # Woven retaining bands and buckled shoulder straps tuck into the plate.
    for sign in (-1,1):
        for y,z,q in ((.108,1.36,-.25),(-.003,1.407,1.57),(-.104,1.316,.28)):
            b((sign*.115,y,z),(.057,.053,.201 if q==1.57 else .161),'velcro',bevel=.009,tilt=q)
        b((sign*.112,.157,1.366),(.045,.018,.071),color,bevel=.007,tilt=-.22)
        b((sign*.111,.177,1.361),(.052,.026,.034),'graphite',bevel=.006)
        b((sign*.111,.192,1.362),(.034,.009,.009),'web')
        for i in range(3):b((sign*.138,.121,1.133+.041*i),(.038,.054,.021),'web')
        b((sign*.154,-.073,1.095),(.083,.086,.173),color,bevel=.014)
        b((sign*.154,-.104,1.143),(.086,.042,.057),'velcro',bevel=.009)
    # Three double magazines on the rifle rig. Belt feed and optical roles
    # have a divider or utility case instead.
    count=2 if role in ('MachineGun','Manpads','Sniper') else 3
    for i in range(count):
        xx=(i-(count-1)*.5)*(.117 if count==2 else .078)
        w=.11 if count==2 else .073
        y=.189-abs(xx)*.19
        b((xx,y,1.169),(w,.079,.153),color,bevel=.012)
        b((xx,y+.019,1.245),(w-.014,.045,.059),'graphite',bevel=.006)
        b((xx,y+.036,1.223),(w,.025,.052),'velcro',bevel=.006)
        b((xx,y+.052,1.188),(.021,.014,.080),'web',bevel=.003)
        b((xx,y+.059,1.159),(.015,.006,.02),'metal')
        for j in range(2):b((xx,y+.044,1.106+.022*j),(w,.009,.01),'web')
        t((xx-w*.22,y+.013,1.274),(xx+w*.22,y+.013,1.274),.004,'web',n=6)
    # Upper chest retaining loops, angled seams and spaced sides.
    for sign in (-1,1):
        for x,y in [(.02,.185),(.064,.184),(.104,.178)]:
            for z in [1.284,1.365]:
                b((sign*x,y,z),(.039,.011,.013),'web',bevel=.003)
        t((sign*.117,.111,1.351),(sign*.1,.146,1.283),.008,'velcro',n=5)
        b((sign*.144,.072,1.18),(.062,.161,.13),'velcro',bevel=.015)
        for n in range(3): b((sign*.178,.063,1.142+.031*n),(.011,.143,.019),'web',bevel=.004)
    # Shoulder comm unit, earpiece cable, short rescue loop.
    b((-.151,.151,1.301),(.055,.049,.083),'graphite',bevel=.011)
    for i in range(4):b((-.151,.179,1.287+.009*i),(.033,.007,.003),'steel')
    lead=[(-.151,.147,1.33),(-.161,.107,1.395),(-.145,.01,1.444),(-.147,-.093,1.414),(-.14,-.207,1.383)]
    for a,c in zip(lead,lead[1:]):t(a,c,.005,'rubber',n=6)
    # A shaped hydration pack, heavier belts for gunners, compact cases
    # beside launcher harnesses. The native body has a shallow back plate.
    w,depth,h={'Rifle':(.237,.134,.33),'MachineGun':(.321,.178,.365),
               'Manpads':(.21,.134,.39),'AntiTank':(.208,.126,.305),'Sniper':(.25,.135,.355)}[role]
    # Standoff pad, web belt and paired load lifters bridge the rear plate.
    # Do not let the pack float behind a flexed torso.
    y=-.148-depth*.46
    b((0,-.116,1.219),(min(.248,w+.016),.077,.323),'velcro',bevel=.024)
    for sign in (-1,1):
        for z in (1.092,1.27):
            b((sign*(w*.43),-.16,z),(.040,.165,.029),'olive',bevel=.006)
            b((sign*(w*.48),-.163,z),(.029,.031,.034),'graphite',bevel=.005)
        b((sign*.095,-.133,1.353),(.043,.165,.046),'web',bevel=.006,tilt=.451)
        b((sign*.095,-.113,1.372),(.052,.031,.051),'graphite',bevel=.005,tilt=.451)
        b((sign*.096,-.144,1.363),(.029,.026,.008),'sage',bevel=.002)
    b((0,-.15,1.052),(min(.224,w),.083,.076),'straps',bevel=.016)
    b((0,y,1.20),(w,depth,h),color,bevel=.034)
    back=y-depth*.5
    b((0,back-.009,1.176),(w*.83,.066,.213),'velcro',bevel=.02)
    b((0,back-.042,1.229),(w*.85,.032,.066),color,bevel=.009)
    for side in (-1,1):
        b((side*w*.275,back-.058,1.168),(.026,.015,.19),'web',bevel=.003)
        b((side*w*.275,back-.066,1.214),(.03,.017,.024),'metal')
        t((side*.057,y,1.19+h*.50),(side*.039,y,1.229+h*.5),.008,'rubber',n=6)
    t((-.039,y,1.229+h*.5),(.039,y,1.229+h*.5),.008,'rubber',n=6)
    for i in range(3):
        for sign in [-1,1]:
            b((sign*w*.118,back-.045,1.107+i*.032),(w*.198,.012,.014),'web',bevel=.003)
    b((-.048,back-.053,1.226),(.075,.008,.035),'graphite',bevel=.004)
    for k in range(3):
        b((-.072+k*.022,back-.058,1.225),(.012,.006,.008 if k==1 else .018),'sage')
    for sign in (-1,1):
        x=sign*w*.416
        t((x,back,1.33),(x,back+.103,1.33),.009,'rubber',n=6)
        t((x,back,1.06),(x,back+.103,1.06),.008,'web',n=6)
    if role in ('Manpads','AntiTank'):
        b((.142,-.18,1.22),(.077,.101,.224),'graphite',bevel=.016)
        t((.135,-.19,1.315),(.135,-.203,1.443),.013,'metal')
        t((.135,-.199,1.412),(.151,-.253,1.74 if role=='Manpads' else 1.53),.005,'rubber',n=7)
        for k in range(3):b((.174,-.218,1.188+.024*k),(.018,.02,.014),'ink')
    if role=='Sniper':
        t((-.172,y,1.379),(.172,y,1.379),.058,'cloth',n=12)
        for i in (-.11,.095):t((i,y,1.379),(i+.023,y,1.379),.060,'velcro')
    if role=='MachineGun':
        b((0,-.275,1.074),(.27,.094,.114),'olive',bevel=.019)
        for side in (-1,1):
            b((side*.092,-.322,1.078),(.032,.024,.105),'graphite')
            b((side*.091,-.331,1.107),(.031,.01,.019),'steel')
    if role=='Rifle':
        t((.152,-.187,1.085),(.152,-.187,1.229),.034,'olive')
        t((.152,-.187,1.224),(.152,-.187,1.253),.024,'graphite')
        t((.152,-.187,1.173),(.152,-.187,1.203),.036,'web')
    # Trim follows the parent bones, including the elbows and each knee.
    # No extra transforms to animate independently at runtime.
    for side,sign in [('L',-1),('R',1)]:
        upper='RigTrim_Arm_'+side; shin='RigTrim_Shin_'+side
        thigh='RigTrim_Thigh_'+side; boot='RigTrim_Foot_'+side
        head='RigTrim_Head'
        b((sign*.269,.020,1.309),(.059,.143,.139),color,upper,.023,tilt=.25)
        b((sign*.298,.028,1.313),(.014,.089,.057),'velcro',upper,.004,tilt=.23)
        b((sign*.307,.033,1.32),(.004,.045,.009),'ink',upper,tilt=.23)
        b((sign*.307,.037,1.304),(.004,.045,.008),'mark',upper,tilt=.23)
        # Webbing around the elbow and a curved cap following the upper arm.
        for band in [1.207,1.288]:
            s.ring(sign*.218,.044,band,.074,.078,.018,'velcro',upper,10)
        b((sign*.214,.038,1.103),(.101,.064,.107),'velcro',upper,.023,tilt=.18)
        b((sign*.216,.009,1.11),(.084,.037,.081),'graphite',upper,.018,tilt=.18)
        b((sign*.217,-.009,1.106),(.052,.006,.007),'steel',upper,.002)
        for seam in [-1,1]:
            b((sign*.294,.009+.04*seam,1.265),(.015,.011,.078),'web',upper,.002,tilt=.23)
        b((sign*.112,.064,.466),(.127,.079,.138),color,shin,.031)
        b((sign*.112,.098,.467),(.105,.048,.095),'rubber',shin,.022)
        for k in [-1,0,1]:b((sign*.112,.123,.462+.019*k),(.07,.006,.007),'steel',shin)
        s.ring(sign*.109,.004,.38,.081,.083,.024,'velcro',shin)
        b((sign*.187,-.01,.677),(.064,.128,.145),'cloth',thigh,.018)
        b((sign*.219,-.014,.717),(.017,.133,.044),'velcro',thigh,.005)
        b((sign*.225,-.012,.678),(.011,.027,.059),color,thigh)
        # Roll the sole under the Ibis boot. A square cap on top floated
        # above the native toe when the shin flexed.
        sole=[(-.058,-.064),(-.038,-.086),(.039,-.086),(.055,-.064),(.056,.123),(.046,.167),(.023,.187),(-.026,.187),(-.052,.164),(-.059,.110)]
        s.stack([[(sign*.105+dx*scale,dy*h,zz) for dx,dy in sole] for scale,h,zz in
            [(.96,.97,.008),(1.,1,.017),(1.,1,.034),(.935,.978,.044)]],'rubber',boot)
        for i in range(5):b((sign*.105,-.054+i*.048,.008),(.102,.024,.011),'rubber',boot,.004)
        for sign2 in (-1,1):
            t((sign*.105+.057*sign2,-.051,.032),(sign*.105+.057*sign2,.119,.032),.004,'boots',boot,5)
        s.ring(sign*.105,-.003,.154,.064,.070,.016,'velcro',shin)
        # Native face and lenses remain visible. Add covers to the sides only.
        b((sign*.095,-.004,1.565),(.041,.107,.116),color,head,.016)
        b((sign*.115,-.009,1.569),(.023,.081,.074),'graphite',head,.01)
        b((sign*.126,-.012,1.572),(.010,.043,.033),'steel',head,.004)
        t((sign*.113,-.059,1.572),(sign*.103,-.063,1.631),.008,'rubber',head,6)
        # Helmet retention, rail fastener, channel for the NVG lead.
        t((sign*.109,.043,1.528),(sign*.068,.065,1.474),.011,'velcro',head,6)
        t((sign*.069,.065,1.474),(sign*.051,.082,1.455),.009,'web',head,6)
        t((sign*.111,.024,1.587),(sign*.104,.018,1.635),.008,'web',head,6)
        t((sign*.104,.018,1.635),(sign*.067,-.018,1.676),.009,'velcro',head,6)
        t((sign*.067,-.018,1.676),(sign*.019,-.045,1.688),.009,'web',head,6)
        t((sign*.111,-.048,1.598),(sign*.056,-.104,1.608),.006,'rubber',head,6)
        t((sign*.074,-.068,1.661),(sign*.018,-.015,1.69),.006,'rubber',head,6)
        b((sign*.106,-.011,1.623),(.018,.064,.027),'graphite',head,.004)
        b((sign*.117,-.009,1.625),(.005,.047,.01),'web',head,.002)
    s.ring(0,0,1.425,.107,.099,.063,'velcro','Kit',14)
    s.ring(0,0,1.455,.101,.091,.022,'cloth','Kit',14)
    b((0,-.104,1.573),(.139,.052,.075),'velcro','RigTrim_Head',.013)
    b((0,-.132,1.58),(.045,.01,.015),'ink','RigTrim_Head')
    b((0,-.025,1.683),(.062,.092,.023),'graphite','RigTrim_Head',.006)
    b((0,-.025,1.695),(.046,.059,.009),'velcro','RigTrim_Head',.004)
    b((0,-.036,1.701),(.03,.012,.003),'sage','RigTrim_Head',.001)
    t((-.115,.009,1.558),(-.116,.122,1.506),.0045,'metal','RigTrim_Head',6)
    t((-.116,.122,1.506),(-.043,.134,1.499),.004,'metal','RigTrim_Head',6)
    b((-.041,.133,1.5),(.045,.021,.022),'rubber','RigTrim_Head',.005)
    return s.mesh(rig,role+' | combat gear',mats)

def launcher_detail(holder,mats,name,length,r,grip):
    s=Shell('Spine');b=s.box;t=s.tube
    # Muzzle and shoulder anchors are in the same space as the tube.
    for i in [-.09,-length+.111,-length*.54]:
        t((0,i,0),(0,i+.018,0),r*1.17,'graphite',n=14)
    for sign in (-1,1):
        for j in range(4):
            b((r*sign,-length+.162+.019*j,.003),(.008,.010,.038),'steel')
        b((r*sign,-length*.34,0),(.011,.094,.04),'rubber')
        for k in range(5):b(((r+.006)*sign,-length*.368+.01*k,0),(.002,.006,.024 if k%2 else .012),'mark')
        t((r*sign,-.10,.004),(r*sign,-length*.39,.004),.008,'graphite',n=6)
    t((0,-.0009,0),(0,-.0003,0),r*.705,'rubber',n=14)
    t((0,-.0008,0),(0,-.0005,0),r*.52,'steel',n=14)
    b((-.053,-grip-.04,.085),(.085,.124,.069),'slate',bevel=.012)
    t((-.053,-grip-.13,.089),(-.053,-grip+.05,.089),.026,'graphite')
    t((-.053,-grip+.05,.089),(-.053,-grip+.052,.089),.019,'lens')
    b((0,-grip+.151,-r-.009),(.056,.118,.033),'rubber',bevel=.009)
    for i in range(6):
        b((0,-grip+.105+.017*i,-r-.022),(.061,.007,.012),'graphite',bevel=.002)
    b((-.048,-grip-.042,.044),(.018,.075,.051),'graphite',bevel=.004)
    b((-.051,-grip-.113,.083),(.053,.038,.045),'rubber',bevel=.008)
    for side in (-1,1):
        for i in range(2):
            t((side*(r+.004),-.325+.068*i,-.005),(side*(r+.012),-.325+.068*i,-.005),.007,'steel',n=6)
    b((0,-grip+.063,-.11),(.02,.086,.012),'steel')
    b((0,-grip+.103,-.087),(.018,.014,.064),'graphite')
    b((0,-grip+.048,-.089),(.012,.012,.034),'rubber')
    for i in range(4): b((0,-grip,-.151+.015*i),(.048,.072,.005),'graphite')
    if name in ['MANPADS','AT145']:
        b((0,-length*.697,-r),(.075,.23,.053),'rubber',bevel=.016)
        b((.052,-length*.51,.013),(.069,.15,.087),'olive',bevel=.012)
        t((.057,-length*.52,0),(.057,-length*.37,0),.032,'metal')
    return s.mesh(holder,name+' | mount',mats)
