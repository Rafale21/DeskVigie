import os,sys,json,locale,time,subprocess,shutil,threading,urllib.request,ipaddress,traceback
from pathlib import Path
import gi
gi.require_version('Gtk','3.0')
gi.require_version('Gdk','3.0')
gi.require_version('GdkPixbuf','2.0')
from gi.repository import Gtk,Gdk,GdkPixbuf,GLib,Gio
from metrics import Metrics,nvidia
from view import Panel,themes,accents
BASE=Path(__file__).resolve().parent
CFG=Path(GLib.get_user_config_dir())
FILE=CFG/'deskvigie/settings.json'
AUTO=CFG/'autostart/deskvigie.desktop'
ICON=str(BASE/'deskvigie.png')
KINDS=['CPU','NET','Disques','Horloge','GPU','Conso','Image','TOP CPU','TOP RAM','TOP Disques','TOP GPU','TOP VRAM']
LANGS=['Français','English','tlhIngan Hol','简体中文','हिन्दी','Español','العربية','বাংলা','Português','Русский','اردو']
translations=json.loads((BASE/'lang.json').read_text())
def tr(label):
    row=translations.get(label,[])
    i=cfg.get('lang',0)
    return row[i] if 0<=i<len(row) and row[i] else label

def config(path):
    d=json.loads(path.read_text())
    assert isinstance(d,dict) and isinstance(d['widgets'],list) and len(d['widgets'])<=100
    for o in d['widgets']:
        assert o['kind'] in KINDS
        for key in ('x','y','page','core','duration','small','large','period','mode','x2','y2'):
            if key in o:assert type(o[key])==int and abs(o[key])<1000000
        assert o.get('duration',120) in [30,60,120,300,600]
        for key in ('theme','accent','metric','net','volume','power','temp','fan','gpu','source','anchor'):
            if key in o:assert isinstance(o[key],str)
        if o.get("anchor"):time.strptime(o["anchor"],"%H:%M")
        assert min(o.get("period",0),o.get("large",0),o.get("small",0))>=0
        assert isinstance(o.get('hidden',[]),list)
    assert type(d.get('lang',0))==int
    return d

def save():
    FILE.parent.mkdir(parents=True,exist_ok=True)
    tmp=FILE.with_suffix('.tmp')
    tmp.write_text(json.dumps(cfg,ensure_ascii=False,indent=2))
    tmp.chmod(0o600)
    tmp.replace(FILE)

def message(text,confirm=False):
    d=Gtk.MessageDialog(text=text,buttons=Gtk.ButtonsType.YES_NO if confirm else Gtk.ButtonsType.OK)
    d.set_title('DeskVigie')
    result=d.run()
    d.destroy()
    return result==Gtk.ResponseType.YES

def prompt(title,fields):
    d=Gtk.Dialog(title=title)
    d.add_buttons(tr('Annuler'),Gtk.ResponseType.CANCEL,'OK',Gtk.ResponseType.OK)
    box=d.get_content_area()
    box.set_border_width(12)
    entries=[]
    for label,value in fields:
        box.add(Gtk.Label(label=label,xalign=0))
        e=Gtk.Entry(text=str(value),width_chars=40)
        box.add(e)
        entries.append(e)
    d.show_all()
    result=[e.get_text().strip() for e in entries] if d.run()==Gtk.ResponseType.OK else None
    d.destroy()
    return result

def background(job,cb):
    def run():
        try:v=job()
        except Exception:v=None
        GLib.idle_add(cb,v)
    threading.Thread(target=run,daemon=True).start()

def external():
    if m.public=='…':return
    m.public='…'
    def fetch():
        with urllib.request.urlopen('https://api.ipify.org',timeout=6) as f:return str(ipaddress.ip_address(f.read(80).decode().strip()))
    background(fetch,lambda value:setattr(m,'public',value or '!'))

