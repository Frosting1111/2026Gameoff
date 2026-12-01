"""Original sixty-second ambient cues for Surreal Clinic.
Deterministic synthesis; no sampled recordings or third-party melodies.
"""
from pathlib import Path
import json, math, re, struct, subprocess, shutil, csv, zipfile
import numpy as np
from scipy import signal
from scipy.io import wavfile
from scipy.fft import rfft, irfft, rfftfreq

ROOT=Path(__file__).resolve().parent
OUT=ROOT/'Surreal_Clinic_BGM'
for folder in ['WAV','OGG','MIDI','Source']:(OUT/folder).mkdir(parents=True,exist_ok=True)
(ROOT/'private').mkdir(exist_ok=True)
(ROOT/'MP3').mkdir(exist_ok=True)
SR=44100;SECONDS=60;N=SR*SECONDS;BPM=64;BEAT=60/BPM

def C(root, notes):return {'root':root,'notes':notes}
SCORES=[
 {'id':'01_Main_Menu','title':'Quiet Admission','instrument':'felt','seed':101,'loop':True,
  'chords':[C(43,[55,59,62,66,69]),C(40,[55,59,62,66,71]),C(36,[55,59,62,64,67]),C(38,[54,57,62,64,69])]*2,
  'melody':[(1.5,74,2.8),(6,78,3),(10.5,76,2.5),(15,71,4),(22,69,2),(25,74,4),(34,78,3),(39,81,3.5),(44,76,4),(49,74,3),(56,71,3),(60,69,2)],
  'mood':'Still, hazy and reassuring; sparse felt piano, breathing pads and a distant room.'},
 {'id':'02_Chapter_1_Size','title':'Rooms Within Rooms','instrument':'felt','seed':202,'loop':True,
  'chords':[C(33,[57,60,64,67,71]),C(36,[55,59,62,64,67]),C(41,[57,60,64,67,72]),C(40,[55,59,62,64,67])]*2,
  'melody':[(.5,57,3),(4.5,64,1.6),(8,72,4),(15.5,71,1.8),(19,69,4),(27,76,4),(34,72,2),(39,67,3),(45,69,2),(48,74,4),(56,72,3),(61,71,2)],
  'mood':'Gentle register expansion, intimate low notes opening into a spacious upper register.'},
 {'id':'03_Chapter_2_Eyesight','title':'Between Two Colors','instrument':'rhodes','seed':303,'loop':True,
  'chords':[C(38,[53,57,60,64,69]),C(34,[53,57,60,62,65]),C(41,[57,60,64,67,72]),C(36,[55,60,62,64,67])]*2,
  'melody':[(2,74,2),(5,77,3.5),(12,76,2),(16,72,3),(22.5,69,2),(26,67,3),(33,72,2.5),(37,76,2),(42,79,4),(48,77,2),(54,74,3),(60,76,2)],
  'mood':'Soft electric keys and subtle differences in harmonic color; no abrupt tonal changes.'},
 {'id':'04_Chapter_3_Reflection','title':'A Room Answering','instrument':'bell','seed':404,'loop':True,
  'chords':[C(41,[57,60,64,67,72]),C(33,[55,59,60,64,69]),C(38,[57,60,64,65,69]),C(36,[55,59,62,64,67])]*2,
  'melody':[(1,69,2),(5,72,2),(10.5,71,3),(17,76,2.5),(21,79,3),(27.5,74,2),(34,72,2.5),(38,77,2),(43,81,3.5),(49,76,3),(54.5,79,2.5),(60,74,2)],
  'mood':'Delicate rounded tones with a soft stereo answering echo; spacious rather than metallic.'},
 {'id':'05_Chapter_4_Existence','title':'The Unseen Interval','instrument':'felt','seed':505,'loop':True,
  'chords':[C(40,[55,59,62,66,71]),C(36,[55,59,62,64,67]),C(33,[55,59,60,64,69]),C(35,[54,57,59,62,66])]*2,
  'melody':[(3,76,3),(11,79,2),(19,74,4),(28,71,2),(36,78,2.5),(42,69,2),(47,76,3),(53.5,74,2),(58,79,2),(62,72,1.5)],
  'mood':'Long meaningful rests, a very soft sustained bed, isolated notes that recede into silence.'},
 {'id':'06_Chapter_5_Life','title':'A Little More Daylight','instrument':'pluck','seed':606,'loop':True,
  'chords':[C(38,[54,57,61,64,69]),C(35,[54,57,61,64,66]),C(43,[55,59,62,66,69]),C(33,[57,59,61,64,66])]*2,
  'melody':[(1,67,1.5),(4,71,2),(8.5,74,2.5),(14,69,2),(18,76,3),(23,79,2),(28,78,2.5),(34,74,2),(39,71,2),(43,72,2),(46.5,76,2),(51,81,3),(56,79,2),(60,74,2)],
  'mood':'Warm plucked keys and clearer air, hopeful but quiet, with no triumphant climax.'},
 {'id':'07_Radio','title':'A Song Through the Wall','instrument':'radio','seed':707,'loop':True,
  'chords':[C(34,[53,57,60,62,65]),C(31,[53,57,58,62,65]),C(39,[55,58,62,65,67]),C(41,[57,60,62,65,69])]*2,
  'melody':[(1,62,2),(3.5,65,2),(6,67,3.5),(10.5,69,2.5),(14,65,2),(17,62,3),(21,60,2),(24,65,3),(29,70,3),(33,69,2),(36,67,3),(40,65,2),(44,62,4),(49,60,2),(52,62,2),(55,65,3),(60,62,2)],
  'mood':'An original wordless synthetic vocal song heard through a small mono radio, with very quiet soft interference.'},
 {'id':'08_Ending','title':'When the Room Becomes Morning','instrument':'felt','seed':808,'loop':False,
  'chords':[C(42,[54,57,61,64,68]),C(43,[55,59,62,66,69]),C(38,[54,57,61,64,69]),C(33,[57,59,61,64,69]),C(35,[54,57,61,64,66]),C(43,[55,59,62,66,69]),C(33,[57,59,61,64,69]),C(38,[54,57,61,64,69])],
  'melody':[(3,66,3),(8,69,2.5),(13,76,3),(19,74,2),(24,71,2),(28,73,3),(33,78,2),(37,76,2),(41,81,3),(46,78,2.5),(50,76,3),(55,74,5)],
  'mood':'Gradually waking from a deep dream: muffled opening, rising warmth, a gentle major resolution, and a complete fade.'},
]

