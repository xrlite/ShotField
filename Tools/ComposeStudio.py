"""Original ShotField score.

Run from the repository root with:
    py Tools/ComposeStudio.py

Requires: numpy, scipy, imageio-ffmpeg.
By default writes generated tracks to repo-local `Tools/GeneratedAudio/Studio_v01`
(outside `Assets/`). Use `--legacy-dir` to target `../../../06_素材/音频/Studio_v01`,
`--sync-legacy` to mirror outputs there as well, or `--ogg-only` for `.ogg` only.
"""
import argparse
from pathlib import Path
import re
import shutil
import subprocess as sp
import numpy as np
from scipy.signal import butter, sosfilt, fftconvolve
from imageio_ffmpeg import get_ffmpeg_exe

SR = 48000
SCRIPT_PATH = Path(__file__).resolve()
REPO_ROOT = SCRIPT_PATH.parents[1]
DEFAULT_OUT_DIR = REPO_ROOT / "Tools" / "GeneratedAudio" / "Studio_v01"


def resolve_legacy_dir() -> Path:
    if len(SCRIPT_PATH.parents) <= 3:
        raise RuntimeError("Cannot resolve ../../../06_素材/音频/Studio_v01 from current path depth.")
    return SCRIPT_PATH.parents[3] / "06_素材" / "音频" / "Studio_v01"


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Generate ShotField SP01 studio audio tracks.")
    parser.add_argument(
        "--out-dir",
        type=Path,
        default=None,
        help="Output directory for generated audio (default: Tools/GeneratedAudio/Studio_v01).",
    )
    parser.add_argument(
        "--legacy-dir",
        action="store_true",
        help="Write directly to ../../../06_素材/音频/Studio_v01 instead of the repo-local path.",
    )
    parser.add_argument(
        "--sync-legacy",
        action="store_true",
        help="Also copy generated files to ../../../06_素材/音频/Studio_v01 when available.",
    )
    parser.add_argument(
        "--ogg-only",
        action="store_true",
        help="Only emit .ogg tracks needed by Sp01SoundBuild (skip .mp3).",
    )
    return parser.parse_args()


ARGS = parse_args()
if ARGS.out_dir is not None:
    ROOT = ARGS.out_dir.resolve()
elif ARGS.legacy_dir:
    ROOT = resolve_legacy_dir()
else:
    ROOT = DEFAULT_OUT_DIR
ROOT.mkdir(parents=True, exist_ok=True)
LEGACY_TARGET = resolve_legacy_dir() if (ARGS.sync_legacy and len(SCRIPT_PATH.parents) > 3) else None
if LEGACY_TARGET is not None and LEGACY_TARGET.parents[1].exists():
    LEGACY_TARGET.mkdir(parents=True, exist_ok=True)
else:
    LEGACY_TARGET = None

FF = get_ffmpeg_exe()
rng = np.random.default_rng(7615)

def band(x, low, high):
    return sosfilt(butter(2, [low, high], "band", fs=SR, output="sos"), x)

def render(name, sound, target):
    channels = sound.shape[1] if sound.ndim == 2 else 1
    args = [FF, "-hide_banner", "-f", "f32le", "-ar", str(SR), "-ac", str(channels), "-i", "-"]
    def pipe(tail, audio):
        return sp.run(args + tail, input=audio.astype("<f4").tobytes(), stderr=sp.PIPE, check=True).stderr.decode()
    stats = pipe(["-af","ebur128=peak=true","-f","null","-"], sound)
    level = float(re.findall(r"I:\s+([-\d.]+) LUFS", stats)[-1])
    sound *= min(10 ** ((target-level)/20), .78 / np.max(np.abs(sound)))
    ogg_path = ROOT / (name + ".ogg")
    pipe(["-y","-map_metadata","-1","-c:a","libvorbis","-q:a","5",str(ogg_path)], sound)
    if LEGACY_TARGET is not None and LEGACY_TARGET != ROOT:
        shutil.copy2(ogg_path, LEGACY_TARGET / ogg_path.name)
    if channels == 2 and not ARGS.ogg_only:
        mp3_path = ROOT / (name + ".mp3")
        pipe(["-y","-c:a","libmp3lame","-b:a","192k",str(mp3_path)], sound)
        if LEGACY_TARGET is not None and LEGACY_TARGET != ROOT:
            shutil.copy2(mp3_path, LEGACY_TARGET / mp3_path.name)
    print(name, round(len(sound)/SR,2), np.max(abs(sound)), flush=True)