def monitor():
    for name in ('gnome-system-monitor','mate-system-monitor','xfce4-taskmanager','ksysguard'):
        if shutil.which(name):
            subprocess.Popen([name])
            return
    message('Moniteur système introuvable.')

def area(x=None,y=None):
    display=Gdk.Display.get_default()
    mon=display.get_monitor_at_point(x,y) if x is not None else display.get_primary_monitor()
    return (mon or display.get_monitor(0)).get_workarea()

def clamp(x,y,w,h):
    a=area(x+w//2,y+h//2)
    return max(a.x,min(x,a.x+a.width-w)),max(a.y,min(y,a.y+a.height-h))

def open_uri(url):Gio.AppInfo.launch_default_for_uri(url,None)

def image_data(source):
    limit=20000000
    if source.startswith(('https://','http://')):
        f=urllib.request.urlopen(source,timeout=12)
    else:f=Path(source).expanduser().open('rb')
    with f:
        data=f.read(limit+1)
        if len(data)>limit:raise ValueError()
    loader=GdkPixbuf.PixbufLoader.new()
    def fit(loader,w,h):
        scale=min(1,4096/max(w,h))
        loader.set_size(max(1,int(w*scale)),max(1,int(h*scale)))
    loader.connect('size-prepared',fit)
    loader.write(data)
    loader.close()
    return loader.get_pixbuf().apply_embedded_orientation()

class Widget(Panel):
    def __init__(self,o):
        super().__init__(o)
        self.pix=None
        self.busy=False
        self.next=0
        self.drag=None
        self.win=Gtk.ApplicationWindow(application=app,title='DeskVigie · '+self.k)
        w=self.win
        w.set_decorated(False)
        w.set_skip_taskbar_hint(True)
        w.set_skip_pager_hint(True)
        w.set_app_paintable(True)
        w.set_resizable(False)
        w.stick()
        w.set_keep_above(o.get('above',False))
        v=w.get_screen().get_rgba_visual()
        if v:w.set_visual(v)
        w.add_events(Gdk.EventMask.BUTTON_PRESS_MASK|Gdk.EventMask.BUTTON_RELEASE_MASK|Gdk.EventMask.BUTTON1_MOTION_MASK)
        w.connect('draw',self.paint)
        w.connect('button-press-event',self.press)
        w.connect('motion-notify-event',self.motion)
        w.connect('button-release-event',self.release)
        w.connect('delete-event',lambda *_:remove(self) or True)
        self.update()
        self.place()
        w.show_all()

    def coords(self):
        return ('x2','y2') if self.k=='Image' and self.o.get('zoom') else ('x','y')

    def place(self,reset=False):
        a=area()
        x,y=self.coords()
        if reset or x not in self.o:
            left,top=a.x+a.width-self.w-8,a.y+8
            for other in widgets:
                if other is self:continue
                xx,yy=other.win.get_position()
                if abs(xx-left)<self.w and yy<=top+self.h:top=max(top,yy+other.h)
            if top+self.h>a.y+a.height:
                top=a.y+8
                left-=160*(1+len(widgets)//6)
            self.o[x],self.o[y]=left,top
        self.win.move(*clamp(self.o[x],self.o[y],self.w,self.h))

    def refresh(self):
        if self.busy or not self.o.get('source'):return
        self.busy=True
        self.status='Chargement…'
        period=self.o.get('period',0)
        now=time.time()
        self.next=now+period if period else float('inf')
        if period and self.o.get('anchor'):
            h,minute=map(int,self.o['anchor'].split(':'))
            start=time.mktime((*time.localtime()[:3],h,minute,0,0,0,-1))
            self.next=start if start>now else start+((now-start)//period+1)*period
        def done(pix):
            self.busy=False
            if self not in widgets:return
            if pix:self.pix=pix
            self.status='Échec du chargement' if not pix else ''
            self.win.set_tooltip_text(self.status or None)
            self.update()
            self.place()
        background(lambda:image_data(self.o['source']),done)

    def update(self):
        before=getattr(self,'w',0),getattr(self,'h',0)
        self.measure(m)
        if self.k=='Image':
            if time.time()>=self.next:self.refresh()
            if self.pix:
                w,h=self.pix.get_width(),self.pix.get_height()
                a=area(*self.win.get_position())
                target=self.o.get('large',480) if self.o.get('zoom') else self.o.get('small',160)
                scale=min((target or w)/w,a.width/w,a.height/h)
                self.w,self.h=max(1,int(w*scale)),max(1,int(h*scale))
        if before!=(self.w,self.h):
            self.win.set_size_request(self.w,self.h)
            self.win.resize(self.w,self.h)
        self.win.queue_draw()

    def paint(self,w,c):
        if self.pix:
            c.scale(self.w/self.pix.get_width(),self.h/self.pix.get_height())
            Gdk.cairo_set_source_pixbuf(c,self.pix,0,0)
            c.paint()
        else:self.draw(c,m)
        return True

    def press(self,w,e):
        if e.button==3:popup(self,e)
        if e.button==1:self.drag=(e.x_root,e.y_root,*w.get_position(),False)
        return True

    def motion(self,w,e):
        if not self.drag:return
        a,b,x,y,moved=self.drag
        dx,dy=int(e.x_root-a),int(e.y_root-b)
        if not moved and abs(dx)+abs(dy)<4:return
        self.drag=(a,b,x,y,True)
        x+=dx
        y+=dy
        if self.o.get('snap',True):
            r=area(int(e.x_root),int(e.y_root))
            xs=[r.x,r.x+r.width-self.w]
            ys=[r.y,r.y+r.height-self.h]
            for other in widgets:
                if other is self or not other.win.get_visible():continue
                u,v=other.win.get_position()
                if v-self.h-10<=y<=v+other.h+10:xs.extend((u,u+other.w,u-self.w,u+other.w-self.w))
                if u-self.w-10<=x<=u+other.w+10:ys.extend((v,v+other.h,v-self.h,v+other.h-self.h))
            x=min(xs,key=lambda n:abs(n-x)) if any(abs(n-x)<9 for n in xs) else x
            y=min(ys,key=lambda n:abs(n-y)) if any(abs(n-y)<9 for n in ys) else y
        x,y=clamp(x,y,self.w,self.h)
        w.move(x,y)
        xx,yy=self.coords()
        self.o[xx],self.o[yy]=x,y

    def release(self,w,e):
        if e.button!=1 or not self.drag:return
        moved=self.drag[-1]
        self.drag=None
        if moved:save();return
        if self.k=='Image':
            if not self.pix:configure(self)
            else:
                x,y=w.get_position()
                self.set('zoom',not self.o.get('zoom'))
                xx,yy=self.coords()
                self.o.setdefault(xx,x)
                self.o.setdefault(yy,y)
                self.place()
                save()
            return
        for x,y,a,b,key in self.hits:
            if x<=e.x<x+a and y<=e.y<y+b:
                if isinstance(key,tuple):self.set(*key)
                elif isinstance(key,int):self.set('core',-1 if self.o.get('core')==key else key)
                elif key=='cpu':self.set('core',-1 if self.o.get('core')==-2 else -2)
                elif key=='page':self.set(key,(self.o.get(key,0)+1)%self.pages)
                elif key=='mode':self.set(key,(self.o.get(key,0)+1)%3)
                elif key in ('max','us'):self.set(key,not self.o.get(key))
                elif key=='reset':self.peak.clear()
                elif key=='monitor':monitor()
                elif key=='refresh':external()
                elif key=='ip':
                    if m.public in ('—','!'):external()
                    elif m.public!='…':open_uri('https://whatismyipaddress.com/ip/'+m.public)
                else:popup(self,e,key)
                return
        if self.k.startswith('TOP'):monitor()

    def set(self,key,value):
        group=widgets if cfg.get('sync',True) and key in ('accent','theme','tint') else [self]
        for item in group:
            if value is None:item.o.pop(key,None)
            else:item.o[key]=value
            if key=='above':item.win.set_keep_above(value)
            if key in ('metric','net','gpu','power','temp','fan'):
                item.history.clear()
                item.peak.clear()
            item.update()
            item.place()
        save()

def configure(p):
    o=p.o
    result=prompt('Image', [('Fichier local ou URL HTTP(S)',o.get('source','')),('Largeur 1 en px (0 = originale)',o.get('small',160)),('Largeur 2 en px (0 = originale)',o.get('large',480)),('Intervalle en secondes (0 = manuel)',o.get('period',0)),('Heure de départ HH:MM (facultative)',o.get('anchor',''))])
    if not result:return
    src,a,b,t,anchor=result
    try:
        if anchor:time.strptime(anchor,'%H:%M')
        assert src and all(0<=int(x)<=999999 for x in [a,b,t])
        assert all(int(x)%80==0 for x in [a,b])
        if p.busy:return message('Chargement en cours. Réessayer dans quelques secondes.')
        o.update(source=src,small=int(a),large=int(b),period=int(t),anchor=anchor)
        p.pix=None
        p.refresh()
        save()
    except (ValueError,AssertionError):message('Vérifier la source, les largeurs multiples de 80, l’heure et la période.')

def add(k):
    o={'kind':k}
    if widgets:
        for key in ('theme','accent','tint'):
            if key in widgets[0].o:o[key]=widgets[0].o[key]
    cfg['widgets'].append(o)
    widgets.append(Widget(o))
    save()
    if k=='Image':configure(widgets[-1])

def remove(p):
    idx=widgets.index(p)
    widgets.pop(idx)
    cfg['widgets'].pop(idx)
    p.win.destroy()
    save()
    if not widgets:app.quit()

def backup(load):
    global cfg
    d=Gtk.FileChooserDialog(title='DeskVigie',action=Gtk.FileChooserAction.OPEN if load else Gtk.FileChooserAction.SAVE)
    d.add_buttons(tr('Annuler'),Gtk.ResponseType.CANCEL,'OK',Gtk.ResponseType.OK)
    if not load:
        d.set_current_name('DeskVigie-Linux.json')
        d.set_do_overwrite_confirmation(True)
    ok=d.run()==Gtk.ResponseType.OK
    name=d.get_filename()
    d.destroy()
    if not ok:return
    try:
        if load:
            new=config(Path(name))
            if not message('Remplacer les réglages actuels ? Utilise une sauvegarde de confiance. Les images configurées seront chargées.',True):return
            cfg=new
            rebuild()
        else:
            save()
            shutil.copyfile(FILE,name)
    except Exception as e:message('Erreur de sauvegarde ou de lecture. '+str(e))

def startup():
    if AUTO.exists():AUTO.unlink()
    else:
        AUTO.parent.mkdir(parents=True,exist_ok=True)
        AUTO.write_text('[Desktop Entry]\nType=Application\nName=DeskVigie\nExec=deskvigie\nIcon=deskvigie\n')

def flash(p):
    p.win.show()
    p.win.present()
    p.flash=time.monotonic()+2
    def blink():
        if p not in widgets:return False
        p.win.queue_draw()
        return time.monotonic()<p.flash
    GLib.timeout_add(125,blink)

def reset():
    if message('Restaurer les widgets par défaut et effacer leurs réglages ?',True):
        cfg.clear()
        if AUTO.exists():AUTO.unlink()
        rebuild()

def popup(p,event=None,section=None):
    global current_menu
    root=Gtk.Menu()
    current_menu=root
    def item(menu,label,action=None,checked=None):
        if checked is None:it=Gtk.MenuItem.new_with_label(tr(str(label)))
        else:
            it=Gtk.CheckMenuItem.new_with_label(tr(str(label)))
            it.set_active(bool(checked))
        menu.append(it)
        if action:it.connect('activate',lambda _:action())
        else:
            sub=Gtk.Menu()
            it.set_submenu(sub)
            return sub
    def globalset(key,v):
        cfg[key]=v
        if key=='nv' and not v:m.nv={}
        save()
    def toggle(label,key,default=False,menu=root):
        v=p.o.get(key,default)
        item(menu,label,lambda:p.set(key,not v),v)
    sections={}
    def options(label,key,data,auto=False):
        menu=item(root,label)
        sections[key]=menu
        if auto:item(menu,'Automatique',lambda:p.set(key,None),key not in p.o)
        for val,title in data.items():item(menu,title,lambda v=val:p.set(key,v),p.o.get(key)==val)
    sub=item(root,'Ajouter un widget')
    for k in KINDS:item(sub,k,lambda k=k:add(k))
    sub=item(root,'Widgets ouverts')
    for n,other in enumerate(widgets):
        child=item(sub,f'{n+1} · {other.k}')
        item(child,'Faire clignoter (2 s)',lambda w=other:flash(w))
        item(child,'Réinitialiser la position',lambda w=other:(w.place(True),w.win.show(),save()))
        item(child,'Fermer',lambda w=other:remove(w))
    item(root,'Afficher les widgets',lambda:[w.win.show() for w in widgets])
    item(root,'Masquer les widgets',lambda:[w.win.hide() for w in widgets])
    root.append(Gtk.SeparatorMenuItem())
    if p:
        k=p.k
        if k in ['CPU','NET','GPU','Conso','Disques']:
            toggle('Afficher le graphique','graph',True)
            options('Durée du graphique…','duration',{30:'30 s',60:'1 min',120:'2 min',300:'5 min',600:'10 min'})
        if k=='CPU':
            toggle('Afficher les lignes des threads','threads',True)
            item(root,'Afficher toutes les courbes CPU',lambda:p.set('core',-1))
            for key,label,source in [('temp','Température',m.temp),('fan','Ventilateur',m.fan)]:
                options(label,key,{x:f'{x} · {v:.0f}' for x,v in source.items()},True)
        if k=='NET':
            options('Interface réseau…','net',{'*':'Toutes les interfaces',**{x:x for x in m.net}},True)
            item(root,'Actualiser l’IP externe',external)
            item(root,'IP externe au lancement (ipify.org)',lambda:globalset('ip',not cfg.get('ip')),cfg.get('ip',False))
        if k in ['GPU','Conso']:
            item(root,'Interroger NVIDIA (peut réveiller le GPU)',lambda:globalset('nv',not cfg.get('nv')),cfg.get('nv',False))
            data,key,label=(m.gpu,'gpu','Carte graphique') if k=='GPU' else (m.power,'power','Capteur')
            options(label,key,{x:x for x in data},True)
        if k=='Disques':
            sub=item(root,'Volumes affichés')
            for mount,(dev,*_) in m.disk.items():
                hidden=set(p.o.get('hidden',[]))
                item(sub,dev+' · '+mount,lambda x=mount:p.set('hidden',sorted(hidden^{x})),mount not in hidden)
        if k.startswith('TOP'):
            toggle('Maxima','max')
            item(root,'Réinitialiser les maxima',p.peak.clear)
            options('TOP','metric',{x:x for x in ['CPU','RAM','Disques','Lecture','Écriture','GPU','VRAM']})
        if k=='Horloge':
            options('Horloge','mode',{0:'24 h',1:'12 h',2:'Analogique'})
            toggle('Semaine · dimanche (%U)','us')
        if k=='Image':
            item(root,'Image et actualisation',lambda:configure(p))
            item(root,'Actualiser l’image',p.refresh)
            def local():
                d=Gtk.FileChooserDialog(title='Image',action=Gtk.FileChooserAction.OPEN)
                d.add_buttons(tr('Annuler'),Gtk.ResponseType.CANCEL,'OK',Gtk.ResponseType.OK)
                if d.run()==Gtk.ResponseType.OK and not p.busy:
                    p.o['source']=d.get_filename()
                    p.refresh()
                    save()
                d.destroy()
            item(root,'Fichier local…',local)
        options('Thème','theme',{x:x for x in themes})
        options('Couleur','accent',{x:x for x in accents})
        toggle('Teinter le fond sombre','tint',True)
        item(root,'Synchroniser les thèmes',lambda:globalset('sync',not cfg.get('sync',True)),cfg.get('sync',True))
        toggle('Aimantation aux bords','snap',True)
        toggle('Toujours au premier plan','above')
        item(root,'Fermer',lambda:remove(p))
    root.append(Gtk.SeparatorMenuItem())
    item(root,'Démarrer avec Linux',startup,AUTO.exists())
    sub=item(root,'Langue')
    for n,l in enumerate(LANGS):item(sub,l,lambda i=n:globalset('lang',i),cfg.get('lang',0)==n)
    sub=item(root,'Récupération et réglages')
    item(sub,'Sauvegarder les réglages…',lambda:backup(False))
    item(sub,'Charger les réglages…',lambda:backup(True))
    item(sub,'Ouvrir le dossier des widgets',lambda:open_uri(FILE.parent.as_uri()))
    item(sub,'Réinitialiser tous les paramètres…',reset)
    sub=item(root,'Aide')
    item(sub,'Guide des widgets',lambda:open_uri((BASE/'Guide.txt').as_uri()))
    item(sub,'Faire un don',lambda:open_uri('https://ko-fi.com/noadsstudio'))
    item(root,'Quitter',app.quit)
    target=sections.get(section,root)
    if target!=root:target.detach()
    current_menu=target
    target.show_all()
    target.popup_at_pointer(event)

def tick():
    global querying
    try:
        kinds={w.k for w in widgets}
        if any(w.k.startswith('TOP') for w in widgets):
            kinds.update('TOP '+w.o.get('metric',w.k[4:]) for w in widgets if w.k.startswith('TOP'))
        if cfg.get('nv') and not querying and kinds.intersection({'GPU','Conso'}):
            querying=True
            def ready(data):
                global querying
                querying=False
                m.nv=(data or {}) if cfg.get('nv') else {}
            background(nvidia,ready)
        m.sample(kinds)
        for w in widgets:w.update()
    except Exception:traceback.print_exc()
    return True

def rebuild():
    for w in widgets:w.win.destroy()
    widgets.clear()
    if not cfg.get('widgets'):cfg['widgets']=[dict(kind=k) for k in KINDS[:4]]
    m.sample({o['kind'] for o in cfg['widgets']})
    for o in cfg['widgets']:widgets.append(Widget(o))
    save()
    if cfg.get('ip') and any(w.k=='NET' for w in widgets):external()

def activate(application):
    global tray,m,cfg,querying
    if widgets:
        for w in widgets:w.win.show();w.place()
        popup(None)
        return
    try:cfg=config(FILE)
    except Exception:cfg={}
    querying=False
    m=Metrics()
    Gtk.Window.set_default_icon_from_file(ICON)
    tray=Gtk.StatusIcon.new_from_file(ICON)
    tray.set_tooltip_text('DeskVigie')
    tray.connect('popup-menu',lambda *_:popup(None,Gtk.get_current_event()))
    tray.connect('activate',lambda *_:popup(None,Gtk.get_current_event()))
    tray.set_visible(True)
    rebuild()
    GLib.timeout_add(1000,tick)

widgets=[]
if __name__=='__main__':
    locale.setlocale(locale.LC_TIME,'')
    app=Gtk.Application(application_id='io.github.rafale21.DeskVigie')
    app.connect('activate',activate)
    sys.exit(app.run(sys.argv))