def midi_frequency(n):return 440*2**((n-69)/12)
def envelope(t,hold,attack=.03,release=1.5):
    e=(1-np.exp(-t/max(attack,1e-4)))**2
    e*=np.exp(-np.maximum(t-hold,0)/release)
    e[-min(512,len(e)):]*=np.linspace(1,0,min(512,len(e)))
    return e

def tone(note,hold,kind,rng,previous=None,vowel=0):
    length=min(hold+5.5,18) if kind!='pad' else hold+5.5
    t=np.arange(int(length*SR),dtype=np.float64)/SR;f=midi_frequency(note)
    if kind=='pad':
        y=np.zeros_like(t)
        for detune,weight in [(-3.1,.29),(0,.42),(3.6,.29)]:
            freq=f*2**(detune/1200)
            phase=2*np.pi*freq*t+rng.uniform(0,2*np.pi)
            drift=.055*np.sin(2*np.pi*.13*t+rng.uniform(0,6))
            for h,w in [(1,1),(2,.16),(3,.045)]:y+=weight*w*np.sin(h*(phase+drift))
        e=envelope(t,hold,1.5,1.8)
        e*=.9+.1*np.sin(2*np.pi*.09*t+.5)
        return (y*e*.65).astype(np.float32)
    if kind=='voice':
        f0=np.full_like(t,f)
        if previous is not None:
            f0+=(midi_frequency(previous)-f)*np.exp(-t/.085)
        cents=(3.6*np.sin(2*np.pi*5.1*t)+1.8*np.sin(2*np.pi*.7*t))*(1-np.exp(-t/.25))
        f0*=2**(cents/1200)
        phase=2*np.pi*np.cumsum(f0)/SR
        forms=[(360,70),(950,125),(2350,240)] if vowel%2==0 else [(610,110),(1120,150),(2500,260)]
        y=np.zeros_like(t)
        for h in range(1,23):
            hz=h*f
            weight=(.10+sum(g*np.exp(-.5*((hz-ff)/bw)**2) for (ff,bw),g in zip(forms,[5.2,3.1,.7])))/(h**1.35)
            y+=weight*np.sin(h*phase-.18*h)
        y/=max(np.max(np.abs(y)),1e-6)
        breath=signal.sosfilt(signal.butter(2,[800,3000],btype='bandpass',fs=SR,output='sos'),rng.standard_normal(len(t)))
        e=envelope(t,hold,.13,.16)
        e*=.97+.03*np.sin(2*np.pi*2.3*t)
        return ((y+.015*breath)*e).astype(np.float32)
    y=np.zeros_like(t)
    if kind=='rhodes':
        phase=2*np.pi*f*t
        y=np.sin(phase+.52*np.exp(-t/.65)*np.sin(2*phase))
        y+=.12*np.sin(phase*3.002)*np.exp(-t/.8)
        y*=np.exp(-t/3.5)
    elif kind=='bell':
        for ratio,amp,decay in [(1,1,4.5),(2.001,.10,2.4),(3.99,.025,.9)]:
            y+=amp*np.sin(2*np.pi*f*ratio*t)*np.exp(-t/decay)
    else:
        power=1.55 if kind=='pluck' else 1.35
        for h in range(1,10):
            amp=np.exp(-h*.22)/(h**power)
            if kind=='pluck':amp*=abs(np.sin(h*np.pi*.24))+.1
            freq=f*h*np.sqrt(1+.000055*h*h)
            decay=(4.4 if kind=='pluck' else 5.4)/(h**.64)
            y+=amp*np.cos(2*np.pi*freq*t+rng.uniform(-.03,.03))*np.exp(-t/decay)
        noise=rng.standard_normal(len(t))
        noise=signal.sosfilt(signal.butter(1,1500,fs=SR,output='sos'),noise)
        y+=noise*.008*np.exp(-t/.025)
    y*=envelope(t,hold,.012 if kind!='bell' else .025,.8)
    return (y*.72).astype(np.float32)