def add(bus, at, audio, pan=0):
    start = round(at*SR) % len(bus)
    n = min(len(audio),len(bus)-start)
    stereo = audio[:,None]*np.sqrt([[.5-pan*.5,.5+pan*.5]])
    bus[start:start+n] += stereo[:n]
    bus[:len(audio)-n] += stereo[n:]

def voice(note, seconds, kind):
    t = np.arange(round(SR*seconds))/SR
    f = 440 * 2 ** ((note-69)/12)
    a = 2*np.pi*f*t
    if kind == "air":
        phase = .13*np.sin(2*np.pi*.31*t)
        y = np.sin(a+phase)+.48*np.sin(a*1.003-phase)+.22*np.sin(a*2.001)+.08*np.sin(a*3.001)
        return y*np.sin(np.pi*t/seconds)**1.65
    if kind == "wood":
        y = np.sin(a)*np.exp(-3.6*t)+.35*np.sin(3.98*a)*np.exp(-14*t)+.13*np.sin(7.13*a)*np.exp(-30*t)
    elif kind == "bass":
        y = (np.sin(a)+.22*np.sin(2*a)+.08*np.sin(3*a))*np.exp(-1.25*t)*(1-np.exp(-26*t))
    else:
        y = (np.sin(a)+.43*np.sin(a*.9991))*np.exp(-1.05*t)
        for h,g in [(2,.37),(3,.19),(4,.095),(5,.044),(7,.016)]:
            y += g*np.sin(a*h*np.sqrt(1+.00013*h*h))*np.exp(-(.9+h*.59)*t)
        y += band(rng.normal(size=len(t)),500,3200)*.15*np.exp(-47*t)
    return y*(1-np.exp(-220*t))*np.minimum(1,(seconds-t)/.14)

def suite(name,bpm,changes,melody,style):
    beat = 60/bpm
    bus = np.zeros((round(SR*beat*4*24),2))
    for bar in range(24):
        root,*chord=changes[bar%8]
        section=bar//8
        def play(b,n,g,pan,kind="felt",length=3.4):
            add(bus,(bar*4+b)*beat+rng.uniform(-.011,.011),
                voice(n,length,kind)*g*rng.uniform(.91,1.06),pan)
        play(0,root,.275,0,"bass",3.1)
        for i,n in enumerate(chord):
            play(-.8,n,.045 if style!=2 else .056,(-1)**i*.54,"air",beat*5.8)
        if style==0:
            for i,b in enumerate([0,.52,1.5,2.51,3.04]):
                if (bar%4==3 and i>1) or (section==2 and i==3): continue
                play(b,chord[[0,2,1,3,2][i]],.134-i*.012,[-.35,.21,-.24,.38,.18][i])
        elif style==1:
            for i,b in enumerate([0,.76,1.51,2,2.76,3.51]):
                if bar%4==3 and i>3: continue
                play(b,chord[[0,1,3,2,1,2][i]],.24 if i%3==0 else .15,(-1)**i*.34,"wood",1.55)
            play(2.52,root+7,.145,.05,"bass",1.25)
            if section==1 or bar%4==2:
                for i in range(8):
                    t=np.arange(5700)/SR
                    brush=band(rng.normal(size=len(t)),4300,8800)*np.exp(-46*t)*(1-np.exp(-280*t))
                    add(bus,(bar*4+i*.5+.026*(i%2))*beat,brush*.033,(-1)**i*.45)
        else:
            for i in range(3):
                play(.04*i,chord[i],.103,-.3+.24*i)
            if bar%2==0: play(2.7,chord[3],.092,.41,"wood")
        phrase=melody[bar%8]
        for i,(b,n) in enumerate(phrase):
            if section==2 and bar%2 and i>0: continue
            if section==1 and i==0: play(b+.75,n-12,.096,-.43,"wood",1.9)
            play(b,n,.205 if style!=1 else .164,.10,"felt",4.8)
            if section==1 and i==1: play(b+.51,n+7,.055,.4,"wood")
    # Circular room response preserves release tails across the loop boundary.
    for ch in range(2):
        t=np.arange(3*SR)/SR
        ir=band(rng.normal(size=len(t)),155,5100)*np.exp(-t*2.25)*(1-np.exp(-t*40))
        ir*=.37/np.linalg.norm(ir)
        for delay,amp in [(.029,.13),(.047,.09),(.081,.07)]: ir[int(SR*(delay+.003*ch))]+=amp
        wet=fftconvolve(bus[:,ch],ir)
        bus[:,ch]+=wet[:len(bus)]
        bus[:len(wet)-len(bus),ch]+=wet[len(bus):]
    render(name,bus,-21)

