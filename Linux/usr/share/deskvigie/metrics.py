import os, re, time, socket, subprocess, shutil
from pathlib import Path
from collections import defaultdict
import psutil as ps

def read(p, default=''):
    try:
        return Path(p).read_text().strip()
    except OSError:
        return default

def number(p, scale=1):
    try:
        return float(read(p))/scale
    except ValueError:
        return None

def delta(cur, prev, dt):
    return tuple(max(0,(v-u)/dt) for v,u in zip(cur,prev or cur))

def nvidia():
    result={}
    if shutil.which('nvidia-smi'):
        fields='name,utilization.gpu,clocks.gr,memory.used,memory.total,temperature.gpu,fan.speed,power.draw'
        try:
            rows=subprocess.check_output(['nvidia-smi','--query-gpu='+fields,'--format=csv,noheader,nounits'],timeout=3,stderr=subprocess.DEVNULL,text=True)
            for i,line in enumerate(rows.splitlines()):
                name,*data=line.split(', ')
                load,freq,used,total,temp,fan,power=[float(x) if x.replace('.','',1).isdigit() else None for x in data]
                result[f'{i} · {name}']=(load,freq,used,total,temp,fan,'%',power)
        except (OSError,ValueError,subprocess.SubprocessError):
            pass
    return result

