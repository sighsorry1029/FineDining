"""One composite drop per pile, with the decay painted into each UV island."""
from math import sin, cos, tau, sqrt
import numpy as np
from mathutils import Vector
from Artwork import Atlas, Shape, mix, noise, saturate


def spot(u, v, x, y, w, h):
    return ((u-x)/w)**2 + ((v-y)/h)**2


def weather(tile, base, bruises, colonies, seed):
    u, v = tile.u, tile.v
    grains = noise(53*u, 38*v, seed) + .46*noise(103*u, 91*v, seed+3)
    patches = noise(28*u, 19*v, seed+5)
    for mark in bruises:
        d = spot(u,v,*mark) + .43*patches + .15*grains
        base = mix(base, [126,62,30], (1.72-d)*1.2)
        base = mix(base, mix([61,26,17], [137,73,42], v*.3+d*.49), (1.03-d)*7)
    for mark in colonies:
        d = spot(u,v,*mark) + .76*patches + .54*grains
        base = mix(base, [219,197,145], (1.37-d)*4)
        base = mix(base, mix([69,74,48], [157,157,119], .42+.44*d+.21*patches), (.78-d)*5)
    base += (19*grains + 16*patches + 8*noise(137*u,153*v,seed+1))[...,None]
    tile.paint(base * (.71+.29*saturate(v*2.4))[...,None])


def bulb(shape, tile, center, profile, bruises, lobes=6, sides=19):
    # The concentrations of rot sit in actual dimples, even seen from the side.
    rows = []
    for j,(radius,z) in enumerate(profile):
        row = []
        v = j/(len(profile)-1)
        for i in range(sides):
            u = i/sides
            a = tau*(u-.5)
            r = radius*(1+.052*cos(lobes*a+v)+.034*sin(a*3+v*5)+.023*sin(i*103+j*7.1))
            for mark in bruises:
                r *= 1-.28*max(0,1-spot(u,v,*mark))**.65
            row.append(Vector(center)+Vector((sin(a)*r,-cos(a)*r*.94,z+.044*r*cos(a*5+v*7))))
        rows.append(row)
    shape.rings(rows,tile)


def sprig(shape, tile, path, roll=0, leaf=False):
    rows = []
    points = [Vector(p[:3]) for p in path]
    for i,(p,(_,_,_,width)) in enumerate(zip(points,path)):
        tangent = (points[min(i+1,len(points)-1)]-points[max(i-1,0)]).normalized()
        side = tangent.cross(Vector((sin(roll),-cos(roll),.14))).normalized()
        up = tangent.cross(side)
        if leaf:
            cross = [(-1,0),(-.28,.24),(0,.55),(.25,.32),(1,.1),(.04,-.07)]
        else:
            cross = [(cos(tau*k/6),sin(tau*k/6)) for k in range(6)]
        rows.append([p+width*(side*x+up*y) for x,y in cross])
    shape.rings(rows,tile)


def finish(shape, atlas, name, out, width, depth, height):
    lo = Vector([min(axis) for axis in zip(*shape.verts)])
    hi = Vector([max(axis) for axis in zip(*shape.verts)])
    pivot = Vector(((lo.x+hi.x)/2,(lo.y+hi.y)/2,lo.z))
    scale = Vector([a/b for a,b in zip((width,depth,height),hi-lo)])
    shape.verts = [(p-pivot)*scale for p in shape.verts]
    return [shape.object(name, atlas.material(name, out))]