suite("Atrium",72,[(38,54,57,61,64),(37,52,57,59,64),(35,50,54,57,61),(31,50,54,57,59),
    (38,54,57,62,64),(42,52,57,61,64),(31,50,54,59,62),(33,52,55,59,62)],
    [[(.03,69),(1.5,73),(2.5,76)],[(1,71),(2.5,69)],[(0,66),(2,69),(3,73)],[(.5,71)],
    [(0,76),(1.5,78),(2,76)],[(1,73),(2.5,69)],[(0,71),(1,69),(2.5,66)],[(1,64)]],0)
suite("Workprint",96,[(36,52,55,59,62),(36,52,57,60,64),(33,52,55,60,64),(29,48,55,57,64),
    (38,53,57,60,64),(40,55,59,62,67),(29,52,55,57,60),(31,50,55,57,62)],
    [[(.75,67),(1.5,71),(3,74)],[(.5,72),(2,69)],[(0,67),(2.75,64)],[(1.5,69)],
    [(.75,72),(1.5,76)],[(0,74),(2.5,71)],[(0,69),(1,67),(2,64)],[(.75,62),(2,67)]],1)
suite("LastLight",64,[(33,52,55,60,64),(29,48,52,57,60),(36,52,55,59,62),(31,50,55,57,62),
    (33,48,52,55,59),(38,53,57,60,64),(29,52,55,57,60),(40,52,57,59,62)],
    [[(1,72),(2.5,71)],[(.5,69)],[(1.5,67),(3,64)],[],[(0,64),(1,69),(2.5,72)],
    [(1,74),(2.5,69)],[(.5,67),(2,64)],[(1,59)]],2)

t=np.arange(SR*24)/SR
rain=band(rng.normal(size=len(t)),570,6300)*.11+band(rng.normal(size=len(t)),96,390)*.34
rain*=1+.105*np.cos(t*2*np.pi/8)+.064*np.sin(t*2*np.pi/12)
for i in range(1950):
    n=rng.integers(0,len(t)-8200)
    x=t[:8200]
    drop=np.sin(2*np.pi*rng.uniform(540,2300)*x*(1+1.6*x))*np.exp(-rng.uniform(36,125)*x)
    rain[n:n+len(x)]+=drop*rng.uniform(.01,.095)
rain[:512]*=np.linspace(0,1,512)
rain[-512:]*=np.linspace(1,0,512)
render("Canopy",rain,-26)
for name,notes in [("Open",[62,69,76]),("Set",[57,64]),("Cut",[69,62])]:
    y=np.zeros(SR)
    for i,n in enumerate(notes):
        j=int(i*.085*SR)
        y[j:j+int(.7*SR)]+=voice(n,.7,"wood")*(1-.19*i)
    render(name,y,-23)