class Metrics:
    def __init__(self):
        self.model=next((x.split(':')[-1].strip() for x in read('/proc/cpuinfo').splitlines() if x.startswith('model name')),'CPU')
        self.previous={}
        self.last=time.monotonic()
        self.nv={}
        self.public='—'
        self.energy={}
        self.proc={}
        self.sample(set())

    def sample(self,kinds):
        now=time.monotonic()
        dt=max(.01,now-self.last)
        self.last=now
        self.cores=ps.cpu_percent(percpu=True)
        self.cpu=sum(self.cores)/max(1,len(self.cores))
        self.mem=ps.virtual_memory()
        self.swap=ps.swap_memory()
        try:
            self.freq=ps.cpu_freq().current
        except (OSError,AttributeError,ValueError):
            self.freq=None
        old,self.previous=self.previous,{}
        def rate(key,*v):
            self.previous[key]=v
            return delta(v,old.get(key),dt)
        self.net={}
        try:ips=ps.net_if_addrs()
        except OSError:ips={}
        for key,v in ps.net_io_counters(pernic=True).items():
            if key=='lo':continue
            ip=next((a.address for a in ips.get(key,[]) if a.family==socket.AF_INET),'—')
            self.net[key]=(*rate('net'+key,v.bytes_recv,v.bytes_sent),ip)
        self.route=next((l.split()[0] for l in read('/proc/net/route').splitlines() if len(l.split())>1 and l.split()[1]=='00000000'),None)
        self.temp,self.fan,self.power={},{},{}
        for h in sorted(Path('/sys/class/hwmon').glob('hwmon*')):
            name=read(h/'name',h.name)
            for pattern,out,scale in [('temp',self.temp,1000),('fan',self.fan,1),('power',self.power,1e6)]:
                files=list(h.glob(pattern+'*_input'))
                if pattern=='power' and not files:files=list(h.glob('power*_average'))
                for p in files:
                    key=p.name.split('_')[0]
                    val=number(p,scale)
                    if val is not None:
                        out[f"{name} · {read(h/(key+'_label'),key)} ({h.name})"]=val
        for p in Path('/sys/class/powercap').glob('*:*'):
            e=number(p/'energy_uj',1e6)
            if e is not None:
                self.power[read(p/'name',p.name)]=rate(str(p),e)[0]
        try:self.bat=ps.sensors_battery()
        except OSError:self.bat=None
        self.charge=None
        for b in Path('/sys/class/power_supply').glob('*'):
            if read(b/'type')!='Battery':continue
            w=number(b/'power_now',1e6)
            if w is None:
                a,v=number(b/'current_now',1e6),number(b/'voltage_now',1e6)
                if None not in (a,v):w=a*v
            if w is not None:
                self.charge=(-1 if read(b/'status')=='Charging' else 1)*abs(w)
                self.power[b.name]=self.charge
        self.disk={}
        if 'Disques' in kinds:
            stats=ps.disk_io_counters(perdisk=True)
            for part in sorted(ps.disk_partitions(False),key=lambda p:p.mountpoint):
                if not os.path.isdir(part.mountpoint):continue
                if not part.device.startswith('/dev/') or part.device.startswith('/dev/loop'):continue
                try:
                    usage=ps.disk_usage(part.mountpoint)
                    dev=Path(part.device).resolve().name
                    path=Path('/sys/class/block',dev).resolve()
                    parent=path.parent.name if (path/'partition').exists() else dev
                    v=stats.get(dev) or stats.get(parent)
                    temp=next((number(t,1000) for t in (Path('/sys/class/block')/parent/'device').glob('hwmon/hwmon*/temp1_input')),None)
                    if temp is None and dev.startswith('nvme'):
                        temp=next((number(t,1000) for t in Path('/sys/class/nvme',re.match('nvme[0-9]+',dev)[0]).glob('hwmon*/temp1_input')),None)
                    io=rate('disk'+part.mountpoint,v.read_bytes,v.write_bytes,v.busy_time) if v else (0,0,0)
                    self.disk[part.mountpoint]=(dev,usage,temp,*io)
                except (OSError,AttributeError,IndexError):continue
        self.gpu=dict(self.nv)
        if 'GPU' in kinds:
            for card in sorted(Path('/sys/class/drm').glob('card[0-9]*')):
                if '-' in card.name:continue
                p=card/'device'
                driver=(p/'driver').resolve().name
                if driver=='nvidia':continue
                h=next((p/'hwmon').glob('hwmon*'),p)
                mhz=number(h/'freq1_input',1e6) or number(card/'gt_cur_freq_mhz')
                self.gpu[card.name+' · '+driver]=(number(p/'gpu_busy_percent'),mhz,number(p/'mem_info_vram_used',2**20),number(p/'mem_info_vram_total',2**20),number(h/'temp1_input',1000),number(h/'fan1_input'),' tr/min',number(h/'power1_average',1e6))
        for name,g in self.gpu.items():
            if g[-1] is not None:self.power[name]=g[-1]
        self.top=defaultdict(dict)
        if any(k.startswith('TOP') for k in kinds):
            self.processes(dt,kinds)

    def processes(self,dt,kinds):
        old,self.proc=self.proc,{}
        grouped=defaultdict(lambda:[0]*6)
        for p in ps.process_iter(['name','memory_info','cpu_times','create_time']):
            try:
                x=p.info
                cpu=x['cpu_times']
                try:
                    io=p.io_counters() if 'TOP Disques' in kinds else None
                except ps.AccessDenied:io=None
                engine=vram=0
                if kinds.intersection({'TOP GPU','TOP VRAM'}):
                    clients=set()
                    for fd in Path('/proc',str(p.pid),'fdinfo').glob('*'):
                        data=read(fd)
                        if 'drm-client-id:' not in data:continue
                        info=dict(l.split(':',1) for l in data.splitlines() if ':' in l)
                        key=(info.get('drm-pdev'),info.get('drm-client-id'))
                        if key in clients:continue
                        clients.add(key)
                        for k,v in info.items():
                            if k.startswith('drm-engine-') and v.endswith(' ns'):engine+=int(v.split()[0])
                            if k=='drm-memory-vram':vram+=int(v.split()[0])*1024
                key=(p.pid,x['create_time'])
                v=(cpu.user+cpu.system,io.read_bytes if io else 0,io.write_bytes if io else 0,engine)
                self.proc[key]=v
                load,r,w,g=delta(v,old.get(key),dt)
                a=grouped[x['name'] or '?']
                for i,val in enumerate([load*100/max(1,len(self.cores)),x['memory_info'].rss,r,w,g/1e7,vram]):a[i]+=val
            except (ps.Error,OSError,AttributeError,ValueError,IndexError):continue
        for name,(cpu,ram,r,w,gpu,vram) in grouped.items():
            for kind,val in zip(('CPU','RAM','Disques','Lecture','Écriture','GPU','VRAM'),(cpu,ram,r+w,r,w,gpu,vram)):
                if val>0:self.top[kind][name]=val
