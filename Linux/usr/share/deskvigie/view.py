import cairo, datetime, math, time
from collections import defaultdict,deque

orange='ffa84a'
purple='dbabff'
red='ff7373'
blue='62d8ff'
green='86e995'
yellow='ffdf70'
themes={'Gris foncé':'12151a','Noir':'000000','Gris':'474747','Blanc':'ffffff','Transparent':'000000'}
accents={'Mint':'88bd62','Orange':'ff8000','Bleu':'248dff','Vert':'48df70','Violet':'a459ff','Rouge':'ff3939'}
def fmt(v,s='',d=0):
    return '—' if v is None else f'{v:.{d}f}'+s
def size(v):
    for u in ['o','Ko','Mo','Go','To']:
        if v<1024:break
        v/=1024
    return fmt(v,u,1 if 0<v<100 else 0)
def rgb(code):
    return tuple(int(code[i:i+2],16)/255 for i in (0,2,4))
def choose(data,key,preferred=None):
    if key not in data:key=preferred if preferred in data else next(iter(data),None)
    return key,data.get(key)
from functools import lru_cache

CPU_STOPS = ('63e5ff','80a1ff','d69dff','ff90bf','ffaf7a','ffe78d')
DISK_STOPS = ('6eefab','5ed5ff','89a0ff','d996ff','ff90b1','ffda7a')

@lru_cache(maxsize=32)
def palette(stops,count):
    colors = [bytes.fromhex(x) for x in stops]
    result = []
    for i in range(count):
        pos = i*(len(colors)-1)/max(1,count-1)
        j = min(int(pos),len(colors)-2)
        result.append(bytes(round(a+(b-a)*(pos-j))
                            for a,b in zip(colors[j],colors[j+1])).hex())
    return tuple(result)

