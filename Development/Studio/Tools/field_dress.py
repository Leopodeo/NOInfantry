"""The jacket, gaiters and trousers are separate closed garments threaded
through the native vest. Bending a shoulder does not stretch a vest triangle.
Blender metric Z up, positive Y toward the face."""
import math
from mathutils import Vector
from field_kit import Shell

def tailor(rig,mats,role):
    s=Shell('RigTrim_Spine')
    def form(bone,a,b,profiles,paint='cloth',n=14,wrinkle=.003,seed=.0):
        """Rings perpendicular to an articulated panel, with diagonal cloth gathers."""
        origin=Vector(a); delta=Vector(b)-origin; d=delta.normalized()
        across=Vector((1,0,0));across=(across-across.dot(d)*d).normalized()
        deep=d.cross(across)
        if deep.y<0:deep=-deep
        layers=[]
        for k,r in enumerate(profiles):
            u,ra,rb,*other=r
            shift=other[0] if other else 0
            centre=origin+delta*u+deep*shift
            ring=[]
            for j in range(n):
                theta=math.tau*j/n
                fold=math.sin(theta*3+seed+k*.31)*.62+math.sin(5*theta+u*5+seed)*.38
                gather=math.sin(theta*2.0+seed+u*4.3)
                wobble=wrinkle*(.58*fold + (.84 if k%3==0 else -.42)*gather)
                point=centre+across*((ra+wobble)*math.cos(theta))+deep*((rb+wobble)*math.sin(theta))
                if 0<k<len(profiles)-1: point+=d*(wrinkle*1.35*gather)
                ring.append(point)
            layers.append(ring)
        s.stack(layers,paint,bone)
    # Stand collar, lower side panels and belt lining. The native chest and
    # belt remain visible above them in the running game.
    form('RigTrim_Spine',(0,0,1.0),(0,0,1.43),
        [(-.10,.119,.079),(.07,.132,.087),(.28,.14,.093),(.54,.158,.095),
         (.82,.186,.096),(.92,.178,.085),(.988,.128,.071),(1.04,.077,.055)],'mask',16)
    form('RigTrim_Spine',(0,0,1.39),(0,0,1.475),
        [(0,.089,.073),(.18,.096,.082),(.62,.096,.082),(.79,.091,.080),(.83,.096,.082),(.92,.094,.084),(1,.078,.073)],'velcro',14,.001)
    # Elastic neck gaiter bridges the independent collar and helmet even as
    # the head pitches, with a second layer overlapping the lower jaw.
    form('RigTrim_Head',(0,0,1.395),(0,0,1.547),
        [(0,.059,.059),(.14,.071,.063),(.31,.075,.075),(.47,.077,.071),
         (.51,.073,.069),(.62,.075,.08,.008),(.89,.076,.079,.011),(1,.073,.066)],'mask',12,.002)
    form('RigTrim_Pelvis',(0,0,.81),(0,0,.985),
        [(-.26,.098,.061,.003),(-.10,.161,.101,-.014),(.17,.18,.117,-.012),
         (.53,.171,.112),(.78,.172,.105),(1,.156,.095),(1.09,.129,.081)],'cloth',16,.004)
    form('RigTrim_Pelvis',(0,0,.929),(0,0,.98),
        [(0,.171,.111),(.1,.177,.118),(.9,.177,.118),(1,.172,.112)],'velcro',16,.0005)
    s.box((0,.121,.954),(.076,.021,.047),'graphite','RigTrim_Pelvis',.007)
    s.box((0,.133,.955),(.049,.006,.028),'steel','RigTrim_Pelvis',.002)
    for side,sign in [('L',-1),('R',1)]:
        x=.105*sign
        arm='RigTrim_Arm_'+side; fore='RigTrim_Forearm_'+side
        leg='RigTrim_Thigh_'+side; shin='RigTrim_Shin_'+side; foot='RigTrim_Foot_'+side
        shoulder=(2*x,0,1.39); elbow=(2*x,.08,1.10); hand=(.084*sign,.354,1.26)
        hip=(x,0,.88);knee=(x,0,.48);ankle=(x,0,.10)
        # A soft shoulder cap turns into the sleeve and overlaps the shirt.
        form(arm,shoulder,elbow,[(-.20,.042,.042),(-.145,.077,.077),(-.062,.087,.085),(.05,.090,.090),
            (.21,.085,.086),(.37,.080,.082),(.44,.082,.084),(.47,.077,.076),(.55,.078,.077),
            (.67,.072,.077),(.705,.075,.079),(.74,.069,.069),(.83,.070,.075),(.875,.068,.071),
            (.963,.066,.064),(1.05,.058,.060),(1.16,.031,.034)],n=14,wrinkle=.0045,seed=sign)
        for frac in (.37,.71):
            form(arm,shoulder,elbow,[(frac-.017,.080,.081),(frac,.082,.082),(frac+.028,.08,.082)],
                 'mask',12,.0006)
        form(fore,elbow,hand,[(-.13,.043,.039),(-.06,.062,.060),(.05,.066,.068),(.165,.068,.071),
            (.225,.066,.070),(.27,.073,.073),(.32,.063,.065),(.39,.066,.069),
            (.45,.061,.064),(.53,.063,.064),(.59,.055,.057),(.63,.057,.061),
            (.68,.052,.054),(.72,.051,.05),(.745,.046,.048),(.79,.036,.035)],n=14,wrinkle=.004,seed=3.1*sign)
        form(fore,elbow,hand,[(.588,.059,.059),(.603,.060,.062),(.665,.06,.061),(.678,.052,.056)],'olive',12,.0012)
        form(fore,elbow,hand,[(.594,.060,.061),(.601,.061,.063),(.615,.061,.063)],'velcro',12,.0003)
        # Articulated jacket gusset. No piece is parented across an armpit.
        form('RigTrim_Spine',(x*1.32,-.006,1.32),(x*1.32,-.006,1.43),[
            (-.85,.052,.073),(-.2,.067,.088),(.45,.071,.089),(.86,.06,.074),(1.05,.032,.048)],'mask',12)
        # Room in the seat, a reinforced knee and bloused shins over the boots.
        form(leg,hip,knee,[(-.202,.042,.054),(-.135,.076,.085),(-.049,.096,.103),(.096,.099,.111,-.006),
            (.23,.094,.11),(.315,.097,.109),(.36,.091,.102),(.48,.091,.103),(.62,.086,.093),
            (.664,.084,.093),(.70,.088,.096),(.73,.081,.090),(.78,.08,.083),(.863,.080,.087),(.907,.076,.08),
            (.992,.071,.073),(1.09,.061,.057),(1.15,.036,.037)],n=16,wrinkle=.0048,seed=side=='R')
        form(leg,hip,knee,[(.742,.087,.094),(.756,.088,.095),(.810,.087,.093),(.819,.083,.086)],'mask',14,.0004)
        form(shin,knee,ankle,[(-.138,.044,.048),(-.081,.064,.065),(.015,.074,.074),(.139,.074,.075),
            (.171,.078,.078),(.236,.075,.078),(.348,.077,.088,-.010),(.396,.078,.086,-.013),
            (.45,.072,.083,-.012),(.522,.073,.079,-.014),(.605,.067,.077,-.012),
            (.645,.070,.078,-.01),(.69,.065,.069,-.01),(.751,.066,.076,-.01),
            (.811,.069,.072,-.009),(.857,.058,.064,-.008),(.89,.056,.059),(.944,.046,.057)],n=14,wrinkle=.0045,seed=4.2*sign)
        form(shin,knee,ankle,[(.808,.070,.076,-.009),(.831,.070,.077,-.009),(.85,.067,.071,-.009),(.885,.062,.069,-.009)],'mask',14,.001)
        # Contoured boot, overlapping collar, toe box, ankle surround and eyelets.
        form(foot,(x,0,0),(x,0,.20),[(.151,.054,.126,.047),(.245,.061,.132,.047),
            (.381,.058,.127,.046),(.478,.057,.115,.039),(.55,.057,.091,.017),(.67,.054,.076,-.002),
            (.76,.056,.068,-.006),(.91,.054,.067,-.007),(.977,.049,.063,-.008)],'boots',14,.001)
        form(foot,(x,0,0),(x,0,.20),[(.15,.056,.125,.049),(.22,.064,.135,.048),(.30,.064,.134,.047),(.339,.061,.132,.047)],'graphite',14,.0005)
        # A visible heel, split sole, collar and traction ribs under the toe.
        s.box((x,-.043,.026),(.095,.069,.021),'rubber',foot,.005)
        for j in range(5):
            s.box((x,.025+j*.03,.027),(.094 if j<4 else .074,.023,.019),'rubber',foot,.004)
        for i in range(4):
            h=.104+.015*i;y=.114-.015*i
            for turn in (-1,1):
                s.tube((x+.028*turn,y,h),(x-.028*turn,y-.013,h+.012),.0033,'web',foot,n=5)
        s.box((x,-.074,.12),(.073,.017,.089),'velcro',foot,.006)
        for off in (-.11,-.065,.078,.126):
            s.box((off*sign,.106,.955),(.017,.018,.062),'straps','RigTrim_Pelvis',.003)
    obj=s.mesh(rig,role+' | combat uniform',mats)
    # Keep one continuous mapping down each panel. Do not stamp a tiny copy of
    # an entire camouflage tile on each triangle.
    data=obj.data
    uv=data.uv_layers.active
    materials=list(mats)
    for face in data.polygons:
        material=materials[face.material_index]
        if material in ('cloth','mask','boots','olive'):face.use_smooth=True
        if material not in ('cloth','mask','boots','olive','velcro'):continue
        for index in face.loop_indices:
            p=data.vertices[data.loops[index].vertex_index].co
            # Map the side of each sleeve along its length so the pattern
            # stays consistent as the elbow folds.
            u=.5+(abs(p.x)-.148)*1.54+p.y*.46
            v=1-(p.z%1.01)*.9 if p.z<.99 else 1-(p.z-.96)*1.46
            if p.z>.998 and p.y>.106:
                u=.40+(abs(p.x)-.148)*1.55+p.y*.69
                v=1-(p.z-.96)*1.43-p.y*.72
            uv.data[index].uv=(max(.015,min(.985,u)),max(.015,min(.985,v)))
    return obj
