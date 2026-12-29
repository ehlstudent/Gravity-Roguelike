# Generates the placeholder sounds in Assets/Resources/Audio (numpy + scipy).
# Usage from repo root: python3 Tools/AudioGen/generate_placeholder_audio.py
# Note: rerunning creates new .meta guids; delete old .wav.meta files only if you want that.
import numpy as np, os, wave, uuid, sys
from scipy.signal import butter, lfilter, sosfilt
SR=44100
OUT=sys.argv[1] if len(sys.argv)>1 else "Assets/Resources/Audio"
rng=np.random.default_rng(1234)
def t(d): return np.arange(int(SR*d))/SR
def env_ad(n,a,d_curve=4.0):
    x=np.linspace(0,1,n); na=max(1,int(n*a))
    e=np.ones(n); e[:na]=np.linspace(0,1,na); e[na:]=np.exp(-d_curve*np.linspace(0,1,n-na))
    return e
def sweep_sine(f0,f1,d,curve='exp'):
    tt=t(d); 
    f=f0*(f1/f0)**(tt/d) if curve=='exp' else np.linspace(f0,f1,len(tt))
    return np.sin(2*np.pi*np.cumsum(f)/SR)
def bp(x,lo,hi,order=2):
    sos=butter(order,[lo/(SR/2),min(hi/(SR/2),0.99)],btype='band',output='sos'); return sosfilt(sos,x)
def lp(x,f,order=2):
    sos=butter(order,min(f/(SR/2),0.99),btype='low',output='sos'); return sosfilt(sos,x)
def hp(x,f,order=2):
    sos=butter(order,f/(SR/2),btype='high',output='sos'); return sosfilt(sos,x)
def sweep_filter(x,f0,f1,q_bw=0.6,blocks=64):
    # time-varying band-pass in blocks (cheap)
    out=np.zeros_like(x); n=len(x); bs=n//blocks+1
    for i in range(blocks):
        s=i*bs; e=min(n,s+bs)
        if s>=n: break
        f=f0*(f1/f0)**(i/(blocks-1))
        seg=bp(np.concatenate([x[max(0,s-256):s],x[s:e]]),f*(1-q_bw/2),f*(1+q_bw/2))
        out[s:e]=seg[-(e-s):]
    return out
def echo(x,delays=((0.12,0.35),(0.27,0.18))):
    tail=int(SR*max(d for d,_ in delays))+1
    y=np.concatenate([x,np.zeros(tail)])
    for d,g in delays:
        k=int(SR*d); y[k:k+len(x)]+=x*g
    return y
def norm(x,peak=0.8):
    m=np.max(np.abs(x))+1e-9; return x/m*peak
def fade(x,fi=0.003,fo=0.02):
    n=len(x); a=int(SR*fi); b=int(SR*fo)
    x=x.copy(); 
    if a: x[:a]*=np.linspace(0,1,a)
    if b: x[-b:]*=np.linspace(1,0,b)
    return x