class Panel:
    def __init__(self,options):
        self.o=options
        self.k=options['kind']
        self.history=defaultdict(lambda:deque(maxlen=600))
        self.peak={}
        self.flash=0
        self.hits=[]
    def measure(self,m):
        o=self.o
        self.series=[]
        def record(key,v,color,scale=100,width=1):
            h=self.history[key]
            h.append(v or 0)
            self.series.append((h,color,scale,width))
        self.w=80 if self.k.startswith('TOP') else 160
        self.h=95
        self.graph=o.get('graph',True)
        gh=62 if self.graph else 0
        if self.k=='CPU':
            self.temp=choose(m.temp,o.get('temp'),next((x for x in m.temp if x.startswith(('coretemp','k10temp','zenpower','cpu'))),None))[1]
            self.fan=choose(m.fan,o.get('fan'))[1]
            self.pages=max(1,(len(m.cores)+23)//24)
            start=o.get('page',0)%self.pages*24
            self.rows=list(enumerate(m.cores))[start:start+24] if o.get('threads',True) else []
            self.h=83+gh+11*len(self.rows)+(14 if self.pages>1 and self.rows else 0)
            self.core_colors=palette(CPU_STOPS,len(m.cores))
            for i,v in enumerate(m.cores):
                self.history[i].append(v)
                if o.get('core',-1) in (-1,i):self.series.append((self.history[i],self.core_colors[i],100,1.65 if o.get("core")==i else 1))
            if o.get('core')==-2:record('cpu',m.cpu,orange,100,1.8)
            record('ram',m.mem.percent,purple,100,1.6)
            record('swap',m.swap.percent,blue)
            if self.temp is not None:record('temp',self.temp,red,100,1.5)
            if self.fan is not None:record('fan',self.fan,green,5000)
        elif self.k=='GPU':
            self.name,self.g=choose(m.gpu,o.get('gpu'))
            self.h=83+gh
            if self.g:
                load,_,used,total,temp,fan,unit,power=self.g
                for key,val,col,scale in [('load',load,orange,100),('vram',used,purple,total),('heat',temp,red,100),('fan',fan,green,100 if unit=='%' else 5000)]:
                    if val is not None and scale:record(key,val,col,scale,1.5)
        elif self.k=='NET':
            self.h=102+gh
            self.name,data=choose(m.net,o.get('net'),m.route)
            self.rx,self.tx,self.ip=data or (0,0,'—')
            if o.get('net')=='*':
                self.name='Toutes'
                self.rx=sum(x[0] for x in m.net.values())
                self.tx=sum(x[1] for x in m.net.values())
            record('rx',self.rx,blue,None,2)
            record('tx',self.tx,orange,None)
        elif self.k=='Disques':
            self.vols={x:v for x,v in m.disk.items() if x not in o.get('hidden',[])}
            self.h=28+max(1,len(self.vols))*34+gh
            self.disk_colors=dict(zip(sorted(m.disk),palette(DISK_STOPS,len(m.disk))))
            self.sel=o.get('volume') if o.get('volume') in self.vols else None
            for name,(_,_,_,r,w,b) in self.vols.items():
                col=self.disk_colors[name]
                if name==self.sel:
                    record((name,'r'),r,blue,None,1.7)
                    record((name,'w'),w,orange,None)
                else:
                    self.history[name,'r'].append(r)
                    self.history[name,'w'].append(w)
                if self.sel is None or name==self.sel:
                    record((name,'b'),b/10,col,100,1.3)
                else:
                    self.history[name,'b'].append(b/10)
        elif self.k=='Conso':
            self.name,self.watts=choose(m.power,o.get('power'))
            self.h=54+gh+(18 if m.bat else 0)
            if self.watts is not None:record('watts',abs(self.watts),orange,None,1.7)
        elif self.k=='Horloge':
            self.h=158 if o.get('mode',0)==2 else 49
        elif self.k.startswith('TOP'):
            self.metric=o.get('metric',self.k[4:])
            values=m.top.get(self.metric,{})
            for name,v in values.items():self.peak[name]=max(v,self.peak.get(name,0))
            self.leaders=sorted((self.peak if o.get('max') else values).items(),key=lambda x:-x[1])[:5]
        elif self.k=='Image':self.h=48

    def draw(self,c,m):
        o=self.o
        w=self.w-6
        self.hits=[]
        light=o.get('theme')=='Blanc'
        clear=o.get('theme')=='Transparent'
        fg='191b21' if light else 'f5f7fb'
        dim='434852' if light else 'bac5d0'
        accent=accents.get(o.get('accent','Mint'),'88bd62')
        def color(col,alpha=1):
            c.set_source_rgba(*(x*(.58 if light and col not in (dim,fg) else 1) for x in rgb(col)),alpha)
        def box(x,y,a,b,col,alpha=1):
            color(col,alpha)
            c.rectangle(x,y,a,b)
            c.fill()
        def hit(x,y,a,b,key):self.hits.append((x+3,y+3,a,b,key))
        def txt(s,x,y,a,sz=11,col=fg,right=False,bold=False):
            c.save()
            c.select_font_face('DejaVu Sans',0,int(bold))
            c.set_font_size(sz)
            s=str(s)
            width=lambda:c.text_extents(s)[4]
            if width()>a*1.22:
                s=s[:-1]+'…'
                while len(s)>1 and width()>a*1.15:s=s[:-2]+'…'
            t=width()
            c.translate(x+max(0,a-t) if right else x,y)
            c.scale(min(1,a/max(1,t)),1)
            c.move_to(0,0)
            if clear:
                c.text_path(s)
                c.set_line_width(3)
                color('000000',.85)
                c.stroke_preserve()
                color(col)
                c.fill()
            else:
                color(col)
                c.show_text(s)
            c.restore()
        def duration(x,y):
            d=o.get('duration',120)
            txt((str(d//60)+' min' if d>=60 else str(d)+' s')+' ▾',x,y,38,10,dim,True)
            hit(x,y-11,39,14,'duration')
        def graph(y):
            if not self.graph:return
            x=4
            a=w-8
            if not clear:box(x,y,a,60,'000000',.12 if light else .38)
            for i in range(5):box(x,y+i*14.75,a,1,dim,.31 if i%2==0 else .18)
            for i in range(9):box(x+i*(a-1)/8,y,1,60,dim,.14)
            d=o.get('duration',120)
            self.scale=max([1]+[max(list(h)[-d:],default=0) for h,_,s,_ in self.series if not s])
            if o.get('scale'):self.scale=o['scale']
            for h,col,s,lw in self.series:
                color(col,120/255 if self.k=="CPU" and lw==1 and col in self.core_colors else 1)
                c.set_line_width(lw)
                vals=list(h)[-d:]
                for i,v in enumerate(reversed(vals)):
                    c.line_to(x+a-i*a/(d-1),y+59-58*min(1,max(0,v/(s or self.scale))))
                c.stroke()
        c.save()
        c.set_operator(cairo.OPERATOR_SOURCE)
        c.set_source_rgba(0,0,0,0)
        c.paint()
        c.set_operator(cairo.OPERATOR_OVER)
        c.translate(3,3)
        if not clear:
            c.set_source_rgb(*rgb(themes.get(o.get('theme'),'12151a')))
            c.rectangle(0,0,w,self.h-6)
            c.fill()
            if o.get('tint',True) and not light:box(0,0,w,self.h-6,accent,.12)
        box(0,0,w,2,accent)
        k=self.k
        if k in ('CPU','GPU'):
            cpu=k=='CPU'
            txt(k,2,17,34,14,fg,False,True)
            txt(m.model if cpu else (self.name or 'Indisponible')+' ▾',37,16,w-41,9,dim,True)
            if cpu:
                load,freq,temp,fan,unit=m.cpu,m.freq,self.temp,self.fan,' tr/min'
                used,total=m.mem.total-m.mem.available,m.mem.total
                used,total=used/2**30,total/2**30
                txt('Swap',4,60,34,10,blue)
                txt(fmt(m.swap.percent,'%'),110,60,40,11,blue,True)
                hit(96,18,57,20,'cpu')
                hit(2,61,44,15,'temp')
                hit(87,61,66,15,'fan')
            else:
                load,freq,used,total,temp,fan,unit,power=self.g or (None,)*6+('%',None)
                if total and used is not None:used,total=used/1024,total/1024
                txt('Puissance',4,60,65,10,blue)
                txt(fmt(power,' W',1),74,60,76,11,blue,True)
                hit(35,0,117,18,'gpu')
            txt(fmt(freq,' MHz'),4,34,85,12,orange)
            txt(fmt(load,'%'),90,35,60,17,orange,True)
            txt('RAM' if cpu else 'VRAM',4,48,38,11,purple)
            txt(f'{used/total:.0%}  {used:.1f} | {total:.1f} Go' if total and used is not None else '—',42,48,108,11,purple,True)
            txt(fmt(temp,'°C')+(' ▾' if cpu else ''),4,74,43,11,red)
            if self.graph:duration(47,74)
            txt(fmt(fan,unit)+(' ▾' if cpu else ''),87,74,63,10,green,True)
            graph(77)
            if cpu:
                y=139 if self.graph else 77
                for i,v in self.rows:
                    col=self.core_colors[i]
                    txt(i+1,2,y+9,18,9,col)
                    box(22,y+4,70,2,'000000')
                    box(22,y+4,round(70*v/100),2,col)
                    if o.get('core')==i:box(0,y,154,10,col,.3)
                    t=next((v for key,v in m.temp.items() if ' · Core '+str(i)+' (' in key),None)
                    txt(fmt(t,'°') if t is not None else '—',93,y+9,31,9,col,True)
                    txt(fmt(v,'%'),124,y+9,28,9,col,True)
                    hit(0,y,w,11,i)
                    y+=11
                if self.pages>1 and self.rows:
                    txt(f"‹   {o.get('page',0)%self.pages+1} / {self.pages}   ›",52,y+11,55,10)
                    hit(0,y,w,15,'page')
        elif k=='NET':
            txt(k,2,17,38,14,fg,False,True)
            txt((self.name or '—')+' ▾',43,16,107,10,dim,True)
            hit(0,0,w,20,'net')
            txt('↓ Réception',4,33,70,10,blue)
            txt('Émission ↑',79,33,71,10,orange,True)
            txt(size(self.rx)+'/s',4,48,72,12,blue)
            txt(size(self.tx)+'/s',78,48,72,12,orange,True)
            graph(54)
            y=129 if self.graph else 67
            if self.graph:
                txt('Max '+size(self.scale)+'/s',4,y,98,10,dim)
                duration(111,y)
            for idx,value in enumerate((self.ip,m.public)):
                yy=y+13*(idx+1)
                txt(['IP int.','IP ext.'][idx],4,yy,34,10,dim)
                txt(value,39,yy,96,11,fg,True)
                hit(0,yy-11,136,13,['monitor','ip'][idx])
            txt('↻',137,y+26,15,13)
            hit(136,y+14,18,14,'refresh')
        elif k=='Disques':
            txt('DISQUES',2,17,95,14,fg,False,True)
            if self.graph:duration(111,16)
            y=21
            if not self.vols:txt('Aucun volume',4,43,140)
            for name,(dev,u,t,r,wr,b) in self.vols.items():
                col=self.disk_colors[name]
                selected=self.graph and name==self.sel
                if selected:
                    if not clear:box(3,y,148,14,col,65/255)
                    color(col)
                    c.set_line_width(1)
                    c.rectangle(3.5,y+.5,147,14)
                    c.stroke()
                label=dev if name=='/' else name.split('/')[-1]
                txt(('▸ ' if selected else '')+label,5,y+11,47,10,col)
                txt(fmt(t,'°'),53,y+12,23,9,red)
                txt(size(u.used)+' | '+size(u.total),77,y+11,72,10,fg,True)
                txt('↓'+size(r),3,y+26,55,11,blue)
                txt(fmt(min(100,b/10),'%'),59,y+26,35,10,col,True)
                txt(size(wr)+'↑',95,y+26,56,11,orange,True)
                box(4,y+28,146,2,col,65/255)
                if u.total:box(4,y+28,round(146*u.used/u.total),2,col)
                box(0,y+32,w,1,'000000')
                hit(0,y,w,33,('volume',None if name==self.sel else name))
                y+=34
            graph(max(55,y))
        elif k=='Conso':
            txt('CONSO',2,17,58,14,fg,False,True)
            txt((self.name or 'Capteur absent')+' ▾',62,16,88,9,dim,True)
            hit(0,0,w,20,'power')
            txt(fmt(self.watts,' W',1),3,37,93,16,orange)
            if self.graph:duration(111,36)
            graph(44)
            if m.bat:
                b=m.bat
                y=self.h-10
                col=green if b.power_plugged else red if b.percent<=15 else yellow
                txt(fmt(b.percent,'%'),3,y,39,12,col)
                if not b.power_plugged and b.secsleft>0:txt(f'{b.secsleft//3600} h {b.secsleft//60%60:02}',43,y,54,10,col)
                txt(fmt(m.charge,' W',1),97,y,54,10,col,True)
        elif k=='Horloge':
            dt=datetime.datetime.now()
            mode=o.get('mode',0)
            txt('HORLOGE',2,17,71,13,fg,False,True)
            txt(dt.strftime('%I:%M:%S %p' if mode==1 else '%H:%M:%S'),73,18,78,14,orange,True)
            txt(dt.strftime('%A %d %b').capitalize(),3,36,110,11)
            txt(dt.strftime('s%U' if o.get('us') else 's%V'),113,36,37,11,purple,True)
            if mode==2:
                for i in range(60):
                    c.save()
                    c.translate(77,96)
                    c.rotate(i*math.pi/30)
                    box(-.7,-51,1.4,6 if i%5==0 else 2,dim)
                    c.restore()
                for a,l,width,col in [(dt.hour/12+dt.minute/720,28,3,fg),(dt.minute/60+dt.second/3600,40,2,dim),(dt.second/60,45,1,orange)]:
                    c.save()
                    c.translate(77,96)
                    c.rotate(a*2*math.pi)
                    box(-width/2,-l,width,l+5,col)
                    c.restore()
            hit(112,21,42,19,'us')
            hit(0,0,w,self.h,'mode')
        elif k.startswith('TOP'):
            txt('TOP',2,15,31,12,fg,False,True)
            txt({'Disques':'I/O','Lecture':'Lec.','Écriture':'Écr.'}.get(self.metric,self.metric),33,15,39,11,orange,True)
            hit(0,0,w,18,'metric')
            txt('max ↻' if o.get('max') else 'direct',2,27,65,10,green if o.get('max') else dim)
            hit(26,17,22,12,'reset')
            hit(0,17,w,12,'max')
            if not self.leaders:txt('—',3,45,66,11,dim)
            for i,(name,v) in enumerate(self.leaders):
                s=fmt(v,'%',1) if self.metric in ('CPU','GPU') else size(v)
                a=min(39,5.6*len(s))
                txt(name,1,39+i*12,w-a-4,9)
                txt(s,w-a-1,39+i*12,a,9,blue,True)
        else:
            txt('IMAGE',3,17,110,14,fg,False,True)
            txt(getattr(self,'status','Choisir une image…'),3,34,146,11,dim)
        if self.flash>time.monotonic() and int(time.monotonic()*6)%2:box(0,0,w,self.h-6,accent,.7)
        c.restore()