def add(dst,wave,start,amp=1,pan=0):
    k=int(round(start*SR))%N
    gains=np.array([np.cos((pan+1)*np.pi/4),np.sin((pan+1)*np.pi/4)],dtype=np.float32)*amp
    pos=0
    while pos<len(wave):
        count=min(N-k,len(wave)-pos)
        dst[k:k+count]+=wave[pos:pos+count,None]*gains
        k=0;pos+=count

def reverb(x,seed,rt60=5.7):
    rng=np.random.default_rng(seed);length=int(SR*7)
    t=np.arange(length)/SR
    kernels=[]
    for c in range(2):
        ir=rng.standard_normal(length)
        ir=signal.sosfilt(signal.butter(2,[220,4700],fs=SR,btype='bandpass',output='sos'),ir)
        ir*=np.exp(-6.9078*t/rt60)
        ir[:int(.032*SR)]=0
        ir=ir/(np.sqrt(np.sum(ir*ir))+1e-9)*.75
        for tm,g in [(.037,.12),(.059,.09),(.097,.07),(.137,.055)]:ir[int((tm+c*.003)*SR)]+=g
        k=np.zeros(N,dtype=np.float32);k[:length]=ir.astype(np.float32);kernels.append(rfft(k))
    wet=np.zeros_like(x)
    wet[:,0]=irfft(rfft(.77*x[:,0]+.23*x[:,1])*kernels[0],n=N)
    wet[:,1]=irfft(rfft(.77*x[:,1]+.23*x[:,0])*kernels[1],n=N)
    return x*.78+wet*.53

def eq(x,high=6100,low=35):
    freq=rfftfreq(N,1/SR)
    curve=1/np.sqrt(1+(freq/high)**10)
    curve*=np.sqrt((freq/max(low,1))**4/(1+(freq/max(low,1))**4))
    return irfft(rfft(x,axis=0)*curve[:,None],n=N,axis=0).astype(np.float32)