def produce(out):
    atlas, shape = Atlas(), Shape()
    turnip = atlas.tile(0,0,288,248)
    onion = atlas.tile(288,0,224,248)
    carrot = atlas.tile(0,248,320,264)
    greens = atlas.tile(320,248,128,264)
    peel = atlas.tile(448,248,64,264)

    u,v = turnip.u,turnip.v
    band = v+.08*noise(18*u,7*v) + .034*np.sin(u*11)
    skin = mix([231,192,131],mix([189,85,124],[101,41,69],v**4),(band-.43)*11)
    rot = [(.58,.55,.065,.19),(.26,.4,.07,.14),(.86,.59,.05,.12)]
    weather(turnip,skin,rot,[(.41,.72,.046,.102),(.61,.46,.044,.09),
        (.84,.67,.07,.06),(.2,.36,.037,.098)],4)
    bulb(shape,turnip,(-.31,.27,0),[(.13,.002),(.36,.09),(.50,.24),(.57,.425),(.58,.6),
        (.53,.76),(.49,.871),(.36,.97),(.23,1.01),(.096,.96)],rot,7,22)

    u,v = onion.u,onion.v
    veins = np.sin(tau*(u*15+.135*np.sin(v*8+u*13)))
    skin = mix([155,80,20],[253,185,75],v+.14*veins+.28*noise(u*31,v*3,2))
    skin += ((.62-veins)*13+7*np.sin(u*317))[...,None]
    rot = [(.566,.454,.078,.164),(.11,.42,.062,.141)]
    weather(onion,skin,rot,[(.43,.61,.041,.075),(.8,.63,.048,.09),(.28,.31,.058,.083)],9)
    bulb(shape,onion,(.475,.046,0),[(.13,.002),(.27,.037),(.369,.145),(.416,.283),(.422,.421),
        (.374,.57),(.279,.68),(.177,.754),(.098,.826),(.047,.917)],rot,8,18)
    peel.paint(mix([128,68,25],[253,175,78],.55+.44*noise(14*peel.u,peel.v*3,4)))
    sprig(shape,peel,[(.475,.046,.818,.093),(.49,.035,.954,.044),(.59,.05,1.027,.048),
        (.683,.033,.989,.036),(.734,.01,.905,.024),(.81,.01,.867,.01)])

    u,v = carrot.u,carrot.v
    ridges = 21*v+.35*noise(11*u,5*v,2)
    skin = mix([155,55,12],[255,137,33],.56+.35*noise(12*u,25*v,3))
    skin -= (34*saturate((np.sin(tau*ridges)-.72)*4)*saturate(noise(u*6,v*13,5)+.35))[...,None]
    rot = [(.573,.265,.078,.089),(.667,.697,.041,.052),(.09,.32,.09,.08)]
    weather(carrot,skin,rot,[(.68,.31,.075,.09),(.596,.61,.061,.077),(.23,.33,.07,.1)],7)
    rows = []
    profile = [(.095,.258),(.208,.254),(.25,.252),(.242,.255),(.224,.235),(.187,.203),
               (.18,.187),(.151,.164),(.129,.138),(.105,.109),(.071,.086),(.038,.043),(.006,.007)]
    for j,(radius,z) in enumerate(profile):
        row = []
        v = j/(len(profile)-1)
        for i in range(14):
            u,a = i/14,tau*(i/14-.5)
            r = radius*(1+.065*cos(a*5+v*3)+.034*sin(i+j*2)-.22*max(0,1-spot(u,v,*rot[0])))
            row.append((-.777+1.51*v**1.28,-.335-.097*v-.083*sin(v*3)-r*cos(a),1.13*(z+r*sin(a))))
        rows.append(row)
    shape.rings(rows,carrot)
    greens.paint(mix([64,53,20],[170,153,55],.52+.26*noise(12*greens.u,11*greens.v)
        +.26*np.sin(greens.u*tau*3)+.12*noise(43*greens.u,22*greens.v)))
    # Wilted tops arc away from the pile. Folded blades have a hollow centre vein.
    sprig(shape,greens,[(-.32,.254,.944,.049),(-.205,.23,1.202,.047),(-.024,.187,1.323,.095),
        (.127,.167,1.296,.127),(.222,.144,1.15,.143),(.296,.098,.99,.068),(.305,.066,.867,.008)],.36,True)
    sprig(shape,greens,[(-.314,.24,.927,.052),(-.309,.198,1.155,.06),(-.245,.172,1.299,.107),
        (-.155,.138,1.383,.066),(-.072,.164,1.37,.006)],-.46,True)
    sprig(shape,greens,[(-.324,.258,.946,.048),(-.228,.39,1.14,.043),(-.1,.46,1.207,.081),
        (.014,.48,1.143,.092),(.085,.483,.958,.009)],1.1,True)
    for y,dx,dz,roll in [(-.43,.08,.05,.49),(-.31,-.018,.13,-.53),(-.59,.034,.006,-.26)]:
        sprig(shape,greens,[(-.721,-.37,.283,.043),(-.876,y,.354+dz,.05),(-.966+dx,y,.319+dz,.075),
            (-1.049+dx,y-.033,.214+dz,.093),(-1.041+dx,y-.043,.077+dz,.056),(-.98+dx,y-.053,.012+dz,.009)],roll,True)
    return finish(shape,atlas,'RottenProduce',out,.44,.372,.352)


def loaf(shape, crust, crumb):
    u,v = crust.u,crust.v
    base = mix([117,48,24],[212,109,49],.42+.44*noise(17*u,8*v,7)+.27*noise(62*u,35*v,3))
    cut = np.abs(u-.532+.04*np.sin(5*v)+.019*noise(8*u,9*v)+.011*noise(29*u,26*v))
    base = mix(base,[70,28,14],saturate(2.4-143*cut)*saturate((v-.4)*9))
    weather(crust,base,[],[(.412,.674,.066,.167),(.34,.831,.034,.079),(.636,.9,.044,.081),
        (.77,.48,.041,.102),(.246,.326,.075,.106)],11)
    u,v = crumb.u,crumb.v
    holes = noise(23*u,19*v,22)+.47*noise(55*u,47*v,14)
    base = mix([236,173,113],[172,97,50],.29+holes*.4+.22*noise(u*9,v*14))
    base = mix(base,[90,47,28],(holes-.29)*2.1)
    base += (noise(u*92,v*89)*28)[...,None]
    crumb.paint(base)
    # Tear across a partial rye loaf. The cut has a broken lip surrounding
    # the porous crumb, and the opposite end is rounded like the baked heel.
    rows = []
    n = 25
    for j,(d,extent) in enumerate([(-.46,.21),(-.415,.56),(-.29,.85),(-.135,.973),
            (.035,1),(.177,.989),(.282,.953),(.315,.906),(.323,.84)]):
        row = []
        for i in range(n):
            a = tau*(i/n-.5)
            r = extent*(1+.035*cos(a*3+j*.21)+.027*sin(33*a+j*3.2))
            x,h = .655*r*sin(a),.472*r*cos(a)
            if i==13 and j>3:
                h -= .063
            y = d+.035*sin(i*6.81+j*.63)+.185*h
            row.append((-.437+.754*x+.56*y-.27*h,.243+.423*x-.832*y-.19*h,
                        .561+max(-.56,.918*h+.523*x-.187*d)))
        rows.append(row)
    ids = shape.rings(rows,crust,cap=False)
    shape.face(ids[0][::-1],crust,[(.48+.06*sin(tau*i/n),.14+.1*cos(tau*i/n)) for i in reversed(range(n))])
    center = shape.vertex((-.28,-.015,.479))
    coords = [(.5+.481*sin(tau*(i/n-.5)),.5+.481*cos(tau*(i/n-.5))) for i in range(n)]
    for i in range(n):
        k = (i+1)%n
        shape.face([ids[-1][i],ids[-1][k],center],crumb,[coords[i],coords[k],(.5,.5)])