def save(name,x,peak=0.8):
    path=os.path.join(OUT,name+'.wav'); os.makedirs(os.path.dirname(path),exist_ok=True)
    y=(np.clip(fade(norm(x,peak)),-1,1)*32767).astype(np.int16)
    with wave.open(path,'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(y.tobytes())
    with open(path+'.meta','w') as m: m.write(f"fileFormatVersion: 2\nguid: {uuid.uuid4().hex}")
def noise(d): return rng.standard_normal(int(SR*d))
def brown(d):
    w=noise(d); b=np.cumsum(w); b-=np.linspace(b[0],b[-1],len(b)); return b/np.max(np.abs(b))

# --- attacks ---
for i in range(3):
    d=0.2+0.03*i; n=noise(d)
    x=sweep_filter(n,700+150*i,2600+300*i,0.7)*env_ad(len(n),0.35,5)
    save(f'SFX/AttackSwing/swing_{i+1}',x,0.55)
for i in range(3):
    d=0.16; th=sweep_sine(150-15*i,55,d)*env_ad(int(SR*d),0.01,7)
    click=noise(0.012)*np.exp(-np.linspace(0,8,int(SR*0.012)))
    crunch=lp(noise(d),1800)*env_ad(int(SR*d),0.005,14)*0.5
    x=th+crunch; x[:len(click)]+=hp(click,1500)*0.8
    save(f'SFX/AttackHit/hit_{i+1}',lp(x,4000),0.85)
for i in range(2):
    # Karplus-Strong string + air
    f=170+25*i; N=int(SR/f); buf=rng.uniform(-1,1,N); out=[]
    for k in range(int(SR*0.3)):
        v=buf[k%N]; nxt=buf[(k+1)%N]; buf[k%N]=0.5*(v+nxt)*0.994; out.append(v)
    x=np.array(out)*env_ad(len(out),0.002,4)+sweep_filter(noise(0.3),2500,900,0.8)*env_ad(int(SR*0.3),0.05,8)*0.4
    save(f'SFX/BowShot/bow_{i+1}',x,0.6)
for i in range(2):
    d=0.42; tt=t(d)
    chirp=sweep_sine(380+60*i,1250+150*i,d)*(0.6+0.4*np.sin(2*np.pi*18*tt))
    shimmer=sum(np.sin(2*np.pi*(f*(1+0.2*tt))*tt+rng.uniform(0,6)) for f in (1800,2400,3100))*0.15*rng.uniform(0.6,1,len(tt))
    x=(chirp+shimmer)*env_ad(len(tt),0.15,3)
    save(f'SFX/MageCast/cast_{i+1}',lp(x,6000),0.5)
# --- damage ---
for i in range(2):
    d=0.24; tt=t(d)
    f=np.linspace(230-20*i,110,len(tt)); sq=np.sign(np.sin(2*np.pi*np.cumsum(f)/SR))
    x=lp(sq,1400)*env_ad(len(tt),0.01,5)+lp(noise(d),900)*env_ad(len(tt),0.005,10)*0.6
    save(f'SFX/PlayerHurt/hurt_{i+1}',x,0.7)
for i in range(3):
    d=0.14; tt=t(d)
    wob=sweep_sine(320+40*i,170,d)*(1+0.3*np.sin(2*np.pi*35*tt))
    x=wob*env_ad(len(tt),0.01,6)+lp(noise(d),1200)*env_ad(len(tt),0.002,12)*0.7
    save(f'SFX/EnemyHurt/enemy_hurt_{i+1}',x,0.6)
for i in range(2):
    d=0.5; tt=t(d)
    tone=sweep_sine(420-40*i,70,d)*env_ad(len(tt),0.01,4)
    pop=np.zeros(len(tt)); k=int(SR*0.03); pop[:k]=lp(noise(0.03),3000)*np.exp(-np.linspace(0,6,k))
    tail=lp(noise(d),700)*env_ad(len(tt),0.05,5)*0.5
    save(f'SFX/EnemyDeath/enemy_death_{i+1}',tone+pop+tail,0.75)
# --- pickups ---
def tri(f,d): tt=t(d); return 2*np.abs(2*((f*tt)%1)-1)-1
def note(f,d,dec=6): return (tri(f,d)*0.6+np.sin(2*np.pi*f*2*t(d))*0.2)*env_ad(int(SR*d),0.01,dec)
def seq(notes,step):
    total=step*(len(notes)-1)+0.35; y=np.zeros(int(SR*total))
    for j,f in enumerate(notes):
        s=int(SR*step*j); n=note(f,0.35); y[s:s+len(n)]+=n
    return y
save('SFX/ItemPickup/item_1',echo(seq([659.3,830.6,987.8],0.07),((0.09,0.25),)),0.6)
save('SFX/HeartPickup/heart_1',echo(seq([523.3,784.0],0.1),((0.1,0.2),)),0.6)
for i in range(2):
    d=0.35; tt=t(d)
    x=(np.sin(2*np.pi*(1900+120*i)*tt)+0.6*np.sin(2*np.pi*(2850+150*i)*tt))*env_ad(len(tt),0.002,9)
    x2=np.zeros(len(tt)); s=int(SR*0.06); x2[s:]=x[:len(tt)-s]*0.7
    save(f'SFX/GoldPickup/gold_{i+1}',x+x2,0.45)
# --- gravity ---
for i in range(2):
    d=0.4; tt=t(d)
    wh=sweep_filter(noise(d),220+30*i,1400+200*i,0.9)*env_ad(len(tt),0.3,4)
    sub=sweep_sine(55,95,d)*env_ad(len(tt),0.2,3)*0.6
    save(f'SFX/GravityTurn/turn_{i+1}',wh+sub,0.7)
d=0.26; tt=t(d)
buzz=lp(np.sign(np.sin(2*np.pi*88*tt)),700)*env_ad(len(tt),0.01,5)
pulse=((tt%0.1)<0.06).astype(float)
thunk=sweep_sine(110,50,d)*env_ad(len(tt),0.005,10)
save('SFX/GravityBlocked/blocked_1',buzz*pulse*0.8+thunk,0.6)
# --- ui ---
for i in range(2):
    d=0.03; tt=t(d); x=np.sin(2*np.pi*(2100+200*i)*tt)*np.exp(-np.linspace(0,10,len(tt)))
    save(f'UI/UiHover/hover_{i+1}',x,0.25)
d=0.06; tt=t(d)
x=(np.sin(2*np.pi*1250*tt)+0.6*np.sin(2*np.pi*620*tt))*np.exp(-np.linspace(0,9,len(tt)))
save('UI/UiClick/click_1',x,0.4)
# --- ambience ---
d=22.0; tt=t(d)
rum=lp(brown(d),140,4)
lfo=0.6+0.4*np.sin(2*np.pi*tt/d*3)          # integer cycles over the loop -> seamless
air=bp(noise(d),300,900)*(0.5+0.5*np.sin(2*np.pi*tt/d*2+1.3))*0.18
drone=(np.sin(2*np.pi*55*tt)+0.5*np.sin(2*np.pi*82.5*tt+0.7))*(0.5+0.5*np.sin(2*np.pi*tt/d*4))*0.08
loop=rum*lfo+air+drone
# crossfade tail into head for a click-free loop
xf=int(SR*2.0); head=loop[:xf].copy(); loop=loop[xf:]; loop[-xf:]=loop[-xf:]*np.linspace(1,0,xf)+head*np.linspace(0,1,xf)
y=(np.clip(norm(loop,0.6),-1,1)*32767).astype(np.int16)
p=os.path.join(OUT,'Ambient/CaveLoop/cave_loop.wav'); os.makedirs(os.path.dirname(p),exist_ok=True)
with wave.open(p,'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(y.tobytes())
open(p+'.meta','w').write(f"fileFormatVersion: 2\nguid: {uuid.uuid4().hex}")
for i in range(4):
    d=0.25; drop=sweep_sine(1600-150*i,650-40*i,0.06)
    x=np.zeros(int(SR*d)); x[:len(drop)]=drop*np.exp(-np.linspace(0,5,len(drop)))
    save(f'Ambient/Drip/drip_{i+1}',echo(x,((0.11,0.4),(0.23,0.25),(0.37,0.14),(0.55,0.07))),0.5)
for i in range(2):
    d=5.0+i; tt=t(d)
    sw=np.sin(np.pi*tt/d)**2
    x=sweep_filter(noise(d),350+80*i,900+120*i,0.5,blocks=96)*sw*(0.8+0.2*np.sin(2*np.pi*0.7*tt))
    save(f'Ambient/Wind/wind_{i+1}',x,0.45)
for i in range(2):
    d=3.5; tt=t(d)
    x=lp(brown(d),90+20*i,4)*np.sin(np.pi*tt/d)**1.5
    save(f'Ambient/Rumble/rumble_{i+1}',x,0.7)
print('done')