def compose(s):
    rng=np.random.default_rng(s['seed']);x=np.zeros((N,2),np.float32);v=np.zeros_like(x)
    notes=[]
    sparse=s['id'].startswith('05');radio=s['instrument']=='radio';ending=not s['loop']
    pad_amp=.028 if not sparse else .024
    for bar,ch in enumerate(s['chords']):
        beat=bar*8
        # Common tones are sustained across chord changes, rather than retriggered ostinatos.
        for j,note in enumerate(ch['notes']):
            w=tone(note,8*BEAT,'pad',rng)
            add(x,w,beat*BEAT,pad_amp*(.88+j*.035),np.linspace(-.7,.7,len(ch['notes']))[j])
            notes.append((0,beat,note,8,.25))
        bass=tone(ch['root'],6*BEAT,'pad',rng)
        add(x,bass,beat*BEAT,.035,0)
        notes.append((2,beat,ch['root'],6,.35))
        # Quiet accompaniment uses voiced chords, with varying spacings and rests.
        if not sparse or bar%2==0:
            upper=ch['notes'][1:4]
            for j,note in enumerate(upper):
                st=(beat+(.35 if radio else .6)+j*.32)*BEAT
                w=tone(note,2.2*BEAT,'rhodes' if radio else 'felt',rng)
                add(x,w,st,.040 if not radio else .045,(-.25,.0,.25)[j])
                notes.append((1,st/BEAT,note,2.2,.28))
    prev=None
    for i,(bt,note,dur) in enumerate(s['melody']):
        kind='voice' if radio else s['instrument']
        w=tone(note,dur*BEAT,kind,rng,previous=prev,vowel=i//3)
        amp=(.26 if radio else .17)*rng.uniform(.91,1.06)
        if sparse:amp*=.82
        pan=0 if radio else .32*np.sin(i*.89)
        add(v if radio else x,w,bt*BEAT,amp,pan)
        notes.append((3 if radio else 4,bt,note,dur,.7))
        if s['instrument']=='bell':
            add(x,w,(bt*BEAT)+.68,amp*.20,-pan)
            add(x,w,(bt*BEAT)+1.37,amp*.07,pan)
        prev=note
    if radio:
        backing=reverb(x,s['seed']+10,3.7);voice=reverb(v,s['seed']+21,2.2)
        song=(backing+voice).mean(axis=1)
        song=eq(song[:,None],3000,220)[:,0]
        # Gentle, periodic tape wow; no hard crackles or tuning squeals.
        timeline=np.arange(N,dtype=float)
        warped=(timeline+SR*.00065*np.sin(2*np.pi*timeline/N*13)+SR*.00014*np.sin(2*np.pi*timeline/N*263))%N
        song=np.interp(warped,np.arange(N+1),np.r_[song,song[0]])
        song=np.tanh(song*1.2)/1.2
        noise=rng.standard_normal(N).astype(np.float32)
        noise=eq(noise[:,None],2500,500)[:,0]
        rms=np.sqrt(np.mean(song*song))
        noise*=rms*10**(-34/20)/(np.sqrt(np.mean(noise*noise))+1e-9)
        t=np.arange(N)/SR
        noise*=.80+.20*np.sin(2*np.pi*t/15+.4)
        hum=np.sin(2*np.pi*600*t)*rms*10**(-49/20)
        result=(song+noise+hum)[:,None]
        np.save(ROOT/'private/radio_clean.npy',song)
        np.save(ROOT/'private/radio_noise.npy',noise+hum)
        noise_db=20*np.log10(np.sqrt(np.mean((noise+hum)**2))/rms)
        extra={'radio_noise_relative_db':round(float(noise_db),2),'vocal':'wordless synthesized vowels, not a human recording'}
    else:
        x=reverb(x,s['seed']+5,6.3 if sparse else 5.5)
        if ending:
            muffled=eq(x,1100,35);clear=eq(x,6100,35)
            t=np.arange(N)/SR;open_=np.clip((t-7)/36,0,1);open_=open_*open_*(3-2*open_)
            result=muffled*(1-open_[:,None])+clear*open_[:,None]
            rise=.42+.58*np.sin(np.clip(t/44,0,1)*np.pi/2)**1.2
            fade_in=np.sin(np.clip(t/3,0,1)*np.pi/2)**2
            fade_out=np.cos(np.clip((t-50)/10,0,1)*np.pi/2)**2
            result*= (rise*fade_in*fade_out)[:,None]
            result[0]=0;result[-1]=0
        else:result=eq(x)
        extra={}
    result-=result.mean(axis=0,keepdims=True)
    peak=np.max(np.abs(result));result=result/max(peak,1e-6)*.72
    if ending:result[0]=0;result[-1]=0
    return result.astype(np.float32),notes,extra

def vlq(value):
    value=int(value);out=[value&127];value>>=7
    while value:out.append((value&127)|128);value>>=7
    return bytes(reversed(out))
def write_midi(path,events):
    ppq=480;chunks=[]
    meta=b'\x00\xff\x51\x03'+int(60000000/BPM).to_bytes(3,'big')+b'\x00\xff\x58\x04\x04\x02\x18\x08'+vlq(64*ppq)+b'\xff\x2f\x00'
    chunks.append(b'MTrk'+len(meta).to_bytes(4,'big')+meta)
    for channel,program in [(0,89),(1,0),(2,32),(3,53),(4,0)]:
        sequence=[]
        for ch,beat,note,duration,velocity in events:
            if ch!=channel:continue
            sequence.append((round(beat*ppq),1,bytes([0x90|channel,note,max(1,min(127,round(velocity*100)))])))
            sequence.append((min(64*ppq,round((beat+duration)*ppq)),0,bytes([0x80|channel,note,0])))
        if not sequence:continue
        sequence.sort(key=lambda e:(e[0],e[1]));data=b'\x00'+bytes([0xc0|channel,program]);last=0
        for tick,_,msg in sequence:data+=vlq(tick-last)+msg;last=tick
        data+=vlq(64*ppq-last)+b'\xff\x2f\x00'
        chunks.append(b'MTrk'+len(data).to_bytes(4,'big')+data)
    path.write_bytes(b'MThd'+struct.pack('>IHHH',6,1,len(chunks),ppq)+b''.join(chunks))

def run(cmd):return subprocess.run(cmd,capture_output=True,text=True,check=True)
def loudness_stats(path):
    r=run(['ffmpeg','-hide_banner','-nostats','-i',str(path),'-af','loudnorm=I=-20:TP=-2:LRA=11:print_format=json','-f','null','-'])
    return json.JSONDecoder().raw_decode(r.stderr[r.stderr.rfind('{'):])[0]
def master_and_export(s,audio):
    temp=ROOT/'private'/f"{s['id']}_float.wav";wavfile.write(temp,SR,audio)
    m=loudness_stats(temp);target=-22 if s['instrument']=='radio' else -20
    # Constant gain preserves the composed dynamics and exact loop boundaries.
    gain=10**((target-float(m['input_i']))/20)
    peak_gain=10**((-2-float(m['input_tp']))/20)
    gain=min(gain,peak_gain)
    dest=OUT/'WAV'/f"{s['id']}.wav"
    run(['ffmpeg','-y','-v','error','-i',str(temp),'-af',f'volume={gain:.10f}','-c:a','pcm_s24le','-ar',str(SR),str(dest)])
    ogg=OUT/'OGG'/f"{s['id']}.ogg"
    run(['ffmpeg','-y','-v','error','-i',str(dest),'-c:a','libvorbis','-q:a','5',str(ogg)])
    mp3=ROOT/'MP3'/f"{s['id']}.mp3"
    run(['ffmpeg','-y','-v','error','-i',str(dest),'-c:a','libmp3lame','-b:a','160k',str(mp3)])
    measured=loudness_stats(dest)
    x=audio.astype(np.float64)*gain
    step=float(np.max(np.abs(x[0]-x[-1])))
    typical=float(np.quantile(np.abs(np.diff(x,axis=0)),.999))
    spec=np.abs(rfft(x[:,0]))**2;freq=rfftfreq(N,1/SR)
    hf=float(np.sum(spec[freq>6000])/max(np.sum(spec),1e-15))
    return {'duration_seconds':SECONDS,'sample_rate':SR,'channels':audio.shape[1],'integrated_lufs':float(measured['input_i']),'true_peak_dbfs':float(measured['input_tp']),'peak_sample':float(np.max(np.abs(x))),'loop_boundary_step':step,'internal_999_step':typical,'energy_above_6khz':hf,'wav':str(dest.relative_to(OUT)),'ogg':str(ogg.relative_to(OUT)),'mp3':str(mp3)}

def build():
    report=[]
    for s in SCORES:
        print('Rendering',s['id'],flush=True)
        cached=ROOT/'private'/f"{s['id']}_float.wav"
        midi=OUT/'MIDI'/f"{s['id']}.mid"
        if cached.exists() and midi.exists():
            _,audio=wavfile.read(cached);extra={}
            if s['instrument']=='radio':
                clean=np.load(ROOT/'private/radio_clean.npy');noise=np.load(ROOT/'private/radio_noise.npy')
                extra={'radio_noise_relative_db':round(float(20*np.log10(np.sqrt(np.mean(noise**2))/np.sqrt(np.mean(clean**2)))),2),'vocal':'wordless synthesized vowels, not a human recording'}
        else:
            audio,events,extra=compose(s)
            write_midi(midi,events)
        stats=master_and_export(s,audio)
        row={k:s[k] for k in ['id','title','loop','mood']};row.update(stats);row.update(extra);report.append(row)
        (ROOT/'private/progress.json').write_text(json.dumps(report,indent=2))
        print('Completed',s['id'],'LUFS',stats['integrated_lufs'],'true peak',stats['true_peak_dbfs'],flush=True)
    for s in SCORES:s['melody_intervals']=[b[1]-a[1] for a,b in zip(s['melody'],s['melody'][1:])]
    contours=[tuple(s['melody_intervals']) for s in SCORES[1:6]]
    assert len(set(contours))==5
    assert all(r['true_peak_dbfs']<=-1.9 for r in report)
    assert all(r['loop_boundary_step']<max(.012,r['internal_999_step']*2) for r in report if r['loop'])
    (OUT/'Source/score.json').write_text(json.dumps(SCORES,indent=2))
    (OUT/'Source/audio_validation.json').write_text(json.dumps(report,indent=2))
    shutil.copyfile(__file__,OUT/'Source/compose.py')
    manifest=[]
    for r in report:manifest.append({k:r[k] for k in ['id','title','duration_seconds','loop','channels','integrated_lufs','true_peak_dbfs','wav','ogg']})
    with (OUT/'Track_List.csv').open('w',newline='') as f:
        w=csv.DictWriter(f,fieldnames=list(manifest[0]));w.writeheader();w.writerows(manifest)
    shared='Original 60-second gentle ambient soundtrack for a first-person surreal spatial puzzle game. Quiet, spacious and warm, sparse melodic notes, soft felt piano or electric keys, slowly breathing analog pads, smooth long reverb, rounded transients, restrained dynamics. No loud drums, sudden impacts, harsh high frequencies, recognizable borrowed melody, or copied recording.'
    prompts=[]
    for s in SCORES:
        text=shared+' '+s['mood']+' Use a new original melodic motif and rhythmic contour, different from every other chapter. '
        text+=('A complete awakening arc and a gentle resolved ending; fade to silence, not a loop.' if not s['loop'] else 'Designed to return smoothly to its opening for looping.')
        if s['instrument']=='radio':text+=' Wordless, softly sung human-like ooh and ah vowels, vintage mono small-speaker band limitation, subtle tape wow. Interference should sit approximately 34 dB below the music: faint, smooth and never piercing. No intelligible speech, station announcement or existing song lyrics.'
        else:text+=' Instrumental only, no vocals or speech.'
        prompts.append(s['id']+' / '+s['title']+'\n'+text)
    (OUT/'Generation_Prompts_EN.txt').write_text('\n\n'.join(prompts))
    readme='''SURREAL CLINIC - ORIGINAL AMBIENT CUES

Eight original synthesized compositions, each exactly 60 seconds.
WAV: 44.1 kHz, 24-bit PCM. OGG: Vorbis quality 5.
01-06 and 08 are stereo. 07_Radio is mono for positional playback.
01-07 have circularly rendered tails for loop playback. 08_Ending has a full fade and should not loop.
The opening and chapter cues have a consistent quiet instrumental palette; all five chapter melodies have different note sequences, interval contours and phrasing.

RADIO
The voice is an intentionally synthetic, wordless vowel melody, not a human vocal recording. A dedicated natural vocal music generator has not been used. Radio hiss and interference are about 34 dB below the clean song, with a rounded limited frequency range and no sharp crackles.

REFERENCES AND ORIGINALITY
The requested references inform the broad quiet, spacious, hazy mood and the ending's awakening arc. No audio, sample, lyric or melody has been extracted from those recordings.

FILES
WAV/ and OGG/: final audio.
MIDI/: editable note and chord sequences, with general MIDI placeholder programs; MIDI timbres will differ from the rendered sound.
Source/: score, deterministic synthesizer and measured validation.
Track_List.csv: duration, loop recommendations, channels and measured levels.
Generation_Prompts_EN.txt: detailed production prompts for a future dedicated music/vocal generation pass.

These are synthesized soundtrack versions. Listen in the game and adjust playback volume to leave room for dialogue. No claim is made that the radio is a natural human singer.
'''
    (OUT/'README.txt').write_text(readme)
    (OUT/'MP3').mkdir(exist_ok=True)
    for p in (ROOT/'MP3').glob('*.mp3'):shutil.copyfile(p,OUT/'MP3'/p.name)
    (ROOT/'private/final_report.json').write_text(json.dumps(report,indent=2))
    archive=ROOT/'Surreal_Clinic_BGM_8x60s.zip'
    with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED,compresslevel=5) as z:
        for p in sorted(OUT.rglob('*')):
            if p.is_file():z.write(p,str(Path(OUT.name)/p.relative_to(OUT)))
    with zipfile.ZipFile(archive) as z:assert z.testzip() is None
    print('PACKAGE',archive,'bytes',archive.stat().st_size,flush=True)

if __name__=='__main__':build()