def sausage(shape, skin, cut):
    u,v = skin.u,skin.v
    lines = noise(23*u,12*v,3)+.57*noise(26*u,38*v,5)
    base = mix([103,31,19],[188,76,45],.57+.45*lines+.24*noise(13*u,36*v))
    weather(skin,base,[(.56,.853,.05,.037)],[(.67,.687,.133,.072),(.848,.94,.071,.044),
        (.51,.212,.094,.074),(.741,.38,.057,.055),(.23,.48,.059,.057)],13)
    u,v = cut.u,cut.v
    bits = noise(u*13,v*13,16) + .51*noise(u*32,v*32,13)
    inside = mix([93,32,24],[197,100,73],.64+bits*.61)
    inside = mix(inside,[231,168,127],(bits-.29)*3.6)
    cut.paint(inside+(24*noise(65*u,65*v,6))[...,None])
    path = [(.056,-.247,.164,.05),(-.005,-.205,.172,.151),(-.196,-.164,.182,.168),
        (-.384,-.15,.196,.179),(-.573,-.185,.202,.19),(-.723,-.256,.219,.206),
        (-.794,-.394,.221,.202),(-.791,-.515,.22,.208),(-.736,-.637,.213,.207),
        (-.624,-.731,.204,.199),(-.469,-.786,.209,.204),(-.318,-.796,.225,.213),
        (-.147,-.83,.23,.224),(.002,-.853,.235,.218),(.121,-.912,.251,.231),
        (.211,-.991,.263,.23),(.229,-1.016,.266,.208)]
    rows = []
    n = 14
    for j,(x,y,z,radius) in enumerate(path):
        dx,dy = (Vector(path[min(len(path)-1,j+1)][:2])-Vector(path[max(0,j-1)][:2])).normalized()
        row = []
        for i in range(n):
            a = tau*(i/n-.5)
            r = radius*(1+.047*cos(5*a+j)+.027*sin(a*3-j*4.8))
            row.append((x+dy*r*cos(a),y-dx*r*cos(a),z+r*sin(a)))
        rows.append(row)
    ids = shape.rings(rows,skin,cap=False)
    shape.face(ids[0][::-1],skin,[(.48,0)]*n)
    shape.face(ids[-1],cut,[(.5+.478*cos(tau*i/n),.5+.478*sin(tau*i/n)) for i in range(n)])


def food(out):
    atlas,shape = Atlas(),Shape()
    loaf(shape,atlas.tile(0,0,320,216),atlas.tile(320,0,192,170))
    sausage(shape,atlas.tile(0,216,238,296),atlas.tile(384,170,128,116))
    stem = atlas.tile(320,170,64,116)
    stem.paint(mix([79,35,14],[182,104,45],.48+.38*noise(stem.u*11,stem.v*5)))
    apple = atlas.tile(238,286,274,226)
    u,v = apple.u,apple.v
    skin = mix([100,22,23],[205,65,39],.51+.36*noise(u*22,v*4,5)+.16*np.sin(u*52+v*4))
    skin = mix(skin,[79,29,10],(v-.85)*7)
    rot = [(.572,.635,.084,.159),(.22,.36,.053,.099),(.913,.53,.064,.18)]
    weather(apple,skin,rot,[(.413,.657,.057,.122),(.626,.423,.089,.102),(.811,.67,.042,.135),
        (.157,.369,.036,.124)],16)
    bulb(shape,apple,(.469,-.06,0),[(.084,.032),(.208,.004),(.326,.084),(.432,.241),
        (.46,.39),(.448,.544),(.423,.665),(.351,.765),(.245,.807),(.112,.78),(.048,.711)],rot,5,21)
    sprig(shape,stem,[(.467,-.06,.68,.041),(.493,-.059,.83,.033),(.55,-.055,.983,.024),
        (.634,-.083,1.039,.026),(.686,-.079,1.031,.021)])
    return finish(shape,atlas,'RottenFood',out,.493,.374,.325)
